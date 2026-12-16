using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Awam.Core;

/// <summary>
/// Native Windows sampler. Process inventory comes from one NtQuerySystemInformation(SystemProcessInformation) call,
/// per-core CPU deltas from SystemProcessorPerformanceInformation, disk/GPU from a primed PDH collector, and network
/// counters from GetIfTable. Buffers and previous-sample maps are reused across samples.
/// </summary>
public sealed unsafe class WindowsSystemSampler : IMonitorSampler
{
    readonly record struct PrevProcess(long CpuTime, long CreateTime, long ReadTransfer, long WriteTransfer, string Name, ProcessMetadata Meta);

    const int MaxCores = 256;
    const int CoreInfoSize = 48;

    byte* _processBuffer;
    int _processBufferSize = 1024 * 1024;
    byte* _coreBuffer;
    readonly int _maxCoreCount;
    int _coreCount;
    long[] _prevIdle = [];
    long[] _prevTotal = [];
    bool _hasPrevCores;
    float[] _coreUsage = [];

    Dictionary<int, PrevProcess> _prev = new(512);
    Dictionary<int, PrevProcess> _next = new(512);
    ProcessInfo[] _processScratch = new ProcessInfo[1024];
    readonly WindowEnumerator _windows = new();
    HashSet<int> _visibleWindowPids = new(128);
    readonly PdhTelemetry _pdh = new();
    readonly HardwareInfo _hardware;
    long _lastTimestamp;
    long _sequence;
    double _profileNtQuery, _profileWindows, _profileLoop;

    public WindowsSystemSampler()
    {
        _hardware = HardwareInfoCollector.Collect();
        _processBuffer = (byte*)NativeMemory.Alloc((nuint)_processBufferSize);
        _maxCoreCount = Math.Clamp(Environment.ProcessorCount, 1, MaxCores);
        _coreBuffer = (byte*)NativeMemory.Alloc((nuint)(MaxCores * CoreInfoSize));
        _ = Sample(DateTimeOffset.Now); // prime CPU/IO/network counters; first published frame is the second call
    }

    public string Name => Localizer.T("Windows 原生采样器");
    public bool IsDemo => false;
    public HardwareInfo Hardware => _hardware;
    public bool PdhAvailable => _pdh.IsAvailable;
    public MonitorSnapshot? LastSnapshot { get; private set; }
    public SampleProfile LastProfile { get; private set; }

    static double Ms(long from, long to) => (to - from) * 1000.0 / Stopwatch.Frequency;

