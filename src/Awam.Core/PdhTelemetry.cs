using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Awam.Core;

/// <summary>
/// PDH-backed telemetry with two primed queries:
/// <list type="bullet">
/// <item>core query — disk read/write/idle, network receive/send and cache bytes, refreshed every sample;</item>
/// <item>GPU query — wildcard GPU Engine(*)/GPU Adapter Memory(*) counters, refreshed on the caller's cadence
/// (the sampler uses every second heavy tick by default because enumerating 500+ engine instances is the most
/// expensive part of the PDH call).</item>
/// </list>
/// Instance names are parsed directly from native UTF-16 buffers without allocating strings. GPU Engine instances are
/// also aggregated by PID, yielding per-process GPU utilization alongside the device-wide value.
/// </summary>
internal sealed unsafe class PdhTelemetry : IDisposable
{
    const uint FmtDouble = 0x00000200;
    const uint MoreData = 0x800007D2;
    const int EngineTypeCount = 8; // 3D, Copy, VideoDecode, VideoEncode, VideoProcessing, Compute, LegacyOverlay, Other
    const int InstanceStride64 = 24;
    const int ValueOffset64 = 16;
    const int InstanceStride32 = 16;
    const int ValueOffset32 = 12;

    nint _coreQuery;
    nint _gpuQuery;
    nint _slowQuery;
    int _coreSampleCount;
    nint _diskRead, _diskWrite, _diskIdle, _cacheBytes, _netRecv, _netSend;
    nint _gpuEngine, _gpuMemory, _gpuShared;

    nint _gpuEngineBuffer, _gpuMemoryBuffer, _gpuSharedBuffer, _diskReadBuffer, _diskWriteBuffer, _diskIdleBuffer, _netRecvBuffer, _netSendBuffer, _cacheBuffer;
    uint _gpuEngineBufferSize, _gpuMemoryBufferSize, _gpuSharedBufferSize, _diskReadBufferSize, _diskWriteBufferSize, _diskIdleBufferSize, _netRecvBufferSize, _netSendBufferSize, _cacheBufferSize;
    nint _cpuPerformance, _cpuPerformanceCores, _thermalTemperature, _energyMeterPower;
    nint _cpuPerformanceBuffer, _thermalTemperatureBuffer, _energyMeterBuffer;
    uint _cpuPerformanceBufferSize, _thermalTemperatureBufferSize, _energyMeterBufferSize;

    bool _hasDiskRead, _hasDiskWrite, _hasDiskIdle, _hasGpuEngine, _hasGpuMemory, _hasGpuShared, _hasNetRecv, _hasNetSend, _hasCache,
        _hasCpuPerformance, _hasCpuPerformanceCores, _hasThermalTemperature, _hasEnergyMeterPower;
    readonly double[] _engineTotals = new double[EngineTypeCount];
    readonly Dictionary<ulong, double> _pidEngineSums = new(512);
    readonly Dictionary<int, double> _gpuByProcess = new(128);
    const int MaxGpus = 8;
    readonly (uint First, uint Second)[] _gpuLuids = new (uint, uint)[MaxGpus];
    readonly double[] _gpuEngineTotals = new double[MaxGpus * EngineTypeCount];
    readonly double[] _gpuMemoryBytes = new double[MaxGpus];
    readonly double[] _gpuSharedBytes = new double[MaxGpus];
    readonly double[] _gpuPercents = new double[MaxGpus];
    readonly bool[] _gpuSeen = new bool[MaxGpus];
    readonly int[] _gpuOrder = new int[MaxGpus];
    int _gpuKnown, _gpuDeviceCount;

    // Reusable per-device buffers populated from the same wildcard PDH arrays used for the aggregate totals.
    // Instance names are cached; steady-state samples allocate nothing here.
    const int MaxDevices = 32;
    readonly string?[] _diskNames = new string?[MaxDevices];
    readonly double[] _diskReads = new double[MaxDevices];
    readonly double[] _diskWrites = new double[MaxDevices];
    readonly double[] _diskActives = new double[MaxDevices];
    readonly bool[] _diskSeen = new bool[MaxDevices];
    readonly int[] _diskOrder = new int[MaxDevices];
    int _diskKnown, _diskDeviceCount;
    readonly string?[] _netNames = new string?[MaxDevices];
    readonly double[] _netReceives = new double[MaxDevices];
    readonly double[] _netSends = new double[MaxDevices];
    readonly bool[] _netSeen = new bool[MaxDevices];
    readonly int[] _netOrder = new int[MaxDevices];
    int _netKnown, _netDeviceCount;

    public bool IsAvailable => _coreQuery != 0 || _gpuQuery != 0;
    public bool HasGpu => _gpuQuery != 0 && _hasGpuEngine;
    public bool HasDisk => _hasDiskRead || _hasDiskWrite;
    public bool HasNetwork => _hasNetRecv && _hasNetSend;

