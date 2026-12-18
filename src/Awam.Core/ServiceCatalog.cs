using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Awam.Core;

public enum ServiceState
{
    Unknown,
    Stopped,
    StartPending,
    StopPending,
    Running,
    ContinuePending,
    PausePending,
    Paused,
}

public sealed record ServiceInfo(
    string Name,
    string DisplayName,
    string BinaryPath,
    ServiceState State,
    int StartType,
    int ProcessId,
    string Description = "")
{
    public bool CanStart => OperatingSystem.IsWindows() && State == ServiceState.Stopped;
    public bool CanStop => OperatingSystem.IsWindows() && State == ServiceState.Running;
    public bool CanRestart => OperatingSystem.IsWindows() && State == ServiceState.Running;
    public bool IsRunning => State == ServiceState.Running;

    public string StartTypeLabel => Localizer.T(StartType switch
    {
        0 => "引导",
        1 => "系统",
        2 => "自动",
        3 => "手动",
        4 => "已禁用",
        _ => "未知",
    });

    public string StateLabel => Localizer.T(State switch
    {
        ServiceState.Running => "正在运行",
        ServiceState.Stopped => "已停止",
        ServiceState.StartPending => "正在启动",
        ServiceState.StopPending => "正在停止",
        ServiceState.Paused => "已暂停",
        ServiceState.PausePending => "正在暂停",
        ServiceState.ContinuePending => "正在继续",
        _ => "未知",
    });
}

/// <summary>Reads and controls Win32 services through the Service Control Manager (no sc.exe process spawning).</summary>
public static unsafe class ServiceCatalog
{
    const uint ScManagerConnect = 0x0001;
    const uint ScManagerEnumerateService = 0x0004;
    const uint ServiceQueryConfig = 0x0001;
    const uint ServiceQueryStatus = 0x0004;
    const uint ServiceStart = 0x0010;
    const uint ServiceStop = 0x0020;
    const uint ServiceWin32 = 0x00000030;
    const uint ServiceStateAll = 0x00000003;
    const int ScEnumProcessInfo = 0;
    const int ErrorMoreData = 122;
    const uint ServiceControlStop = 1;

    public static ServiceInfo[] Load(out string? error)
    {
        if (!OperatingSystem.IsWindows())
        {
            if (OperatingSystem.IsMacOS()) return MacCatalogs.Services(out error);
            error = MacCatalogs.Unsupported;
            return [];
        }
        error = null;
        var result = new List<ServiceInfo>(256);
        nint manager = Native.OpenSCManagerW(null, null, ScManagerConnect | ScManagerEnumerateService);
        if (manager == 0)
        {
            error = new Win32Exception(Marshal.GetLastWin32Error()).Message;
            return [];
        }
        try
        {
            uint resume = 0;
            uint bufferSize = 256 * 1024;
            byte* buffer = (byte*)NativeMemory.Alloc(bufferSize);
            try
            {
                while (true)
                {
                    uint bytesNeeded;
                    uint returned;
                    bool ok = Native.EnumServicesStatusExW(manager, ScEnumProcessInfo, ServiceWin32, ServiceStateAll,
                        buffer, bufferSize, out bytesNeeded, out returned, ref resume, null);
                    if (!ok)
                    {
                        int err = Marshal.GetLastWin32Error();
                        if (err == ErrorMoreData && bytesNeeded > bufferSize)
                        {
                            if (buffer != null) NativeMemory.Free(buffer);
                            bufferSize = bytesNeeded + 16 * 1024;
                            buffer = (byte*)NativeMemory.Alloc(bufferSize);
                            continue;
                        }
                        if (err == 259) break; // ERROR_NO_MORE_ITEMS
                        error = new Win32Exception(err).Message;
                        break;
                    }

                    int entrySize = Marshal.SizeOf<Native.EnumServiceStatusProcess>();
                    for (int i = 0; i < returned; i++)
                    {
                        nint entryPtr = (nint)(buffer + i * entrySize);
                        var entry = Marshal.PtrToStructure<Native.EnumServiceStatusProcess>(entryPtr);
                        string? name = Marshal.PtrToStringUni(entry.ServiceName);
                        string? display = Marshal.PtrToStringUni(entry.DisplayName);
                        if (string.IsNullOrEmpty(name)) continue;
                        var info = ReadOne(manager, name!, display ?? name!, entry.CurrentState, (int)entry.ProcessId);
                        if (info is not null) result.Add(info);
                    }
                    if (resume == 0) break;
                }
            }
            finally
            {
                if (buffer != null) NativeMemory.Free(buffer);
            }
        }
        finally
        {
            Native.CloseServiceHandle(manager);
        }

        result.Sort(static (a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase));
        return result.ToArray();
    }

