using System;
using System.Collections.Generic;

namespace Awam.Core;

public enum ProcessRowKind
{
    Group,
    Process,
}

public readonly record struct AppMemorySummary(string Name, long MemoryBytes, int ProcessCount);

public readonly record struct ProcessAggregate(
    int Count,
    double CpuPercent,
    double GpuPercent,
    long PrivateWorkingSetBytes,
    long CommitBytes,
    long WorkingSetBytes,
    double DiskRead,
    double DiskWrite,
    int Threads,
    int Handles,
    double DiskOther = 0,
    double NetRecv = 0,
    double NetSend = 0);

/// <summary>One row in the process view. Groups and processes share the same shape so the renderer stays simple.</summary>
public sealed class ProcessRow
{
    public ProcessRowKind Kind { get; init; }
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public int Depth { get; init; }
    public bool Collapsed { get; init; }
    public int Count { get; init; }
    public int MemberCount { get; init; } = 1;
    public bool IsApplicationRoot { get; init; }
    public bool HasChildren { get; init; }
    public ProcessCategory Category { get; init; }
    public ProcessInfo Process { get; init; }
    public double CpuPercent { get; init; }
    public double GpuPercent { get; init; }
    public double MemoryPercent { get; init; }
    /// <summary>Summable memory column value: private working set (专用工作集), not full working set.</summary>
    public long MemoryBytes { get; init; }
    /// <summary>Private committed memory (提交内存), including pages paged out to disk.</summary>
    public long CommitBytes { get; init; }
    /// <summary>Full working set including shareable pages (shown only as secondary detail, never summed in the table).</summary>
    public long WorkingSetBytes { get; init; }
    public double DiskRead { get; init; }
    public double DiskWrite { get; init; }
    public double DiskOther { get; init; }
    public double NetRecv { get; init; }
    public double NetSend { get; init; }
    public double Io => DiskRead + DiskWrite + DiskOther;
    public double Net => NetRecv + NetSend;
    public int Threads { get; init; }
    public int Handles { get; init; }
    /// <summary>For an application parent row or a group row: all included processes; empty for a single process row.</summary>
    public ProcessInfo[] Members { get; init; } = [];
    public LeakFinding? Leak { get; init; }
    public bool IsGroup => Kind == ProcessRowKind.Group;
}

public readonly struct ProcessInfoComparer : IComparer<ProcessInfo>
{
    readonly ProcessSortColumn _column;
    readonly bool _descending;

    public ProcessInfoComparer(ProcessSortColumn column, bool descending)
    {
        _column = column;
        _descending = descending;
    }

    public int Compare(ProcessInfo a, ProcessInfo b)
    {
        int c = _column switch
        {
            ProcessSortColumn.Name => string.Compare(a.FriendlyName, b.FriendlyName, StringComparison.CurrentCultureIgnoreCase),
            ProcessSortColumn.Pid => a.Pid.CompareTo(b.Pid),
            ProcessSortColumn.Cpu => a.CpuPercent.CompareTo(b.CpuPercent),
            ProcessSortColumn.Memory => a.EffectivePrivateWorkingSetBytes.CompareTo(b.EffectivePrivateWorkingSetBytes),
            ProcessSortColumn.Commit => a.CommitBytes.CompareTo(b.CommitBytes),
            ProcessSortColumn.DiskRead => a.DiskReadBytesPerSec.CompareTo(b.DiskReadBytesPerSec),
            ProcessSortColumn.DiskWrite => a.DiskWriteBytesPerSec.CompareTo(b.DiskWriteBytesPerSec),
            ProcessSortColumn.Threads => a.Threads.CompareTo(b.Threads),
            ProcessSortColumn.Handles => a.Handles.CompareTo(b.Handles),
            ProcessSortColumn.Io => a.IoBytesPerSec.CompareTo(b.IoBytesPerSec),
            ProcessSortColumn.Net => a.NetBytesPerSec.CompareTo(b.NetBytesPerSec),
            ProcessSortColumn.Gpu => a.GpuPercent.CompareTo(b.GpuPercent),
            ProcessSortColumn.Priority => Formatting.PriorityRank(a.PriorityClass).CompareTo(Formatting.PriorityRank(b.PriorityClass)),
            _ => 0,
        };
        if (c == 0)
        {
            c = string.Compare(a.Meta.ExeName, b.Meta.ExeName, StringComparison.OrdinalIgnoreCase);
            if (c == 0) c = a.Pid.CompareTo(b.Pid);
        }
        return _descending ? -c : c;
    }
}

public static class ProcessViewLogic
{
    /// <summary>
    /// Reusable scratch buffers for the 1 Hz process-table rebuild. Holds no snapshot references between builds;
    /// callers should keep one instance per page/store so arrays and dictionaries are reused across samples.
    /// </summary>
    public sealed class ProcessViewScratch
    {
        internal readonly Dictionary<int, int> ByPid = new(512);
        internal int[] ParentOf = [];
        internal int[] AppRoot = [];
        internal int[] ClusterOf = [];
        internal ProcessInfo[] FilterBuffer = [];
        internal readonly Dictionary<int, List<int>> ClusterMembers = new();
        internal readonly Stack<List<int>> ClusterListPool = new();
        internal readonly List<AppCluster> AppClusters = [];
        internal readonly Stack<AppCluster> AppClusterPool = new();
        internal readonly List<ProcessRow> AppRows = [];
    }