    public double GpuPercent { get; private set; }
    public long GpuDedicatedBytes { get; private set; }
    public long GpuSharedBytes { get; private set; }
    public double DiskReadBytesPerSec { get; private set; }
    public double DiskWriteBytesPerSec { get; private set; }
    public double DiskActivePercent { get; private set; }
    public double NetRecvBytesPerSec { get; private set; }
    public double NetSendBytesPerSec { get; private set; }
    public long SystemCacheBytes { get; private set; }
    public double CpuPerformancePercent { get; private set; } = 100;
    public double? CpuTemperatureC { get; private set; }
    /// <summary>RAPL PP1 integrated-graphics rail from \Energy Meter(*)\Power (watts), when Windows exposes it.</summary>
    public double? IntegratedGraphicsPowerWatts { get; private set; }
    public int GpuProcessCount => _gpuByProcess.Count;
    public int GpuDeviceCount => _gpuDeviceCount;
    public int DiskDeviceCount => _diskDeviceCount;
    public int NetworkDeviceCount => _netDeviceCount;

    public GpuEngineValues GetGpuEngines(int index)
    {
        if ((uint)index >= (uint)_gpuDeviceCount) return default;
        int slot = _gpuOrder[index];
        int b = slot * EngineTypeCount;
        return new GpuEngineValues(
            EnginePercent(_gpuEngineTotals[b]),
            EnginePercent(_gpuEngineTotals[b + 1]),
            EnginePercent(_gpuEngineTotals[b + 2]),
            EnginePercent(_gpuEngineTotals[b + 3]),
            EnginePercent(_gpuEngineTotals[b + 4]),
            EnginePercent(_gpuEngineTotals[b + 5]),
            EnginePercent(_gpuEngineTotals[b + 6]),
            EnginePercent(_gpuEngineTotals[b + 7]));
    }

    static float EnginePercent(double value) => (float)Math.Clamp(double.IsFinite(value) ? value : 0, 0, 100);

    public bool TryGetGpuDevice(int index, out uint luidFirst, out uint luidSecond, out double percent, out long dedicatedBytes, out long sharedBytes)
    {
        luidFirst = luidSecond = 0;
        percent = 0;
        dedicatedBytes = 0;
        sharedBytes = 0;
        if ((uint)index >= (uint)_gpuDeviceCount) return false;
        int slot = _gpuOrder[index];
        (luidFirst, luidSecond) = _gpuLuids[slot];
        percent = Math.Clamp(_gpuPercents[slot], 0, 100);
        dedicatedBytes = BytesFromDouble(_gpuMemoryBytes[slot]);
        sharedBytes = BytesFromDouble(_gpuSharedBytes[slot]);
        return true;
    }

    static long BytesFromDouble(double value) =>
        !double.IsFinite(value) || value <= 0 ? 0 : value >= long.MaxValue ? long.MaxValue : (long)value;

    public bool TryGetDiskDevice(int index, out string name, out double read, out double write, out double active)
    {
        name = ""; read = write = active = 0;
        if ((uint)index >= (uint)_diskDeviceCount) return false;
        int slot = _diskOrder[index];
        name = _diskNames[slot] ?? "";
        read = _diskReads[slot];
        write = _diskWrites[slot];
        active = _diskActives[slot];
        return true;
    }

    public bool TryGetNetworkDevice(int index, out string name, out double recv, out double send)
    {
        name = ""; recv = send = 0;
        if ((uint)index >= (uint)_netDeviceCount) return false;
        int slot = _netOrder[index];
        name = _netNames[slot] ?? "";
        recv = _netReceives[slot];
        send = _netSends[slot];
        return true;
    }

    // Last-call timing breakdown for benchmarks and diagnostics (not used by the UI hot path).
    public double LastCoreCollectMs { get; private set; }
    public double LastCoreReadMs { get; private set; }
    public double LastGpuCollectMs { get; private set; }
    public double LastGpuReadMs { get; private set; }

