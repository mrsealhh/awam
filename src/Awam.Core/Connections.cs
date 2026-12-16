using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;

namespace Awam.Core;

public sealed class ConnectionInfo
{
    public string Protocol { get; init; } = "TCP";
    public string LocalAddress { get; init; } = "";
    public int LocalPort { get; init; }
    public string RemoteAddress { get; init; } = "";
    public int RemotePort { get; init; }
    public string State { get; init; } = "";
    public int StateCode { get; init; }
    public int Pid { get; init; }
    public string ProcessName { get; init; } = "";
    public string FriendlyName { get; init; } = "";
    public bool IsIpv6 { get; init; }
    public bool IsUdp { get; init; }
    public bool CanDisconnect { get; init; }

    internal uint RawLocalAddr { get; init; }
    internal uint RawLocalPort { get; init; }
    internal uint RawRemoteAddr { get; init; }
    internal uint RawRemotePort { get; init; }

    public string LocalEndpoint => IsIpv6 ? $"[{LocalAddress}]:{LocalPort}" : $"{LocalAddress}:{LocalPort}";
    public string RemoteEndpoint => string.IsNullOrEmpty(RemoteAddress) || (RemotePort == 0 && IsUdp) ? "—" : IsIpv6 ? $"[{RemoteAddress}]:{RemotePort}" : $"{RemoteAddress}:{RemotePort}";
    public string Key => $"{Protocol}:{(IsIpv6 ? "6" : "4")}:{LocalEndpoint}:{RemoteEndpoint}:{Pid}:{StateCode}";
}

public static unsafe class ConnectionCatalog
{
    const int AfInet = 2;
    const int AfInet6 = 23;
    const int TcpTableOwnerPidAll = 5;
    const int UdpTableOwnerPid = 1;
    const int ErrorInsufficientBuffer = 122;
    const uint MibTcpStateDeleteTcb = 12;

