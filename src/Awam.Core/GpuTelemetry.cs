using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Awam.Core;

/// <summary>
/// Optional NVIDIA Management Library (NVML) reader for board temperature and power draw.
/// Loaded lazily and only on Windows; absence of nvml.dll or a non-NVIDIA GPU simply yields no readings.
/// </summary>
internal sealed unsafe class NvmlTelemetry : IDisposable
{
    readonly record struct Device(nint Handle, string Name);

    nint _library;
    delegate* unmanaged[Cdecl]<int> _init;
    delegate* unmanaged[Cdecl]<int> _shutdown;
    delegate* unmanaged[Cdecl]<uint*, int> _getCount;
    delegate* unmanaged[Cdecl]<uint, nint*, int> _getHandle;
    delegate* unmanaged[Cdecl]<nint, byte*, uint, int> _getName;
    delegate* unmanaged[Cdecl]<nint, int, uint*, int> _getTemperature;
    delegate* unmanaged[Cdecl]<nint, uint*, int> _getPowerUsage;
    readonly List<Device> _devices = new(4);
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
        string[] candidates =
        [
            "nvml.dll",
            @"C:\Windows\System32\nvml.dll",
            @"C:\Program Files\NVIDIA Corporation\NVSMI\nvml.dll",
        ];
        foreach (string candidate in candidates)
        {
            if (!NativeLibrary.TryLoad(candidate, out nint library)) continue;
            if (Bind(library))
            {
                _library = library;
                break;
            }
            NativeLibrary.Free(library);
        }
        if (_library == 0 || _init is null) return false;
        if (_init() != 0) return false;
        _initialized = true;
        if (_getCount is not null && _getHandle is not null && _getName is not null)
        {
            uint count = 0;
            if (_getCount(&count) == 0)
            {
                count = Math.Min(count, 8);
                byte* name = stackalloc byte[96];
                for (uint i = 0; i < count; i++)
                {
                    nint handle = 0;
                    if (_getHandle(i, &handle) != 0 || handle == 0) continue;
                    *name = 0;
                    _ = _getName(handle, name, 96);
                    _devices.Add(new Device(handle, Marshal.PtrToStringAnsi((nint)name) ?? ""));
                }
            }
        }
        return _devices.Count > 0;
    }

    bool Bind(nint library)
    {
        if (!TryExport(library, out nint init, "nvmlInit_v2", "nvmlInit")) return false;
        if (!TryExport(library, out nint shutdown, "nvmlShutdown")) return false;
        if (!TryExport(library, out nint count, "nvmlDeviceGetCount_v2", "nvmlDeviceGetCount")) return false;
        if (!TryExport(library, out nint handle, "nvmlDeviceGetHandleByIndex_v2", "nvmlDeviceGetHandleByIndex")) return false;
        if (!TryExport(library, out nint temp, "nvmlDeviceGetTemperature")) return false;
        if (!TryExport(library, out nint power, "nvmlDeviceGetPowerUsage")) return false;
        _init = (delegate* unmanaged[Cdecl]<int>)init;
        _shutdown = (delegate* unmanaged[Cdecl]<int>)shutdown;
        _getCount = (delegate* unmanaged[Cdecl]<uint*, int>)count;
        _getHandle = (delegate* unmanaged[Cdecl]<uint, nint*, int>)handle;
        _getTemperature = (delegate* unmanaged[Cdecl]<nint, int, uint*, int>)temp;
        _getPowerUsage = (delegate* unmanaged[Cdecl]<nint, uint*, int>)power;
        if (TryExport(library, out nint name, "nvmlDeviceGetName", "nvmlDeviceGetName_v2"))
            _getName = (delegate* unmanaged[Cdecl]<nint, byte*, uint, int>)name;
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

    public bool Query(string gpuName, out double? temperatureC, out double? powerWatts)
    {
        temperatureC = null;
        powerWatts = null;
        if (!_initialized || _devices.Count == 0) return false;
        int index = -1;
        for (int i = 0; i < _devices.Count; i++)
        {
            if (NameMatches(gpuName, _devices[i].Name)) { index = i; break; }
        }
        if (index < 0 && gpuName.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) index = 0;
        if (index < 0) return false;
        nint handle = _devices[index].Handle;
        if (_getTemperature is not null)
        {
            uint raw = 0;
            if (_getTemperature(handle, 0, &raw) == 0 && raw is > 0 and < 200) temperatureC = raw;
        }
        if (_getPowerUsage is not null)
        {
            uint milliwatts = 0;
            if (_getPowerUsage(handle, &milliwatts) == 0 && milliwatts > 0 && milliwatts < 2_000_000) powerWatts = milliwatts / 1000.0;
        }
        return temperatureC is not null || powerWatts is not null;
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
        _getTemperature = null;
        _getPowerUsage = null;
    }
}