    public static bool Matches(in ProcessInfo p, string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        var q = query.AsSpan().Trim();
        if (p.FriendlyName.Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
        if (p.Name.Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
        if (q.Length <= 10 && int.TryParse(q, out int pid)) return p.Pid == pid;
        return false;
    }

    public static ProcessInfo[] FilterAndSort(ProcessInfo[] source, string? query, ProcessSortColumn column, bool descending, out int matched)
    {
        // Filter directly into the result array, avoiding the intermediate List<T> + ToArray copy.
        var result = new ProcessInfo[source.Length];
        int count = 0;
        for (int i = 0; i < source.Length; i++)
            if (Matches(source[i], query)) result[count++] = source[i];
        matched = count;
        if (count != result.Length) Array.Resize(ref result, count);
        Array.Sort(result, new ProcessInfoComparer(column, descending));
        return result;
    }

    static ProcessInfo[] FilterAndSortScratch(ProcessInfo[] source, string? query, ProcessSortColumn column, bool descending,
        ProcessViewScratch scratch, out int matched)
    {
        if (scratch.FilterBuffer.Length < source.Length)
            scratch.FilterBuffer = new ProcessInfo[source.Length];
        var result = scratch.FilterBuffer;
        int count = 0;
        for (int i = 0; i < source.Length; i++)
            if (Matches(source[i], query)) result[count++] = source[i];
        matched = count;
        Array.Sort(result, 0, count, new ProcessInfoComparer(column, descending));
        return result;
    }

    public static ProcessAggregate Aggregate(IReadOnlyList<ProcessInfo> members)
    {
        int count = members.Count;
        double cpu = 0, gpu = 0, read = 0, write = 0, other = 0, netRecv = 0, netSend = 0;
        long privateWs = 0, commit = 0, workingSet = 0;
        int threads = 0, handles = 0;
        for (int i = 0; i < count; i++)
        {
            var p = members[i];
            cpu += p.CpuPercent;
            gpu += p.GpuPercent;
            privateWs += p.EffectivePrivateWorkingSetBytes;
            commit += p.CommitBytes;
            workingSet += p.WorkingSetBytes;
            read += p.DiskReadBytesPerSec;
            write += p.DiskWriteBytesPerSec;
            other += p.DiskOtherBytesPerSec;
            netRecv += p.NetRecvBytesPerSec;
            netSend += p.NetSendBytesPerSec;
            threads += p.Threads;
            handles += p.Handles;
        }
        return new ProcessAggregate(count, cpu, gpu, privateWs, commit, workingSet, read, write, threads, handles, other, netRecv, netSend);
    }

    /// <summary>
    /// Top application clusters by aggregated private working set (the same memory column value used by the
    /// process page), with one entry per Application root. Used by the tray hover card and right-click menu.
    /// </summary>
    public static List<AppMemorySummary> TopApplicationsByMemory(MonitorSnapshot snapshot, int limit = 3)
    {
        var result = new List<AppMemorySummary>(Math.Min(Math.Max(limit, 0), 8));
        var processes = snapshot.Processes;
        if (processes.Length == 0 || limit <= 0) return result;
        var byPid = Index(processes);
        var parentOf = BuildParentIndex(processes, byPid);
        var clusterOf = ComputeClusterKeys(processes, byPid, parentOf);
        var totals = new Dictionary<int, (long Bytes, int Count)>(16);
        for (int i = 0; i < processes.Length; i++)
        {
            int key = clusterOf[i];
            if (key <= 0) continue;
            long bytes = Math.Max(0, processes[i].EffectivePrivateWorkingSetBytes);
            if (totals.TryGetValue(key, out var current))
                totals[key] = (current.Bytes + bytes, current.Count + 1);
            else
                totals[key] = (bytes, 1);
        }
        foreach (var pair in totals)
        {
            if (!byPid.TryGetValue(pair.Key, out int rootIndex)) continue;
            var root = processes[rootIndex];
            if (root.Category != ProcessCategory.Application) continue;
            result.Add(new AppMemorySummary(root.FriendlyName, pair.Value.Bytes, pair.Value.Count));
        }
        result.Sort(static (a, b) =>
        {
            int c = b.MemoryBytes.CompareTo(a.MemoryBytes);
            if (c != 0) return c;
            c = b.ProcessCount.CompareTo(a.ProcessCount);
            return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
        });
        if (result.Count > limit) result.RemoveRange(limit, result.Count - limit);
        return result;
    }

    /// <summary>Builds rows for the current view mode. Pure logic, unit-tested without the UI.</summary>
    public static List<ProcessRow> BuildRows(
        MonitorSnapshot snapshot,
        ProcessViewMode mode,
        string? query,
        ProcessSortColumn column,
        bool descending,
        Func<string, bool> isCollapsed,
        Func<ProcessInfo, LeakFinding?>? leakLookup = null,
        ProcessViewScratch? scratch = null)
    {
        List<ProcessRow> rows = [with(capacity: Math.Max(16, snapshot.Processes.Length + 4))];
        if (snapshot.Processes.Length == 0) return rows;

        if (mode == ProcessViewMode.List)
        {
            if (scratch is null)
            {
                var sorted = FilterAndSort(snapshot.Processes, query, column, descending, out int matched);
                for (int i = 0; i < matched; i++)
                    rows.Add(MakeProcessRow(sorted[i], 0, snapshot.MemoryTotalBytes, leakLookup));
            }
            else
            {
                var sorted = FilterAndSortScratch(snapshot.Processes, query, column, descending, scratch, out int matched);
                for (int i = 0; i < matched; i++)
                    rows.Add(MakeProcessRow(sorted[i], 0, snapshot.MemoryTotalBytes, leakLookup));
            }
        }
        else if (mode == ProcessViewMode.Tree)
        {
            BuildTreeRows(rows, snapshot, query, column, descending, leakLookup);
        }
        else
        {
            BuildApplicationRows(rows, snapshot, query, column, descending, isCollapsed, leakLookup, scratch ?? new ProcessViewScratch());
        }
        return rows;
    }

    /// <summary>
    /// Builds the My Favorites page rows: one aggregate row per favorited executable that is currently running
    /// (grouping all of its instances), sorted by the active column on the aggregate values. Multi-instance
    /// groups default to collapsed; expanding lists the remaining instances as depth-1 child rows.
    /// </summary>
    public static List<ProcessRow> BuildFavoriteRows(
        MonitorSnapshot snapshot,
        IReadOnlyList<string> favoriteKeys,
        ProcessSortColumn column,
        bool descending,
        Func<string, bool> isCollapsed,
        Func<ProcessInfo, LeakFinding?>? leakLookup = null)
    {
        List<ProcessRow> rows = [with(capacity: Math.Max(4, favoriteKeys.Count * 2))];
        if (snapshot.Processes.Length == 0 || favoriteKeys.Count == 0) return rows;

        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < favoriteKeys.Count; i++)
        {
            string key = ProcessRule.NormalizeImage(favoriteKeys[i]);
            if (key.Length > 0) wanted.Add(key);
        }
        if (wanted.Count == 0) return rows;

        var grouped = new Dictionary<string, List<ProcessInfo>>(wanted.Count, StringComparer.OrdinalIgnoreCase);
        var processes = snapshot.Processes;
        for (int i = 0; i < processes.Length; i++)
        {
            ref readonly var p = ref processes[i];
            string key = ProcessRule.ImageKey(p);
            if (!wanted.Contains(key)) continue;
            if (!grouped.TryGetValue(key, out var list)) grouped[key] = list = new List<ProcessInfo>(4);
            list.Add(p);
        }
        if (grouped.Count == 0) return rows;

        List<AppCluster> clusters = [with(capacity: grouped.Count)];
        foreach (var pair in grouped)
        {
            var members = pair.Value.ToArray();
            Array.Sort(members, static (a, b) => a.Pid.CompareTo(b.Pid));
            clusters.Add(new AppCluster
            {
                Root = members[0],
                Members = members,
                Shown = members,
                Aggregate = Aggregate(members),
                Leak = FindFirstLeak(members, leakLookup),
            });
        }
        clusters.Sort(new AppClusterComparer(column, descending));
        for (int c = 0; c < clusters.Count; c++)
        {
            var cluster = clusters[c];
            string imageKey = ProcessRule.ImageKey(cluster.Root);
            string rowKey = "fav:" + imageKey;
            bool collapsed = cluster.Members.Length > 1 && isCollapsed(rowKey);
            rows.Add(MakeApplicationRow(cluster.Root, cluster.Members, cluster.Aggregate, rowKey, collapsed, snapshot.MemoryTotalBytes, cluster.Leak));
            if (collapsed) continue;
            for (int i = 0; i < cluster.Members.Length; i++)
            {
                var member = cluster.Members[i];
                if (member.Pid == cluster.Root.Pid) continue;
                rows.Add(MakeProcessRow(member, 1, snapshot.MemoryTotalBytes, leakLookup));
            }
        }
        return rows;
    }

    /// <summary>Favorite executable keys that have no process in the current snapshot, preserving favorite order.</summary>
    public static List<string> MissingFavoriteKeys(MonitorSnapshot snapshot, IReadOnlyList<string> favoriteKeys)
    {
        List<string> missing = [with(capacity: Math.Min(8, favoriteKeys.Count))];
        if (favoriteKeys.Count == 0) return missing;
        var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < snapshot.Processes.Length; i++)
        {
            string key = ProcessRule.ImageKey(snapshot.Processes[i]);
            if (key.Length > 0) running.Add(key);
        }
        for (int i = 0; i < favoriteKeys.Count; i++)
        {
            string key = ProcessRule.NormalizeImage(favoriteKeys[i]);
            if (key.Length == 0 || running.Contains(key)) continue;
            bool seen = false;
            for (int j = 0; j < missing.Count; j++)
                if (string.Equals(missing[j], key, StringComparison.OrdinalIgnoreCase)) { seen = true; break; }
            if (!seen) missing.Add(key);
        }
        return missing;
    }

