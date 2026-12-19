using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Awam.Core;

/// <summary>Token, SID and privilege helpers shared by Scheduled Tasks classification and privileged Run-new-task identities.</summary>
public static unsafe class WindowsTokenService
{
    const uint TokenQuery = 0x0008;
    const uint TokenAssignPrimary = 0x0001;
    const uint TokenDuplicate = 0x0002;
    const uint TokenAdjustSessionId = 0x0100;
    const uint TokenAdjustPrivileges = 0x0020;
    const uint TokenAllAccess = 0xF01FF;
    const uint MaximumAllowed = 0x02000000;
    const int TokenUser = 1;
    const int TokenSessionId = 12;
    const uint ProcessQueryLimitedInformation = 0x1000;
    const uint SecurityImpersonation = 2;
    const int TokenPrimaryType = 1;
    const uint LogonWithProfile = 1;
    const uint CreateUnicodeEnvironment = 0x00000400;
    const uint CreateNewConsole = 0x00000010;

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool OpenProcessToken(nint process, uint access, out nint token);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetTokenInformation(nint token, int infoClass, void* info, uint length, out uint returnLength);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool LookupAccountNameW(string? systemName, string accountName, void* sid, ref uint sidSize,
        char* domain, ref uint domainSize, out int sidUse);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool ConvertSidToStringSidW(nint sid, out nint text);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool ConvertStringSidToSidW(string sid, out nint outSid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool EqualSid(nint sid1, nint sid2);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool DuplicateTokenEx(nint existingToken, uint access, nint attributes,
        uint impersonationLevel, int tokenType, out nint newToken);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetTokenInformation(nint token, int infoClass, void* info, uint length);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool LookupPrivilegeValueW(string? systemName, string privilegeName, out Luid luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool AdjustTokenPrivileges(nint token, [MarshalAs(UnmanagedType.Bool)] bool disableAll,
        ref TokenPrivileges newState, uint bufferLength, void* previousState, void* returnLength);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CreateProcessWithTokenW(nint token, uint logonFlags, string? applicationName,
        char* commandLine, uint creationFlags, nint environment, string? currentDirectory,
        ref StartupInfoW startupInfo, out ProcessInformation processInfo);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint OpenSCManagerW(string? machine, string? database, uint access);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint OpenServiceW(nint manager, string name, uint access);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool StartServiceW(nint service, uint args, nint argVectors);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CloseServiceHandle(nint handle);

    [DllImport("kernel32.dll")]
    static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CloseHandle(nint handle);

    [DllImport("kernel32.dll")]
    internal static extern uint WTSGetActiveConsoleSessionId();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern uint SearchPathW(string? path, string fileName, string? extension, uint bufferLength, char* buffer, nint filePart);

    [DllImport("kernel32.dll")]
    internal static extern nint LocalFree(nint memory);

    [StructLayout(LayoutKind.Sequential)]
    struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct TokenPrivileges
    {
        public uint PrivilegeCount;
        public Luid Luid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct StartupInfoW
    {
        public uint cb;
        public nint lpReserved;
        public nint lpDesktop;
        public nint lpTitle;
        public uint dwX;
        public uint dwY;
        public uint dwXSize;
        public uint dwYSize;
        public uint dwXCountChars;
        public uint dwYCountChars;
        public uint dwFillAttribute;
        public uint dwFlags;
        public ushort wShowWindow;
        public ushort cbReserved2;
        public nint lpReserved2;
        public nint hStdInput;
        public nint hStdOutput;
        public nint hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ProcessInformation
    {
        public nint hProcess;
        public nint hThread;
        public uint dwProcessId;
        public uint dwThreadId;
    }

    /// <summary>Returns the current process user's SID string (S-1-...), or null when unavailable.</summary>
    public static string? GetCurrentUserSid()
    {
        if (!OperatingSystem.IsWindows()) return null;
        return GetTokenSid(GetCurrentProcess(), out _);
    }

    /// <summary>Resolves a Task Scheduler account (SID, user name, group name, SYSTEM, etc.) to an uppercase SID string.</summary>
    public static string? ResolveAccountSid(string? account)
    {
        if (string.IsNullOrWhiteSpace(account)) return null;
        string trimmed = account.Trim();
        if (trimmed.Length > 4 && trimmed.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase))
            return trimmed.ToUpperInvariant();
        string upper = trimmed.ToUpperInvariant();
        switch (upper)
        {
            case "SYSTEM":
            case "LOCALSYSTEM":
            case "NT AUTHORITY\\SYSTEM":
            case "NT AUTHORITY\\LOCALSYSTEM":
                return "S-1-5-18";
            case "LOCAL SERVICE":
            case "NT AUTHORITY\\LOCAL SERVICE":
                return "S-1-5-19";
            case "NETWORK SERVICE":
            case "NT AUTHORITY\\NETWORK SERVICE":
                return "S-1-5-20";
            case "ADMINISTRATORS":
            case "BUILTIN\\ADMINISTRATORS":
                return "S-1-5-32-544";
            case "USERS":
            case "BUILTIN\\USERS":
                return "S-1-5-32-545";
            case "INTERACTIVE":
            case "NT AUTHORITY\\INTERACTIVE":
                return "S-1-5-4";
            case "AUTHENTICATED USERS":
            case "NT AUTHORITY\\AUTHENTICATED USERS":
                return "S-1-5-11";
            case "EVERYONE":
                return "S-1-1-0";
        }
        if (!OperatingSystem.IsWindows()) return null;
        uint sidSize = 0, domainSize = 0;
        LookupAccountNameW(null, trimmed, null, ref sidSize, null, ref domainSize, out _);
        if (sidSize == 0 || sidSize > 1024 || domainSize > 1024) return null;
        byte* sid = stackalloc byte[(int)sidSize];
        char* domain = stackalloc char[(int)Math.Max(1u, domainSize)];
        if (!LookupAccountNameW(null, trimmed, sid, ref sidSize, domain, ref domainSize, out _)) return null;
        return SidToString((nint)sid);
    }

    internal static string? SidToString(nint sid)
    {
        if (sid == 0) return null;
        if (!ConvertSidToStringSidW(sid, out nint text) || text == 0) return null;
        try { return Marshal.PtrToStringUni(text)?.ToUpperInvariant(); }
        finally { LocalFree(text); }
    }

    internal static string? GetTokenSid(nint token, out int error)
    {
        error = 0;
        uint needed = 0;
        GetTokenInformation(token, TokenUser, null, 0, out needed);
        if (needed == 0 || needed > 4096)
        {
            error = Marshal.GetLastWin32Error();
            return null;
        }
        byte* buffer = stackalloc byte[(int)needed];
        if (!GetTokenInformation(token, TokenUser, buffer, needed, out needed))
        {
            error = Marshal.GetLastWin32Error();
            return null;
        }
        nint sid = *(nint*)buffer;
        return SidToString(sid);
    }

    internal static bool TryGetProcessUserSid(nint processHandle, out string? sid, out int error)
    {
        sid = null;
        error = 0;
        if (!OpenProcessToken(processHandle, TokenQuery, out nint token))
        {
            error = Marshal.GetLastWin32Error();
            return false;
        }
        try
        {
            sid = GetTokenSid(token, out error);
            return sid is not null;
        }
        finally { CloseHandle(token); }
    }

    internal static bool TryGetTokenSid(nint token, out string? sid)
    {
        sid = GetTokenSid(token, out _);
        return sid is not null;
    }

    internal static void EnablePrivilege(string name)
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out nint token)) return;
        try
        {
            if (LookupPrivilegeValueW(null, name, out Luid luid))
            {
                var tp = new TokenPrivileges
                {
                    PrivilegeCount = 1,
                    Luid = luid,
                    Attributes = 2, // SE_PRIVILEGE_ENABLED
                };
                AdjustTokenPrivileges(token, false, ref tp, 0, null, null);
            }
        }
        finally { CloseHandle(token); }
    }

