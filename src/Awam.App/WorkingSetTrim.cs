using System;
using System.Runtime.InteropServices;

namespace Awam.App;

/// <summary>
/// Releases resident pages after the main window is hidden/minimized. This lowers the Working Set reported by
/// Task Manager; committed private memory only drops once its pages are actually replaced or freed.
/// </summary>
public static class WorkingSetTrim
{
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr minimumWorkingSetSize, IntPtr maximumWorkingSetSize);

    public static bool TrimCurrent()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            return SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
        }
        catch
        {
            return false;
        }
    }
}
