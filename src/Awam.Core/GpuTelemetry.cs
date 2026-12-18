using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Awam.Core;

/// <summary>
/// GPU temperature and board power reader with the same sources as Argus:
/// temperature comes from WDDM adapter performance data (D3DKMT, deci-Celsius),
/// while NVIDIA board power comes from NVML (milliwatts), matched by PCI address.
/// Vendor libraries are optional; any missing source simply yields no reading.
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
        public uint LuidLow;
        public int LuidHigh;
        public string Name = "";
        public bool IsNvidia;
        public uint Handle;
        public long RetryAtMs;
        public bool HasPci;
        public uint Bus;
        public uint Device;
        public uint Function;
    }

    readonly List<AdapterState> _adapters = new(4);
    readonly NvmlTelemetry? _nvml;
    bool _disposed;

    GpuTelemetryCollector(HardwareInfo? hardware)
    {
        bool anyNvidia = false;
        if (hardware is not null)
        {
            foreach (var gpu in hardware.Gpus)
            {
                bool nvidia = gpu.VendorId == 0x10DE || gpu.Name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase);
                if (nvidia) anyNvidia = true;
                _adapters.Add(new AdapterState
                {
                    LuidLow = (uint)gpu.Luid,
                    LuidHigh = (int)(uint)(gpu.Luid >> 32),
                    Name = gpu.Name,
                    IsNvidia = nvidia,
                });
            }
            if (_adapters.Count == 0 && hardware.GpuName.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
                anyNvidia = true;
        }
        // NVML initialization wakes NVIDIA adapters, so only load it when such an adapter exists.
        if (anyNvidia) _nvml = NvmlTelemetry.TryCreate();
    }

    public static GpuTelemetryCollector? TryCreate(HardwareInfo? hardware)
    {
        if (!OperatingSystem.IsWindows()) return null;
        return new GpuTelemetryCollector(hardware);
    }

    bool EnsureOpen(AdapterState state)
    {
        if (state.Handle != 0) return true;
        long now = Environment.TickCount64;
        if (now < state.RetryAtMs) return false;
        var open = new D3dkmtOpenAdapterFromLuid
        {
            AdapterLuid = new Luid { LowPart = state.LuidLow, HighPart = state.LuidHigh },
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
            Type = KmtQueryAdapterAddress,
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

    public bool Query(int index, GpuHardwareInfo? gpu, out double? temperatureC, out double? powerWatts)
    {
        temperatureC = null;
        powerWatts = null;
        if (_disposed || !OperatingSystem.IsWindows()) return false;
        AdapterState? state = index >= 0 && index < _adapters.Count ? _adapters[index] : null;
        string name = state?.Name ?? gpu?.Name ?? "";
        bool isNvidia = state?.IsNvidia ?? (gpu?.VendorId == 0x10DE || name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase));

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
            }
            else
            {
                // Adapter reset/TDR or eGPU removal: reopen on the next sample.
                CloseAdapter(state);
                state.RetryAtMs = Environment.TickCount64 + 1500;
            }
        }

        if (_nvml is not null)
        {
            if (isNvidia || state is null)
            {
                _nvml.QueryPower(state?.HasPci == true, state?.Bus ?? 0, state?.Device ?? 0, state?.Function ?? 0, name, isNvidia,
                    out double? nvmlPower);
                if (nvmlPower is not null) powerWatts = nvmlPower;
            }
            if (temperatureC is null && (isNvidia || state is null))
            {
                _nvml.QueryTemperature(state?.HasPci == true, state?.Bus ?? 0, state?.Device ?? 0, state?.Function ?? 0, name, isNvidia,
                    out double? nvmlTemp);
                if (nvmlTemp is not null) temperatureC = nvmlTemp;
            }
        }
        powerWatts ??= wddmPower;
        return temperatureC is not null || powerWatts is not null;
    }

    /// <summary>Query NVML only (fallback when no DXGI adapter metadata was available).</summary>
    public bool QueryByName(string gpuName, out double? temperatureC, out double? powerWatts)
    {
        temperatureC = null;
        powerWatts = null;
        if (_disposed || _nvml is null) return false;
        bool nvidia = gpuName.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase);
        _nvml.QueryPower(false, 0, 0, 0, gpuName, nvidia, out powerWatts);
        _nvml.QueryTemperature(false, 0, 0, 0, gpuName, nvidia, out temperatureC);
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
    }
}

/// <summary>
/// Optional NVIDIA Management Library (NVML) reader for board power draw and temperature fallback.
/// The library is loaded from System32 (or the legacy NVSMI folder) by absolute path only;
/// absence of nvml.dll or a non-NVIDIA GPU simply yields no readings.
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
        var candidates = new List<string>(3);
        try
        {
            string system32 = Path.Combine(Environment.SystemDirectory, "nvml.dll");
            candidates.Add(system32);
        }
        catch { }
        candidates.Add(@"C:\Program Files\NVIDIA Corporation\NVSMI\nvml.dll");
        foreach (string candidate in candidates)
        {
            if (!File.Exists(candidate)) continue;
            if (!NativeLibrary.TryLoad(candidate, out nint library)) continue;
            if (Bind(library))
            {
                _library = library;
                break;
            }
            NativeLibrary.Free(library);
        }
        if (_library == 0 || _init is null) return false;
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
        foreach (string name in names)
        {
            if (NativeLibrary.TryGetExport(library, name, out address) && address != 0) return true;
        }
        address = 0;
        return false;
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

    public double? QueryPowerLimit(bool hasPci, uint bus, uint device, uint function, string name, bool isNvidia)
    {
        if (!_initialized || _getPowerLimit is null) return null;
        int index = FindDevice(hasPci, bus, device, function, name, isNvidia);
        if (index < 0) return null;
        uint milliwatts = 0;
        if (_getPowerLimit(_devices[index].Handle, &milliwatts) != NvmlSuccess || milliwatts == 0 || milliwatts > 2_000_000) return null;
        return milliwatts / 1000.0;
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
        try { NativeLibrary.Free(_library); } catch { }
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
