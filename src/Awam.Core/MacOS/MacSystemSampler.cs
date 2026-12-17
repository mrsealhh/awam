using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;

namespace Awam.Core;

/// <summary>Darwin counters; one instance per monitor, with PID + start-time identity across frames.</summary>
public sealed unsafe partial class MacSystemSampler : IMonitorSampler
{
    [StructLayout(LayoutKind.Sequential)]
    struct TaskRow
    {
        public int Pid, Parent, Threads, Descriptors, Application, System;
        public long StartUs, CpuNs, Resident, Footprint, Read, Written;
        public fixed byte Name[128];
    }

    [DllImport("awam")] static extern int aw_processes(TaskRow* rows, int capacity);
    [DllImport("awam")] static extern int aw_cpu(uint* ticks, int capacity);
    [DllImport("awam")] static extern int aw_memory(out long available, out long cached);
    [DllImport("awam")] static extern int aw_network(out long rx, out long tx);
    [DllImport("awam")] static extern int aw_path(int pid, byte* buffer, int length);
    [LibraryImport("libSystem.B.dylib", StringMarshalling = StringMarshalling.Utf8)] private static partial int sysctlbyname(string name, void* data, ref nuint size, void* value, nuint length);
    [DllImport("libSystem.B.dylib")] static extern uint geteuid();

    readonly record struct Previous(long Start, long Cpu, long Read, long Written, string Name, ProcessMetadata Metadata);
    Dictionary<int, Previous> _previous = new(1024), _next = new(1024);
    TaskRow[] _rows = new TaskRow[1024];
    readonly uint[] _ticks = new uint[4 * 256];
    readonly uint[] _lastTicks = new uint[4 * 256];
    int _lastCores;
    long _lastTime, _seq;
    long _rx = -1, _tx = -1;
    public HardwareInfo Hardware { get; }
    public string Name => "macOS · Mach / libproc";
    public bool IsDemo => false;