    static double ElapsedMs(long from, long to) => (to - from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

    public PdhTelemetry()
    {
        if (Native.PdhOpenQueryW(null, 0, out _coreQuery) != 0 || _coreQuery == 0)
        {
            _coreQuery = 0;
            return;
        }
        _hasDiskRead = Add(_coreQuery, @"\PhysicalDisk(*)\Disk Read Bytes/sec", out _diskRead);
        _hasDiskWrite = Add(_coreQuery, @"\PhysicalDisk(*)\Disk Write Bytes/sec", out _diskWrite);
        _hasDiskIdle = Add(_coreQuery, @"\PhysicalDisk(*)\% Idle Time", out _diskIdle);
        _hasNetRecv = Add(_coreQuery, @"\Network Interface(*)\Bytes Received/sec", out _netRecv);
        _hasNetSend = Add(_coreQuery, @"\Network Interface(*)\Bytes Sent/sec", out _netSend);
        _hasCache = Add(_coreQuery, @"\Memory\Cache Bytes", out _cacheBytes);
        _hasCpuPerformance = Add(_coreQuery, @"\Processor Information(_Total)\% Processor Performance", out _cpuPerformance);
        _hasCpuPerformanceCores = Add(_coreQuery, @"\Processor Information(*)\% Processor Performance", out _cpuPerformanceCores);

        // Slow-changing sensors live in their own query and are refreshed every 4th core sample (previous values
        // are retained in between); this keeps the hot core query focused on disk/network/cache/CPU frequency.
        if (Native.PdhOpenQueryW(null, 2, out _slowQuery) == 0 && _slowQuery != 0)
        {
            _hasThermalTemperature = Add(_slowQuery, @"\Thermal Zone Information(*)\Temperature", out _thermalTemperature);
            _hasEnergyMeterPower = Add(_slowQuery, @"\Energy Meter(*)\Power", out _energyMeterPower);
            if (!_hasThermalTemperature && !_hasEnergyMeterPower)
            {
                Native.PdhCloseQuery(_slowQuery);
                _slowQuery = 0;
            }
            else
            {
                _ = Native.PdhCollectQueryData(_slowQuery);
            }
        }

        if (Native.PdhOpenQueryW(null, 1, out _gpuQuery) != 0) _gpuQuery = 0;
        if (_gpuQuery != 0)
        {
            _hasGpuEngine = Add(_gpuQuery, @"\GPU Engine(*)\Utilization Percentage", out _gpuEngine);
            _hasGpuMemory = Add(_gpuQuery, @"\GPU Adapter Memory(*)\Dedicated Usage", out _gpuMemory);
            _hasGpuShared = Add(_gpuQuery, @"\GPU Adapter Memory(*)\Shared Usage", out _gpuShared);
            if (!_hasGpuEngine && !_hasGpuMemory && !_hasGpuShared)
            {
                Native.PdhCloseQuery(_gpuQuery);
                _gpuQuery = 0;
            }
            else
            {
                _ = Native.PdhCollectQueryData(_gpuQuery); // prime GPU rate counters
            }
        }
        _ = Native.PdhCollectQueryData(_coreQuery); // prime core rate counters
    }

    static bool Add(nint query, string path, out nint counter)
    {
        counter = 0;
        return query != 0 && Native.PdhAddEnglishCounterW(query, path, 0, out counter) == 0 && counter != 0;
    }

    /// <summary>
    /// Collects one PDH frame. Core disk/network/cache counters run every call; pass <paramref name="includeGpu"/>
    /// false on light ticks to skip the expensive wildcard GPU query (previous GPU values are retained).
    /// </summary>
    public void Sample(bool includeGpu = true)
    {
        long coreStart = System.Diagnostics.Stopwatch.GetTimestamp();
        bool coreCollected = _coreQuery != 0 && Native.PdhCollectQueryData(_coreQuery) == 0;
        long afterCoreCollect = System.Diagnostics.Stopwatch.GetTimestamp();
        LastCoreCollectMs = ElapsedMs(coreStart, afterCoreCollect);
        if (coreCollected)
        {
            SampleDiskDevices();
            SampleNetworkDevices();
            DiskReadBytesPerSec = Math.Max(0, _diskTotalRead);
            DiskWriteBytesPerSec = Math.Max(0, _diskTotalWrite);
            DiskActivePercent = Math.Clamp(_diskActiveValue, 0, 100);
            NetRecvBytesPerSec = Math.Max(0, _netTotalRecv);
            NetSendBytesPerSec = Math.Max(0, _netTotalSend);
            SystemCacheBytes = _hasCache ? (long)Math.Max(0, SumArray(_cacheBytes, ref _cacheBuffer, ref _cacheBufferSize, excludeVirtual: false)) : 0;
            SampleCpuPerformance();
            _coreSampleCount++;
            if ((_coreSampleCount & 3) == 1 && _slowQuery != 0 && Native.PdhCollectQueryData(_slowQuery) == 0)
            {
                if (_hasThermalTemperature) SampleCpuTemperature();
                if (_hasEnergyMeterPower) SampleIntegratedGraphicsPower();
            }
            LastCoreReadMs = ElapsedMs(afterCoreCollect, System.Diagnostics.Stopwatch.GetTimestamp());
        }

        if (!includeGpu || _gpuQuery == 0) return;
        long gpuStart = System.Diagnostics.Stopwatch.GetTimestamp();
        bool gpuCollected = Native.PdhCollectQueryData(_gpuQuery) == 0;
        long afterGpuCollect = System.Diagnostics.Stopwatch.GetTimestamp();
        LastGpuCollectMs = ElapsedMs(gpuStart, afterGpuCollect);
        if (!gpuCollected) return;
        Array.Clear(_gpuSeen);
        Array.Clear(_gpuEngineTotals);
        Array.Clear(_gpuPercents);
        Array.Clear(_gpuMemoryBytes);
        Array.Clear(_gpuSharedBytes);
        if (_hasGpuEngine) SampleGpuEngine();
        GpuDedicatedBytes = _hasGpuMemory ? SampleGpuMemoryCounter(_gpuMemory, ref _gpuMemoryBuffer, ref _gpuMemoryBufferSize, _gpuMemoryBytes) : 0;
        GpuSharedBytes = _hasGpuShared ? SampleGpuMemoryCounter(_gpuShared, ref _gpuSharedBuffer, ref _gpuSharedBufferSize, _gpuSharedBytes) : 0;
        _gpuDeviceCount = 0;
        for (int i = 0; i < _gpuKnown && _gpuDeviceCount < MaxGpus; i++)
            if (_gpuSeen[i]) _gpuOrder[_gpuDeviceCount++] = i;
        LastGpuReadMs = ElapsedMs(afterGpuCollect, System.Diagnostics.Stopwatch.GetTimestamp());
    }

    void SampleCpuPerformance()
    {
        // Prefer the per-core wildcard like Argus: the _Total instance can briefly return 1% on
        // some systems, which previously made the overview frequency read as 0.03 GHz.
        double sum = 0;
        int count = 0;
        double totalValue = 0;
        bool hasTotal = false;
        if (_hasCpuPerformanceCores &&
            ReadArray(_cpuPerformanceCores, ref _cpuPerformanceBuffer, ref _cpuPerformanceBufferSize, out uint perfCount, out nint perfBuf))
        {
            int stride = IntPtr.Size == 8 ? InstanceStride64 : InstanceStride32;
            int valueOffset = IntPtr.Size == 8 ? ValueOffset64 : ValueOffset32;
            for (int i = 0; i < perfCount; i++)
            {
                nint item = perfBuf + i * stride;
                double value = *(double*)(item + valueOffset);
                if (!double.IsFinite(value) || value <= 0 || value > 500) continue;
                nint namePtr = *(nint*)item;
                bool isTotal = false;
                if (namePtr != 0)
                {
                    var name = new ReadOnlySpan<char>((char*)namePtr, PtrLength((char*)namePtr));
                    isTotal = IsTotalInstance(name);
                }
                if (isTotal)
                {
                    totalValue = value;
                    hasTotal = true;
                    continue;
                }
                sum += value;
                count++;
            }
        }
        if (count > 0)
        {
            CpuPerformancePercent = Math.Clamp(sum / count, 1, 400);
            return;
        }
        if (hasTotal)
        {
            CpuPerformancePercent = Math.Clamp(totalValue, 1, 400);
            return;
        }
        if (_hasCpuPerformance && Native.PdhGetFormattedCounterValue(_cpuPerformance, FmtDouble, out _, out double perf) == 0 &&
            double.IsFinite(perf) && perf > 0)
            CpuPerformancePercent = Math.Clamp(perf, 1, 400);
    }

    internal static double? ThermalZoneToCelsius(double value)
    {
        if (!double.IsFinite(value) || value <= 0) return null;
        // PDH reports ACPI thermal zone temperatures in Kelvin; tolerate drivers that expose deci-Kelvin.
        if (value > 1000) value /= 10.0;
        if (value is < 200 or > 400) return null;
        return Math.Clamp(value - 273.15, 0, 125);
    }

    void SampleCpuTemperature()
    {
        if (!_hasThermalTemperature ||
            !ReadArray(_thermalTemperature, ref _thermalTemperatureBuffer, ref _thermalTemperatureBufferSize, out uint count, out nint buffer))
            return;
        int stride = IntPtr.Size == 8 ? InstanceStride64 : InstanceStride32;
        int valueOffset = IntPtr.Size == 8 ? ValueOffset64 : ValueOffset32;
        double hottestCelsius = 0;
        for (int i = 0; i < count; i++)
        {
            double value = *(double*)(buffer + i * stride + valueOffset);
            if (ThermalZoneToCelsius(value) is { } celsius && celsius > hottestCelsius) hottestCelsius = celsius;
        }
        if (hottestCelsius > 0) CpuTemperatureC = hottestCelsius;
    }

    internal static bool IsGraphicsRail(ReadOnlySpan<char> name)
    {
        if (name.Length == 3 && name.Equals("PP1", StringComparison.OrdinalIgnoreCase)) return true;
        return name.Length > 4 && name[^4..].Equals("_PP1", StringComparison.OrdinalIgnoreCase);
    }

    void SampleIntegratedGraphicsPower()
    {
        if (!_hasEnergyMeterPower ||
            !ReadArray(_energyMeterPower, ref _energyMeterBuffer, ref _energyMeterBufferSize, out uint count, out nint buffer))
        {
            IntegratedGraphicsPowerWatts = null;
            return;
        }
        int stride = IntPtr.Size == 8 ? InstanceStride64 : InstanceStride32;
        int valueOffset = IntPtr.Size == 8 ? ValueOffset64 : ValueOffset32;
        double milliwatts = 0;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            nint item = buffer + i * stride;
            nint namePtr = *(nint*)item;
            if (namePtr == 0) continue;
            var name = new ReadOnlySpan<char>((char*)namePtr, PtrLength((char*)namePtr));
            if (!IsGraphicsRail(name)) continue;
            double value = *(double*)(item + valueOffset);
            if (!double.IsFinite(value) || value < 0 || value > 1_000_000) continue;
            milliwatts += value;
            found = true;
        }
        IntegratedGraphicsPowerWatts = found ? milliwatts / 1000.0 : null;
    }