    sealed class NodeComparer : IComparer<ProcessInfo>
    {
        readonly ProcessInfoComparer _inner;
        public NodeComparer(ProcessInfoComparer inner) => _inner = inner;
        public int Compare(ProcessInfo a, ProcessInfo b) => _inner.Compare(a, b);
    }

    /// <summary>Maps PID to its position in the snapshot array. Indexes avoid copying the large ProcessInfo struct into dictionaries.</summary>
    static Dictionary<int, int> Index(ProcessInfo[] processes, ProcessViewScratch? scratch = null)
    {
        var byPid = scratch?.ByPid ?? new Dictionary<int, int>(processes.Length);
        byPid.Clear();
        for (int i = 0; i < processes.Length; i++) byPid[processes[i].Pid] = i;
        return byPid;
    }

    static void BuildTreeRows(
        List<ProcessRow> rows,
        MonitorSnapshot snapshot,
        string? query,
        ProcessSortColumn column,
        bool descending,
        Func<ProcessInfo, LeakFinding?>? leakLookup)
    {
        var byPid = Index(snapshot.Processes);
        var parentOf = BuildParentIndex(snapshot.Processes, byPid);
        var children = new Dictionary<int, List<ProcessInfo>>(byPid.Count);
        List<ProcessInfo> roots = [with(capacity: Math.Max(4, snapshot.Processes.Length / 4))];
        for (int i = 0; i < snapshot.Processes.Length; i++)
        {
            var p = snapshot.Processes[i];
            int parentIndex = parentOf[i];
            if (parentIndex >= 0 && !CreatesCycle(i, parentOf))
            {
                int parentPid = snapshot.Processes[parentIndex].Pid;
                if (!children.TryGetValue(parentPid, out var list)) children[parentPid] = list = new List<ProcessInfo>();
                list.Add(p);
            }
            else
            {
                roots.Add(p);
            }
        }

        var comparer = new ProcessInfoComparer(column, descending);
        var nodeComparer = new NodeComparer(comparer);
        bool hasQuery = !string.IsNullOrWhiteSpace(query);
        var visited = new HashSet<int>();

        int Walk(ProcessInfo p, int depth)
        {
            if (depth > 16 || !visited.Add(p.Pid)) return 0;
            int included = hasQuery && Matches(p, query) ? 1 : 0;
            int insertAt = rows.Count;
            if (children.TryGetValue(p.Pid, out var kids))
            {
                kids.Sort(nodeComparer);
                for (int k = 0; k < kids.Count; k++)
                    included += Walk(kids[k], depth + 1);
            }
            if (!hasQuery || included > 0)
            {
                if (rows.Count == insertAt) rows.Add(MakeProcessRow(p, depth, snapshot.MemoryTotalBytes, leakLookup));
                else rows.Insert(insertAt, MakeProcessRow(p, depth, snapshot.MemoryTotalBytes, leakLookup));
            }
            return included;
        }

        roots.Sort(nodeComparer);
        for (int i = 0; i < roots.Count; i++) Walk(roots[i], 0);
    }

