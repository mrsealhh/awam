using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Awam.Core;

public enum RunTaskIdentity
{
    Standard = 0,
    Administrator = 1,
    System = 2,
    TrustedInstaller = 3,
    OtherUser = 4,
}

public static class RunTaskIdentityInfo
{
    public static string Label(RunTaskIdentity identity) => Localizer.T(identity switch
    {
        RunTaskIdentity.Administrator => "管理员（UAC）",
        RunTaskIdentity.System => "SYSTEM",
        RunTaskIdentity.TrustedInstaller => "TrustedInstaller",
        RunTaskIdentity.OtherUser => "其他用户",
        _ => "标准权限",
    });

    public static string Description(RunTaskIdentity identity) => Localizer.T(identity switch
    {
        RunTaskIdentity.Administrator => "通过 UAC 提升权限启动；需要确认管理员授权。",
        RunTaskIdentity.System => "复制登录进程令牌，以 SYSTEM 身份在桌面启动；需要管理员权限。",
        RunTaskIdentity.TrustedInstaller => "按需启动 TrustedInstaller 服务并使用其令牌；需要管理员权限。",
        RunTaskIdentity.OtherUser => "弹出 Windows 凭据提示，以其他用户身份运行；需要提供该账户密码。",
        _ => "以当前用户的普通权限通过系统外壳启动。",
    });

    public static bool RequiresAdmin(RunTaskIdentity identity) =>
        identity is RunTaskIdentity.System or RunTaskIdentity.TrustedInstaller;
}

public static unsafe partial class ProcessActions
{
    const string TrustedInstallerSid = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

    /// <summary>Launches a command using the selected Windows identity. Returns null on success.</summary>
    public static string? RunNewTask(string? commandLine, RunTaskIdentity identity)
    {
        if (identity is RunTaskIdentity.Standard or RunTaskIdentity.Administrator)
            return RunNewTask(commandLine, identity == RunTaskIdentity.Administrator);
        if (!OperatingSystem.IsWindows()) return Localizer.T("当前平台不支持运行新任务。");
        if (string.IsNullOrWhiteSpace(commandLine)) return Localizer.T("请输入要运行的程序或命令。");
        if (!TryParseCommandLine(commandLine, out string fileName, out string arguments))
            return Localizer.T("无法解析命令行。");
        if (identity == RunTaskIdentity.OtherUser)
            return RunAsOtherUser(fileName, arguments);
        if (!Native.IsUserAnAdmin())
            return Localizer.T("以此身份运行需要管理员权限，请先以管理员身份启动 Awam。");
        string applicationPath = ResolveLaunchPath(fileName);
        nint token = 0;
        try
        {
            int error;
            if (identity == RunTaskIdentity.System)
            {
                WindowsTokenService.EnablePrivilege("SeDebugPrivilege");
                if (!TryGetSystemToken(out token, out error))
                    return DescribeIdentityError("SYSTEM", error);
            }
            else
            {
                if (!TryGetTrustedInstallerToken(out token, out error))
                    return error == 2
                        ? Localizer.T("无法找到 TrustedInstaller 进程，请确认 TrustedInstaller 服务可用。")
                        : DescribeIdentityError("TrustedInstaller", error);
            }
            return WindowsTokenService.LaunchWithToken(token, applicationPath, arguments);
        }
        finally
        {
            if (token != 0) WindowsTokenService.CloseHandle(token);
        }
    }

