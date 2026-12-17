using System;
using System.Runtime.InteropServices;

namespace Awam.PerfProbe;

internal readonly record struct WindowSnapshot(bool Visible, bool Foreground, bool Minimized, int Width, int Height);

/// <summary>External visibility state of the target process's main top-level window (user32, no WGC).</summary>
internal static class WindowMetrics
{
    delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom; }

    public static WindowSnapshot Read(int targetPid)
    {
        IntPtr foregroundWindow = GetForegroundWindow();
        GetWindowThreadProcessId(foregroundWindow, out uint foregroundPid);
        bool foreground = foregroundPid == (uint)targetPid;
        bool visible = false, minimized = false, isForegroundWindow = false;
        int width = 0, height = 0;
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid != (uint)targetPid || !IsWindowVisible(hwnd)) return true;
            if (!GetWindowRect(hwnd, out Rect rect)) return true;
            int w = rect.Right - rect.Left, h = rect.Bottom - rect.Top;
            if (w < 100 || h < 100) return true;
            visible = true;
            width = w;
            height = h;
            minimized = IsIconic(hwnd);
            if (hwnd == foregroundWindow) isForegroundWindow = true;
            return true;
        }, IntPtr.Zero);
        return new WindowSnapshot(visible, foreground && visible && isForegroundWindow, minimized, width, height);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
}
