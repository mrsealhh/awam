using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;

namespace Awam.PerfProbe;

internal sealed class ProcessTreeSampler : IDisposable
{
    readonly int _rootPid;
    readonly object _gate = new();
    readonly Dictionary<int, int> _parentByPid = new();
    readonly Dictionary<int, (double CpuMs, long Timestamp)> _previousCpu = new();
    readonly HashSet<int> _owned = [];
    readonly Timer _timer;
    readonly object _refreshGate = new();
    bool _disposed;

    public ProcessTreeSampler(int rootPid)
    {
        _rootPid = rootPid;
        _owned.Add(rootPid);
        _timer = new Timer(_ => Refresh(), null, 0, 500);
    }

    public ProcessMetric[] Sample()
    {
        lock (_gate)
        {
            long now = Stopwatch.GetTimestamp();
            var output = new List<ProcessMetric>(_owned.Count);
            foreach (int pid in _owned)
            {
                try
                {
                    using Process p = Process.GetProcessById(pid);
                    double cpuMs = p.TotalProcessorTime.TotalMilliseconds;
                    double cpuPercent = 0;
                    if (_previousCpu.TryGetValue(pid, out var previous))
                    {
                        double elapsedMs = (now - previous.Timestamp) * 1000.0 / Stopwatch.Frequency;
                        if (elapsedMs > 0 && cpuMs >= previous.CpuMs)
                            cpuPercent = (cpuMs - previous.CpuMs) / (elapsedMs * Math.Max(1, Environment.ProcessorCount)) * 100.0;
                    }
                    _previousCpu[pid] = (cpuMs, now);
                    output.Add(new ProcessMetric
                    {
                        ProcessId = pid,
                        Name = p.ProcessName,
                        CpuTotalMs = cpuMs,
                        CpuPercent = Math.Clamp(cpuPercent, 0, 100),
                        PrivateBytes = p.PrivateMemorySize64,
                        WorkingSetBytes = p.WorkingSet64,
                        PeakWorkingSetBytes = p.PeakWorkingSet64,
                        ThreadCount = p.Threads.Count,
                        HandleCount = SafeHandleCount(p),
                    });
                }
                catch { }
            }
            return output.ToArray();
        }
    }

    void Refresh()
    {
        if (_disposed) return;
        lock (_refreshGate)
        {
            try
            {
                var pids = new List<int>();
                IntPtr snapshot = CreateToolhelp32Snapshot(2, 0);
                if (snapshot == new IntPtr(-1)) return;
                try
                {
                    var entry = new ProcessEntry32 { Size = (uint)Marshal.SizeOf<ProcessEntry32>(), ExeFile = string.Empty };
                    if (!Process32FirstW(snapshot, ref entry)) return;
                    do
                    {
                        int pid = checked((int)entry.ProcessId);
                        int parent = checked((int)entry.ParentProcessId);
                        pids.Add(pid);
                        _parentByPid[pid] = parent;
                    } while (Process32NextW(snapshot, ref entry));
                }
                finally { CloseHandle(snapshot); }
                lock (_gate)
                {
                bool changed;
                do
                {
                    changed = false;
                    foreach (int pid in pids)
                        if (_parentByPid.TryGetValue(pid, out int parent) && _owned.Contains(parent) && _owned.Add(pid)) changed = true;
                } while (changed);
                _owned.RemoveWhere(pid => pid != _rootPid && !pids.Contains(pid));
                foreach (int stale in _previousCpu.Keys.Where(pid => !_owned.Contains(pid)).ToArray()) _previousCpu.Remove(stale);
                }
            }
            catch { }
        }
    }

    static int SafeHandleCount(Process p) { try { return p.HandleCount; } catch { return -1; } }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ProcessEntry32
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public UIntPtr DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int BasePriority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool Process32FirstW(IntPtr snapshot, ref ProcessEntry32 entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool Process32NextW(IntPtr snapshot, ref ProcessEntry32 entry);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CloseHandle(IntPtr handle);

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
    }
}