    public MonitorSnapshot Sample(DateTimeOffset timestamp)
    {
        long started = Stopwatch.GetTimestamp();
        long now = Stopwatch.GetTimestamp();
        double elapsedSeconds = _lastTimestamp == 0 ? 0 : (now - _lastTimestamp) / (double)Stopwatch.Frequency;
        if (elapsedSeconds <= 0 || elapsedSeconds > 30) elapsedSeconds = 0;
        _lastTimestamp = now;

        // Memory / commit / cache
        var mem = new Native.MemoryStatusEx { Length = (uint)Marshal.SizeOf<Native.MemoryStatusEx>() };
        Native.GlobalMemoryStatusEx(ref mem);
        long totalPhys = (long)mem.TotalPhys;
        long availPhys = (long)mem.AvailPhys;
        long usedPhys = Math.Max(0, totalPhys - availPhys);
        long commitLimit = (long)mem.TotalPageFile;
        long commitUsed = Math.Max(0, (long)mem.TotalPageFile - (long)mem.AvailPageFile);
        long afterMemory = Stopwatch.GetTimestamp();

        // CPU per logical core
        double cpuPercent = SampleCpu(out long totalCapacityDelta);
        long afterCpu = Stopwatch.GetTimestamp();

        // PDH: disk/network/cache every tick; GPU wildcard query runs every 4th tick (4s at defaults) to keep
        // the critical sampling path lean, while retaining the previous GPU values in between.
        _pdh.Sample((_sequence & 3) == 0);
        long afterPdh = Stopwatch.GetTimestamp();
        double diskRead = _pdh.DiskReadBytesPerSec;
        double diskWrite = _pdh.DiskWriteBytesPerSec;
        double diskActive = _pdh.DiskActivePercent;

        // Process inventory in one native call
        int count = ParseProcesses(timestamp, elapsedSeconds, totalCapacityDelta, out long sumRead, out long sumWrite, out int totalThreads, out int totalHandles);
        if (!_pdh.HasDisk)
        {
            // Disk counter unavailable: fall back to aggregate process IO rates.
            diskRead = elapsedSeconds > 0 ? sumRead / elapsedSeconds : 0;
            diskWrite = elapsedSeconds > 0 ? sumWrite / elapsedSeconds : 0;
        }

        double durationMs = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
        var snapshot = new MonitorSnapshot
        {
            Timestamp = timestamp,
            Sequence = ++_sequence,
            IsDemo = false,
            IsEmpty = false,
            CpuPercent = cpuPercent,
            CpuPerCore = (float[])_coreUsage.Clone(),
            CpuFrequencyMHz = _hardware.CpuBaseMHz,
            MemoryUsedBytes = usedPhys,
            MemoryTotalBytes = totalPhys,
            MemoryPercent = totalPhys > 0 ? usedPhys * 100.0 / totalPhys : 0,
            CommitUsedBytes = commitUsed,
            CommitLimitBytes = commitLimit,
            SystemCacheBytes = _pdh.SystemCacheBytes,
            DiskReadBytesPerSec = diskRead,
            DiskWriteBytesPerSec = diskWrite,
            DiskActivePercent = diskActive,
            NetRecvBytesPerSec = _pdh.NetRecvBytesPerSec,
            NetSendBytesPerSec = _pdh.NetSendBytesPerSec,
            GpuPercent = _pdh.HasGpu ? _pdh.GpuPercent : 0,
            GpuDedicatedBytes = _pdh.GpuDedicatedBytes,
            GpuSharedBytes = 0,
            GpuAvailable = _pdh.HasGpu,
            Processes = _lastProcesses!,
            TotalProcesses = count,
            TotalThreads = totalThreads,
            TotalHandles = totalHandles,
            SampleDurationMs = Math.Round(durationMs, 3),
            Warning = null,
        };
        long finished = Stopwatch.GetTimestamp();
        LastProfile = new SampleProfile(
            Ms(started, finished), Ms(started, afterMemory), Ms(afterMemory, afterCpu), Ms(afterCpu, afterPdh), Ms(afterPdh, finished),
            _profileNtQuery, _profileWindows, _profileLoop);
        LastSnapshot = snapshot;
        return snapshot;
    }

    ProcessInfo[]? _lastProcesses;

    double SampleCpu(out long totalCapacityDelta)
    {
        totalCapacityDelta = 0;
        int status = Native.NtQuerySystemInformation(Native.SystemProcessorPerformanceInformation, _coreBuffer, MaxCores * CoreInfoSize, out int returned);
        if (status != 0) return 0;
        int cores = Math.Clamp(returned / CoreInfoSize, 1, MaxCores);
        if (cores != _coreCount)
        {
            _coreCount = cores;
            _prevIdle = new long[cores];
            _prevTotal = new long[cores];
            _hasPrevCores = false;
            _coreUsage = new float[cores];
        }
        if (_coreUsage.Length != cores) _coreUsage = new float[cores];

        long sumIdle = 0, sumTotal = 0;
        for (int i = 0; i < cores; i++)
        {
            nint p = (nint)(_coreBuffer + i * CoreInfoSize);
            long idle = *(long*)p;
            long kernel = *(long*)(p + 8);
            long user = *(long*)(p + 16);
            long total = kernel + user; // kernel time includes idle time
            if (_hasPrevCores)
            {
                long dIdle = idle - _prevIdle[i];
                long dTotal = total - _prevTotal[i];
                if (dIdle < 0) dIdle = 0;
                if (dTotal < 0) dTotal = 0;
                if (dIdle > dTotal) dIdle = dTotal;
                sumIdle += dIdle;
                sumTotal += dTotal;
                _coreUsage[i] = dTotal > 0 ? (float)Math.Clamp((1.0 - (double)dIdle / dTotal) * 100.0, 0, 100) : 0f;
            }
            else
            {
                _coreUsage[i] = 0f;
            }
            _prevIdle[i] = idle;
            _prevTotal[i] = total;
        }
        _hasPrevCores = true;
        totalCapacityDelta = sumTotal;
        return sumTotal > 0 ? Math.Clamp((1.0 - (double)sumIdle / sumTotal) * 100.0, 0, 100) : 0;
    }