    public double GetGpuPercentForProcess(int pid) =>
        _gpuByProcess.TryGetValue(pid, out double value) && double.IsFinite(value) ? Math.Clamp(value, 0, 100) : 0;

    double _diskTotalRead, _diskTotalWrite, _diskActiveValue;
    double _netTotalRecv, _netTotalSend;

    static bool IsTotalInstance(ReadOnlySpan<char> name) =>
        name.Length == 6 && name.Equals("_Total", StringComparison.OrdinalIgnoreCase);

    int FindOrAddDiskSlot(ReadOnlySpan<char> name)
    {
        for (int i = 0; i < _diskKnown; i++)
            if (_diskNames[i].AsSpan().SequenceEqual(name)) return i;
        if (_diskKnown >= MaxDevices) return -1;
        _diskNames[_diskKnown] = new string(name);
        return _diskKnown++;
    }

    int FindOrAddNetworkSlot(ReadOnlySpan<char> name)
    {
        for (int i = 0; i < _netKnown; i++)
            if (_netNames[i].AsSpan().SequenceEqual(name)) return i;
        if (_netKnown >= MaxDevices) return -1;
        _netNames[_netKnown] = new string(name);
        return _netKnown++;
    }

    void SampleDiskDevices()
    {
        double totalRead = 0, totalWrite = 0, totalActive = 0;
        bool totalReadSeen = false, totalWriteSeen = false, totalIdleSeen = false;
        double sumRead = 0, sumWrite = 0, sumActive = 0;
        int seenCount = 0;
        Array.Clear(_diskSeen);
        Array.Clear(_diskReads);
        Array.Clear(_diskWrites);
        Array.Clear(_diskActives);

        if (_hasDiskRead && ReadArray(_diskRead, ref _diskReadBuffer, ref _diskReadBufferSize, out uint readCount, out nint readBuf))
        {
            const int stride = InstanceStride64, valueOffset = ValueOffset64;
            for (int i = 0; i < readCount; i++)
            {
                nint item = readBuf + i * stride;
                nint namePtr = *(nint*)item;
                if (namePtr == 0) continue;
                var name = new ReadOnlySpan<char>((char*)namePtr, PtrLength((char*)namePtr));
                double value = *(double*)(item + valueOffset);
                if (!double.IsFinite(value) || value < 0) value = 0;
                if (IsTotalInstance(name)) { totalRead = value; totalReadSeen = true; continue; }
                int slot = FindOrAddDiskSlot(name);
                if (slot < 0) continue;
                _diskReads[slot] = value;
                sumRead += value;
                if (!_diskSeen[slot]) { _diskSeen[slot] = true; seenCount++; }
            }
        }
        if (_hasDiskWrite && ReadArray(_diskWrite, ref _diskWriteBuffer, ref _diskWriteBufferSize, out uint writeCount, out nint writeBuf))
        {
            const int stride = InstanceStride64, valueOffset = ValueOffset64;
            for (int i = 0; i < writeCount; i++)
            {
                nint item = writeBuf + i * stride;
                nint namePtr = *(nint*)item;
                if (namePtr == 0) continue;
                var name = new ReadOnlySpan<char>((char*)namePtr, PtrLength((char*)namePtr));
                double value = *(double*)(item + valueOffset);
                if (!double.IsFinite(value) || value < 0) value = 0;
                if (IsTotalInstance(name)) { totalWrite = value; totalWriteSeen = true; continue; }
                int slot = FindOrAddDiskSlot(name);
                if (slot < 0) continue;
                _diskWrites[slot] = value;
                sumWrite += value;
                if (!_diskSeen[slot]) { _diskSeen[slot] = true; seenCount++; }
            }
        }
        if (_hasDiskIdle && ReadArray(_diskIdle, ref _diskIdleBuffer, ref _diskIdleBufferSize, out uint idleCount, out nint idleBuf))
        {
            const int stride = InstanceStride64, valueOffset = ValueOffset64;
            for (int i = 0; i < idleCount; i++)
            {
                nint item = idleBuf + i * stride;
                nint namePtr = *(nint*)item;
                if (namePtr == 0) continue;
                var name = new ReadOnlySpan<char>((char*)namePtr, PtrLength((char*)namePtr));
                double idle = *(double*)(item + valueOffset);
                double active = double.IsFinite(idle) ? Math.Clamp(100.0 - idle, 0, 100) : 0;
                if (IsTotalInstance(name)) { totalActive = active; totalIdleSeen = true; continue; }
                int slot = FindOrAddDiskSlot(name);
                if (slot < 0) continue;
                _diskActives[slot] = active;
                sumActive += active;
                if (!_diskSeen[slot]) { _diskSeen[slot] = true; seenCount++; }
            }
        }

        _diskDeviceCount = 0;
        for (int i = 0; i < _diskKnown && _diskDeviceCount < MaxDevices; i++)
            if (_diskSeen[i]) _diskOrder[_diskDeviceCount++] = i;

        _diskTotalRead = totalReadSeen ? totalRead : sumRead;
        _diskTotalWrite = totalWriteSeen ? totalWrite : sumWrite;
        _diskActiveValue = totalIdleSeen ? totalActive : (seenCount > 0 ? sumActive / seenCount : 0);
    }