    static bool IsAncestorInCluster(int ancestorPid, int descendantPid, int rootPid,
        ProcessInfo[] processes, Dictionary<int, int> byPid, int[] parentOf)
    {
        if (!byPid.TryGetValue(descendantPid, out int cur)) return false;
        int rootIndex = rootPid > 0 && byPid.TryGetValue(rootPid, out int ri) ? ri : -1;
        for (int hop = 0; hop < 16; hop++)
        {
            int next = parentOf[cur];
            if (next < 0) return false;
            if (processes[next].Pid == ancestorPid) return true;
            if (cur == rootIndex || next == cur) return false;
            cur = next;
        }
        return false;
    }

    static bool IsValidParentEdge(int childIndex, int parentIndex, ProcessInfo[] processes)
    {
        if (childIndex == parentIndex) return false;
        ref readonly var child = ref processes[childIndex];
        ref readonly var parent = ref processes[parentIndex];
        if (child.ParentPid <= 0 || child.ParentPid != parent.Pid) return false;
        // Windows reuses PIDs: if the supposed parent was created after the child it cannot be the real parent.
        if (child.CreateTime100ns != 0 && parent.CreateTime100ns != 0 &&
            parent.CreateTime100ns > child.CreateTime100ns) return false;
        return true;
    }

    /// <summary>Maps each process index to a time-validated parent index, or -1 for roots/stale parent PIDs.</summary>
    static int[] BuildParentIndex(ProcessInfo[] processes, Dictionary<int, int> byPid, ProcessViewScratch? scratch = null)
    {
        var parentOf = scratch?.ParentOf ?? new int[processes.Length];
        if (parentOf.Length < processes.Length) Array.Resize(ref parentOf, processes.Length);
        if (scratch is not null) scratch.ParentOf = parentOf;
        for (int i = 0; i < processes.Length; i++)
        {
            parentOf[i] = -1;
            int parentPid = processes[i].ParentPid;
            if (parentPid <= 0 || parentPid == processes[i].Pid) continue;
            if (!byPid.TryGetValue(parentPid, out int parentIndex)) continue;
            if (IsValidParentEdge(i, parentIndex, processes)) parentOf[i] = parentIndex;
        }
        return parentOf;
    }

    static bool CreatesCycle(int index, int[] parentOf)
    {
        int cur = parentOf[index];
        for (int hop = 0; hop < 64 && cur >= 0; hop++)
        {
            if (cur == index) return true;
            cur = parentOf[cur];
        }
        return false;
    }

