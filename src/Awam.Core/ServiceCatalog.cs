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

public enum ServiceRecoveryPreset
{
    Unknown = 0,
    None = 1,
    RestartFast = 2,
    RestartSlow = 3,
    Custom = 4,
}

public sealed record ServiceInfo(
    string Name,
    string DisplayName,
    string BinaryPath,
    ServiceState State,
    int StartType,
    int ProcessId,
    string Description = "",
    bool DelayedAutoStart = false,
    ServiceRecoveryPreset RecoveryPreset = ServiceRecoveryPreset.Unknown)
{
    public bool CanStart => OperatingSystem.IsWindows() && State == ServiceState.Stopped;
    public bool CanStop => OperatingSystem.IsWindows() && State == ServiceState.Running;
    public bool CanRestart => OperatingSystem.IsWindows() && State == ServiceState.Running;
    public bool IsRunning => State == ServiceState.Running;

    public string RecoveryLabel => Localizer.T(RecoveryPreset switch
    {
        ServiceRecoveryPreset.None => "失败时不执行操作",
        ServiceRecoveryPreset.RestartFast => "失败后重启（1 秒 / 5 秒 / 15 秒）",
        ServiceRecoveryPreset.RestartSlow => "失败后重启（1 分钟 / 5 分钟 / 15 分钟）",
        ServiceRecoveryPreset.Custom => "自定义恢复策略",
        _ => "未知",
    });

    public string StartTypeLabel => Localizer.T(StartType switch
    {
        0 => "引导",
        1 => "系统",
        2 when DelayedAutoStart => "自动（延迟启动）",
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
    const uint ServiceChangeConfig = 0x0002;
    const uint ServiceQueryStatus = 0x0004;
    const uint ServiceStart = 0x0010;
    const uint ServiceStop = 0x0020;
    const uint ServiceDeleteAccess = 0x00010000;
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
        bool delayedAutoStart = false;
        var recoveryPreset = ServiceRecoveryPreset.Unknown;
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
                    int delayed = 0;
                    uint delayedNeeded;
                    if (Native.QueryServiceConfig2W(service, 3 /* SERVICE_CONFIG_DELAYED_AUTO_START_INFO */,
                        (byte*)&delayed, (uint)sizeof(int), out delayedNeeded))
                    {
                        delayedAutoStart = delayed != 0;
                    }
                    recoveryPreset = ReadRecoveryPreset(service);
                }
            }
            finally
            {
                if (buffer != null) NativeMemory.Free(buffer);
                Native.CloseServiceHandle(service);
            }
        }
        return new ServiceInfo(name, displayName, binaryPath, MapState(state), startType, pid, description.Trim(), delayedAutoStart, recoveryPreset);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ServiceFailureActionsW
    {
        public uint ResetPeriod;
        public nint RebootMessage;
        public nint Command;
        public uint ActionsCount;
        public nint Actions;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ServiceActionRaw
    {
        public uint Type;
        public uint Delay;
    }

    internal readonly record struct RecoveryAction(uint Type, uint Delay);

    static ServiceRecoveryPreset ReadRecoveryPreset(nint service)
    {
        uint needed = 0;
        if (!Native.QueryServiceConfig2W(service, 2 /* SERVICE_CONFIG_FAILURE_ACTIONS */, null, 0, out needed) || needed == 0 || needed > 65536)
            return ServiceRecoveryPreset.Unknown;
        byte* buffer = (byte*)NativeMemory.Alloc(needed);
        try
        {
            if (!Native.QueryServiceConfig2W(service, 2, buffer, needed, out needed)) return ServiceRecoveryPreset.Unknown;
            var config = (ServiceFailureActionsW*)buffer;
            int count = (int)Math.Min(config->ActionsCount, 16u);
            Span<RecoveryAction> actions = stackalloc RecoveryAction[16];
            if (count > 0 && config->Actions != 0)
            {
                var raw = (ServiceActionRaw*)config->Actions;
                for (int i = 0; i < count; i++) actions[i] = new RecoveryAction(raw[i].Type, raw[i].Delay);
                return ClassifyRecovery(actions[..count]);
            }
            return ClassifyRecovery(ReadOnlySpan<RecoveryAction>.Empty);
        }
        finally
        {
            NativeMemory.Free(buffer);
        }
    }

    internal static ServiceRecoveryPreset ClassifyRecovery(ReadOnlySpan<RecoveryAction> actions)
    {
        if (actions.Length == 0) return ServiceRecoveryPreset.None;
        bool allNone = true;
        for (int i = 0; i < actions.Length; i++)
            if (actions[i].Type != 0) { allNone = false; break; }
        if (allNone) return ServiceRecoveryPreset.None;
        if (MatchesRestart(actions, 1000, 5000, 15000)) return ServiceRecoveryPreset.RestartFast;
        if (MatchesRestart(actions, 60000, 300000, 900000)) return ServiceRecoveryPreset.RestartSlow;
        return ServiceRecoveryPreset.Custom;
    }

    static bool MatchesRestart(ReadOnlySpan<RecoveryAction> actions, uint first, uint second, uint third) =>
        actions.Length == 3 &&
        actions[0].Type == 1 && actions[0].Delay == first &&
        actions[1].Type == 1 && actions[1].Delay == second &&
        actions[2].Type == 1 && actions[2].Delay == third;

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

    /// <summary>
    /// Changes a service's startup type (2 automatic, 3 manual, 4 disabled); automatic services can also be
    /// marked delayed. Returns null on success, otherwise a user-readable error.
    /// </summary>
    public static string? SetStartType(string name, int startType, bool delayed)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        if (startType is not (2 or 3 or 4)) return Localizer.T("不支持的启动类型。");
        nint manager = Native.OpenSCManagerW(null, null, ScManagerConnect);
        if (manager == 0) return DescribeServiceError(Marshal.GetLastWin32Error());
        try
        {
            nint service = Native.OpenServiceW(manager, name, ServiceChangeConfig | ServiceQueryConfig);
            if (service == 0) return DescribeServiceError(Marshal.GetLastWin32Error());
            try
            {
                const uint noChange = 0xFFFFFFFF;
                if (!Native.ChangeServiceConfigW(service, noChange, (uint)startType, noChange,
                    null, null, 0, null, null, null, null))
                    return DescribeServiceError(Marshal.GetLastWin32Error());
                int delayedValue = startType == 2 && delayed ? 1 : 0;
                if (!Native.ChangeServiceConfig2W(service, 3 /* SERVICE_CONFIG_DELAYED_AUTO_START_INFO */,
                    (nint)(&delayedValue)))
                    return DescribeServiceError(Marshal.GetLastWin32Error());
                return null;
            }
            finally { Native.CloseServiceHandle(service); }
        }
        finally { Native.CloseServiceHandle(manager); }
    }

    /// <summary>
    /// Writes one of the built-in recovery-action presets (SERVICE_CONFIG_FAILURE_ACTIONS).
    /// Returns null on success, otherwise a user-readable error.
    /// </summary>
    public static string? SetRecovery(string name, ServiceRecoveryPreset preset)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        uint resetPeriod;
        uint[] delays;
        switch (preset)
        {
            case ServiceRecoveryPreset.None:
                resetPeriod = 0;
                delays = [];
                break;
            case ServiceRecoveryPreset.RestartFast:
                resetPeriod = 86400;
                delays = [1000, 5000, 15000];
                break;
            case ServiceRecoveryPreset.RestartSlow:
                resetPeriod = 86400;
                delays = [60000, 300000, 900000];
                break;
            default:
                return Localizer.T("不支持的恢复策略。");
        }

        nint manager = Native.OpenSCManagerW(null, null, ScManagerConnect);
        if (manager == 0) return DescribeServiceError(Marshal.GetLastWin32Error());
        try
        {
            nint service = Native.OpenServiceW(manager, name, ServiceChangeConfig | ServiceQueryConfig);
            if (service == 0) return DescribeServiceError(Marshal.GetLastWin32Error());
            try
            {
                ServiceActionRaw* actions = null;
                try
                {
                    if (delays.Length > 0)
                    {
                        actions = (ServiceActionRaw*)NativeMemory.Alloc((nuint)delays.Length, (nuint)sizeof(ServiceActionRaw));
                        for (int i = 0; i < delays.Length; i++)
                            actions[i] = new ServiceActionRaw { Type = 1 /* SC_ACTION_RESTART */, Delay = delays[i] };
                    }
                    var info = new ServiceFailureActionsW
                    {
                        ResetPeriod = resetPeriod,
                        RebootMessage = 0,
                        Command = 0,
                        ActionsCount = (uint)delays.Length,
                        Actions = (nint)actions,
                    };
                    if (Native.ChangeServiceConfig2W(service, 2 /* SERVICE_CONFIG_FAILURE_ACTIONS */, (nint)(&info))) return null;
                    return DescribeServiceError(Marshal.GetLastWin32Error());
                }
                finally
                {
                    if (actions != null) NativeMemory.Free(actions);
                }
            }
            finally { Native.CloseServiceHandle(service); }
        }
        finally { Native.CloseServiceHandle(manager); }
    }

    /// <summary>Deletes (or marks for deletion) a Win32 service. Returns null on success.</summary>
    public static string? Delete(string name)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        nint manager = Native.OpenSCManagerW(null, null, ScManagerConnect);
        if (manager == 0) return DescribeServiceError(Marshal.GetLastWin32Error());
        try
        {
            nint service = Native.OpenServiceW(manager, name, ServiceDeleteAccess | ServiceQueryStatus);
            if (service == 0) return DescribeServiceError(Marshal.GetLastWin32Error());
            try
            {
                if (!Native.DeleteService(service))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err == 1072 /* ERROR_SERVICE_MARKED_FOR_DELETE */)
                        return Localizer.T("服务已标记为删除，等待停止并从系统中移除。");
                    return DescribeServiceError(err);
                }
                return null;
            }
            finally { Native.CloseServiceHandle(service); }
        }
        finally { Native.CloseServiceHandle(manager); }
    }

    static string DescribeServiceError(int err) => err switch
    {
        2 => Localizer.T("找不到指定的服务。"),
        5 => Localizer.T("没有权限执行此服务操作，请以管理员身份运行 Awam。"),
        1060 => Localizer.T("指定的服务不存在。"),
        1072 => Localizer.T("服务已标记为删除，等待停止并从系统中移除。"),
        1073 => Localizer.T("指定的服务已存在。"),
        _ => new Win32Exception(err).Message,
    };
}