    void SampleNetworkDevices()
    {
        double sumRecv = 0, sumSend = 0;
        Array.Clear(_netSeen);
        Array.Clear(_netReceives);
        Array.Clear(_netSends);

        if (_hasNetRecv && ReadArray(_netRecv, ref _netRecvBuffer, ref _netRecvBufferSize, out uint recvCount, out nint recvBuf))
        {
            const int stride = InstanceStride64, valueOffset = ValueOffset64;
            for (int i = 0; i < recvCount; i++)
            {
                nint item = recvBuf + i * stride;
                nint namePtr = *(nint*)item;
                if (namePtr == 0) continue;
                var name = new ReadOnlySpan<char>((char*)namePtr, PtrLength((char*)namePtr));
                if (IsVirtualNetworkInstance(name)) continue;
                double value = *(double*)(item + valueOffset);
                if (!double.IsFinite(value) || value < 0) value = 0;
                int slot = FindOrAddNetworkSlot(name);
                if (slot < 0) continue;
                _netReceives[slot] = value;
                sumRecv += value;
                if (!_netSeen[slot]) _netSeen[slot] = true;
            }
        }
        if (_hasNetSend && ReadArray(_netSend, ref _netSendBuffer, ref _netSendBufferSize, out uint sendCount, out nint sendBuf))
        {
            const int stride = InstanceStride64, valueOffset = ValueOffset64;
            for (int i = 0; i < sendCount; i++)
            {
                nint item = sendBuf + i * stride;
                nint namePtr = *(nint*)item;
                if (namePtr == 0) continue;
                var name = new ReadOnlySpan<char>((char*)namePtr, PtrLength((char*)namePtr));
                if (IsVirtualNetworkInstance(name)) continue;
                double value = *(double*)(item + valueOffset);
                if (!double.IsFinite(value) || value < 0) value = 0;
                int slot = FindOrAddNetworkSlot(name);
                if (slot < 0) continue;
                _netSends[slot] = value;
                sumSend += value;
                if (!_netSeen[slot]) _netSeen[slot] = true;
            }
        }

        _netDeviceCount = 0;
        for (int i = 0; i < _netKnown && _netDeviceCount < MaxDevices; i++)
            if (_netSeen[i]) _netOrder[_netDeviceCount++] = i;
        _netTotalRecv = sumRecv;
        _netTotalSend = sumSend;
    }

