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
    readonly SnapshotArrayPool<ProcessInfo> _processPool = new();
    readonly SnapshotArrayPool<float> _corePool = new();
    readonly SnapshotArrayPool<DiskDeviceSample> _diskPool = new();
    readonly SnapshotArrayPool<NetworkDeviceSample> _networkPool = new();
    readonly SnapshotArrayPool<GpuDeviceSample> _gpuPool = new();
    readonly Dictionary<string, (string Name, string Detail)> _diskLabelCache = new(StringComparer.Ordinal);
    readonly Dictionary<string, (string Name, string Detail)> _networkLabelCache = new(StringComparer.Ordinal);
    readonly Dictionary<ulong, string> _gpuIdCache = new();
    readonly string?[] _gpuSlotLabels = new string?[64];
    readonly string?[] _gpuPdhIds = new string?[64];
    readonly List<GpuDeviceSample> _gpuDeviceScratch = new(4);
    GpuMetric[] _gpuMetricsScratch = [];
    bool[] _gpuUsedScratch = [];
    GpuHardwareInfo[]? _discoveredGpuScratch;
    string? _gpuFallbackId;
    readonly record struct GpuMetric(uint First, uint Second, double Percent, long Memory, long SharedMemory, GpuEngineValues Engines);

    readonly record struct PrevProcess(long CpuTime, long CreateTime, long ReadTransfer, long WriteTransfer, long OtherTransfer, string Name, ProcessMetadata Meta);

    const int MaxCores = 256;
    const int CoreInfoSize = 48;
    const int PowerInfoSize = 24; // PROCESSOR_POWER_INFORMATION
    const int ProcessInfoMinBytes = 256; // SYSTEM_PROCESS_INFORMATION x64
    const int MaxProcessBufferBytes = 64 * 1024 * 1024;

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
    HashSet<int> _appWindowPids = new(128);
    readonly PdhTelemetry _pdh = new();
    readonly KernelNetworkSampler _network = new();
    readonly GpuTelemetryCollector? _gpuTelemetry;
    nint _powerInfoBuffer;
    readonly Dictionary<int, (long Sent, long Recv)> _netDelta = new(128);
    readonly Dictionary<int, (long Sent, long Recv)> _netPending = new(128);
    readonly Dictionary<int, (double Recv, double Send)> _netRates = new(128);
    double _netWindowStartSeconds;
    readonly HardwareInfo _hardware;
    long _lastTimestamp;
    long _sequence;
    double _profileNtQuery, _profileWindows, _profileLoop;

    public WindowsSystemSampler() : this(null)
    {
    }

    /// <summary>
    /// Builds the native sampler. When <paramref name="hardware"/> is supplied (from a background collector)
    /// hardware discovery is not repeated synchronously on the sampling thread.
    /// </summary>
    public WindowsSystemSampler(HardwareInfo? hardware)
    {
        _hardware = hardware ?? HardwareInfoCollector.Collect();
        _netWindowStartSeconds = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        _gpuTelemetry = GpuTelemetryCollector.TryCreate(_hardware);
        _processBuffer = (byte*)NativeMemory.Alloc((nuint)_processBufferSize);
        try
        {
            _maxCoreCount = Math.Clamp(Environment.ProcessorCount, 1, MaxCores);
            _coreBuffer = (byte*)NativeMemory.Alloc((nuint)(MaxCores * CoreInfoSize));
            _powerInfoBuffer = (nint)NativeMemory.Alloc((nuint)(MaxCores * PowerInfoSize));
            _ = Sample(DateTimeOffset.Now); // prime CPU/IO/network counters; first published frame is the second call
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public string Name => Localizer.T("Windows 原生采样器");
    public bool IsDemo => false;
    public HardwareInfo Hardware => _hardware;
    public bool PdhAvailable => _pdh.IsAvailable;
    public bool VendorGpuTelemetryEnabled => _gpuTelemetry?.VendorSensorsEnabled == true;
    public void SetVendorGpuTelemetry(bool enabled) => _gpuTelemetry?.SetVendorSensorsEnabled(enabled);
    public MonitorSnapshot? LastSnapshot { get; private set; }
    public SampleProfile LastProfile { get; private set; }

    static double Ms(long from, long to) => (to - from) * 1000.0 / Stopwatch.Frequency;

    public MonitorSnapshot Sample(DateTimeOffset timestamp)
    {
        long started = Stopwatch.GetTimestamp();
        _processPool.BeginSample();
        _corePool.BeginSample();
        _diskPool.BeginSample();
        _networkPool.BeginSample();
        _gpuPool.BeginSample();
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
        UpdatePerProcessNetworkRates();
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
        double nativeCpuMhz = SampleNativeCpuMhz(out double nativeMaxMhz);
        double cpuFrequencyMHz = ComputeCpuFrequency(_hardware.CpuBaseMHz, _pdh.CpuPerformancePercent, nativeCpuMhz, nativeMaxMhz);
        var gpuDevices = BuildGpuDevices();
        GpuDeviceSample? primaryGpu = gpuDevices.Length > 0 ? gpuDevices[0] : null;
        var processes = _processPool.Rent(count);
        if (count > 0) Array.Copy(_processScratch, processes, count);
        var perCore = _corePool.Rent(_coreUsage.Length);
        if (perCore.Length > 0) Array.Copy(_coreUsage, perCore, perCore.Length);
        var snapshot = new MonitorSnapshot
        {
            Timestamp = timestamp,
            Sequence = ++_sequence,
            IsDemo = false,
            IsEmpty = false,
            CpuPercent = cpuPercent,
            CpuPerCore = perCore,
            CpuFrequencyMHz = Math.Round(cpuFrequencyMHz, 0),
            CpuTemperatureC = _pdh.CpuTemperatureC is { } cpuTemp ? Math.Round(cpuTemp, 0) : null,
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
            GpuPercent = primaryGpu?.UtilizationPercent ?? (_pdh.HasGpu ? _pdh.GpuPercent : 0),
            GpuDedicatedBytes = primaryGpu?.DedicatedBytes ?? _pdh.GpuDedicatedBytes,
            GpuSharedBytes = primaryGpu?.SharedBytes ?? _pdh.GpuSharedBytes,
            GpuAvailable = _pdh.HasGpu || gpuDevices.Length > 0,
            GpuTemperatureC = primaryGpu?.TemperatureC,
            GpuPowerWatts = primaryGpu?.PowerWatts,
            GpuDevices = gpuDevices,
            DiskDevices = BuildDiskDevices(),
            NetworkDevices = BuildNetworkDevices(),
            Processes = processes,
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

        HashSet<int> appWindowPids;
        if ((_sequence & 1) == 0)
        {
            appWindowPids = _windows.GetAppWindowPids();
            _appWindowPids = appWindowPids;
        }
        else
        {
            appWindowPids = _appWindowPids;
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
        byte* end = _processBuffer + _processBufferSize;
        int guard = 0;
        while (p <= end - ProcessInfoMinBytes)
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
            long otherTransfer = *(long*)(p + 248);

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
            double readRate = 0, writeRate = 0, otherRate = 0;
            if (hasOld)
            {
                long dCpu = cpuTime - old.CpuTime;
                if (dCpu < 0) dCpu = 0;
                if (totalCapacityDelta > 0) cpuPercent = dCpu * 100.0 / totalCapacityDelta;
                long dRead = readTransfer - old.ReadTransfer;
                long dWrite = writeTransfer - old.WriteTransfer;
                long dOther = otherTransfer - old.OtherTransfer;
                if (dRead < 0) dRead = 0;
                if (dWrite < 0) dWrite = 0;
                if (dOther < 0) dOther = 0;
                if (elapsedSeconds > 0)
                {
                    readRate = dRead / elapsedSeconds;
                    writeRate = dWrite / elapsedSeconds;
                    otherRate = dOther / elapsedSeconds;
                }
                sumRead += dRead;
                sumWrite += dWrite;
            }
            _next[pid] = new PrevProcess(cpuTime, createTime, readTransfer, writeTransfer, otherTransfer, name, meta);

            var category = pid <= 4 || sessionId == 0
                ? ProcessCategory.System
                : (appWindowPids.Contains(pid) ? ProcessCategory.Application : ProcessCategory.Background);
            if (pid != 0) // Task Manager hides the Idle pseudo-process from its process list.
            {
                if (processCount == _processScratch.Length)
                    Array.Resize(ref _processScratch, _processScratch.Length * 2);
                _netRates.TryGetValue(pid, out var netRate);
                _processScratch[processCount++] = new ProcessInfo(
                    pid, ppid, sessionId, name, meta, category,
                    cpuPercent, workingSet, commitBytes, readRate, writeRate,
                    threadCount, handleCount, PriorityClassFromBase(basePriority), createTime,
                    _pdh.GetGpuPercentForProcess(pid), privateWorkingSet,
                    otherRate, netRate.Recv, netRate.Send);
                totalThreads += Math.Max(0, threadCount);
                totalHandles += Math.Max(0, handleCount);
            }

            if (nextOffset == 0) break;
            // Reject corrupt/truncated records before advancing instead of reading past the native buffer.
            if (nextOffset < ProcessInfoMinBytes || nextOffset > end - p) break;
            p += nextOffset;
        }

        long afterLoop = Stopwatch.GetTimestamp();
        _profileNtQuery = Ms(parseStart, afterQuery);
        _profileWindows = Ms(afterQuery, afterWindows);
        _profileLoop = Ms(afterWindows, afterLoop);
        (_prev, _next) = (_next, _prev);
        return processCount;
    }

    void UpdatePerProcessNetworkRates()
    {
        _network.Drain(_netDelta);
        foreach (var pair in _netDelta)
        {
            _netPending.TryGetValue(pair.Key, out var pending);
            pending.Sent += pair.Value.Sent;
            pending.Recv += pair.Value.Recv;
            _netPending[pair.Key] = pending;
        }
        double nowSeconds = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        double elapsed = nowSeconds - _netWindowStartSeconds;
        if (elapsed < 0.45) return;
        if (elapsed > 35)
        {
            _netPending.Clear();
            _netRates.Clear();
            _netWindowStartSeconds = nowSeconds;
            return;
        }
        _netRates.Clear();
        foreach (var pair in _netPending)
            _netRates[pair.Key] = (pair.Value.Recv / elapsed, pair.Value.Sent / elapsed);
        _netPending.Clear();
        _netWindowStartSeconds = nowSeconds;
    }

    DiskDeviceSample[] BuildDiskDevices()
    {
        int count = _pdh.DiskDeviceCount;
        if (count <= 0) return [];
        var result = _diskPool.Rent(count);
        int n = 0;
        for (int i = 0; i < count && n < result.Length; i++)
        {
            if (!_pdh.TryGetDiskDevice(i, out string raw, out double read, out double write, out double active)) continue;
            if (!_diskLabelCache.TryGetValue(raw, out var label))
            {
                int space = raw.IndexOf(' ');
                string name = raw;
                string detail = "";
                if (space > 0)
                {
                    string indexText = raw[..space];
                    name = Localizer.T("磁盘") + " " + indexText;
                    detail = raw[(space + 1)..].Trim();
                    if (int.TryParse(indexText, out int diskIndex))
                    {
                        for (int h = 0; h < _hardware.Disks.Length; h++)
                        {
                            var disk = _hardware.Disks[h];
                            if (disk.PhysicalDiskIndex == diskIndex && !string.IsNullOrWhiteSpace(disk.Model))
                            {
                                detail = disk.Model;
                                break;
                            }
                        }
                    }
                }
                label = (name, detail);
                _diskLabelCache[raw] = label;
            }
            result[n++] = new DiskDeviceSample(raw, label.Name, label.Detail, read, write, active);
        }
        if (n == count) return result;
        var exact = new DiskDeviceSample[n];
        Array.Copy(result, exact, n);
        return exact;
    }

    GpuDeviceSample[] BuildGpuDevices()
    {
        if (!_pdh.HasGpu) return [];
        int pdhCount = _pdh.GpuDeviceCount;
        if (_gpuMetricsScratch.Length < pdhCount) _gpuMetricsScratch = new GpuMetric[Math.Max(pdhCount, 4)];
        if (_gpuUsedScratch.Length < pdhCount) _gpuUsedScratch = new bool[Math.Max(pdhCount, 4)];
        for (int i = 0; i < pdhCount; i++)
        {
            _ = _pdh.TryGetGpuDevice(i, out uint first, out uint second, out double percent, out long memory, out long shared);
            _gpuMetricsScratch[i] = new GpuMetric(first, second, percent, memory, shared, _pdh.GetGpuEngines(i));
            _gpuUsedScratch[i] = false;
        }
        var hwGpus = _hardware.Gpus;
        if (hwGpus.Length == 0)
        {
            if (_discoveredGpuScratch is null && _gpuTelemetry?.HardwareAdapters is { Count: > 0 } discovered)
            {
                _discoveredGpuScratch = new GpuHardwareInfo[discovered.Count];
                for (int i = 0; i < _discoveredGpuScratch.Length; i++) _discoveredGpuScratch[i] = discovered[i];
            }
            hwGpus = _discoveredGpuScratch ?? [];
        }
        _gpuDeviceScratch.Clear();
        int slot = 0;
        for (int gpuIndex = 0; gpuIndex < hwGpus.Length; gpuIndex++)
        {
            var hwGpu = hwGpus[gpuIndex];
            int match = -1;
            for (int j = 0; j < pdhCount; j++)
            {
                if (_gpuUsedScratch[j] || !LuidMatches(hwGpu.Luid, _gpuMetricsScratch[j].First, _gpuMetricsScratch[j].Second)) continue;
                match = j;
                break;
            }
            double percent = match >= 0 ? _gpuMetricsScratch[match].Percent : 0;
            long dedicated = match >= 0 ? _gpuMetricsScratch[match].Memory : 0;
            long shared = match >= 0 ? _gpuMetricsScratch[match].SharedMemory : 0;
            if (match >= 0) _gpuUsedScratch[match] = true;
            if (GpuMemoryProbe.TryRead(hwGpu.Luid, out long wddmDedicated, out long wddmShared))
            {
                dedicated = Math.Max(dedicated, wddmDedicated);
                shared = Math.Max(shared, wddmShared);
            }
            double? temp = null, power = null, memoryClock = null, fanRpm = null;
            _gpuTelemetry?.Query(gpuIndex, hwGpu, out temp, out power, out memoryClock, out fanRpm);
            if (IsIntegratedIntel(hwGpu) && _pdh.IntegratedGraphicsPowerWatts is { } integratedPower) power = integratedPower;
            var engines = match >= 0 ? _gpuMetricsScratch[match].Engines : default;
            _gpuDeviceScratch.Add(new GpuDeviceSample(GetGpuId(hwGpu.Luid, slot), GetGpuSlotLabel(slot), hwGpu.Name, percent, dedicated, shared, temp, power,
                engines, hwGpu.MemoryBytes, hwGpu.SharedMemoryBytes, memoryClock, fanRpm));
            slot++;
        }
        for (int j = 0; j < pdhCount; j++)
        {
            if (_gpuUsedScratch[j]) continue;
            double? temp = null, power = null;
            string name = "";
            if (_gpuTelemetry?.HardwareAdapters is { Count: > 0 } discoveredAdapters)
            {
                for (int a = 0; a < discoveredAdapters.Count; a++)
                {
                    if (!LuidMatches(discoveredAdapters[a].Luid, _gpuMetricsScratch[j].First, _gpuMetricsScratch[j].Second)) continue;
                    name = discoveredAdapters[a].Name;
                    _gpuTelemetry.Query(a, discoveredAdapters[a], out temp, out power);
                    if (IsIntegratedIntel(discoveredAdapters[a]) && _pdh.IntegratedGraphicsPowerWatts is { } integratedPower) power = integratedPower;
                    break;
                }
            }
            long secondDedicated = _gpuMetricsScratch[j].Memory;
            long secondShared = _gpuMetricsScratch[j].SharedMemory;
            double secondPercent = _gpuMetricsScratch[j].Percent;
            if (secondPercent <= 0 && secondDedicated <= 0 && secondShared < 1_048_576) continue; // skip idle/basic-render memory-only slots
            ulong secondLuid = ((ulong)_gpuMetricsScratch[j].First << 32) | _gpuMetricsScratch[j].Second;
            if (GpuMemoryProbe.TryRead(secondLuid, out long secondWddmDedicated, out long secondWddmShared))
            {
                secondDedicated = Math.Max(secondDedicated, secondWddmDedicated);
                secondShared = Math.Max(secondShared, secondWddmShared);
            }
            _gpuDeviceScratch.Add(new GpuDeviceSample(GetPdhGpuId(slot), GetGpuSlotLabel(slot), name, secondPercent, secondDedicated, secondShared, temp, power,
                _gpuMetricsScratch[j].Engines));
            slot++;
        }
        if (_gpuDeviceScratch.Count == 0)
        {
            double? temp = null, power = null;
            _gpuTelemetry?.QueryByName(_hardware.GpuName, out temp, out power);
            _gpuDeviceScratch.Add(new GpuDeviceSample(_gpuFallbackId ??= "gpu:0", GetGpuSlotLabel(0), _hardware.GpuName, _pdh.GpuPercent, _pdh.GpuDedicatedBytes, _pdh.GpuSharedBytes, temp, power,
                default, _hardware.GpuMemoryBytes));
        }
        int resultCount = _gpuDeviceScratch.Count;
        var result = _gpuPool.Rent(resultCount);
        for (int i = 0; i < resultCount; i++) result[i] = _gpuDeviceScratch[i];
        return result;
    }

    string GetGpuId(ulong luid, int slot)
    {
        ulong key = luid != 0 ? luid : (0x8000000000000000UL | (uint)slot);
        if (_gpuIdCache.TryGetValue(key, out string? id)) return id;
        id = luid != 0
            ? "gpu:" + luid.ToString("x16", System.Globalization.CultureInfo.InvariantCulture)
            : "gpu:hw" + slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _gpuIdCache[key] = id;
        return id;
    }

    string GetPdhGpuId(int slot)
    {
        if ((uint)slot >= (uint)_gpuPdhIds.Length) return "gpu:pdh" + slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return _gpuPdhIds[slot] ??= "gpu:pdh" + slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    string GetGpuSlotLabel(int slot)
    {
        if ((uint)slot >= (uint)_gpuSlotLabels.Length) return "GPU " + slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return _gpuSlotLabels[slot] ??= "GPU " + slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    static bool IsIntegratedIntel(GpuHardwareInfo gpu) =>
        !gpu.IsDiscrete && (gpu.VendorId == 0x8086 || gpu.Name.Contains("Intel", StringComparison.OrdinalIgnoreCase));

    static bool LuidMatches(ulong hardwareLuid, uint first, uint second)
    {
        if (hardwareLuid == 0) return false;
        uint low = (uint)hardwareLuid;
        uint high = (uint)(hardwareLuid >> 32);
        return (low == first && high == second) || (low == second && high == first);
    }

    NetworkDeviceSample[] BuildNetworkDevices()
    {
        int count = _pdh.NetworkDeviceCount;
        if (count <= 0) return [];
        var result = _networkPool.Rent(count);
        int n = 0;
        for (int i = 0; i < count && n < result.Length; i++)
        {
            if (!_pdh.TryGetNetworkDevice(i, out string raw, out double recv, out double send)) continue;
            if (!_networkLabelCache.TryGetValue(raw, out var label))
            {
                string name = raw;
                string detail = "";
                for (int a = 0; a < _hardware.Adapters.Length; a++)
                {
                    var adapter = _hardware.Adapters[a];
                    if (!string.Equals(adapter.Description, raw, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(adapter.Name, raw, StringComparison.OrdinalIgnoreCase)) continue;
                    name = string.IsNullOrWhiteSpace(adapter.Name) ? adapter.Description : adapter.Name;
                    detail = adapter.Description;
                    break;
                }
                label = (name, detail);
                _networkLabelCache[raw] = label;
            }
            result[n++] = new NetworkDeviceSample(raw, label.Name, label.Detail, recv, send);
        }
        if (n == count) return result;
        var exact = new NetworkDeviceSample[n];
        Array.Copy(result, exact, n);
        return exact;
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
            if (returnLength > MaxProcessBufferBytes) return status;
            long requested = returnLength > 0 ? (long)returnLength + 65536 : 0;
            long candidate = Math.Max((long)_processBufferSize * 2, requested);
            if (candidate > MaxProcessBufferBytes) candidate = MaxProcessBufferBytes;
            if (candidate <= _processBufferSize) return status;
            ResizeProcessBuffer((int)candidate);
        }
        return Native.StatusInfoLengthMismatch;
    }

    internal static double ComputeCpuFrequency(double baseMhz, double perfPercent, double nativeMhz, double nativeMaxMhz)
    {
        if (baseMhz < 200 || baseMhz > 10000) baseMhz = nativeMaxMhz;
        double frequency = baseMhz > 0 && perfPercent > 5 && perfPercent <= 500
            ? baseMhz * perfPercent / 100.0
            : 0;
        if (frequency < 200 || frequency > 20_000)
            frequency = nativeMhz > 0 ? nativeMhz : baseMhz;
        return Math.Max(0, frequency);
    }

    double SampleNativeCpuMhz(out double maxMhz)
    {
        maxMhz = 0;
        if (_powerInfoBuffer == 0) return 0;
        uint bytes = (uint)(MaxCores * PowerInfoSize);
        if (Native.CallNtPowerInformation(11 /* ProcessorInformation */, 0, 0, _powerInfoBuffer, bytes) != 0) return 0;
        byte* p = (byte*)_powerInfoBuffer;
        double sum = 0;
        int count = 0;
        for (int i = 0; i < MaxCores; i++)
        {
            uint max = *(uint*)(p + i * PowerInfoSize + 4);
            uint current = *(uint*)(p + i * PowerInfoSize + 8);
            if (max == 0 && current == 0) continue;
            if (max > maxMhz) maxMhz = max;
            if (current is >= 100 and <= 20_000)
            {
                sum += current;
                count++;
            }
        }
        return count > 0 ? sum / count : 0;
    }

    void ResizeProcessBuffer(int newSize)
    {
        // Allocate the replacement before freeing the current buffer. Under memory pressure an OOM here now
        // leaves the sampler with its last valid buffer so the next sample can retry instead of reading freed memory.
        byte* next = (byte*)NativeMemory.Alloc((nuint)newSize);
        if (_processBuffer != null) NativeMemory.Free(_processBuffer);
        _processBuffer = next;
        _processBufferSize = newSize;
    }

    public void Dispose()
    {
        _gpuTelemetry?.Dispose();
        _pdh.Dispose();
        _network.Dispose();
        _processPool.Clear();
        _corePool.Clear();
        _diskPool.Clear();
        _networkPool.Clear();
        _gpuPool.Clear();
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
        if (_powerInfoBuffer != 0)
        {
            NativeMemory.Free((void*)_powerInfoBuffer);
            _powerInfoBuffer = 0;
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
    public static IMonitorSampler Create(bool demo) => CreateCore(demo, hardware: null);

    /// <summary>
    /// Returns a sampler that defers expensive native construction / PDH priming until the first background
    /// sample. <see cref="IMonitorSampler.IsDemo"/> is synchronously false for live mode and never forces
    /// the inner sampler to be created. <paramref name="hardwareProvider"/> (optional) supplies already
    /// collected hardware telemetry so WindowsSystemSampler does not collect it a second time.
    /// </summary>
    public static IMonitorSampler CreateDeferred(bool demo, Func<HardwareInfo>? hardwareProvider = null)
    {
        if (demo) return new DemoSystemSampler(DateTimeOffset.Now);
        return new DeferredSystemSampler(() =>
        {
            HardwareInfo? hardware = null;
            if (hardwareProvider is not null)
            {
                try { hardware = hardwareProvider(); } catch { hardware = null; }
            }
            return CreateCore(false, hardware);
        });
    }

    static IMonitorSampler CreateCore(bool demo, HardwareInfo? hardware)
    {
        if (demo) return new DemoSystemSampler(DateTimeOffset.Now);
        if (OperatingSystem.IsMacOS()) return new MacSystemSampler();
        if (OperatingSystem.IsLinux()) return new LinuxSystemSampler();
        if (!OperatingSystem.IsWindows()) return new DemoSystemSampler(DateTimeOffset.Now);
        try
        {
            return hardware is null ? new WindowsSystemSampler() : new WindowsSystemSampler(hardware);
        }
        catch
        {
            return new DemoSystemSampler(DateTimeOffset.Now);
        }
    }

    /// <summary>Collects hardware info on the calling thread; never throws (falls back to demo metadata).</summary>
    public static HardwareInfo CollectHardware()
    {
        try { return HardwareInfoCollector.Collect(); } catch { return DemoSnapshotFactory.DemoHardware; }
    }

    /// <summary>Lightweight hardware placeholder shown before background discovery completes.</summary>
    public static HardwareInfo CreatePlaceholderHardware() => new()
    {
        CpuName = Localizer.T("正在检测硬件…"),
        PhysicalCores = 0,
        LogicalCores = Environment.ProcessorCount,
        Architecture = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(),
        MemoryTotalBytes = 0,
        MemoryType = Localizer.T("物理内存"),
        OsName = OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : "Linux",
        OsVersion = "",
        MachineName = Environment.MachineName,
        UserName = Environment.UserName,
        GpuName = Localizer.T("正在检测硬件…"),
        GpuMemoryBytes = 0,
        Disks = [],
        Adapters = [],
        IsAdministrator = false,
    };

    public static HardwareInfo GetHardware(bool demo, IMonitorSampler? sampler = null)
    {
        if (demo) return DemoSnapshotFactory.DemoHardware;
        if (sampler is MacSystemSampler mac) return mac.Hardware;
        if (sampler is LinuxSystemSampler linux) return linux.Hardware;
        if (sampler is WindowsSystemSampler w) return w.Hardware;
        if (sampler is DeferredSystemSampler deferred)
            return deferred.InnerSampler is { } inner ? GetHardware(false, inner) : CreatePlaceholderHardware();
        try { return HardwareInfoCollector.Collect(); } catch { return DemoSnapshotFactory.DemoHardware; }
    }
}
