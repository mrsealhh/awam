using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Awam.Core;

public enum ProcessWindowAction
{
    BringToFront,
    Restore,
    Minimize,
    Maximize,
    Close,
}

public static unsafe partial class ProcessActions
{
    const uint ProcessSuspendResume = 0x0800;
    const int SwShow = 5;
    const int SwMaximize = 3;
    const int SwMinimize = 6;
    const int SwRestore = 9;
    const uint GwOwner = 4;
    const uint GaRoot = 2;
    const int GwlExStyle = -20;
    const long WsExToolWindow = 0x00000080;
    const uint WmClose = 0x0010;
    const int MaxWindowTitleChars = 512;

    [StructLayout(LayoutKind.Sequential)]
    struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("ntdll.dll", ExactSpelling = true)]
    static extern int NtSuspendProcess(nint processHandle);

    [DllImport("ntdll.dll", ExactSpelling = true)]
    static extern int NtResumeProcess(nint processHandle);

    [DllImport("user32.dll", ExactSpelling = true)]
    static extern nint GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll", ExactSpelling = true)]
    static extern nint WindowFromPoint(Point point);

    [DllImport("user32.dll", ExactSpelling = true)]
    static extern nint GetAncestor(nint hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    static extern int GetWindowTextW(nint hwnd, char* buffer, int maxCount);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetForegroundWindow(nint hwnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool ShowWindow(nint hwnd, int command);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool ShowWindowAsync(nint hwnd, int command);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool BringWindowToTop(nint hwnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool IsIconic(nint hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool PostMessageW(nint hwnd, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", ExactSpelling = true, SetLastError = true)]
    static extern int GetWindowLongW(nint hwnd, int index);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetWindowRect(nint hwnd, out Rect rect);

    /// <summary>
    /// Brings, restores, minimizes, maximizes or gracefully closes the main visible window of a process.
    /// Returns null on success or a readable error; the process identity is validated before any UI action.
    /// </summary>
    public static string? ApplyWindowAction(int pid, ProcessWindowAction action, long createTime100ns = 0)
    {
        if (!OperatingSystem.IsWindows()) return Localizer.T("仅 Windows 支持窗口操作。");
        if (pid <= 0) return Localizer.T("无效的进程 ID。");
        if (IsProtected(pid)) return Localizer.T("该进程受保护，不能执行窗口操作。");
        if (action is not (ProcessWindowAction.BringToFront or ProcessWindowAction.Restore or ProcessWindowAction.Minimize or ProcessWindowAction.Maximize or ProcessWindowAction.Close))
            return Localizer.T("不支持的窗口操作。");

        string? identityError = ValidateWindowTarget(pid, createTime100ns);
        if (identityError is not null) return identityError;

        nint hwnd = FindMainWindow(pid);
        if (hwnd == 0) return Localizer.F("未找到进程 {0} 的可见窗口。", pid);

        switch (action)
        {
            case ProcessWindowAction.BringToFront:
                if (IsIconic(hwnd)) _ = ShowWindow(hwnd, SwRestore);
                if (!SetForegroundWindow(hwnd))
                {
                    _ = ShowWindowAsync(hwnd, SwShow);
                    _ = BringWindowToTop(hwnd);
                    if (!SetForegroundWindow(hwnd))
                        return Localizer.F("无法将进程 {0} 的窗口切换到前台。", pid);
                }
                return null;
            case ProcessWindowAction.Restore:
                _ = ShowWindow(hwnd, SwRestore);
                return null;
            case ProcessWindowAction.Minimize:
                _ = ShowWindow(hwnd, SwMinimize);
                return null;
            case ProcessWindowAction.Maximize:
                _ = ShowWindow(hwnd, SwMaximize);
                return null;
            case ProcessWindowAction.Close:
                if (PostMessageW(hwnd, WmClose, 0, 0)) return null;
                return Localizer.F("无法向进程 {0} 的窗口发送关闭请求：{1}", pid, new Win32Exception(Marshal.GetLastWin32Error()).Message);
            default:
                return Localizer.T("不支持的窗口操作。");
        }
    }

    /// <summary>Returns the process id and caption of the foreground window, or false when unavailable.</summary>
    public static bool TryGetForegroundWindowOwner(out int pid, out string? title)
    {
        pid = 0;
        title = null;
        if (!OperatingSystem.IsWindows()) return false;
        nint hwnd = GetForegroundWindow();
        return TryGetWindowOwner(hwnd, out pid, out title);
    }

    /// <summary>Returns the process id and caption of the root window under the cursor, or false when unavailable.</summary>
    public static bool TryGetWindowUnderCursorOwner(out int pid, out string? title)
    {
        pid = 0;
        title = null;
        if (!OperatingSystem.IsWindows()) return false;
        if (!GetCursorPos(out Point point)) return false;
        nint hwnd = WindowFromPoint(point);
        if (hwnd == 0) return false;
        nint root = GetAncestor(hwnd, GaRoot);
        if (root != 0) hwnd = root;
        return TryGetWindowOwner(hwnd, out pid, out title);
    }

    static string? ValidateWindowTarget(int pid, long createTime100ns)
    {
        nint handle = Native.OpenProcess(Native.ProcessQueryLimitedInformation, false, pid);
        if (handle == 0)
        {
            int err = Marshal.GetLastWin32Error();
            if (err == 5) return Localizer.T("拒绝访问：执行窗口操作可能需要管理员权限。");
            if (err == 3 || err == 87) return Localizer.T("进程已经退出。");
            return Localizer.F("无法打开进程：{0}", new Win32Exception(err).Message);
        }
        try
        {
            if (createTime100ns != 0)
            {
                if (!Native.GetProcessTimes(handle, out long creation, out _, out _, out _))
                    return Localizer.T("进程已经退出。");
                if (creation != createTime100ns)
                    return Localizer.T("目标进程已退出或被另一个实例替换，请刷新后重试。");
            }
            return null;
        }
        finally
        {
            Native.CloseHandle(handle);
        }
    }

    static nint FindMainWindow(int pid)
    {
        nint best = 0;
        long bestScore = long.MinValue;
        Native.EnumWindowsProc callback = (hwnd, _) =>
        {
            Native.GetWindowThreadProcessId(hwnd, out uint ownerPid);
            if (ownerPid != (uint)pid) return true;
            if (!Native.IsWindowVisible(hwnd)) return true;
            if (Native.GetWindow(hwnd, GwOwner) != 0) return true;
            if ((GetWindowLongW(hwnd, GwlExStyle) & WsExToolWindow) != 0) return true;

            bool hasTitle = Native.GetWindowTextLengthW(hwnd) > 0;
            long area = 0;
            if (GetWindowRect(hwnd, out Rect rect))
            {
                long width = rect.Right > rect.Left ? rect.Right - rect.Left : 0;
                long height = rect.Bottom > rect.Top ? rect.Bottom - rect.Top : 0;
                area = width * height;
            }
            bool hasArea = area > 0;
            long score = (hasTitle ? 1L << 52 : 0) | (hasArea ? 1L << 51 : 0) | Math.Min(area, (1L << 51) - 1);
            if (best == 0 || score > bestScore || (score == bestScore && hwnd < best))
            {
                best = hwnd;
                bestScore = score;
            }
            return true;
        };
        _ = Native.EnumWindows(callback, 0);
        GC.KeepAlive(callback);
        return best;
    }

    static bool TryGetWindowOwner(nint hwnd, out int pid, out string? title)
    {
        pid = 0;
        title = null;
        if (hwnd == 0) return false;
        _ = Native.GetWindowThreadProcessId(hwnd, out uint processId);
        if (processId == 0 || processId > int.MaxValue) return false;
        pid = (int)processId;
        title = ReadWindowTitle(hwnd);
        return true;
    }

    static string? ReadWindowTitle(nint hwnd)
    {
        int length = Native.GetWindowTextLengthW(hwnd);
        if (length <= 0) return null;
        char* buffer = stackalloc char[MaxWindowTitleChars];
        int copied = GetWindowTextW(hwnd, buffer, MaxWindowTitleChars);
        if (copied <= 0) return null;
        string text = new string(buffer, 0, copied);
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