    [StructLayout(LayoutKind.Sequential)]
    struct MibTcpRowOwnerPid
    {
        public uint State, LocalAddr, LocalPort, RemoteAddr, RemotePort, OwningPid;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MibUdpRowOwnerPid
    {
        public uint LocalAddr, LocalPort, OwningPid;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MibTcp6RowOwnerPid
    {
        public fixed byte LocalAddr[16];
        public uint LocalScopeId;
        public uint LocalPort;
        public fixed byte RemoteAddr[16];
        public uint RemoteScopeId;
        public uint RemotePort;
        public uint State;
        public uint OwningPid;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MibUdp6RowOwnerPid
    {
        public fixed byte LocalAddr[16];
        public uint LocalScopeId;
        public uint LocalPort;
        public uint OwningPid;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MibTcpRow
    {
        public uint State, LocalAddr, LocalPort, RemoteAddr, RemotePort;
    }

    public static ConnectionInfo[] Load(MonitorSnapshot? snapshot, out string? error)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Connections(snapshot, out error);
        error = null;
        var namesByPid = new Dictionary<int, (string Friendly, string Name)>(snapshot?.Processes.Length ?? 256);
        if (snapshot is not null)
        {
            for (int i = 0; i < snapshot.Processes.Length; i++)
                namesByPid[snapshot.Processes[i].Pid] = (snapshot.Processes[i].FriendlyName, snapshot.Processes[i].Meta.ExeName);
        }

        var list = new List<ConnectionInfo>(256);
        CollectTcpV4(list, namesByPid, ref error);
        CollectTcpV6(list, namesByPid, ref error);
        CollectUdpV4(list, namesByPid, ref error);
        CollectUdpV6(list, namesByPid, ref error);
        list.Sort(static (a, b) =>
        {
            int c = a.IsUdp.CompareTo(b.IsUdp);
            if (c != 0) return c;
            c = a.LocalPort.CompareTo(b.LocalPort);
            if (c != 0) return c;
            c = a.StateCode.CompareTo(b.StateCode);
            return c != 0 ? c : a.Pid.CompareTo(b.Pid);
        });
        return list.ToArray();
    }

    static (int Pid, string Friendly, string Name) Resolve(Dictionary<int, (string Friendly, string Name)> map, int pid)
    {
        if (map.TryGetValue(pid, out var value)) return (pid, value.Friendly, value.Name);
        if (pid == 0) return (pid, Localizer.T("系统空闲进程"), "Idle");
        if (pid == 4) return (pid, Localizer.T("系统"), "System");
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            string raw = process.ProcessName;
            var meta = ProcessCatalog.Get(raw);
            return (pid, meta.FriendlyName, Formatting.ExeLabel(raw));
        }
        catch
        {
            return (pid, $"PID {pid}", "");
        }
    }

    static void CollectTcpV4(List<ConnectionInfo> list, Dictionary<int, (string Friendly, string Name)> names, ref string? error)
    {
        if (!TryGetTable(true, AfInet, TcpTableOwnerPidAll, out nint buffer, out int size, out uint status))
        {
            error ??= Describe(status);
            return;
        }
        try
        {
            int count = *(int*)buffer;
            int rowSize = Marshal.SizeOf<MibTcpRowOwnerPid>();
            for (int i = 0; i < count; i++)
            {
                var row = Marshal.PtrToStructure<MibTcpRowOwnerPid>(buffer + 4 + i * rowSize);
                var proc = Resolve(names, (int)row.OwningPid);
                int state = (int)row.State;
                list.Add(new ConnectionInfo
                {
                    Protocol = "TCP",
                    LocalAddress = V4(row.LocalAddr),
                    LocalPort = Port(row.LocalPort),
                    RemoteAddress = row.RemotePort == 0 ? "" : V4(row.RemoteAddr),
                    RemotePort = Port(row.RemotePort),
                    State = TcpStateName(state),
                    StateCode = state,
                    Pid = proc.Pid,
                    ProcessName = proc.Name,
                    FriendlyName = proc.Friendly,
                    IsIpv6 = false,
                    IsUdp = false,
                    CanDisconnect = state != 2 && proc.Pid > 4,
                    RawLocalAddr = row.LocalAddr,
                    RawLocalPort = row.LocalPort,
                    RawRemoteAddr = row.RemoteAddr,
                    RawRemotePort = row.RemotePort,
                });
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        _ = size;
    }

    static void CollectTcpV6(List<ConnectionInfo> list, Dictionary<int, (string Friendly, string Name)> names, ref string? error)
    {
        if (!TryGetTable(true, AfInet6, TcpTableOwnerPidAll, out nint buffer, out _, out uint status))
        {
            error ??= Describe(status);
            return;
        }
        try
        {
            int count = *(int*)buffer;
            int rowSize = Marshal.SizeOf<MibTcp6RowOwnerPid>();
            for (int i = 0; i < count; i++)
            {
                nint p = buffer + 4 + i * rowSize;
                string local = V6((byte*)p);
                string remote = V6((byte*)(p + 24));
                uint localPortRaw = *(uint*)(p + 20);
                uint remotePortRaw = *(uint*)(p + 44);
                int state = (int)*(uint*)(p + 48);
                int pid = (int)*(uint*)(p + 52);
                var proc = Resolve(names, pid);
                list.Add(new ConnectionInfo
                {
                    Protocol = "TCP",
                    LocalAddress = local,
                    LocalPort = Port(localPortRaw),
                    RemoteAddress = remotePortRaw == 0 ? "" : remote,
                    RemotePort = Port(remotePortRaw),
                    State = TcpStateName(state),
                    StateCode = state,
                    Pid = proc.Pid,
                    ProcessName = proc.Name,
                    FriendlyName = proc.Friendly,
                    IsIpv6 = true,
                    IsUdp = false,
                    CanDisconnect = false,
                });
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    static void CollectUdpV4(List<ConnectionInfo> list, Dictionary<int, (string Friendly, string Name)> names, ref string? error)
    {
        if (!TryGetTable(false, AfInet, UdpTableOwnerPid, out nint buffer, out _, out uint status))
        {
            error ??= Describe(status);
            return;
        }
        try
        {
            int count = *(int*)buffer;
            int rowSize = Marshal.SizeOf<MibUdpRowOwnerPid>();
            for (int i = 0; i < count; i++)
            {
                var row = Marshal.PtrToStructure<MibUdpRowOwnerPid>(buffer + 4 + i * rowSize);
                var proc = Resolve(names, (int)row.OwningPid);
                list.Add(new ConnectionInfo
                {
                    Protocol = "UDP",
                    LocalAddress = V4(row.LocalAddr),
                    LocalPort = Port(row.LocalPort),
                    State = "UDP",
                    StateCode = 0,
                    Pid = proc.Pid,
                    ProcessName = proc.Name,
                    FriendlyName = proc.Friendly,
                    IsUdp = true,
                });
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    static void CollectUdpV6(List<ConnectionInfo> list, Dictionary<int, (string Friendly, string Name)> names, ref string? error)
    {
        if (!TryGetTable(false, AfInet6, UdpTableOwnerPid, out nint buffer, out _, out uint status))
        {
            error ??= Describe(status);
            return;
        }
        try
        {
            int count = *(int*)buffer;
            int rowSize = Marshal.SizeOf<MibUdp6RowOwnerPid>();
            for (int i = 0; i < count; i++)
            {
                nint p = buffer + 4 + i * rowSize;
                string local = V6((byte*)p);
                uint portRaw = *(uint*)(p + 20);
                int pid = (int)*(uint*)(p + 24);
                var proc = Resolve(names, pid);
                list.Add(new ConnectionInfo
                {
                    Protocol = "UDP",
                    LocalAddress = local,
                    LocalPort = Port(portRaw),
                    State = "UDP",
                    StateCode = 0,
                    Pid = proc.Pid,
                    ProcessName = proc.Name,
                    FriendlyName = proc.Friendly,
                    IsIpv6 = true,
                    IsUdp = true,
                });
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    static bool TryGetTable(bool tcp, int af, int tableClass, out nint buffer, out int count, out uint status)
    {
        count = 0;
        int size = 64 * 1024;
        buffer = Marshal.AllocHGlobal(size);
        status = 0;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            size = Math.Max(size, 16 * 1024);
            status = tcp
                ? Native.GetExtendedTcpTable((void*)buffer, ref size, false, af, tableClass, 0)
                : Native.GetExtendedUdpTable((void*)buffer, ref size, false, af, tableClass, 0);
            if (status == 0)
            {
                count = *(int*)buffer;
                return true;
            }
            if (status != ErrorInsufficientBuffer) break;
            Marshal.FreeHGlobal(buffer);
            buffer = Marshal.AllocHGlobal(size + 4096);
        }
        Marshal.FreeHGlobal(buffer);
        buffer = 0;
        return false;
    }

    static string V4(uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        bytes[0] = (byte)(value & 0xFF);
        bytes[1] = (byte)((value >> 8) & 0xFF);
        bytes[2] = (byte)((value >> 16) & 0xFF);
        bytes[3] = (byte)((value >> 24) & 0xFF);
        return $"{bytes[0]}.{bytes[1]}.{bytes[2]}.{bytes[3]}";
    }

    static string V6(byte* address)
    {
        var ip = new IPAddress(new ReadOnlySpan<byte>(address, 16));
        return ip.ToString();
    }

    static int Port(uint raw) => (ushort)IPAddress.NetworkToHostOrder((short)(raw & 0xFFFF));

    static string TcpStateName(int state) => Localizer.T(state switch
    {
        1 => "已关闭",
        2 => "侦听",
        3 => "正在同步发送",
        4 => "正在同步接收",
        5 => "已建立",
        6 => "FIN 等待 1",
        7 => "FIN 等待 2",
        8 => "关闭等待",
        9 => "正在关闭",
        10 => "最后确认",
        11 => "时间等待",
        12 => "删除 TCB",
        _ => "未知",
    });

    static string Describe(uint status) => status == 5 ? Localizer.T("读取连接表需要相应权限。") : new Win32Exception((int)status).Message;

    /// <summary>Disconnects an IPv4 TCP connection using SetTcpEntry with DELETE_TCB. Null = success.</summary>
    public static string? Disconnect(ConnectionInfo connection)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        if (!connection.CanDisconnect) return Localizer.T("仅支持断开 IPv4 TCP 连接。");
        var row = new MibTcpRow
        {
            State = MibTcpStateDeleteTcb,
            LocalAddr = connection.RawLocalAddr,
            LocalPort = connection.RawLocalPort,
            RemoteAddr = connection.RawRemoteAddr,
            RemotePort = connection.RawRemotePort,
        };
        uint status = Native.SetTcpEntry(&row);
        return status == 0 ? null
            : status == 5 ? Localizer.T("断开连接需要管理员权限。")
            : new Win32Exception((int)status).Message;
    }
}