    double SumArray(nint counter, ref nint buffer, ref uint bufferSize, bool excludeVirtual, double maxPerInstance = 0)
    {
        if (!ReadArray(counter, ref buffer, ref bufferSize, out uint count, out nint data)) return 0;
        int stride = IntPtr.Size == 8 ? InstanceStride64 : InstanceStride32;
        int valueOffset = IntPtr.Size == 8 ? ValueOffset64 : ValueOffset32;
        double sum = 0;
        for (int i = 0; i < count; i++)
        {
            nint item = data + i * stride;
            double value = *(double*)(item + valueOffset);
            if (!double.IsFinite(value) || value <= 0) continue;
            if (excludeVirtual)
            {
                nint namePtr = *(nint*)item;
                if (namePtr != 0)
                {
                    var name = new ReadOnlySpan<char>((char*)namePtr, PtrLength((char*)namePtr));
                    if (IsVirtualNetworkInstance(name)) continue;
                }
            }
            if (maxPerInstance > 0 && value > maxPerInstance) value = maxPerInstance;
            sum += value;
        }
        return sum;
    }

    static int PtrLength(char* p)
    {
        if (p == null) return 0;
        int len = 0;
        while (len < 4096 && p[len] != '\0') len++;
        return len;
    }

    static bool ContainsIgnoreCase(ReadOnlySpan<char> haystack, ReadOnlySpan<char> needle)
    {
        if (needle.IsEmpty) return true;
        if (haystack.Length < needle.Length) return false;
        scan: for (int i = 0; i <= haystack.Length - needle.Length; i++)
        {
            for (int j = 0; j < needle.Length; j++)
            {
                if (char.ToUpperInvariant(haystack[i + j]) != char.ToUpperInvariant(needle[j])) continue scan;
            }
            return true;
        }
        return false;
    }

    static bool IsVirtualNetworkInstance(ReadOnlySpan<char> name)
    {
        return ContainsIgnoreCase(name, "Loopback")
            || ContainsIgnoreCase(name, "Teredo")
            || ContainsIgnoreCase(name, "Pseudo")
            || ContainsIgnoreCase(name, "isatap")
            || ContainsIgnoreCase(name, "WAN Miniport")
            || ContainsIgnoreCase(name, "Bluetooth")
            || ContainsIgnoreCase(name, "VPN")
            || ContainsIgnoreCase(name, "Virtual");
    }