    public MacSystemSampler()
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException();
        Hardware = CollectHardware();
        _ = Sample(DateTimeOffset.Now);
    }

    static long ReadNumber(string key)
    {
        long number = 0;
        nuint size = sizeof(long);
        return sysctlbyname(key, &number, ref size, null, 0) == 0 ? number : 0;
    }

    static string? ReadString(string key)
    {
        byte* bytes = stackalloc byte[256];
        nuint size = 256;
        return sysctlbyname(key, bytes, ref size, null, 0) == 0 ? Marshal.PtrToStringUTF8((nint)bytes) : null;
    }

    internal static HardwareInfo CollectHardware()
    {
        var root = new DriveInfo("/");
        var adapters = new List<NetworkAdapterInfo>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var addresses = nic.GetIPProperties().UnicastAddresses.Select(a => a.Address.ToString());
                adapters.Add(new(nic.Name, nic.Description, 0, string.Join(", ", addresses)));
            }
        }
        catch (NetworkInformationException) { }
        return new HardwareInfo
        {
            OsName = "macOS", OsVersion = Environment.OSVersion.Version.ToString(),
            UserName = Environment.UserName, MachineName = Environment.MachineName, IsAdministrator = geteuid() == 0,
            Architecture = RuntimeInformation.OSArchitecture.ToString(),
            CpuName = ReadString("machdep.cpu.brand_string") ?? ReadString("hw.model") ?? "Mac",
            PhysicalCores = (int)ReadNumber("hw.physicalcpu"), LogicalCores = Environment.ProcessorCount,
            MemoryTotalBytes = ReadNumber("hw.memsize"), Adapters = adapters.ToArray(),
            Disks = [new(root.Name, root.VolumeLabel, root.DriveFormat, root.TotalSize, "/")],
            GpuName = "—",
        };
    }

    internal static string? GetPath(int pid)
    {
        byte* path = stackalloc byte[4096];
        return aw_path(pid, path, 4096) > 0 ? Marshal.PtrToStringUTF8((nint)path) : null;
    }

    float[] ReadCores(out double average)
    {
        int cores;
        fixed (uint* buffer = _ticks) cores = aw_cpu(buffer, _ticks.Length);
        if (cores <= 0 || cores > _ticks.Length / 4) throw new InvalidOperationException("host_processor_info failed");
        var result = new float[cores];
        long total = 0, busy = 0;
        if (_lastCores == cores)
        {
            for (int i = 0; i < cores; i++)
            {
                long sum = 0, idle = 0;
                for (int j = 0; j < 4; j++)
                {
                    int index = 4 * i + j;
                    uint delta = unchecked(_ticks[index] - _lastTicks[index]);
                    sum += delta;
                    if (j == 2) idle = delta; // CPU_STATE_IDLE
                }
                total += sum;
                busy += sum - idle;
                result[i] = sum == 0 ? 0 : 100f * (sum - idle) / sum;
            }
        }
        _lastCores = cores;
        Array.Copy(_ticks, _lastTicks, cores * 4);
        average = total > 0 ? 100d * busy / total : 0;
        return result;
    }

    public MonitorSnapshot Sample(DateTimeOffset timestamp)
    {
        long start = Stopwatch.GetTimestamp();
        double elapsed = _lastTime == 0 ? 0 : Stopwatch.GetElapsedTime(_lastTime, start).TotalSeconds;
        double rate = elapsed is > 0 and <= 30 ? 1 / elapsed : 0;
        long memory = Hardware.MemoryTotalBytes;
        if (aw_memory(out long available, out long cached) == 0 || memory <= 0) throw new InvalidOperationException("host_statistics64 failed");
        long used = Math.Clamp(memory - available, 0, memory);
        int count;
        while (true)
        {
            fixed (TaskRow* rows = _rows) count = aw_processes(rows, _rows.Length);
            if (count < _rows.Length) break;
            if (_rows.Length >= 131072) throw new InvalidOperationException("Too many processes");
            _rows = new TaskRow[_rows.Length * 2];
        }
        if (count <= 0) throw new InvalidOperationException("proc_listallpids failed");
        float[] cores = ReadCores(out double cpu);
        var processes = new ProcessInfo[count];
        int threads = 0, descriptors = 0;
        double reads = 0, writes = 0;
        _next.Clear();
        for (int i = 0; i < count; i++)
        {
            ref var row = ref _rows[i];
            bool same = _previous.TryGetValue(row.Pid, out var old) && old.Start == row.StartUs;
            string name;
            fixed (byte* bytes = row.Name)
            {
                var raw = new ReadOnlySpan<byte>(bytes, 128);
                int length = raw.IndexOf((byte)0);
                if (length >= 0) raw = raw[..length];
                // Most process names are ASCII. Compare native bytes directly before
                // falling back to a UTF-8 comparison for non-ASCII names.
                bool unchanged = same && (Ascii.Equals(raw, old.Name.AsSpan()) ||
                    (!Ascii.IsValid(raw) && raw.SequenceEqual(_encodedName.AsSpan(0, Encoding.UTF8.GetBytes(old.Name, _encodedName)))));
                name = unchanged ? old.Name : Encoding.UTF8.GetString(raw);
            }
            var meta = same && name == old.Name ? old.Metadata : new ProcessMetadata(name, name, "macOS", (name.GetHashCode(StringComparison.Ordinal) & int.MaxValue) % 8);
            _next[row.Pid] = new(row.StartUs, row.CpuNs, row.Read, row.Written, name, meta);
            double percent = same ? Math.Clamp((row.CpuNs - old.Cpu) * rate / 1e7 / cores.Length, 0, 100) : 0;
            double read = same ? Math.Max(0, row.Read - old.Read) * rate : 0;
            double write = same ? Math.Max(0, row.Written - old.Written) * rate : 0;
            reads += read;
            writes += write;
            threads += row.Threads;
            descriptors += row.Descriptors;
            var category = row.Application != 0 ? ProcessCategory.Application : row.System != 0 ? ProcessCategory.System : ProcessCategory.Background;
            // Darwin doesn't expose Windows private commit. Keep footprint and RSS separate.
            long footprint = row.Footprint > 0 ? row.Footprint : row.Resident;
            processes[i] = new(row.Pid, row.Parent, 0, name, meta, category, percent, row.Resident, footprint,
                read, write, row.Threads, row.Descriptors, 0, DateTime.UnixEpoch.ToFileTimeUtc() + row.StartUs * 10,
                PrivateWorkingSetBytes: footprint);
        }
        (_previous, _next) = (_next, _previous);
        _lastTime = start;
        bool network = aw_network(out long rx, out long tx) != 0;
        double receive = network && _rx >= 0 ? Math.Max(0, rx - _rx) * rate : 0;
        double send = network && _tx >= 0 ? Math.Max(0, tx - _tx) * rate : 0;
        _rx = network ? rx : -1;
        _tx = network ? tx : -1;
        return new MonitorSnapshot
        {
            Timestamp = timestamp, Sequence = ++_seq, IsEmpty = false,
            CpuPerCore = cores, CpuPercent = cpu, MemoryTotalBytes = memory, MemoryUsedBytes = used,
            MemoryPercent = used * 100d / memory, SystemCacheBytes = cached,
            DiskReadBytesPerSec = reads, DiskWriteBytesPerSec = writes,
            NetRecvBytesPerSec = receive, NetSendBytesPerSec = send,
            TotalThreads = threads, TotalHandles = descriptors, Processes = processes, TotalProcesses = count,
            SampleDurationMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds,
        };
    }

    readonly byte[] _encodedName = new byte[384];
    public void Dispose() { }
}
