using System;
using System.Runtime.InteropServices;

namespace Awam.PerfProbe;

internal static class SystemMetrics
{
    static bool s_primed;
    static ulong s_prevIdle;
    static ulong s_prevKernel;
    static ulong s_prevUser;
    static readonly object s_gate = new();

    public static void Reset()
    {
        lock (s_gate) s_primed = false;
    }

    public static SystemSample Read()
    {
        double busy = 0;
        if (ProbeNative.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            ulong i = ((ulong)idle.High << 32) | idle.Low;
            ulong k = ((ulong)kernel.High << 32) | kernel.Low;
            ulong u = ((ulong)user.High << 32) | user.Low;
            lock (s_gate)
            {
                if (s_primed)
                {
                    ulong di = i >= s_prevIdle ? i - s_prevIdle : 0;
                    ulong dk = k >= s_prevKernel ? k - s_prevKernel : 0;
                    ulong du = u >= s_prevUser ? u - s_prevUser : 0;
                    ulong totalTicks = dk + du;
                    if (totalTicks > 0) busy = Math.Clamp(100.0 * (1.0 - (double)di / totalTicks), 0, 100);
                }
                s_prevIdle = i; s_prevKernel = k; s_prevUser = u; s_primed = true;
            }
        }
        long available = 0;
        long total = 0;
        var status = new ProbeNative.MemoryStatusEx { Length = (uint)Marshal.SizeOf<ProbeNative.MemoryStatusEx>() };
        if (ProbeNative.GlobalMemoryStatusEx(ref status))
        {
            available = (long)Math.Min(long.MaxValue, status.AvailablePhysical);
            total = (long)Math.Min(long.MaxValue, status.TotalPhysical);
        }
        return new SystemSample
        {
            TimestampUtc = DateTimeOffset.UtcNow,
            BusyPercent = busy,
            AvailableMemoryBytes = available,
            TotalMemoryBytes = total,
        };
    }
}