    static bool SameApplicationIdentity(in ProcessInfo a, in ProcessInfo b) =>
        string.Equals(ProcessRule.ImageKey(a), ProcessRule.ImageKey(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Cluster key per snapshot index: application root PID, or negative PID for standalone processes.</summary>
    static int[] ComputeClusterKeys(ProcessInfo[] processes, Dictionary<int, int> byPid) =>
        ComputeClusterKeys(processes, byPid, BuildParentIndex(processes, byPid));

    static int[] ComputeClusterKeys(ProcessInfo[] processes, Dictionary<int, int> byPid, int[] parentOf,
        ProcessViewScratch? scratch = null)
    {
        // An Application window process is its own application root unless its nearest Application ancestor
        // has the same executable identity (e.g. Chrome/msedge/Electron helpers). This prevents desktop shells
        // and launchers (Explorer, cmd, terminals) from absorbing every app they start into one huge cluster.
        // Background/system helpers attach to the nearest valid Application ancestor's cluster root instead.
        int n = processes.Length;
        var appRoot = scratch?.AppRoot ?? new int[n];
        var clusterOf = scratch?.ClusterOf ?? new int[n];
        if (appRoot.Length < n) Array.Resize(ref appRoot, n);
        if (clusterOf.Length < n) Array.Resize(ref clusterOf, n);
        if (scratch is not null) { scratch.AppRoot = appRoot; scratch.ClusterOf = clusterOf; }
        for (int i = 0; i < n; i++) appRoot[i] = processes[i].Category == ProcessCategory.Application ? -2 : -1;

        int ResolveApplicationRoot(int index)
        {
            if (appRoot[index] >= 0) return appRoot[index];
            if (appRoot[index] == -1) return -1;
            appRoot[index] = index; // cycle guard
            int cur = parentOf[index];
            for (int hop = 0; hop < 32 && cur >= 0; hop++)
            {
                ref readonly var ancestor = ref processes[cur];
                if (ancestor.Category == ProcessCategory.Application)
                {
                    if (SameApplicationIdentity(processes[index], ancestor))
                    {
                        int root = ResolveApplicationRoot(cur);
                        if (root >= 0) appRoot[index] = root;
                    }
                    break;
                }
                cur = parentOf[cur];
            }
            return appRoot[index];
        }

        for (int i = 0; i < n; i++)
            if (processes[i].Category == ProcessCategory.Application)
                clusterOf[i] = processes[ResolveApplicationRoot(i)].Pid;

        for (int i = 0; i < n; i++)
        {
            if (processes[i].Category == ProcessCategory.Application) continue;
            int root = 0;
            int cur = parentOf[i];
            for (int hop = 0; hop < 32 && cur >= 0; hop++)
            {
                if (processes[cur].Category == ProcessCategory.Application)
                {
                    root = clusterOf[cur] > 0 ? clusterOf[cur] : processes[cur].Pid;
                    break;
                }
                cur = parentOf[cur];
            }
            clusterOf[i] = root > 0 ? root : -processes[i].Pid;
        }
        return clusterOf;
    }

    /// <summary>
    /// Returns all processes belonging to the application cluster rooted at <paramref name="rootPid"/>, plus
    /// the aggregated memory/CPU values. Used by the detail panel so the application parent heading and its
    /// details report the same totals.
    /// </summary>
    public static bool TryGetApplicationCluster(
        MonitorSnapshot snapshot, int rootPid, out ProcessInfo[] members, out ProcessAggregate aggregate)
    {
        members = [];
        aggregate = default;
        var processes = snapshot.Processes;
        if (processes.Length == 0) return false;
        var byPid = Index(processes);
        if (!byPid.TryGetValue(rootPid, out int rootIndex) || processes[rootIndex].Category != ProcessCategory.Application) return false;
        var clusterOf = ComputeClusterKeys(processes, byPid);
        if (clusterOf[rootIndex] != rootPid) return false;
        List<ProcessInfo> list = [with(capacity: 8)];
        for (int i = 0; i < processes.Length; i++)
            if (clusterOf[i] == rootPid) list.Add(processes[i]);
        if (list.Count == 0) return false;
        members = list.ToArray();
        aggregate = Aggregate(members);
        return true;
    }

    internal sealed class AppCluster
    {
        public ProcessInfo Root;
        public ProcessInfo[] Members = [];
        public ProcessInfo[] Shown = [];
        public ProcessAggregate Aggregate;
        public LeakFinding? Leak;
    }

    readonly struct ClusterMemberComparer : IComparer<ProcessInfo>
    {
        readonly int _rootPid;
        readonly ProcessInfo[] _processes;
        readonly Dictionary<int, int> _byPid;
        readonly int[] _parentOf;
        readonly ProcessInfoComparer _inner;

        public ClusterMemberComparer(int rootPid, ProcessInfo[] processes, Dictionary<int, int> byPid, int[] parentOf, ProcessInfoComparer inner)
        {
            _rootPid = rootPid;
            _processes = processes;
            _byPid = byPid;
            _parentOf = parentOf;
            _inner = inner;
        }

        public int Compare(ProcessInfo a, ProcessInfo b)
        {
            if (a.Pid == _rootPid) return b.Pid == _rootPid ? 0 : -1;
            if (b.Pid == _rootPid) return 1;
            if (IsAncestorInCluster(a.Pid, b.Pid, _rootPid, _processes, _byPid, _parentOf)) return -1;
            if (IsAncestorInCluster(b.Pid, a.Pid, _rootPid, _processes, _byPid, _parentOf)) return 1;
            return _inner.Compare(a, b);
        }
    }

    readonly struct AppClusterComparer : IComparer<AppCluster>
    {
        readonly ProcessSortColumn _column;
        readonly bool _descending;
        public AppClusterComparer(ProcessSortColumn column, bool descending)
        {
            _column = column;
            _descending = descending;
        }

        public int Compare(AppCluster? x, AppCluster? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x is null) return -1;
            if (y is null) return 1;
            int c = _column switch
            {
                ProcessSortColumn.Pid => x.Root.Pid.CompareTo(y.Root.Pid),
                ProcessSortColumn.Cpu => x.Aggregate.CpuPercent.CompareTo(y.Aggregate.CpuPercent),
                ProcessSortColumn.Memory => x.Aggregate.PrivateWorkingSetBytes.CompareTo(y.Aggregate.PrivateWorkingSetBytes),
                ProcessSortColumn.Commit => x.Aggregate.CommitBytes.CompareTo(y.Aggregate.CommitBytes),
                ProcessSortColumn.DiskRead => x.Aggregate.DiskRead.CompareTo(y.Aggregate.DiskRead),
                ProcessSortColumn.DiskWrite => x.Aggregate.DiskWrite.CompareTo(y.Aggregate.DiskWrite),
                ProcessSortColumn.Gpu => x.Aggregate.GpuPercent.CompareTo(y.Aggregate.GpuPercent),
                ProcessSortColumn.Threads => x.Aggregate.Threads.CompareTo(y.Aggregate.Threads),
                ProcessSortColumn.Handles => x.Aggregate.Handles.CompareTo(y.Aggregate.Handles),
                ProcessSortColumn.Io => (x.Aggregate.DiskRead + x.Aggregate.DiskWrite + x.Aggregate.DiskOther)
                    .CompareTo(y.Aggregate.DiskRead + y.Aggregate.DiskWrite + y.Aggregate.DiskOther),
                ProcessSortColumn.Net => (x.Aggregate.NetRecv + x.Aggregate.NetSend)
                    .CompareTo(y.Aggregate.NetRecv + y.Aggregate.NetSend),
                ProcessSortColumn.Priority => Formatting.PriorityRank(x.Root.PriorityClass).CompareTo(Formatting.PriorityRank(y.Root.PriorityClass)),
                _ => string.Compare(x.Root.FriendlyName, y.Root.FriendlyName, StringComparison.CurrentCultureIgnoreCase),
            };
            if (c == 0)
            {
                c = string.Compare(x.Root.Meta.ExeName, y.Root.Meta.ExeName, StringComparison.OrdinalIgnoreCase);
                if (c == 0) c = x.Root.Pid.CompareTo(y.Root.Pid);
            }
            return _descending ? -c : c;
        }
    }

    static void BuildApplicationRows(
        List<ProcessRow> rows,
        MonitorSnapshot snapshot,
        string? query,
        ProcessSortColumn column,
        bool descending,
        Func<string, bool> isCollapsed,
        Func<ProcessInfo, LeakFinding?>? leakLookup,
        ProcessViewScratch scratch)
    {
        var processes = snapshot.Processes;
        var byPid = Index(processes, scratch);
        var parentOf = BuildParentIndex(processes, byPid, scratch);
        var comparer = new ProcessInfoComparer(column, descending);
        var nodeComparer = new NodeComparer(comparer);
        bool hasQuery = !string.IsNullOrWhiteSpace(query);
        var clusterOf = ComputeClusterKeys(processes, byPid, parentOf, scratch);

        // depth relative to the Application root (capped for stable compact indentation)
        int ClusterDepth(in ProcessInfo p, int appRoot)
        {
            if (appRoot <= 0 || p.Pid == appRoot) return 0;
            if (!byPid.TryGetValue(p.Pid, out int cur) || !byPid.TryGetValue(appRoot, out int rootIndex)) return 0;
            int depth = 0;
            for (int hop = 0; hop < 16 && cur != rootIndex; hop++)
            {
                int next = parentOf[cur];
                if (next < 0) break;
                cur = next;
                depth++;
            }
            return Math.Min(Math.Max(depth, 1), 3);
        }

        // Only positive cluster keys (application subtrees) need member lists; standalone processes do not
        // allocate per-process cluster lists at all. Reuse the scratch dictionary/lists across samples.
        var clusterMembers = scratch.ClusterMembers;
        foreach (var pair in clusterMembers)
        {
            pair.Value.Clear();
            scratch.ClusterListPool.Push(pair.Value);
        }
        clusterMembers.Clear();
        for (int i = 0; i < processes.Length; i++)
        {
            int key = clusterOf[i];
            if (key <= 0) continue;
            if (!clusterMembers.TryGetValue(key, out var list))
            {
                list = scratch.ClusterListPool.Count > 0 ? scratch.ClusterListPool.Pop() : new List<int>(4);
                clusterMembers[key] = list;
            }
            list.Add(i);
        }

        var appClusters = scratch.AppClusters;
        appClusters.Clear();
        int visibleRowTotal = 0;
        for (int i = 0; i < processes.Length; i++)
        {
            ref readonly var p = ref processes[i];
            if (p.Category != ProcessCategory.Application || clusterOf[i] != p.Pid) continue;
            ProcessInfo[] members;
            if (clusterMembers.TryGetValue(p.Pid, out var positions))
            {
                members = new ProcessInfo[positions.Count];
                for (int k = 0; k < positions.Count; k++) members[k] = processes[positions[k]];
            }
            else
            {
                members = [p];
            }
            var aggregate = Aggregate(members);
            // Parent row always shows the full application size, even while collapsed or filtered.
            LeakFinding? parentLeak = FindFirstLeak(members, leakLookup);

            // Visibility under search: always keep the application parent as context for matching children;
            // if neither the root nor any child matches, the cluster is hidden.
            ProcessInfo[] shown;
            if (hasQuery)
            {
                bool rootMatches = Matches(p, query);
                var visible = new ProcessInfo[members.Length];
                int visibleCount = 0;
                visible[visibleCount++] = p;
                bool anyChild = false;
                for (int k = 0; k < members.Length; k++)
                {
                    var m = members[k];
                    if (m.Pid == p.Pid) continue;
                    if (Matches(m, query))
                    {
                        visible[visibleCount++] = m;
                        anyChild = true;
                    }
                }
                if (!rootMatches && !anyChild) continue;
                if (visibleCount != visible.Length) Array.Resize(ref visible, visibleCount);
                shown = visible;
            }
            else
            {
                // Without a search filter every member is shown: sort the member array in place (root first)
                // instead of allocating a duplicate VisibleMembers list of ProcessInfo structs.
                shown = members;
            }
            if (shown.Length > 1)
                Array.Sort(shown, new ClusterMemberComparer(p.Pid, processes, byPid, parentOf, comparer));
            visibleRowTotal += shown.Length;
            var cluster = scratch.AppClusterPool.Count > 0 ? scratch.AppClusterPool.Pop() : new AppCluster();
            cluster.Root = p;
            cluster.Members = members;
            cluster.Shown = shown;
            cluster.Aggregate = aggregate;
            cluster.Leak = parentLeak;
            appClusters.Add(cluster);
        }
        foreach (var pair in clusterMembers)
        {
            pair.Value.Clear();
            scratch.ClusterListPool.Push(pair.Value);
        }
        clusterMembers.Clear();

        // Global sorting in Applications view must use the aggregated application values (especially memory)
        // rather than the root process's own counters, otherwise a multi-process app appears artificially small.
        appClusters.Sort(new AppClusterComparer(column, descending));

        var appRows = scratch.AppRows;
        appRows.Clear();
        int appCount = 0;
        ProcessAggregate appAggregate = default;
        LeakFinding? appLeak = null;

        foreach (var cluster in appClusters)
        {
            var root = cluster.Root;
            var members = cluster.Members;
            var aggregate = cluster.Aggregate;
            appCount += aggregate.Count;
            appAggregate = new ProcessAggregate(
                appAggregate.Count + aggregate.Count,
                appAggregate.CpuPercent + aggregate.CpuPercent,
                appAggregate.GpuPercent + aggregate.GpuPercent,
                appAggregate.PrivateWorkingSetBytes + aggregate.PrivateWorkingSetBytes,
                appAggregate.CommitBytes + aggregate.CommitBytes,
                appAggregate.WorkingSetBytes + aggregate.WorkingSetBytes,
                appAggregate.DiskRead + aggregate.DiskRead,
                appAggregate.DiskWrite + aggregate.DiskWrite,
                appAggregate.Threads + aggregate.Threads,
                appAggregate.Handles + aggregate.Handles,
                appAggregate.DiskOther + aggregate.DiskOther,
                appAggregate.NetRecv + aggregate.NetRecv,
                appAggregate.NetSend + aggregate.NetSend);

            appLeak ??= cluster.Leak;
            string appKey = $"app:{root.Pid}";
            bool collapsed = !hasQuery && isCollapsed(appKey);

            if (isCollapsed("group:app")) continue;

            appRows.Add(MakeApplicationRow(root, members, aggregate, appKey, collapsed, snapshot.MemoryTotalBytes, cluster.Leak));
            if (collapsed) continue;

            var shown = cluster.Shown;
            for (int i = 0; i < shown.Length; i++)
            {
                if (shown[i].Pid == root.Pid) continue;
                appRows.Add(MakeProcessRow(shown[i], ClusterDepth(shown[i], root.Pid), snapshot.MemoryTotalBytes, leakLookup));
            }
        }
        for (int i = 0; i < appClusters.Count; i++)
        {
            var cluster = appClusters[i];
            cluster.Members = [];
            cluster.Shown = [];
            scratch.AppClusterPool.Push(cluster);
        }
        appClusters.Clear();

        if (appCount > 0)
        {
            rows.Add(MakeGroupRow("group:app", "应用", ProcessCategory.Application, 0, isCollapsed("group:app"),
                appCount, appAggregate.CpuPercent, appAggregate.GpuPercent, appAggregate.PrivateWorkingSetBytes,
                appAggregate.CommitBytes, appAggregate.WorkingSetBytes, appAggregate.DiskRead, appAggregate.DiskWrite,
                snapshot.MemoryTotalBytes, null, appLeak,
                appAggregate.DiskOther, appAggregate.NetRecv, appAggregate.NetSend));
            rows.AddRange(appRows);
        }
        appRows.Clear();

        // Background and System groups contain only standalone roots; descendants of apps are shown inside their app cluster.
        AddStandaloneGroup(rows, snapshot, query, nodeComparer, isCollapsed, ProcessCategory.Background, clusterOf, "group:bg", "后台进程", leakLookup);
        AddStandaloneGroup(rows, snapshot, query, nodeComparer, isCollapsed, ProcessCategory.System, clusterOf, "group:sys", "Windows 系统进程", leakLookup);
    }

    static LeakFinding? FindFirstLeak(ProcessInfo[] members, Func<ProcessInfo, LeakFinding?>? leakLookup)
    {
        if (leakLookup is null) return null;
        for (int i = 0; i < members.Length; i++)
        {
            var leak = leakLookup(members[i]);
            if (leak is not null) return leak;
        }
        return null;
    }

    static void AddStandaloneGroup(
        List<ProcessRow> rows,
        MonitorSnapshot snapshot,
        string? query,
        IComparer<ProcessInfo> comparer,
        Func<string, bool> isCollapsed,
        ProcessCategory category,
        int[] clusterOf,
        string key,
        string title,
        Func<ProcessInfo, LeakFinding?>? leakLookup)
    {
        var processes = snapshot.Processes;
        bool hasQuery = !string.IsNullOrWhiteSpace(query);
        int count = 0;
        for (int i = 0; i < processes.Length; i++)
        {
            ref readonly var p = ref processes[i];
            if (p.Category != category) continue;
            if (clusterOf[i] > 0) continue; // already shown inside an Application cluster
            if (hasQuery && !Matches(p, query)) continue;
            count++;
        }
        if (count == 0) return;
        var members = new ProcessInfo[count];
        int n = 0;
        for (int i = 0; i < processes.Length; i++)
        {
            ref readonly var p = ref processes[i];
            if (p.Category != category) continue;
            if (clusterOf[i] > 0) continue;
            if (hasQuery && !Matches(p, query)) continue;
            members[n++] = p;
        }
        Array.Sort(members, comparer);
        var aggregate = Aggregate(members);
        bool collapsed = isCollapsed(key);
        rows.Add(MakeGroupRow(key, title, category, 0, collapsed, count, aggregate.CpuPercent, aggregate.GpuPercent,
            aggregate.PrivateWorkingSetBytes, aggregate.CommitBytes, aggregate.WorkingSetBytes, aggregate.DiskRead, aggregate.DiskWrite,
            snapshot.MemoryTotalBytes, members, FindFirstLeak(members, leakLookup),
            aggregate.DiskOther, aggregate.NetRecv, aggregate.NetSend));
        if (collapsed) return;
        for (int i = 0; i < members.Length; i++)
            rows.Add(MakeProcessRow(members[i], 0, snapshot.MemoryTotalBytes, leakLookup));
    }

    static ProcessRow MakeProcessRow(in ProcessInfo p, int depth, long totalMemory, Func<ProcessInfo, LeakFinding?>? leakLookup)
    {
        long memory = p.EffectivePrivateWorkingSetBytes;
        return new ProcessRow
        {
            Kind = ProcessRowKind.Process,
            Key = $"proc:{p.Pid}",
            Title = p.FriendlyName,
            Depth = depth,
            Process = p,
            CpuPercent = p.CpuPercent,
            GpuPercent = p.GpuPercent,
            MemoryBytes = memory,
            MemoryPercent = totalMemory > 0 ? memory * 100.0 / totalMemory : 0,
            CommitBytes = p.CommitBytes,
            WorkingSetBytes = p.WorkingSetBytes,
            DiskRead = p.DiskReadBytesPerSec,
            DiskWrite = p.DiskWriteBytesPerSec,
            DiskOther = p.DiskOtherBytesPerSec,
            NetRecv = p.NetRecvBytesPerSec,
            NetSend = p.NetSendBytesPerSec,
            Threads = p.Threads,
            Handles = p.Handles,
            Leak = leakLookup?.Invoke(p),
        };
    }

    static ProcessRow MakeApplicationRow(
        in ProcessInfo root,
        ProcessInfo[] members,
        in ProcessAggregate aggregate,
        string appKey,
        bool collapsed,
        long totalMemory,
        LeakFinding? leak)
    {
        return new ProcessRow
        {
            Kind = ProcessRowKind.Process,
            Key = appKey,
            Title = root.FriendlyName,
            Depth = 0,
            Process = root,
            IsApplicationRoot = true,
            HasChildren = members.Length > 1,
            Collapsed = collapsed,
            Count = members.Length,
            MemberCount = members.Length,
            Members = members,
            CpuPercent = aggregate.CpuPercent,
            GpuPercent = aggregate.GpuPercent,
            MemoryBytes = aggregate.PrivateWorkingSetBytes,
            MemoryPercent = totalMemory > 0 ? aggregate.PrivateWorkingSetBytes * 100.0 / totalMemory : 0,
            CommitBytes = aggregate.CommitBytes,
            WorkingSetBytes = aggregate.WorkingSetBytes,
            DiskRead = aggregate.DiskRead,
            DiskWrite = aggregate.DiskWrite,
            DiskOther = aggregate.DiskOther,
            NetRecv = aggregate.NetRecv,
            NetSend = aggregate.NetSend,
            Threads = aggregate.Threads,
            Handles = aggregate.Handles,
            Leak = leak,
        };
    }

    static ProcessRow MakeGroupRow(
        string key,
        string title,
        ProcessCategory category,
        int depth,
        bool collapsed,
        int count,
        double cpu,
        double gpu,
        long memory,
        long commit,
        long workingSet,
        double read,
        double write,
        long totalMemory,
        ProcessInfo[]? members,
        LeakFinding? leak,
        double diskOther = 0,
        double netRecv = 0,
        double netSend = 0)
    {
        return new ProcessRow
        {
            Kind = ProcessRowKind.Group,
            Key = key,
            Title = title,
            Category = category,
            Depth = depth,
            Collapsed = collapsed,
            Count = count,
            MemberCount = count,
            CpuPercent = cpu,
            GpuPercent = gpu,
            MemoryBytes = memory,
            MemoryPercent = totalMemory > 0 ? memory * 100.0 / totalMemory : 0,
            CommitBytes = commit,
            WorkingSetBytes = workingSet,
            DiskRead = read,
            DiskWrite = write,
            DiskOther = diskOther,
            NetRecv = netRecv,
            NetSend = netSend,
            Members = members ?? [],
            Leak = leak,
        };
    }
}
