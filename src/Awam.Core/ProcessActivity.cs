using System;
using System.Collections.Generic;

namespace Awam.Core;

/// <summary>One file (or directory) path currently opened by a process, with the number of open handles to it.</summary>
public sealed record ProcessFileUsage(int Pid, string ProcessName, string Path, int HandleCount);

/// <summary>On-demand snapshot of a process (or application cluster) ports and open/scanned files.</summary>
public sealed record ProcessActivitySnapshot(
    bool Success,
    string? Error,
    string? PortsError,
    string? FilesError,
    ConnectionInfo[] Connections,
    ProcessFileUsage[] Files,
    int TotalFileHandles,
    bool Truncated);

/// <summary>
/// On-demand inspector used by the process detail activity tab. It combines the system endpoint table
/// (TCP/UDP ports owned by the selected process) with the process handle table filtered to File handles,
/// which reveals what a suspicious program is reading, scanning or locking. Never invoked by periodic sampling.
/// </summary>
public static class ProcessActivityService
{
    public const int DefaultMaxHandlesPerProcess = 1024;

    public static ProcessActivitySnapshot Load(IReadOnlyList<int> pids, MonitorSnapshot? snapshot,
        int maxHandlesPerProcess = DefaultMaxHandlesPerProcess)
    {
        var uniquePids = new List<int>(pids.Count);
        var pidSet = new HashSet<int>();
        for (int i = 0; i < pids.Count; i++)
        {
            int pid = pids[i];
            if (pid > 0 && pidSet.Add(pid)) uniquePids.Add(pid);
        }
        if (uniquePids.Count == 0)
            return new ProcessActivitySnapshot(false, Localizer.T("请选择一个进程。"), null, null, [], [], 0, false);

        ConnectionInfo[] ownedConnections = [];
        string? portsError = null;
        try
        {
            var all = ConnectionCatalog.Load(snapshot, out string? connectionLoadError);
            portsError = connectionLoadError;
            var filtered = new List<ConnectionInfo>(8);
            for (int i = 0; i < all.Length; i++)
                if (pidSet.Contains(all[i].Pid)) filtered.Add(all[i]);
            filtered.Sort(static (a, b) =>
            {
                int listen = ListeningRank(a).CompareTo(ListeningRank(b));
                if (listen != 0) return listen;
                int proto = string.Compare(a.Protocol, b.Protocol, StringComparison.OrdinalIgnoreCase);
                if (proto != 0) return proto;
                int port = a.LocalPort.CompareTo(b.LocalPort);
                if (port != 0) return port;
                int pidCmp = a.Pid.CompareTo(b.Pid);
                return pidCmp != 0 ? pidCmp : a.StateCode.CompareTo(b.StateCode);
            });
            ownedConnections = filtered.ToArray();
        }
        catch (Exception ex)
        {
            portsError = Localizer.F("读取端口占用失败：{0}", ex.Message);
        }

        var files = new List<ProcessFileUsage>(32);
        var counts = new Dictionary<(int Pid, string Path), int>();
        int totalFileHandles = 0;
        bool anyHandleSuccess = false;
        bool truncated = false;
        string? firstHandleError = null;

        for (int i = 0; i < uniquePids.Count; i++)
        {
            int pid = uniquePids[i];
            ProcessHandleSnapshot handles;
            try
            {
                handles = ProcessHandleService.Load(pid, maxHandlesPerProcess);
            }
            catch (Exception ex)
            {
                handles = new ProcessHandleSnapshot(false, Localizer.F("读取进程句柄失败：{0}", ex.Message), [], 0, false);
            }
            if (!handles.Success)
            {
                firstHandleError ??= handles.Error;
                continue;
            }
            anyHandleSuccess = true;
            truncated |= handles.Truncated;
            for (int h = 0; h < handles.Handles.Length; h++)
            {
                var entry = handles.Handles[h];
                if (!entry.TypeName.Equals("File", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(entry.Name))
                    continue;
                totalFileHandles++;
                var key = (pid, entry.Name);
                counts[key] = counts.TryGetValue(key, out int current) ? current + 1 : 1;
            }
        }

        string ProcessNameFor(int pid)
        {
            if (snapshot is not null && snapshot.FindProcess(pid) is { } p) return p.FriendlyName;
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById(pid);
                return ProcessCatalog.Get(process.ProcessName).FriendlyName;
            }
            catch
            {
                return "PID " + pid.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        foreach (var pair in counts)
            files.Add(new ProcessFileUsage(pair.Key.Pid, ProcessNameFor(pair.Key.Pid), pair.Key.Path, pair.Value));
        files.Sort(static (a, b) =>
        {
            int path = string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
            if (path != 0) return path;
            int pid = a.Pid.CompareTo(b.Pid);
            return pid != 0 ? pid : b.HandleCount.CompareTo(a.HandleCount);
        });

        string? filesError = null;
        if (!anyHandleSuccess)
            filesError = firstHandleError ?? Localizer.T("读取进程句柄失败。");
        bool success = anyHandleSuccess || portsError is null;
        string? error = success ? null : Localizer.T("无法读取进程的端口与文件占用。");
        return new ProcessActivitySnapshot(success, error, portsError, filesError,
            ownedConnections, files.ToArray(), totalFileHandles, truncated);
    }

    static int ListeningRank(ConnectionInfo connection) =>
        connection.IsUdp || connection.StateCode == 2 ? 0 : 1;
}