    void SampleGpuEngine()
    {
        if (!ReadArray(_gpuEngine, ref _gpuEngineBuffer, ref _gpuEngineBufferSize, out uint count, out nint buffer)) return;
        int stride = IntPtr.Size == 8 ? InstanceStride64 : InstanceStride32;
        int valueOffset = IntPtr.Size == 8 ? ValueOffset64 : ValueOffset32;
        Array.Clear(_engineTotals, 0, _engineTotals.Length);
        _pidEngineSums.Clear();

        ReadOnlySpan<char> marker = "engtype_";
        for (int i = 0; i < count; i++)
        {
            nint item = buffer + i * stride;
            nint namePtr = *(nint*)item;
            if (namePtr == 0) continue;
            // Parse the instance name first so zero-value idle instances still contribute cheaply without strings.
            var name = new ReadOnlySpan<char>((char*)namePtr, PtrLength((char*)namePtr));
            int markerIndex = LastIndexOfIgnoreCase(name, marker);
            if (markerIndex < 0) continue;
            int typeStart = markerIndex + marker.Length;
            if (typeStart >= name.Length) continue;
            int slot = EngineTypeSlot(name[typeStart..]);
            if (slot < 0) continue;

            double value = *(double*)(item + valueOffset);
            if (!double.IsFinite(value) || value <= 0) continue;
            double rounded = Math.Min(value, 100.0);
            _engineTotals[slot] += rounded;
            if (TryParseGpuLuid(name, out uint luidFirst, out uint luidSecond))
            {
                int gpu = FindOrAddGpuSlot(luidFirst, luidSecond);
                if (gpu >= 0)
                {
                    _gpuEngineTotals[gpu * EngineTypeCount + slot] += rounded;
                    _gpuSeen[gpu] = true;
                }
            }

            int pid = ParseInstancePid(name);
            if (pid > 0)
            {
                ulong key = ((ulong)(uint)pid << 32) | (uint)slot;
                _pidEngineSums.TryGetValue(key, out double sum);
                _pidEngineSums[key] = sum + rounded;
            }
        }

        double max = 0;
        for (int slot = 0; slot < EngineTypeCount; slot++)
            if (_engineTotals[slot] > max) max = _engineTotals[slot];
        GpuPercent = Math.Clamp(max, 0, 100);
        for (int gpu = 0; gpu < _gpuKnown; gpu++)
        {
            double gpuMax = 0;
            int baseSlot = gpu * EngineTypeCount;
            for (int slot = 0; slot < EngineTypeCount; slot++)
                if (_gpuEngineTotals[baseSlot + slot] > gpuMax) gpuMax = _gpuEngineTotals[baseSlot + slot];
            _gpuPercents[gpu] = Math.Clamp(gpuMax, 0, 100);
        }

        _gpuByProcess.Clear();
        foreach (var pair in _pidEngineSums)
        {
            int pid = (int)(pair.Key >> 32);
            if (!_gpuByProcess.TryGetValue(pid, out double current) || pair.Value > current)
                _gpuByProcess[pid] = pair.Value;
        }
    }

    static int EngineTypeSlot(ReadOnlySpan<char> type)
    {
        if (type.Equals("3D", StringComparison.OrdinalIgnoreCase)) return 0;
        if (type.Equals("Copy", StringComparison.OrdinalIgnoreCase)) return 1;
        if (type.Equals("VideoDecode", StringComparison.OrdinalIgnoreCase)) return 2;
        if (type.Equals("VideoEncode", StringComparison.OrdinalIgnoreCase)) return 3;
        if (type.Equals("VideoProcessing", StringComparison.OrdinalIgnoreCase)) return 4;
        if (type.Equals("Compute", StringComparison.OrdinalIgnoreCase)) return 5;
        if (type.Equals("LegacyOverlay", StringComparison.OrdinalIgnoreCase)) return 6;
        return 7; // any other named engine type is grouped as "Other"
    }

    static int LastIndexOfIgnoreCase(ReadOnlySpan<char> text, ReadOnlySpan<char> needle)
    {
        if (text.Length < needle.Length) return -1;
        scan: for (int i = text.Length - needle.Length; i >= 0; i--)
        {
            for (int j = 0; j < needle.Length; j++)
                if (char.ToUpperInvariant(text[i + j]) != char.ToUpperInvariant(needle[j])) continue scan;
            return i;
        }
        return -1;
    }

    static int ParseInstancePid(ReadOnlySpan<char> name)
    {
        // Instance names look like pid_39740_luid_0x00000000_0x000D4E76_phys_0_eng_0_engtype_3D.
        if (name.Length < 6 || name[0] != 'p' || name[1] != 'i' || name[2] != 'd' || name[3] != '_') return -1;
        int value = 0;
        int i = 4;
        while (i < name.Length)
        {
            char c = name[i];
            if (c is < '0' or > '9') break;
            value = value * 10 + (c - '0');
            i++;
        }
        return i > 4 && i < name.Length && name[i] == '_' ? value : -1;
    }

    long SampleGpuMemoryCounter(nint counter, ref nint buffer, ref uint bufferSize, double[] perGpu)
    {
        if (!ReadArray(counter, ref buffer, ref bufferSize, out uint count, out nint data)) return 0;
        int stride = IntPtr.Size == 8 ? InstanceStride64 : InstanceStride32;
        int valueOffset = IntPtr.Size == 8 ? ValueOffset64 : ValueOffset32;
        double sum = 0;
        for (int i = 0; i < count; i++)
        {
            nint item = data + i * stride;
            double value = *(double*)(item + valueOffset);
            if (!double.IsFinite(value) || value <= 0) continue;
            sum += value;
            nint namePtr = *(nint*)item;
            if (namePtr == 0) continue;
            var name = new ReadOnlySpan<char>((char*)namePtr, PtrLength((char*)namePtr));
            if (TryParseGpuLuid(name, out uint luidFirst, out uint luidSecond))
            {
                int gpu = FindOrAddGpuSlot(luidFirst, luidSecond);
                if (gpu >= 0)
                {
                    perGpu[gpu] += value;
                    _gpuSeen[gpu] = true;
                }
            }
        }
        return BytesFromDouble(sum);
    }

    int FindOrAddGpuSlot(uint first, uint second)
    {
        for (int i = 0; i < _gpuKnown; i++)
            if (_gpuLuids[i].First == first && _gpuLuids[i].Second == second) return i;
        if (_gpuKnown >= MaxGpus) return -1;
        _gpuLuids[_gpuKnown] = (first, second);
        return _gpuKnown++;
    }