    int ParseProcesses(DateTimeOffset timestamp, double elapsedSeconds, long totalCapacityDelta, out long sumRead, out long sumWrite, out int totalThreads, out int totalHandles)
    {
        long parseStart = Stopwatch.GetTimestamp();
        int status = EnsureProcessBuffer();
        if (status != 0) throw new InvalidOperationException($"NtQuerySystemInformation(SystemProcessInformation) failed: 0x{status:X8}");
        long afterQuery = Stopwatch.GetTimestamp();

        HashSet<int> visibleWindowPids;
        if ((_sequence & 1) == 0)
        {
            visibleWindowPids = _windows.GetVisibleWindowPids();
            _visibleWindowPids = visibleWindowPids;
        }
        else
        {
            visibleWindowPids = _visibleWindowPids;
        }
        long afterWindows = Stopwatch.GetTimestamp();
        int processCount = 0;
        _next.Clear();
        sumRead = 0;
        sumWrite = 0;
        totalThreads = 0;
        totalHandles = 0;
        bool hasPrev = _prev.Count > 0;

        byte* p = _processBuffer;
        int guard = 0;
        while (true)
        {
            if (++guard > 100_000) break;

            int nextOffset = *(int*)(p + 0);
            int threadCount = *(int*)(p + 4);
            long createTime = *(long*)(p + 32);
            long userTime = *(long*)(p + 40);
            long kernelTime = *(long*)(p + 48);
            ushort nameBytes = *(ushort*)(p + 56);
            char* namePtr = *(char**)(p + 64);
            int basePriority = *(int*)(p + 72);
            int pid = (int)(long)*(nint*)(p + 80);
            int ppid = (int)(long)*(nint*)(p + 88);
            int handleCount = *(int*)(p + 96);
            int sessionId = *(int*)(p + 100);
            // SYSTEM_PROCESS_INFORMATION (x64): offset 8 is WorkingSetPrivateSize (private resident bytes),
            // offset 144 is the full WorkingSetSize (includes shared pages) and offset 200 is PrivatePageCount
            // (private commit / "提交内存"). The private working set is the summable per-process memory metric.
            long privateWorkingSet = Math.Max(0, *(long*)(p + 8));
            long workingSet = Math.Max(0, *(long*)(p + 144));
            long commitBytes = Math.Max(0, *(long*)(p + 200));
            if (privateWorkingSet == 0 && workingSet > 0)
                privateWorkingSet = Math.Min(workingSet, commitBytes);
            long readTransfer = *(long*)(p + 232);
            long writeTransfer = *(long*)(p + 240);

            // Reuse the previous sample's name string and metadata object for an unchanged PID + creation time.
            // Every process in steady state therefore performs zero string/metadata allocations here.
            PrevProcess old = default;
            bool hasOld = hasPrev && _prev.TryGetValue(pid, out old) && old.CreateTime == createTime;
            string name;
            ProcessMetadata meta;
            if (hasOld && old.Name is not null && old.Meta is not null)
            {
                name = old.Name;
                meta = old.Meta;
            }
            else
            {
                name = nameBytes > 0 && namePtr != null
                    ? new string(namePtr, 0, nameBytes / 2)
                    : (pid == 0 ? "Idle" : pid == 4 ? "System" : "System");
                meta = ProcessCatalog.Get(name);
            }

            long cpuTime = kernelTime + userTime;
            double cpuPercent = 0;
            double readRate = 0, writeRate = 0;
            if (hasOld)
            {
                long dCpu = cpuTime - old.CpuTime;
                if (dCpu < 0) dCpu = 0;
                if (totalCapacityDelta > 0) cpuPercent = dCpu * 100.0 / totalCapacityDelta;
                long dRead = readTransfer - old.ReadTransfer;
                long dWrite = writeTransfer - old.WriteTransfer;
                if (dRead < 0) dRead = 0;
                if (dWrite < 0) dWrite = 0;
                if (elapsedSeconds > 0)
                {
                    readRate = dRead / elapsedSeconds;
                    writeRate = dWrite / elapsedSeconds;
                }
                sumRead += dRead;
                sumWrite += dWrite;
            }
            _next[pid] = new PrevProcess(cpuTime, createTime, readTransfer, writeTransfer, name, meta);

            var category = pid <= 4 || sessionId == 0
                ? ProcessCategory.System
                : (visibleWindowPids.Contains(pid) ? ProcessCategory.Application : ProcessCategory.Background);
            if (pid != 0) // Task Manager hides the Idle pseudo-process from its process list.
            {
                if (processCount == _processScratch.Length)
                    Array.Resize(ref _processScratch, _processScratch.Length * 2);
                _processScratch[processCount++] = new ProcessInfo(
                    pid, ppid, sessionId, name, meta, category,
                    cpuPercent, workingSet, commitBytes, readRate, writeRate,
                    threadCount, handleCount, PriorityClassFromBase(basePriority), createTime,
                    _pdh.GetGpuPercentForProcess(pid), privateWorkingSet);
                totalThreads += Math.Max(0, threadCount);
                totalHandles += Math.Max(0, handleCount);
            }

            if (nextOffset == 0) break;
            p += nextOffset;
        }

        long afterLoop = Stopwatch.GetTimestamp();
        _profileNtQuery = Ms(parseStart, afterQuery);
        _profileWindows = Ms(afterQuery, afterWindows);
        _profileLoop = Ms(afterWindows, afterLoop);
        (_prev, _next) = (_next, _prev);
        // Single exact-size allocation per snapshot; the growable scratch array is reused across samples.
        var processes = new ProcessInfo[processCount];
        Array.Copy(_processScratch, processes, processCount);
        _lastProcesses = processes;
        return processCount;
    }

