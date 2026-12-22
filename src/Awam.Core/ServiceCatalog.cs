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

/// <summary>Full SERVICE_CONFIG_FAILURE_ACTIONS plus the non-crash failure flag.</summary>
public sealed record ServiceRecoveryConfig(
    uint ResetPeriodSeconds,
    ServiceCatalog.RecoveryAction[] Actions,
    string FailureCommand,
    string RebootMessage,
    bool NonCrashFailures)
{
    public static ServiceRecoveryConfig Empty => new(0, [], "", "", false);

    public static ServiceRecoveryConfig FromPreset(ServiceRecoveryPreset preset) => preset switch
    {
        ServiceRecoveryPreset.RestartFast => new(86400, [new(1, 1000), new(1, 5000), new(1, 15000)], "", "", false),
        ServiceRecoveryPreset.RestartSlow => new(86400, [new(1, 60000), new(1, 300000), new(1, 900000)], "", "", false),
        ServiceRecoveryPreset.None => new(0, [], "", "", false),
        _ => Empty,
    };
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
    /// <summary>One failure action: type 0 = none, 1 = restart service, 2 = run command, 3 = reboot.</summary>
    public readonly record struct RecoveryAction(uint Type, uint Delay);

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
                            byte* grown = (byte*)NativeMemory.Alloc(bytesNeeded + 16 * 1024);
                            if (buffer != null) NativeMemory.Free(buffer);
                            buffer = grown;
                            bufferSize = bytesNeeded + 16 * 1024;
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
                    byte* grown = (byte*)NativeMemory.Alloc(needed);
                    NativeMemory.Free(buffer);
                    buffer = grown;
                    size = needed;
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
                        byte* grown = (byte*)NativeMemory.Alloc(descNeeded);
                        NativeMemory.Free(buffer);
                        buffer = grown;
                        size = descNeeded;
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

    static ServiceRecoveryPreset ReadRecoveryPreset(nint service)
    {
        if (!TryReadFailureActions(service, out var config, out bool flagRead, out bool nonCrash, out _))
            return ServiceRecoveryPreset.Unknown;
        if (config.FailureCommand.Length > 0 || config.RebootMessage.Length > 0 || (flagRead && nonCrash))
            return ServiceRecoveryPreset.Custom;
        return ClassifyRecovery(config.Actions);
    }

    static bool TryReadFailureActions(nint service, out ServiceRecoveryConfig config, out bool flagRead,
        out bool nonCrashFailures, out int error)
    {
        config = ServiceRecoveryConfig.Empty;
        flagRead = false;
        nonCrashFailures = false;
        error = 0;
        uint needed = 0;
        bool first = Native.QueryServiceConfig2W(service, 2 /* SERVICE_CONFIG_FAILURE_ACTIONS */, null, 0, out needed);
        if (!first && needed == 0)
        {
            error = Marshal.GetLastWin32Error();
            if (error == 124 /* ERROR_INVALID_LEVEL */ || error == 0) return true; // no config available
            if (needed == 0 && error != 122 /* ERROR_INSUFFICIENT_BUFFER */) return false;
        }
        uint size = Math.Max(needed, (uint)Marshal.SizeOf<ServiceFailureActionsW>()) + 16384;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            byte* buffer = (byte*)NativeMemory.Alloc(size);
            try
            {
                if (Native.QueryServiceConfig2W(service, 2, buffer, size, out needed))
                {
                    var raw = (ServiceFailureActionsW*)buffer;
                    int count = (int)Math.Min(raw->ActionsCount, 16u);
                    var actions = new RecoveryAction[count];
                    if (count > 0 && raw->Actions != 0)
                    {
                        var entries = (ServiceActionRaw*)raw->Actions;
                        for (int i = 0; i < count; i++)
                            actions[i] = new RecoveryAction(entries[i].Type, entries[i].Delay);
                    }
                    string command = raw->Command != 0 ? Marshal.PtrToStringUni(raw->Command) ?? "" : "";
                    string message = raw->RebootMessage != 0 ? Marshal.PtrToStringUni(raw->RebootMessage) ?? "" : "";
                    int flag = 0;
                    flagRead = Native.QueryServiceConfig2W(service, 4 /* SERVICE_CONFIG_FAILURE_ACTIONS_FLAG */,
                        (byte*)&flag, (uint)sizeof(int), out _);
                    nonCrashFailures = flagRead && flag != 0;
                    config = new ServiceRecoveryConfig(raw->ResetPeriod, actions, command, message, nonCrashFailures);
                    return true;
                }
                error = Marshal.GetLastWin32Error();
                if (needed > size)
                {
                    size = needed + 1024;
                    continue;
                }
                if (error == 124) return true; // invalid level: treat as empty
                return false;
            }
            finally
            {
                NativeMemory.Free(buffer);
            }
        }
        return false;
    }

    /// <summary>Reads the complete recovery policy of a service. The config is empty and error non-null on failure.</summary>
    public static ServiceRecoveryConfig ReadRecoveryConfig(string name, out string? error)
    {
        error = null;
        if (!OperatingSystem.IsWindows())
        {
            error = MacCatalogs.Unsupported;
            return ServiceRecoveryConfig.Empty;
        }
        nint manager = Native.OpenSCManagerW(null, null, ScManagerConnect);
        if (manager == 0)
        {
            error = DescribeServiceError(Marshal.GetLastWin32Error());
            return ServiceRecoveryConfig.Empty;
        }
        try
        {
            nint service = Native.OpenServiceW(manager, name, ServiceQueryConfig);
            if (service == 0)
            {
                error = DescribeServiceError(Marshal.GetLastWin32Error());
                return ServiceRecoveryConfig.Empty;
            }
            try
            {
                if (!TryReadFailureActions(service, out var config, out _, out _, out int err))
                {
                    error = DescribeServiceError(err);
                    return ServiceRecoveryConfig.Empty;
                }
                return config;
            }
            finally { Native.CloseServiceHandle(service); }
        }
        finally { Native.CloseServiceHandle(manager); }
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
        if (preset == ServiceRecoveryPreset.Custom || preset == ServiceRecoveryPreset.Unknown)
            return Localizer.T("不支持的恢复策略。");
        return SetRecoveryConfig(name, ServiceRecoveryConfig.FromPreset(preset));
    }

    /// <summary>Writes full failure actions, optional failure command/reboot message and non-crash failure flag.</summary>
    public static string? SetRecoveryConfig(string name, ServiceRecoveryConfig config)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        if (config.Actions.Length > 16) return Localizer.T("恢复操作最多支持 16 项。");
        for (int i = 0; i < config.Actions.Length; i++)
            if (config.Actions[i].Type > 3) return Localizer.T("不支持的恢复操作类型。");
        if (config.FailureCommand.Length > 1024 || config.RebootMessage.Length > 1024)
            return Localizer.T("失败命令或重启消息过长。");

        nint manager = Native.OpenSCManagerW(null, null, ScManagerConnect);
        if (manager == 0) return DescribeServiceError(Marshal.GetLastWin32Error());
        try
        {
            nint service = Native.OpenServiceW(manager, name, ServiceChangeConfig | ServiceQueryConfig);
            if (service == 0) return DescribeServiceError(Marshal.GetLastWin32Error());
            try
            {
                ServiceActionRaw* actions = null;
                nint command = 0, rebootMessage = 0;
                try
                {
                    int count = config.Actions.Length;
                    if (count > 0)
                    {
                        actions = (ServiceActionRaw*)NativeMemory.Alloc((nuint)count, (nuint)sizeof(ServiceActionRaw));
                        for (int i = 0; i < count; i++)
                            actions[i] = new ServiceActionRaw { Type = config.Actions[i].Type, Delay = config.Actions[i].Delay };
                    }
                    if (!string.IsNullOrEmpty(config.FailureCommand))
                        command = Marshal.StringToHGlobalUni(config.FailureCommand);
                    if (!string.IsNullOrEmpty(config.RebootMessage))
                        rebootMessage = Marshal.StringToHGlobalUni(config.RebootMessage);
                    var info = new ServiceFailureActionsW
                    {
                        ResetPeriod = config.ResetPeriodSeconds,
                        RebootMessage = rebootMessage,
                        Command = command,
                        ActionsCount = (uint)count,
                        Actions = (nint)actions,
                    };
                    if (!Native.ChangeServiceConfig2W(service, 2 /* SERVICE_CONFIG_FAILURE_ACTIONS */, (nint)(&info)))
                        return DescribeServiceError(Marshal.GetLastWin32Error());
                    int flag = config.NonCrashFailures ? 1 : 0;
                    if (!Native.ChangeServiceConfig2W(service, 4 /* SERVICE_CONFIG_FAILURE_ACTIONS_FLAG */, (nint)(&flag)))
                        return DescribeServiceError(Marshal.GetLastWin32Error());
                    return null;
                }
                finally
                {
                    if (actions != null) NativeMemory.Free(actions);
                    if (command != 0) Marshal.FreeHGlobal(command);
                    if (rebootMessage != 0) Marshal.FreeHGlobal(rebootMessage);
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
