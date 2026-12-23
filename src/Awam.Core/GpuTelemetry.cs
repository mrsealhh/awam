using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Awam.Core;

/// <summary>
/// GPU temperature and board power reader with the same sources as Argus:
/// temperature comes from WDDM adapter performance data (D3DKMT, deci-Celsius),
/// NVIDIA board power from NVML (milliwatts) matched by PCI address, and AMD board/chip
/// power plus temperature fallback from ADL2. Vendor libraries are optional; any missing
/// source simply yields no reading.
/// </summary>
internal sealed unsafe class GpuTelemetryCollector : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct D3dkmtOpenAdapterFromLuid
    {
        public Luid AdapterLuid;
        public uint hAdapter;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct D3dkmtQueryAdapterInfo
    {
        public uint hAdapter;
        public uint Type;
        public nint pPrivateDriverData;
        public uint PrivateDriverDataSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct D3dkmtAdapterAddress
    {
        public uint BusNumber;
        public uint DeviceNumber;
        public uint FunctionNumber;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct D3dkmtAdapterPerfData
    {
        public uint PhysicalAdapterIndex;
        public ulong MemoryFrequency;
        public ulong MaxMemoryFrequency;
        public ulong MaxMemoryFrequencyOC;
        public ulong MemoryBandwidth;
        public ulong PCIEBandwidth;
        public uint FanRPM;
        public uint Power;
        public uint Temperature;
        public byte PowerStateOverride;
    }

    const uint KmtQueryAdapterAddress = 6;
    const uint KmtQueryAdapterPerfData = 62;

    [DllImport("gdi32.dll")]
    static extern int D3DKMTOpenAdapterFromLuid(ref D3dkmtOpenAdapterFromLuid open);

    [DllImport("gdi32.dll")]
    static extern int D3DKMTQueryAdapterInfo(ref D3dkmtQueryAdapterInfo query);

    [DllImport("gdi32.dll")]
    static extern int D3DKMTCloseAdapter(ref uint adapter);

    sealed class AdapterState
    {
        public ulong Luid;
        public string Name = "";
        public bool IsNvidia;
        public bool IsAmd;
        public bool IsIntel;
        public uint Handle;
        public long RetryAtMs;
        public bool HasPci;
        public uint Bus;
        public uint Device;
        public uint Function;
    }

    readonly List<AdapterState> _adapters = new(4);
    readonly GpuHardwareInfo[] _hardwareAdapters;
    NvmlTelemetry? _nvml;
    bool _nvmlAttempted;
    AdlTelemetry? _adl;
    bool _adlAttempted;
    IgclTelemetry? _igcl;
    bool _igclAttempted;
    bool _disposed;
    volatile bool _vendorEnabled;

    /// <summary>Vendor libraries (IGCL/ADL/NVML) are loaded only when GPU thermal/power readings are actually requested.</summary>
    public bool VendorSensorsEnabled => _vendorEnabled;

    public void SetVendorSensorsEnabled(bool enabled) => _vendorEnabled = enabled;

    GpuTelemetryCollector(HardwareInfo? hardware)
    {
        GpuHardwareInfo[] gpus = hardware?.Gpus ?? [];
        if (gpus.Length == 0)
        {
            try { gpus = HardwareInfoCollector.EnumerateGpuAdapters(); } catch { gpus = []; }
        }
        _hardwareAdapters = gpus;
        foreach (var gpu in gpus)
        {
            bool nvidia = gpu.VendorId == 0x10DE || gpu.Name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                gpu.Name.Contains("GeForce", StringComparison.OrdinalIgnoreCase) || gpu.Name.Contains("Quadro", StringComparison.OrdinalIgnoreCase);
            bool amd = gpu.VendorId == 0x1002 || gpu.Name.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
                gpu.Name.Contains("Radeon", StringComparison.OrdinalIgnoreCase);
            bool intel = gpu.VendorId == 0x8086 || gpu.Name.Contains("Intel", StringComparison.OrdinalIgnoreCase) && !nvidia && !amd;
            _adapters.Add(new AdapterState
            {
                Luid = gpu.Luid,
                Name = gpu.Name,
                IsNvidia = nvidia,
                IsAmd = amd,
                IsIntel = intel,
            });
        }
        // Vendor libraries (NVML/ADL/IGCL) stay unloaded until GPU thermal/power detail is requested.
    }

    public static GpuTelemetryCollector? TryCreate(HardwareInfo? hardware)
    {
        if (!OperatingSystem.IsWindows()) return null;
        return new GpuTelemetryCollector(hardware);
    }

    public IReadOnlyList<GpuHardwareInfo> HardwareAdapters => _hardwareAdapters;

    void EnsureNvml()
    {
        if (_nvmlAttempted) return;
        _nvmlAttempted = true;
        try { _nvml = NvmlTelemetry.TryCreate(); } catch { _nvml = null; }
    }

    void EnsureAdl()
    {
        if (_adlAttempted) return;
        _adlAttempted = true;
        try { _adl = AdlTelemetry.TryCreate(); } catch { _adl = null; }
    }

    void EnsureIgcl()
    {
        if (_igclAttempted) return;
        _igclAttempted = true;
        try { _igcl = IgclTelemetry.TryCreate(); } catch { _igcl = null; }
    }

    bool EnsureOpen(AdapterState state)
    {
        if (state.Handle != 0) return true;
        long now = Environment.TickCount64;
        if (now < state.RetryAtMs) return false;
        var open = new D3dkmtOpenAdapterFromLuid
        {
            AdapterLuid = new Luid { LowPart = (uint)state.Luid, HighPart = (int)(uint)(state.Luid >> 32) },
        };
        int status = D3DKMTOpenAdapterFromLuid(ref open);
        if (status != 0 || open.hAdapter == 0)
        {
            state.RetryAtMs = now + 3000;
            return false;
        }
        state.Handle = open.hAdapter;
        var address = default(D3dkmtAdapterAddress);
        var query = new D3dkmtQueryAdapterInfo
        {
            hAdapter = state.Handle,
            Type = 6, // KMTQAITYPE_ADAPTERADDRESS
            pPrivateDriverData = (nint)(&address),
            PrivateDriverDataSize = (uint)sizeof(D3dkmtAdapterAddress),
        };
        if (D3DKMTQueryAdapterInfo(ref query) == 0 &&
            address.BusNumber <= 255 && address.DeviceNumber <= 31 && address.FunctionNumber <= 7)
        {
            state.Bus = address.BusNumber;
            state.Device = address.DeviceNumber;
            state.Function = address.FunctionNumber;
            state.HasPci = true;
        }
        return true;
    }

    void CloseAdapter(AdapterState state)
    {
        if (state.Handle == 0) return;
        uint handle = state.Handle;
        state.Handle = 0;
        try { _ = D3DKMTCloseAdapter(ref handle); } catch { }
    }

    public bool Query(int index, GpuHardwareInfo? gpu, out double? temperatureC, out double? powerWatts) =>
        Query(index, gpu, out temperatureC, out powerWatts, out _, out _);

    public bool Query(int index, GpuHardwareInfo? gpu, out double? temperatureC, out double? powerWatts, out double? memoryClockMHz, out double? fanRpm)
    {
        temperatureC = null;
        powerWatts = null;
        memoryClockMHz = null;
        fanRpm = null;
        if (_disposed || !OperatingSystem.IsWindows()) return false;
        AdapterState? state = index >= 0 && index < _adapters.Count ? _adapters[index] : null;
        string name = state?.Name ?? gpu?.Name ?? "";
        bool isNvidia = state?.IsNvidia ?? (gpu?.VendorId == 0x10DE || name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("GeForce", StringComparison.OrdinalIgnoreCase));
        bool isAmd = state?.IsAmd ?? (gpu?.VendorId == 0x1002 || name.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Radeon", StringComparison.OrdinalIgnoreCase));
        bool isIntel = state?.IsIntel ?? (gpu?.VendorId == 0x8086 || name.Contains("Intel", StringComparison.OrdinalIgnoreCase));

        double? wddmPower = null;
        if (state is not null && EnsureOpen(state))
        {
            var perf = default(D3dkmtAdapterPerfData);
            var query = new D3dkmtQueryAdapterInfo
            {
                hAdapter = state.Handle,
                Type = KmtQueryAdapterPerfData,
                pPrivateDriverData = (nint)(&perf),
                PrivateDriverDataSize = (uint)sizeof(D3dkmtAdapterPerfData),
            };
            if (D3DKMTQueryAdapterInfo(ref query) == 0)
            {
                double? temp = AdapterTemperature(perf.Temperature);
                if (temp is not null) temperatureC = temp;
                if (perf.Power > 0 && perf.Power <= 20_000) wddmPower = perf.Power / 10.0;
                if (perf.MemoryFrequency is >= 1_000_000 and <= 100_000_000_000)
                    memoryClockMHz = Math.Round(perf.MemoryFrequency / 1_000_000.0, 0);
                if (perf.FanRPM is >= 1 and <= 20_000) fanRpm = perf.FanRPM;
            }
            else
            {
                // Adapter reset/TDR or eGPU removal: reopen on the next sample.
                CloseAdapter(state);
                state.RetryAtMs = Environment.TickCount64 + 1500;
            }
        }

        if (isNvidia)
        {
            if (_vendorEnabled)
            {
                EnsureNvml();
                if (_nvml is not null)
                {
                    _nvml.QueryPower(state?.HasPci == true, state?.Bus ?? 0, state?.Device ?? 0, state?.Function ?? 0, name, true,
                        out double? nvmlPower);
                    if (nvmlPower is not null) powerWatts = nvmlPower;
                    if (temperatureC is null)
                    {
                        _nvml.QueryTemperature(state?.HasPci == true, state?.Bus ?? 0, state?.Device ?? 0, state?.Function ?? 0, name, true,
                            out double? nvmlTemp);
                        if (nvmlTemp is not null) temperatureC = nvmlTemp;
                    }
                }
            }
        }
        else if (isAmd)
        {
            if (_vendorEnabled)
            {
                EnsureAdl();
                if (_adl is not null)
                {
                    _adl.Query(state?.HasPci == true, state?.Bus ?? 0, state?.Device ?? 0, state?.Function ?? 0, name,
                        out double? adlTemp, out double? adlPower);
                    if (adlPower is not null) powerWatts = adlPower;
                    if (temperatureC is null && adlTemp is not null) temperatureC = adlTemp;
                }
            }
        }
        else if (isIntel)
        {
            if (_vendorEnabled)
            {
                EnsureIgcl();
                if (_igcl is not null)
                {
                    _igcl.Query(state?.HasPci == true, state?.Bus ?? 0, state?.Device ?? 0, state?.Function ?? 0, name,
                        out double? igclTemp, out double? igclPower);
                    if (igclPower is not null) powerWatts = igclPower;
                    if (temperatureC is null && igclTemp is not null) temperatureC = igclTemp;
                }
            }
        }
        else if (state is null)
        {
            // Fallback path when no adapter metadata is available: try NVML by name.
            if (_vendorEnabled)
            {
                EnsureNvml();
                if (_nvml is not null)
                {
                    _nvml.QueryPower(false, 0, 0, 0, name, false, out double? nvmlPower);
                    if (nvmlPower is not null) powerWatts = nvmlPower;
                    if (temperatureC is null)
                    {
                        _nvml.QueryTemperature(false, 0, 0, 0, name, false, out double? nvmlTemp);
                        if (nvmlTemp is not null) temperatureC = nvmlTemp;
                    }
                }
            }
        }
        powerWatts ??= wddmPower;
        return temperatureC is not null || powerWatts is not null;
    }

    /// <summary>Query vendor libraries only (fallback when no DXGI adapter metadata was available).</summary>
    public bool QueryByName(string gpuName, out double? temperatureC, out double? powerWatts)
    {
        temperatureC = null;
        powerWatts = null;
        if (_disposed) return false;
        bool nvidia = gpuName.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
            gpuName.Contains("GeForce", StringComparison.OrdinalIgnoreCase) || gpuName.Contains("Quadro", StringComparison.OrdinalIgnoreCase);
        if (!nvidia || !_vendorEnabled) return false;
        EnsureNvml();
        if (_nvml is null) return false;
        _nvml.QueryPower(false, 0, 0, 0, gpuName, true, out powerWatts);
        _nvml.QueryTemperature(false, 0, 0, 0, gpuName, true, out temperatureC);
        return temperatureC is not null || powerWatts is not null;
    }

    /// <summary>WDDM adapter temperature in °C from deci-Celsius, rejecting 0 and 0xFFFF sentinels.</summary>
    internal static double? AdapterTemperature(uint deciCelsius) =>
        deciCelsius is >= 1 and <= 2000 ? deciCelsius / 10.0 : null;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var adapter in _adapters) CloseAdapter(adapter);
        _adapters.Clear();
        _nvml?.Dispose();
        _adl?.Dispose();
        _igcl?.Dispose();
    }
}

/// <summary>
/// Kernel-mode WDDM residency query (D3DKMTQueryStatistics) — the same source Task Manager uses
/// for GPU memory. Sums <c>BytesResident</c> per adapter segment and classifies aperture segments
/// as shared memory, local segments as dedicated memory. Independent of PDH's GPU Adapter Memory
/// counters, which can report 0 on some drivers (notably hybrid/NVIDIA setups).
/// </summary>
internal static unsafe class GpuMemoryProbe
{
    const int QuerySize = 808;
    const int TypeAdapter = 0;
    const int TypeSegment = 3;
    const int LuidOffset = 4;            // D3DKMT_QUERYSTATISTICS: Type(4), LUID @4 (two DWORDs), pad, hProcess @16
    const int ResultOffset = 24;
    const int AdapterNbSegmentsOffset = ResultOffset + 0;
    const int SegmentBytesResidentOffset = ResultOffset + 16;
    const int SegmentApertureOffset = ResultOffset + 40;
    const int QuerySegmentOffset = 800;  // after the 776-byte D3DKMT_QUERYSTATISTICS_RESULT union

    [DllImport("gdi32.dll")]
    static extern int D3DKMTQueryStatistics(byte* query);

    /// <summary>Reads live dedicated/shared residency for an adapter LUID. Returns false if WDDM denied the query.</summary>
    public static bool TryRead(ulong luid, out long dedicatedBytes, out long sharedBytes)
    {
        dedicatedBytes = 0;
        sharedBytes = 0;
        if (!OperatingSystem.IsWindows() || IntPtr.Size != 8 || luid == 0) return false;
        byte* query = stackalloc byte[QuerySize];
        uint low = (uint)luid, high = (uint)(luid >> 32);
        new Span<byte>(query, QuerySize).Clear();
        *(int*)query = TypeAdapter;
        *(uint*)(query + LuidOffset) = low;
        *(uint*)(query + LuidOffset + 4) = high;
        if (D3DKMTQueryStatistics(query) < 0) return false;
        uint segments = *(uint*)(query + AdapterNbSegmentsOffset);
        if (segments == 0 || segments > 64) return false;
        bool any = false;
        for (uint segment = 0; segment < segments; segment++)
        {
            new Span<byte>(query, QuerySize).Clear();
            *(int*)query = TypeSegment;
            *(uint*)(query + LuidOffset) = low;
            *(uint*)(query + LuidOffset + 4) = high;
            *(uint*)(query + QuerySegmentOffset) = segment;
            if (D3DKMTQueryStatistics(query) < 0) continue;
            any = true;
            ulong resident = *(ulong*)(query + SegmentBytesResidentOffset);
            uint aperture = *(uint*)(query + SegmentApertureOffset);
            long bytes = resident >= long.MaxValue ? long.MaxValue : (long)resident;
            if (aperture != 0) sharedBytes = SaturatingAdd(sharedBytes, bytes);
            else dedicatedBytes = SaturatingAdd(dedicatedBytes, bytes);
        }
        return any;
    }

    static long SaturatingAdd(long a, long b) => a >= long.MaxValue - b ? long.MaxValue : a + b;
}

internal static unsafe class VendorLibrary
{
    internal const uint LoadLibrarySearchSystem32 = 0x00000800;

    public static nint Load(string systemFileName, params string[] fallbackPaths)
    {
        nint library = 0;
        try { library = Native.LoadLibraryExW(systemFileName, 0, LoadLibrarySearchSystem32); } catch { }
        if (library != 0) return library;
        foreach (string path in fallbackPaths)
        {
            try
            {
                if (!File.Exists(path)) continue;
                library = Native.LoadLibraryExW(path, 0, 0);
                if (library != 0) return library;
            }
            catch { }
        }
        return 0;
    }

    public static nint Export(nint library, params string[] names)
    {
        if (library == 0) return 0;
        foreach (string name in names)
        {
            try
            {
                nint address = Native.GetProcAddress(library, name);
                if (address != 0) return address;
            }
            catch { }
        }
        return 0;
    }

    public static void Free(nint library)
    {
        if (library == 0) return;
        try { Native.FreeLibrary(library); } catch { }
    }
}

/// <summary>
/// Optional NVIDIA Management Library (NVML) reader for board power draw and temperature fallback.
/// Loaded from System32 with LOAD_LIBRARY_SEARCH_SYSTEM32 first (same as Argus), with absolute-path
/// fallbacks; absence of nvml.dll or a non-NVIDIA GPU simply yields no readings.
/// </summary>
internal sealed unsafe class NvmlTelemetry : IDisposable
{
    const int NvmlSuccess = 0;

    readonly record struct NvmlDevice(nint Handle, string Name, bool HasPci, uint Bus, uint Dev, uint Func);

    [StructLayout(LayoutKind.Sequential)]
    struct PciInfo
    {
        public fixed byte BusIdLegacy[16];
        public uint Domain;
        public uint Bus;
        public uint Device;
        public uint PciDeviceId;
        public uint PciSubSystemId;
        public fixed byte BusId[32];
    }

    nint _library;
    delegate* unmanaged[Cdecl]<int> _init;
    delegate* unmanaged[Cdecl]<int> _shutdown;
    delegate* unmanaged[Cdecl]<uint*, int> _getCount;
    delegate* unmanaged[Cdecl]<uint, nint*, int> _getHandle;
    delegate* unmanaged[Cdecl]<nint, byte*, uint, int> _getName;
    delegate* unmanaged[Cdecl]<nint, PciInfo*, int> _getPciInfo;
    delegate* unmanaged[Cdecl]<nint, int, uint*, int> _getTemperature;
    delegate* unmanaged[Cdecl]<nint, uint*, int> _getPowerUsage;
    delegate* unmanaged[Cdecl]<nint, uint*, int> _getPowerLimit;
    readonly List<NvmlDevice> _devices = new(4);
    bool _initialized;

    public static NvmlTelemetry? TryCreate()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var telemetry = new NvmlTelemetry();
        if (telemetry.Initialize()) return telemetry;
        telemetry.Dispose();
        return null;
    }

    bool Initialize()
    {
        string system32 = "";
        try { system32 = Path.Combine(Environment.SystemDirectory, "nvml.dll"); } catch { }
        _library = VendorLibrary.Load("nvml.dll", system32,
            @"C:\Program Files\NVIDIA Corporation\NVSMI\nvml.dll",
            @"C:\Program Files\NVIDIA Corporation\NVSM\nvml.dll");
        if (_library == 0 || !Bind(_library)) return false;
        if (_init() != NvmlSuccess) return false;
        _initialized = true;
        if (_getCount is not null && _getHandle is not null)
        {
            uint count = 0;
            if (_getCount(&count) == NvmlSuccess)
            {
                count = Math.Min(count, 32);
                byte* name = stackalloc byte[96];
                for (uint i = 0; i < count; i++)
                {
                    nint handle = 0;
                    if (_getHandle(i, &handle) != NvmlSuccess || handle == 0) continue;
                    *name = 0;
                    string deviceName = "";
                    if (_getName is not null && _getName(handle, name, 96) == NvmlSuccess)
                        deviceName = Marshal.PtrToStringAnsi((nint)name) ?? "";
                    bool hasPci = false;
                    uint bus = 0, device = 0, function = 0;
                    if (_getPciInfo is not null)
                    {
                        var pci = default(PciInfo);
                        if (_getPciInfo(handle, &pci) == NvmlSuccess && pci.Domain == 0)
                        {
                            int end = 0;
                            while (end < 32 && pci.BusId[end] != 0) end++;
                            string busId = Marshal.PtrToStringAnsi((nint)pci.BusId, end) ?? "";
                            int dot = busId.LastIndexOf('.');
                            if (dot >= 0 && dot + 1 < busId.Length &&
                                uint.TryParse(busId.AsSpan(dot + 1), System.Globalization.NumberStyles.HexNumber, null, out uint fn) &&
                                fn < 8)
                            {
                                hasPci = true;
                                bus = pci.Bus;
                                device = pci.Device;
                                function = fn;
                            }
                        }
                    }
                    _devices.Add(new NvmlDevice(handle, deviceName, hasPci, bus, device, function));
                }
            }
        }
        return _devices.Count > 0;
    }

    bool Bind(nint library)
    {
        if (!TryExport(library, out nint init, "nvmlInit_v2", "nvmlInit")) return false;
        _init = (delegate* unmanaged[Cdecl]<int>)init;
        if (TryExport(library, out nint shutdown, "nvmlShutdown"))
            _shutdown = (delegate* unmanaged[Cdecl]<int>)shutdown;
        if (TryExport(library, out nint count, "nvmlDeviceGetCount_v2", "nvmlDeviceGetCount"))
            _getCount = (delegate* unmanaged[Cdecl]<uint*, int>)count;
        if (TryExport(library, out nint handle, "nvmlDeviceGetHandleByIndex_v2", "nvmlDeviceGetHandleByIndex"))
            _getHandle = (delegate* unmanaged[Cdecl]<uint, nint*, int>)handle;
        if (TryExport(library, out nint name, "nvmlDeviceGetName", "nvmlDeviceGetName_v2"))
            _getName = (delegate* unmanaged[Cdecl]<nint, byte*, uint, int>)name;
        if (TryExport(library, out nint pci, "nvmlDeviceGetPciInfo_v3", "nvmlDeviceGetPciInfo_v2", "nvmlDeviceGetPciInfo"))
            _getPciInfo = (delegate* unmanaged[Cdecl]<nint, PciInfo*, int>)pci;
        if (TryExport(library, out nint temp, "nvmlDeviceGetTemperature"))
            _getTemperature = (delegate* unmanaged[Cdecl]<nint, int, uint*, int>)temp;
        if (TryExport(library, out nint power, "nvmlDeviceGetPowerUsage"))
            _getPowerUsage = (delegate* unmanaged[Cdecl]<nint, uint*, int>)power;
        if (TryExport(library, out nint limit, "nvmlDeviceGetEnforcedPowerLimit"))
            _getPowerLimit = (delegate* unmanaged[Cdecl]<nint, uint*, int>)limit;
        return true;
    }

    static bool TryExport(nint library, out nint address, params string[] names)
    {
        address = VendorLibrary.Export(library, names);
        return address != 0;
    }

    int FindDevice(bool hasPci, uint bus, uint device, uint function, string name, bool isNvidia)
    {
        if (_devices.Count == 0) return -1;
        if (hasPci)
        {
            for (int i = 0; i < _devices.Count; i++)
            {
                var candidate = _devices[i];
                if (candidate.HasPci && candidate.Bus == bus && candidate.Dev == device && candidate.Func == function)
                    return i;
            }
        }
        for (int i = 0; i < _devices.Count; i++)
        {
            if (NameMatches(name, _devices[i].Name)) return i;
        }
        // Single-GPU systems: tolerate abbreviated names from DXGI versus NVML.
        if (_devices.Count == 1 && (isNvidia || name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))) return 0;
        return -1;
    }

    public void QueryPower(bool hasPci, uint bus, uint device, uint function, string name, bool isNvidia, out double? watts)
    {
        watts = null;
        if (!_initialized || _getPowerUsage is null) return;
        int index = FindDevice(hasPci, bus, device, function, name, isNvidia);
        if (index < 0) return;
        uint milliwatts = 0;
        if (_getPowerUsage(_devices[index].Handle, &milliwatts) != NvmlSuccess) return;
        if (milliwatts <= 2_000_000) watts = milliwatts / 1000.0;
    }

    public void QueryTemperature(bool hasPci, uint bus, uint device, uint function, string name, bool isNvidia, out double? temperatureC)
    {
        temperatureC = null;
        if (!_initialized || _getTemperature is null) return;
        int index = FindDevice(hasPci, bus, device, function, name, isNvidia);
        if (index < 0) return;
        uint raw = 0;
        if (_getTemperature(_devices[index].Handle, 0, &raw) == NvmlSuccess && raw is > 0 and < 200)
            temperatureC = raw;
    }

    static bool NameMatches(string requested, string device)
    {
        if (string.IsNullOrWhiteSpace(requested) || string.IsNullOrWhiteSpace(device)) return false;
        return requested.Contains(device, StringComparison.OrdinalIgnoreCase) || device.Contains(requested, StringComparison.OrdinalIgnoreCase)
            || Normalize(requested).Contains(Normalize(device), StringComparison.OrdinalIgnoreCase);
    }

    static string Normalize(string name)
    {
        Span<char> buffer = stackalloc char[name.Length];
        int n = 0;
        foreach (char c in name)
            if (char.IsLetterOrDigit(c)) buffer[n++] = char.ToUpperInvariant(c);
        return new string(buffer[..n]);
    }

    public void Dispose()
    {
        if (_library == 0) return;
        try
        {
            if (_initialized && _shutdown is not null) _shutdown();
        }
        catch { }
        _initialized = false;
        _devices.Clear();
        VendorLibrary.Free(_library);
        _library = 0;
        _init = null;
        _shutdown = null;
        _getCount = null;
        _getHandle = null;
        _getName = null;
        _getPciInfo = null;
        _getTemperature = null;
        _getPowerUsage = null;
        _getPowerLimit = null;
    }
}

