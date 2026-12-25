using System;
using System.Runtime.InteropServices;
using AwAUI.Platform;
using AwAUI.UI;

namespace Awam.App;

internal static class WindowRepaint
{
    [DllImport("user32.dll")]
    static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);

    [DllImport("user32.dll")]
    static extern bool UpdateWindow(IntPtr hWnd);

    /// <summary>Invalidates and synchronously paints the native window on Windows; falls back to a frame request elsewhere.</summary>
    internal static void Force(Window window)
    {
        if (window.IsClosed) return;
        if (OperatingSystem.IsWindows() && window.TryGetPlatformHandle() is { IsValid: true } handle)
        {
            InvalidateRect(handle.Handle, IntPtr.Zero, false);
            UpdateWindow(handle.Handle);
            return;
        }
        window.Host?.RequestFrame();
    }

    /// <summary>Marks the native window dirty without forcing a synchronous paint.</summary>
    internal static void Invalidate(Window window)
    {
        if (window.IsClosed) return;
        if (OperatingSystem.IsWindows() && window.TryGetPlatformHandle() is { IsValid: true } handle)
        {
            InvalidateRect(handle.Handle, IntPtr.Zero, false);
            return;
        }
        window.Host?.RequestFrame();
    }
}