    static string? RunAsOtherUser(string fileName, string arguments)
    {
        nint verb = Marshal.StringToHGlobalUni("runasuser");
        nint file = Marshal.StringToHGlobalUni(fileName);
        nint args = arguments.Length == 0 ? 0 : Marshal.StringToHGlobalUni(arguments);
        try
        {
            var info = new ShellExecuteInfoW
            {
                cbSize = (uint)Marshal.SizeOf<ShellExecuteInfoW>(),
                fMask = 0x00000040,
                lpVerb = verb,
                lpFile = file,
                lpParameters = args,
                nShow = 1,
            };
            if (!ShellExecuteExW(ref info))
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 1223) return Localizer.T("已取消其他用户启动。");
                return Localizer.F("以其他用户身份启动失败：{0}", new Win32Exception(err).Message);
            }
            if (info.hProcess != 0) Native.CloseHandle(info.hProcess);
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(verb);
            Marshal.FreeHGlobal(file);
            if (args != 0) Marshal.FreeHGlobal(args);
        }
    }

    static string ResolveLaunchPath(string fileName)
    {
        string expanded = Environment.ExpandEnvironmentVariables(fileName.Trim());
        if (expanded.Contains('\\') || expanded.Contains('/') || expanded.Contains(':'))
        {
            if (Path.IsPathRooted(expanded))
            {
                if (File.Exists(expanded)) return expanded;
                if (string.IsNullOrEmpty(Path.GetExtension(expanded)) && File.Exists(expanded + ".exe")) return expanded + ".exe";
            }
            return expanded;
        }
        string? resolved = StartupCatalog.ResolveTaskProgram(expanded, "");
        return string.IsNullOrWhiteSpace(resolved) ? expanded : resolved;
    }

    static string DescribeIdentityError(string identity, int error) => error switch
    {
        5 => Localizer.F("以 {0} 身份启动被拒绝：请以管理员身份运行 Awam。", identity),
        87 or 2 => Localizer.F("以 {0} 身份启动失败：找不到可用的进程令牌或可执行文件。", identity),
        _ => Localizer.F("以 {0} 身份启动失败：{1}", identity, new Win32Exception(error).Message),
    };

    static bool TryGetSystemToken(out nint primaryToken, out int error)
    {
        primaryToken = 0;
        error = 0;
        uint activeSession = WindowsTokenService.WTSGetActiveConsoleSessionId();
        Process[] candidates = Process.GetProcessesByName("winlogon");
        int chosenPid = 0;
        for (int i = 0; i < candidates.Length; i++)
        {
            try
            {
                int pid = candidates[i].Id;
                if (chosenPid == 0) chosenPid = pid;
                if (activeSession != 0xFFFFFFFF && candidates[i].SessionId == (int)activeSession)
                {
                    chosenPid = pid;
                    break;
                }
            }
            catch { }
            finally { candidates[i].Dispose(); }
        }
        if (chosenPid == 0)
        {
            error = 2;
            return false;
        }
        return WindowsTokenService.TryGetPrimaryToken(chosenPid, out primaryToken, out error);
    }

    static bool TryGetTrustedInstallerToken(out nint primaryToken, out int error)
    {
        primaryToken = 0;
        error = 0;
        if (!EnsureTrustedInstallerRunning(out error)) return false;
        for (int attempt = 0; attempt < 25; attempt++)
        {
            Process[] processes = Process.GetProcessesByName("TrustedInstaller");
            try
            {
                for (int i = 0; i < processes.Length; i++)
                {
                    int pid = processes[i].Id;
                    nint process = WindowsTokenService.OpenProcess(0x1000, false, pid);
                    if (process == 0) continue;
                    try
                    {
                        if (!WindowsTokenService.TryGetProcessUserSid(process, out string? sid, out _) || sid != TrustedInstallerSid)
                            continue;
                        if (WindowsTokenService.TryGetPrimaryToken(pid, out primaryToken, out error))
                            return true;
                    }
                    finally { WindowsTokenService.CloseHandle(process); }
                }
            }
            finally
            {
                for (int i = 0; i < processes.Length; i++) processes[i].Dispose();
            }
            System.Threading.Thread.Sleep(120);
        }
        error = 2;
        return false;
    }

    static bool EnsureTrustedInstallerRunning(out int error)
    {
        error = 0;
        nint manager = WindowsTokenService.OpenSCManagerW(null, null, 0x0001);
        if (manager == 0)
        {
            error = Marshal.GetLastWin32Error();
            return false;
        }
        try
        {
            nint service = WindowsTokenService.OpenServiceW(manager, "TrustedInstaller", 0x0010 | 0x0004);
            if (service == 0)
            {
                error = Marshal.GetLastWin32Error();
                return false;
            }
            try
            {
                if (!WindowsTokenService.StartServiceW(service, 0, 0))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != 1056 /* ERROR_SERVICE_ALREADY_RUNNING */)
                    {
                        error = err;
                        return false;
                    }
                }
                return true;
            }
            finally { WindowsTokenService.CloseServiceHandle(service); }
        }
        finally { WindowsTokenService.CloseServiceHandle(manager); }
    }
}