    static int PriorityClassFromBase(int basePriority) => basePriority switch
    {
        <= 4 => 0x40,
        <= 6 => 0x4000,
        <= 8 => 0x20,
        <= 10 => 0x8000,
        < 24 => 0x80,
        _ => 0x100,
    };

    int EnsureProcessBuffer()
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            int status = Native.NtQuerySystemInformation(Native.SystemProcessInformation, _processBuffer, _processBufferSize, out int returnLength);
            if (status == Native.StatusSuccess) return 0;
            if (status != Native.StatusInfoLengthMismatch && status != Native.StatusBufferTooSmall)
                return status;
            int nextSize = Math.Max(returnLength + 65536, _processBufferSize * 2);
            ResizeProcessBuffer(nextSize);
        }
        return Native.StatusInfoLengthMismatch;
    }

    void ResizeProcessBuffer(int newSize)
    {
        if (_processBuffer != null) NativeMemory.Free(_processBuffer);
        _processBufferSize = newSize;
        _processBuffer = (byte*)NativeMemory.Alloc((nuint)newSize);
    }

    public void Dispose()
    {
        _pdh.Dispose();
        if (_processBuffer != null)
        {
            NativeMemory.Free(_processBuffer);
            _processBuffer = null;
        }
        if (_coreBuffer != null)
        {
            NativeMemory.Free(_coreBuffer);
            _coreBuffer = null;
        }
    }
}

/// <summary>Last-sample timing breakdown (milliseconds) for diagnostics and the performance page.</summary>
public readonly record struct SampleProfile(
    double TotalMs, double MemoryMs, double CpuMs, double PdhMs, double ProcessesMs,
    double NtQueryMs, double WindowEnumMs, double ParseLoopMs);

public static class SystemSamplerFactory
{
    /// <summary>Returns the native platform sampler, or the deterministic demo sampler when explicitly requested or unavailable.</summary>
    public static IMonitorSampler Create(bool demo)
    {
        if (demo) return new DemoSystemSampler(DateTimeOffset.Now);
        if (OperatingSystem.IsMacOS()) return new MacSystemSampler();
        if (!OperatingSystem.IsWindows()) return new DemoSystemSampler(DateTimeOffset.Now);
        try
        {
            return new WindowsSystemSampler();
        }
        catch
        {
            return new DemoSystemSampler(DateTimeOffset.Now);
        }
    }

    public static HardwareInfo GetHardware(bool demo, IMonitorSampler? sampler = null)
    {
        if (demo) return DemoSnapshotFactory.DemoHardware;
        if (sampler is MacSystemSampler mac) return mac.Hardware;
        if (sampler is WindowsSystemSampler w) return w.Hardware;
        try { return HardwareInfoCollector.Collect(); } catch { return DemoSnapshotFactory.DemoHardware; }
    }
}
