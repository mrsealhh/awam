using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Awam.PerfProbe;

internal readonly record struct WindowSnapshot(bool Visible, bool Foreground, bool Minimized, int Width, int Height, long Handle, string Title);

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
        bool visible = false, minimized = false;
        int width = 0, height = 0, bestArea = 0;
        long handle = 0;
        string title = "";
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid != (uint)targetPid || !IsWindowVisible(hwnd)) return true;
            if (!GetWindowRect(hwnd, out Rect rect)) return true;
            int w = rect.Right - rect.Left, h = rect.Bottom - rect.Top;
            if (w < 100 || h < 100) return true;
            int area = w * h;
            if (area < bestArea) return true;
            bestArea = area;
            visible = true;
            width = w;
            height = h;
            handle = hwnd.ToInt64();
            minimized = IsIconic(hwnd);
            title = ReadTitle(hwnd);
            return true;
        }, IntPtr.Zero);
        return new WindowSnapshot(visible, foreground && visible, minimized, width, height, handle, title);
    }

    static unsafe string ReadTitle(IntPtr hwnd)
    {
        try
        {
            char* buffer = stackalloc char[512];
            int len = GetWindowTextW(hwnd, buffer, 512);
            return len > 0 ? new ReadOnlySpan<char>(buffer, len).ToString() : "";
        }
        catch { return ""; }
    }

    /// <summary>Raises an externally launched window for visible-window WGC measurement (same intent as --visible for AWAM).</summary>
    public static void BringToForeground(long handle)
    {
        if (handle == 0) return;
        try
        {
            IntPtr hwnd = new(handle);
            ShowWindow(hwnd, 5);
            IntPtr foreground = GetForegroundWindow();
            uint foregroundThread = GetWindowThreadProcessId(foreground, out _);
            uint currentThread = GetCurrentThreadId();
            bool attached = foregroundThread != 0 && foregroundThread != currentThread && AttachThreadInput(currentThread, foregroundThread, true);
            try
            {
                SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040);
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
                SetFocus(hwnd);
            }
            finally
            {
                if (attached) AttachThreadInput(currentThread, foregroundThread, false);
            }
        }
        catch { }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool BringWindowToTop(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern IntPtr SetFocus(IntPtr hwnd);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, [MarshalAs(UnmanagedType.Bool)] bool attach);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();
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
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern unsafe int GetWindowTextW(IntPtr hwnd, char* text, int maxCount);
}