    internal static bool TryGetPrimaryToken(int processId, out nint primaryToken, out int error)
    {
        primaryToken = 0;
        error = 0;
        nint process = OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (process == 0)
        {
            error = Marshal.GetLastWin32Error();
            return false;
        }
        try
        {
            if (!OpenProcessToken(process, TokenAllAccess, out nint source))
            {
                error = Marshal.GetLastWin32Error();
                return false;
            }
            try
            {
                if (!DuplicateTokenEx(source, MaximumAllowed, 0, SecurityImpersonation, TokenPrimaryType, out primaryToken))
                {
                    error = Marshal.GetLastWin32Error();
                    return false;
                }
                uint session = WTSGetActiveConsoleSessionId();
                if (session != 0xFFFFFFFF)
                    SetTokenInformation(primaryToken, TokenSessionId, &session, sizeof(uint));
                return true;
            }
            finally { CloseHandle(source); }
        }
        finally { CloseHandle(process); }
    }

    internal static string? LaunchWithToken(nint token, string applicationPath, string arguments)
    {
        string commandLine = "\"" + applicationPath + "\"" + (string.IsNullOrWhiteSpace(arguments) ? "" : " " + arguments.Trim());
        char[] buffer = new char[commandLine.Length + 1];
        commandLine.CopyTo(0, buffer, 0, commandLine.Length);
        buffer[commandLine.Length] = '\0';
        nint desktop = Marshal.StringToHGlobalUni("winsta0\\default");
        try
        {
            var si = new StartupInfoW
            {
                cb = (uint)Marshal.SizeOf<StartupInfoW>(),
                lpDesktop = desktop,
            };
            fixed (char* cmd = buffer)
            {
                if (!CreateProcessWithTokenW(token, LogonWithProfile, applicationPath, cmd,
                        CreateNewConsole | CreateUnicodeEnvironment, 0, null, ref si, out var pi))
                {
                    int err = Marshal.GetLastWin32Error();
                    return err switch
                    {
                        740 => Localizer.T("需要提升权限才能启动该任务。"),
                        5 => Localizer.T("访问被拒绝：需要一个已提升权限的管理员进程。"),
                        1314 => Localizer.T("缺少所需权限（SeImpersonatePrivilege），请以管理员身份运行 Awam。"),
                        _ => Localizer.F("以指定身份启动失败：{0}", new System.ComponentModel.Win32Exception(err).Message),
                    };
                }
                if (pi.hThread != 0) CloseHandle(pi.hThread);
                if (pi.hProcess != 0) CloseHandle(pi.hProcess);
                return null;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(desktop);
        }
    }
}