/// <summary>
/// Optional AMD Display Library (ADL2) reader for Radeon board/chip power and temperature fallback.
/// Mirrors the read-only ADL2 PMLog and Overdrive queries Argus uses; all calls are best-effort.
/// </summary>
internal sealed unsafe class AdlTelemetry : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct AdlAdapter
    {
        public int Size;
        public int Index;
        public fixed byte Udid[256];
        public int Bus;
        public int Device;
        public int Function;
        public int Vendor;
        public fixed byte Name[256];
        public fixed byte Display[256];
        public int Present;
        public int Exists;
        public fixed byte Driver[256];
        public fixed byte DriverExt[256];
        public fixed byte Pnp[256];
        public int DisplayIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Sensor
    {
        public int Supported;
        public int Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Log
    {
        public int Size;
        public fixed int Sensors[512]; // 256 sensors * 2 ints
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Temperature
    {
        public int Size;
        public int Millidegrees;
    }

    sealed class AdlDevice
    {
        public int Index;
        public bool HasPci;
        public uint Bus;
        public uint Device;
        public uint Function;
        public int Scope = -2; // -2 unknown, 1 discrete, 2 graphics, 0 unavailable
    }

    readonly List<AdlDevice> _devices = new(4);
    nint _library;
    nint _context;
    delegate* unmanaged[Cdecl]<nint, int, nint*, int> _create;
    delegate* unmanaged[Cdecl]<nint, int> _destroy;
    delegate* unmanaged[Cdecl]<nint, int*, int> _count;
    delegate* unmanaged[Cdecl]<nint, AdlAdapter*, int, int> _info;
    delegate* unmanaged[Cdecl]<nint, int, Log*, int> _log;
    delegate* unmanaged[Cdecl]<nint, int, int, int*, int> _power;
    delegate* unmanaged[Cdecl]<nint, int, int, Temperature*, int> _temperature;
    delegate* unmanaged[Cdecl]<nint, int, int*, int*, int> _family;

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    static nint Allocate(int size)
    {
        if (size <= 0 || size > 16_777_216) return 0;
        try { return Marshal.AllocHGlobal(size); } catch { return 0; }
    }

    public static AdlTelemetry? TryCreate()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var adl = new AdlTelemetry();
        if (adl.Initialize()) return adl;
        adl.Dispose();
        return null;
    }

    bool Initialize()
    {
        _library = VendorLibrary.Load("atiadlxx.dll");
        if (_library == 0) return false;
        nint create = VendorLibrary.Export(_library, "ADL2_Main_Control_Create");
        nint destroy = VendorLibrary.Export(_library, "ADL2_Main_Control_Destroy");
        nint count = VendorLibrary.Export(_library, "ADL2_Adapter_NumberOfAdapters_Get");
        nint info = VendorLibrary.Export(_library, "ADL2_Adapter_AdapterInfo_Get");
        if (create == 0 || destroy == 0 || count == 0 || info == 0) return false;
        _create = (delegate* unmanaged[Cdecl]<nint, int, nint*, int>)create;
        _destroy = (delegate* unmanaged[Cdecl]<nint, int>)destroy;
        _count = (delegate* unmanaged[Cdecl]<nint, int*, int>)count;
        _info = (delegate* unmanaged[Cdecl]<nint, AdlAdapter*, int, int>)info;
        nint log = VendorLibrary.Export(_library, "ADL2_New_QueryPMLogData_Get");
        nint power = VendorLibrary.Export(_library, "ADL2_Overdrive6_CurrentPower_Get");
        nint temperature = VendorLibrary.Export(_library, "ADL2_Overdrive5_Temperature_Get");
        nint family = VendorLibrary.Export(_library, "ADL2_Adapter_ASICFamilyType_Get");
        if (log != 0) _log = (delegate* unmanaged[Cdecl]<nint, int, Log*, int>)log;
        if (power != 0) _power = (delegate* unmanaged[Cdecl]<nint, int, int, int*, int>)power;
        if (temperature != 0) _temperature = (delegate* unmanaged[Cdecl]<nint, int, int, Temperature*, int>)temperature;
        if (family != 0) _family = (delegate* unmanaged[Cdecl]<nint, int, int*, int*, int>)family;

        nint context = 0;
        nint allocPtr = (nint)(delegate* unmanaged[Cdecl]<int, nint>)&Allocate;
        if (_create(allocPtr, 1, &context) != 0 || context == 0) return false;
        _context = context;
        int n = 0;
        if (_count(_context, &n) != 0 || n < 1 || n > 64) return false;
        int adapterSize = sizeof(AdlAdapter);
        nint buffer = Marshal.AllocHGlobal(adapterSize * n);
        try
        {
            for (int i = 0; i < n; i++) *(int*)(buffer + i * adapterSize) = adapterSize;
            if (_info(_context, (AdlAdapter*)buffer, adapterSize * n) != 0) return false;
            for (int i = 0; i < n; i++)
            {
                var a = (AdlAdapter*)(buffer + i * adapterSize);
                if (a->Present == 0 || (a->Vendor != 0x1002 && a->Vendor != 1002)) continue;
                if (a->Bus is < 0 or > 255 || a->Device is < 0 or > 31 || a->Function is < 0 or > 7) continue;
                uint bus = (uint)a->Bus, device = (uint)a->Device, function = (uint)a->Function;
                bool duplicate = false;
                foreach (var d in _devices)
                    if (d.Bus == bus && d.Device == device && d.Function == function) { duplicate = true; break; }
                if (duplicate) continue;
                _devices.Add(new AdlDevice { Index = a->Index, HasPci = true, Bus = bus, Device = device, Function = function });
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return _devices.Count > 0;
    }

    public void Query(bool hasPci, uint bus, uint device, uint function, string name, out double? temperatureC, out double? powerWatts)
    {
        temperatureC = null;
        powerWatts = null;
        if (_context == 0) return;
        AdlDevice? target = null;
        if (hasPci)
        {
            foreach (var d in _devices)
                if (d.HasPci && d.Bus == bus && d.Device == device && d.Function == function) { target = d; break; }
        }
        if (target is null)
        {
            if (_devices.Count == 1 && (name.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Radeon", StringComparison.OrdinalIgnoreCase))) target = _devices[0];
            else return;
        }
        int scope = target.Scope;
        if (scope == -2)
        {
            if (_family is not null)
            {
                int flags = 0, valid = 0;
                if (_family(_context, target.Index, &flags, &valid) == 0)
                {
                    bool discrete = (flags & valid & (1 | 2 | 32)) == 1;
                    scope = discrete ? 1 : 2;
                    target.Scope = scope;
                }
                else scope = 2;
            }
            else { scope = 2; target.Scope = 2; }
        }
        double? temp = null;
        double? watts = null;
        if (_log is not null)
        {
            Log log = default;
            log.Size = 4 + 256 * 8;
            if (_log(_context, target.Index, &log) == 0)
            {
                int* sensors = (int*)((byte*)&log + 4);
                int Read(int id, double low, double high)
                {
                    int raw = sensors[id * 2 + 1];
                    if (sensors[id * 2] == 0) return int.MinValue;
                    return raw >= low && raw <= high ? raw : int.MinValue;
                }
                if (scope == 1)
                {
                    int v = Read(73, 0, 2000);
                    if (v == int.MinValue) v = Read(23, 0, 2000);
                    if (v != int.MinValue) watts = v;
                }
                else if (scope == 2)
                {
                    int v = Read(30, 0, 2000);
                    if (v != int.MinValue) watts = v;
                }
                int t = Read(8, -20, 150);
                if (t != int.MinValue) temp = t;
            }
        }
        if (scope == 1 && watts is null && _power is not null)
        {
            int raw = 0;
            if (_power(_context, target.Index, 0, &raw) == 0)
            {
                double w = raw / 256.0;
                if (double.IsFinite(w) && w >= 0 && w <= 2000) watts = w;
            }
        }
        if (temp is null && _temperature is not null)
        {
            var t = new Temperature { Size = 8, Millidegrees = 0 };
            if (_temperature(_context, target.Index, 0, &t) == 0)
            {
                double c = t.Millidegrees / 1000.0;
                if (double.IsFinite(c) && c >= -20 && c <= 150) temp = c;
            }
        }
        temperatureC = temp;
        powerWatts = watts;
    }

    public void Dispose()
    {
        if (_context != 0 && _destroy is not null)
        {
            try { _destroy(_context); } catch { }
        }
        _context = 0;
        VendorLibrary.Free(_library);
        _library = 0;
        _devices.Clear();
    }
}

/// <summary>
/// Optional Intel Graphics Control Library (IGCL) reader for integrated/discrete Intel GPU power
/// (gpu energy over time) and temperature fallback. ControlLib registers an ETW provider that is
/// not unregistered on unload, so the library is intentionally kept loaded for the process lifetime.
/// </summary>
internal sealed unsafe class IgclTelemetry : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public uint Size;
        public byte Version;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Init
    {
        public Header Header;
        public uint AppVersion;
        public uint Flags;
        public uint Supported;
        public fixed uint Uid[4];
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Address
    {
        public Header Header;
        public uint Domain;
        public uint Bus;
        public uint Device;
        public uint Function;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Speed
    {
        public Header Header;
        public int Generation;
        public int Width;
        public long Bandwidth;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Properties
    {
        public Header Header;
        public Address Address;
        public Speed Speed;
        public byte BarSupported;
        public byte BarEnabled;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Item
    {
        public byte Supported;
        public int Units;
        public int Kind;
        public ulong Value;
    }

    const int UnitsMHz = 0;
    const int UnitsCelsius = 5;
    const int UnitsJoules = 6;
    const int UnitsSeconds = 7;
    const int TelemetrySizeV1 = 1024;
    const int TelemetrySizeV0 = 808;
    const int OffsetTimestamp = 8;
    const int OffsetGpuEnergy = 32;
    const int OffsetGpuTemperature = 104;

    sealed class Device
    {
        public nint Handle;
        public bool HasPci;
        public uint Bus;
        public uint DeviceId;
        public uint Function;
        public bool ProcessorGraphics;
        public bool HasPrevious;
        public double PreviousEnergy;
        public double PreviousTime;
    }

    readonly List<Device> _devices = new(2);
    nint _library;
    nint _api;
    delegate* unmanaged[Cdecl]<Init*, nint*, int> _init;
    delegate* unmanaged[Cdecl]<nint, int> _close;
    delegate* unmanaged[Cdecl]<nint, uint*, nint*, int> _enumerate;
    delegate* unmanaged[Cdecl]<nint, Properties*, int> _pci;
    delegate* unmanaged[Cdecl]<nint, byte*, int> _telemetry;

    public static IgclTelemetry? TryCreate()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var igcl = new IgclTelemetry();
        if (igcl.Initialize()) return igcl;
        igcl.Dispose();
        return null;
    }

    bool Initialize()
    {
        _library = VendorLibrary.Load("ControlLib.dll");
        if (_library == 0) return false;
        nint init = VendorLibrary.Export(_library, "ctlInit");
        nint close = VendorLibrary.Export(_library, "ctlClose");
        nint enumerate = VendorLibrary.Export(_library, "ctlEnumerateDevices");
        nint pci = VendorLibrary.Export(_library, "ctlPciGetProperties");
        nint telemetry = VendorLibrary.Export(_library, "ctlPowerTelemetryGet");
        if (init == 0 || close == 0 || enumerate == 0 || pci == 0 || telemetry == 0) return false;
        _init = (delegate* unmanaged[Cdecl]<Init*, nint*, int>)init;
        _close = (delegate* unmanaged[Cdecl]<nint, int>)close;
        _enumerate = (delegate* unmanaged[Cdecl]<nint, uint*, nint*, int>)enumerate;
        _pci = (delegate* unmanaged[Cdecl]<nint, Properties*, int>)pci;
        _telemetry = (delegate* unmanaged[Cdecl]<nint, byte*, int>)telemetry;
        Init args = default;
        args.Header.Size = (uint)sizeof(Init);
        args.Header.Version = 0;
        args.AppVersion = 1u << 16;
        args.Flags = 1;
        nint api = 0;
        if (_init(&args, &api) != 0 || api == 0) return false;
        _api = api;
        uint count = 0;
        if (_enumerate(api, &count, null) != 0 || count < 1 || count > 64) return false;
        nint* handles = stackalloc nint[(int)count];
        if (_enumerate(api, &count, handles) != 0) return false;
        for (int i = 0; i < (int)count && i < 64; i++)
        {
            nint handle = handles[i];
            if (handle == 0) continue;
            Properties props = default;
            props.Header.Size = (uint)sizeof(Properties);
            props.Header.Version = 0;
            props.Address.Header.Size = (uint)sizeof(Address);
            props.Address.Header.Version = 0;
            props.Speed.Header.Size = (uint)sizeof(Speed);
            props.Speed.Header.Version = 0;
            if (_pci(handle, &props) != 0 || props.Address.Domain != 0) continue;
            bool duplicate = false;
            foreach (var d in _devices)
            {
                if (d.HasPci && d.Bus == props.Address.Bus && d.DeviceId == props.Address.Device && d.Function == props.Address.Function)
                {
                    duplicate = true;
                    break;
                }
            }
            if (duplicate) continue;
            _devices.Add(new Device
            {
                Handle = handle,
                HasPci = true,
                Bus = props.Address.Bus,
                DeviceId = props.Address.Device,
                Function = props.Address.Function,
                ProcessorGraphics = IsProcessorGraphics(props.Address.Bus, props.Address.Device, props.Address.Function),
            });
        }
        return _devices.Count > 0;
    }

    // Intel processor graphics (00:02.0): its "GPU chip" energy covers the whole package (CPU
    // cores included). The sampler prefers the dedicated RAPL PP1 rail when Windows exposes it
    // and only falls back to this IGCL chip counter on systems (such as Windows 10) where PP1
    // is unavailable, so the GPU card still has a live watt reading instead of an empty field.
    internal static bool IsProcessorGraphics(uint bus, uint device, uint function) =>
        bus == 0 && device == 2 && function == 0;

    static bool TryScalar(byte* telemetry, int offset, int expectedUnits, out double value)
    {
        value = 0;
        var item = *(Item*)(telemetry + offset);
        if (item.Supported == 0 || item.Units != expectedUnits) return false;
        double v;
        ulong raw = item.Value;
        switch (item.Kind)
        {
            case 0: v = (sbyte)(byte)raw; break;
            case 1: v = (byte)raw; break;
            case 2: v = (short)(ushort)raw; break;
            case 3: v = (ushort)raw; break;
            case 4: v = (int)(uint)raw; break;
            case 5: v = (uint)raw; break;
            case 6: v = (long)raw; break;
            case 7: v = raw; break;
            case 8: v = BitConverter.Int32BitsToSingle((int)(uint)raw); break;
            case 9: v = BitConverter.Int64BitsToDouble((long)raw); break;
            default: return false;
        }
        if (!double.IsFinite(v)) return false;
        value = v;
        return true;
    }

    public void Query(bool hasPci, uint bus, uint device, uint function, string name, out double? temperatureC, out double? powerWatts)
    {
        temperatureC = null;
        powerWatts = null;
        if (_api == 0) return;
        Device? target = null;
        if (hasPci)
        {
            foreach (var d in _devices)
                if (d.HasPci && d.Bus == bus && d.DeviceId == device && d.Function == function) { target = d; break; }
        }
        if (target is null && _devices.Count == 1 &&
            (name.Contains("Intel", StringComparison.OrdinalIgnoreCase) || name.Length == 0)) target = _devices[0];
        if (target is null) return;
        byte* buffer = stackalloc byte[TelemetrySizeV1];
        new Span<byte>(buffer, TelemetrySizeV1).Clear();
        *(uint*)buffer = TelemetrySizeV1;
        buffer[4] = 1;
        int status = _telemetry(target.Handle, buffer);
        if (status != 0)
        {
            new Span<byte>(buffer, TelemetrySizeV1).Clear();
            *(uint*)buffer = TelemetrySizeV0;
            buffer[4] = 0;
            status = _telemetry(target.Handle, buffer);
            if (status != 0) return;
        }
        if (TryScalar(buffer, OffsetGpuTemperature, UnitsCelsius, out double temp) && temp >= -20 && temp <= 150)
            temperatureC = temp;
        if (TryScalar(buffer, OffsetGpuEnergy, UnitsJoules, out double energy) &&
            TryScalar(buffer, OffsetTimestamp, UnitsSeconds, out double time) &&
            energy >= 0 && time >= 0)
        {
            if (target.HasPrevious && energy >= target.PreviousEnergy)
            {
                double elapsed = time - target.PreviousTime;
                if (elapsed >= 0.001 && elapsed <= 30)
                {
                    double watts = (energy - target.PreviousEnergy) / elapsed;
                    if (double.IsFinite(watts) && watts >= 0 && watts <= 2000) powerWatts = watts;
                }
            }
            target.HasPrevious = true;
            target.PreviousEnergy = energy;
            target.PreviousTime = time;
        }
    }

    public void Dispose()
    {
        if (_api != 0 && _close is not null)
        {
            try { _close(_api); } catch { }
        }
        _api = 0;
        _devices.Clear();
        // ControlLib is pinned for process lifetime due to its ETW provider callback (see Argus).
    }
}
