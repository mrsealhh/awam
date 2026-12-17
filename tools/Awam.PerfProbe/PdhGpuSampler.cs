using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Awam.PerfProbe;

/// <summary>
/// Minimal PDH reader for \GPU Engine(*)\Utilization Percentage. Returns the busiest engine percentage per PID,
/// matching AWAM's own PdhTelemetry aggregation. No WMI and no external package dependency.
/// </summary>
internal sealed unsafe class PdhGpuSampler : IDisposable
{
    const uint FmtDouble = 0x00000200;
    const uint MoreData = 0x800007D2;

    nint _query;
    nint _engineCounter;
    nint _buffer;
    uint _bufferSize;

    public bool IsAvailable { get; private set; }
    public string Reason { get; private set; } = "";

    public PdhGpuSampler()
    {
        try
        {
            if (Native.PdhOpenQueryW(null, 1, out _query) != 0 || _query == 0)
            {
                _query = 0;
                Reason = "PDH PdhOpenQuery failed.";
                return;
            }
            if (Native.PdhAddEnglishCounterW(_query, @"\GPU Engine(*)\Utilization Percentage", 0, out _engineCounter) != 0 || _engineCounter == 0)
            {
                Reason = "PDH GPU Engine counter is not available on this system.";
                Native.PdhCloseQuery(_query);
                _query = 0;
                return;
            }
            _ = Native.PdhCollectQueryData(_query);
            IsAvailable = true;
            Reason = "PDH \\GPU Engine(*)\\Utilization Percentage sampled at --interval-ms; per PID = busiest engine (max).";
        }
        catch (Exception ex)
        {
            Reason = "PDH GPU counter error: " + ex.Message;
        }
    }

    /// <summary>Samples current GPU engine utilization for all PIDs. Returns false if collection failed.</summary>
    public bool Sample(Dictionary<int, double> byPid, out double busiestEngine)
    {
        byPid.Clear();
        busiestEngine = 0;
        if (!IsAvailable || Native.PdhCollectQueryData(_query) != 0) return false;
        uint size = 0, count = 0;
        uint status = Native.PdhGetFormattedCounterArrayW(_engineCounter, FmtDouble, ref size, ref count, 0);
        if (status != MoreData || size == 0) return true;
        if (_buffer == 0 || _bufferSize < size)
        {
            if (_buffer != 0) Marshal.FreeHGlobal(_buffer);
            _buffer = Marshal.AllocHGlobal((int)size);
            _bufferSize = size;
        }
        uint actual = _bufferSize;
        if (Native.PdhGetFormattedCounterArrayW(_engineCounter, FmtDouble, ref actual, ref count, _buffer) != 0) return false;
        int stride = IntPtr.Size == 8 ? 24 : 16;
        int valueOffset = IntPtr.Size == 8 ? 16 : 12;
        for (int i = 0; i < count; i++)
        {
            nint item = _buffer + i * stride;
            nint namePtr = *(nint*)item;
            if (namePtr == 0) continue;
            double value = *(double*)(item + valueOffset);
            if (!double.IsFinite(value) || value <= 0) continue;
            value = Math.Min(value, 100.0);
            var name = new ReadOnlySpan<char>((char*)namePtr, PtrLength((char*)namePtr));
            int pid = ParsePid(name);
            if (pid <= 0) continue;
            if (!byPid.TryGetValue(pid, out double current) || value > current) byPid[pid] = value;
            if (value > busiestEngine) busiestEngine = value;
        }
        return true;
    }

    static int ParsePid(ReadOnlySpan<char> name)
    {
        for (int i = 0; i <= name.Length - 4; i++)
        {
            if ((name[i] | 0x20) != 'p' || (name[i + 1] | 0x20) != 'i' || (name[i + 2] | 0x20) != 'd' || name[i + 3] != '_') continue;
            int start = i + 4, end = start;
            while (end < name.Length && name[end] >= '0' && name[end] <= '9') end++;
            if (end == start || end - start > 10) return 0;
            int pid = 0;
            for (int k = start; k < end; k++) pid = pid * 10 + (name[k] - '0');
            return pid;
        }
        return 0;
    }

    static int PtrLength(char* p)
    {
        if (p == null) return 0;
        int len = 0;
        while (len < 4096 && p[len] != '\0') len++;
        return len;
    }

    public void Dispose()
    {
        if (_buffer != 0) { Marshal.FreeHGlobal(_buffer); _buffer = 0; _bufferSize = 0; }
        if (_query != 0) { Native.PdhCloseQuery(_query); _query = 0; }
    }

    static class Native
    {
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        internal static extern uint PdhOpenQueryW(string? dataSource, nint userData, out nint query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        internal static extern uint PdhAddEnglishCounterW(nint query, string fullCounterPath, nint userData, out nint counter);
        [DllImport("pdh.dll")]
        internal static extern uint PdhCollectQueryData(nint query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        internal static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint bufferSize, ref uint itemCount, nint buffer);
        [DllImport("pdh.dll")]
        internal static extern uint PdhCloseQuery(nint query);
    }
}