    static ServiceInfo? ReadOne(nint manager, string name, string displayName, uint state, int pid)
    {
        int startType = -1;
        string binaryPath = "";
        string description = "";
        nint service = Native.OpenServiceW(manager, name, ServiceQueryConfig);
        if (service != 0)
        {
            byte* buffer = null;
            try
            {
                uint size = 8192;
                buffer = (byte*)NativeMemory.Alloc(size);
                uint needed;
                bool ok = Native.QueryServiceConfigW(service, buffer, size, out needed);
                if (!ok && needed > size)
                {
                    NativeMemory.Free(buffer);
                    size = needed;
                    buffer = (byte*)NativeMemory.Alloc(size);
                    ok = Native.QueryServiceConfigW(service, buffer, size, out needed);
                }
                if (ok)
                {
                    var config = Marshal.PtrToStructure<Native.QueryServiceConfig>((nint)buffer);
                    startType = (int)config.StartType;
                    binaryPath = Marshal.PtrToStringUni(config.BinaryPathName) ?? "";
                    uint descNeeded;
                    bool descOk = Native.QueryServiceConfig2W(service, 1 /* SERVICE_CONFIG_DESCRIPTION */, buffer, size, out descNeeded);
                    if (!descOk && descNeeded > size)
                    {
                        NativeMemory.Free(buffer);
                        size = descNeeded;
                        buffer = (byte*)NativeMemory.Alloc(size);
                        descOk = Native.QueryServiceConfig2W(service, 1, buffer, size, out descNeeded);
                    }
                    if (descOk && buffer != null)
                    {
                        nint descPtr = *(nint*)buffer;
                        description = descPtr != 0 ? Marshal.PtrToStringUni(descPtr) ?? "" : "";
                    }
                }
            }
            finally
            {
                if (buffer != null) NativeMemory.Free(buffer);
                Native.CloseServiceHandle(service);
            }
        }
        return new ServiceInfo(name, displayName, binaryPath, MapState(state), startType, pid, description.Trim());
    }

    static ServiceState MapState(uint state) => state switch
    {
        1 => ServiceState.Stopped,
        2 => ServiceState.StartPending,
        3 => ServiceState.StopPending,
        4 => ServiceState.Running,
        5 => ServiceState.ContinuePending,
        6 => ServiceState.PausePending,
        7 => ServiceState.Paused,
        _ => ServiceState.Unknown,
    };

    /// <summary>Starts a service. Returns null on success, otherwise a user-readable error.</summary>
    public static string? Start(string name)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        nint manager = Native.OpenSCManagerW(null, null, ScManagerConnect);
        if (manager == 0) return new Win32Exception(Marshal.GetLastWin32Error()).Message;
        try
        {
            nint service = Native.OpenServiceW(manager, name, ServiceStart | ServiceQueryStatus);
            if (service == 0) return new Win32Exception(Marshal.GetLastWin32Error()).Message;
            try
            {
                if (Native.StartServiceW(service, 0, 0)) return null;
                int err = Marshal.GetLastWin32Error();
                return err == 1056 ? Localizer.T("服务已在运行。") : new Win32Exception(err).Message;
            }
            finally { Native.CloseServiceHandle(service); }
        }
        finally { Native.CloseServiceHandle(manager); }
    }

    /// <summary>Stops a service. Returns null on success, otherwise a user-readable error.</summary>
    public static string? Stop(string name)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        nint manager = Native.OpenSCManagerW(null, null, ScManagerConnect);
        if (manager == 0) return new Win32Exception(Marshal.GetLastWin32Error()).Message;
        try
        {
            nint service = Native.OpenServiceW(manager, name, ServiceStop | ServiceQueryStatus);
            if (service == 0) return new Win32Exception(Marshal.GetLastWin32Error()).Message;
            try
            {
                if (Native.ControlService(service, ServiceControlStop, out _)) return null;
                int err = Marshal.GetLastWin32Error();
                return err == 1062 ? Localizer.T("服务未启动。") : new Win32Exception(err).Message;
            }
            finally { Native.CloseServiceHandle(service); }
        }
        finally { Native.CloseServiceHandle(manager); }
    }

    /// <summary>Stops and starts a running service, waiting briefly for the stop transition.</summary>
    public static string? Restart(string name)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        string? stopError = Stop(name);
        if (stopError is not null) return stopError;
        for (int i = 0; i < 50; i++)
        {
            if (QueryState(name) is ServiceState.Stopped or ServiceState.Unknown) break;
            System.Threading.Thread.Sleep(100);
        }
        return Start(name);
    }

    static ServiceState QueryState(string name)
    {
        nint manager = Native.OpenSCManagerW(null, null, ScManagerConnect);
        if (manager == 0) return ServiceState.Unknown;
        try
        {
            nint service = Native.OpenServiceW(manager, name, ServiceQueryStatus);
            if (service == 0) return ServiceState.Unknown;
            try
            {
                return Native.QueryServiceStatus(service, out var status) ? MapState(status.CurrentState) : ServiceState.Unknown;
            }
            finally { Native.CloseServiceHandle(service); }
        }
        finally { Native.CloseServiceHandle(manager); }
    }
}