    internal static bool TryParseGpuLuid(ReadOnlySpan<char> name, out uint first, out uint second)
    {
        first = second = 0;
        ReadOnlySpan<char> marker = "_luid_";
        int index = IndexOfIgnoreCase(name, marker);
        int pos;
        if (index >= 0)
        {
            pos = index + marker.Length; // GPU Engine: pid_1234_luid_high_low_phys_0_...
        }
        else if (name.Length > 5 && name[..5].Equals("luid_", StringComparison.OrdinalIgnoreCase))
        {
            pos = 5; // GPU Adapter Memory: luid_high_low_phys_0 (no leading underscore)
        }
        else
        {
            return false;
        }
        if (!TryParseHexUInt(name, ref pos, out first)) return false;
        if (pos < name.Length && name[pos] == '_') pos++;
        if (!TryParseHexUInt(name, ref pos, out second)) return false;
        return true;
    }

    static int IndexOfIgnoreCase(ReadOnlySpan<char> text, ReadOnlySpan<char> needle)
    {
        if (text.Length < needle.Length) return -1;
        for (int i = 0; i <= text.Length - needle.Length; i++)
        {
            int j = 0;
            while (j < needle.Length && char.ToUpperInvariant(text[i + j]) == char.ToUpperInvariant(needle[j])) j++;
            if (j == needle.Length) return i;
        }
        return -1;
    }

    static bool TryParseHexUInt(ReadOnlySpan<char> text, ref int pos, out uint value)
    {
        value = 0;
        if (pos >= text.Length) return false;
        if (pos + 1 < text.Length && text[pos] == '0' && (text[pos + 1] == 'x' || text[pos + 1] == 'X')) pos += 2;
        int start = pos;
        uint parsed = 0;
        while (pos < text.Length)
        {
            char c = text[pos];
            int digit = c switch
            {
                >= '0' and <= '9' => c - '0',
                >= 'a' and <= 'f' => c - 'a' + 10,
                >= 'A' and <= 'F' => c - 'A' + 10,
                _ => -1,
            };
            if (digit < 0) break;
            parsed = (parsed << 4) | (uint)digit;
            pos++;
        }
        value = parsed;
        return pos > start;
    }

    bool ReadArray(nint counter, ref nint buffer, ref uint bufferSize, out uint count, out nint outBuffer)
    {
        count = 0;
        outBuffer = 0;
        uint size = 0;
        uint status = Native.PdhGetFormattedCounterArrayW(counter, FmtDouble, ref size, ref count, 0);
        if (status != MoreData || size == 0) return false;
        if (buffer == 0 || bufferSize < size)
        {
            if (size > int.MaxValue) return false;
            nint next;
            try { next = Marshal.AllocHGlobal((int)size); }
            catch (OutOfMemoryException) { return false; } // keep the existing buffer valid for a later retry
            if (buffer != 0) Marshal.FreeHGlobal(buffer);
            buffer = next;
            bufferSize = size;
        }
        uint actualSize = bufferSize;
        status = Native.PdhGetFormattedCounterArrayW(counter, FmtDouble, ref actualSize, ref count, buffer);
        if (status != 0) return false;
        outBuffer = buffer;
        return true;
    }

    public void Dispose()
    {
        if (_gpuEngineBuffer != 0) Marshal.FreeHGlobal(_gpuEngineBuffer);
        if (_gpuMemoryBuffer != 0) Marshal.FreeHGlobal(_gpuMemoryBuffer);
        if (_gpuSharedBuffer != 0) Marshal.FreeHGlobal(_gpuSharedBuffer);
        if (_diskReadBuffer != 0) Marshal.FreeHGlobal(_diskReadBuffer);
        if (_diskWriteBuffer != 0) Marshal.FreeHGlobal(_diskWriteBuffer);
        if (_diskIdleBuffer != 0) Marshal.FreeHGlobal(_diskIdleBuffer);
        if (_netRecvBuffer != 0) Marshal.FreeHGlobal(_netRecvBuffer);
        if (_netSendBuffer != 0) Marshal.FreeHGlobal(_netSendBuffer);
        if (_cacheBuffer != 0) Marshal.FreeHGlobal(_cacheBuffer);
        if (_cpuPerformanceBuffer != 0) Marshal.FreeHGlobal(_cpuPerformanceBuffer);
        if (_thermalTemperatureBuffer != 0) Marshal.FreeHGlobal(_thermalTemperatureBuffer);
        if (_energyMeterBuffer != 0) Marshal.FreeHGlobal(_energyMeterBuffer);
        _gpuEngineBuffer = _gpuMemoryBuffer = _gpuSharedBuffer = _diskReadBuffer = _diskWriteBuffer = _diskIdleBuffer = _netRecvBuffer = _netSendBuffer = _cacheBuffer = 0;
        _cpuPerformanceBuffer = _thermalTemperatureBuffer = _energyMeterBuffer = 0;
        if (_coreQuery != 0) Native.PdhCloseQuery(_coreQuery);
        if (_gpuQuery != 0) Native.PdhCloseQuery(_gpuQuery);
        if (_slowQuery != 0) Native.PdhCloseQuery(_slowQuery);
        _coreQuery = 0;
        _gpuQuery = 0;
        _slowQuery = 0;
    }
}
