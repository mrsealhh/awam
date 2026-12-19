using System;
using System.Collections.Generic;
using System.Linq;
using Awam.App;
using Awam.Core;

namespace Awam.Tests;

public class ViewLogicTests
{
    static ProcessInfo P(int pid, int parent, string name, ProcessCategory cat, double cpu = 1, long memMb = 100, int threads = 5, double gpu = 0)
    {
        var meta = ProcessCatalog.Get(name);
        long fullWs = memMb * 1048576L;
        long commit = (long)(fullWs * 0.92);
        long privateWs = (long)(fullWs * 0.76);
        return new ProcessInfo(pid, parent, 1, name, meta, cat, cpu, fullWs, commit, 0, 0, threads, 10, 0x20, 0, gpu, privateWs);
    }

    static MonitorSnapshot Snapshot(params ProcessInfo[] procs) => new()
    {
        IsEmpty = false,
        Processes = procs,
        MemoryTotalBytes = 32L * 1024 * 1024 * 1024,
        TotalProcesses = procs.Length,
    };

    static MonitorSnapshot SampleTree() => Snapshot(
        P(100, 0, "explorer", ProcessCategory.Application, 0.5, 200),
        P(200, 0, "chrome", ProcessCategory.Application, 8, 1000),
        P(201, 200, "chrome", ProcessCategory.Application, 2, 100),
        P(202, 201, "chrome", ProcessCategory.Application, 0.5, 50),
        P(300, 0, "pwsh", ProcessCategory.Application, 1, 80),
        P(301, 300, "node", ProcessCategory.Application, 1.5, 120),
        P(400, 0, "steam", ProcessCategory.Background, 0.5, 300),
        P(401, 400, "updater", ProcessCategory.Background, 0.1, 20),
        P(4, 0, "System", ProcessCategory.System, 1.0, 0),
        P(500, 4, "svchost", ProcessCategory.System, 0.2, 30));

    [Fact]
    public void ListView_SortsByCpuDescending_AndFiltersByNameOrPid()
    {
        var snap = SampleTree();
        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.List, null, ProcessSortColumn.Cpu, descending: true, static _ => false);
        Assert.Equal(10, rows.Count);
        Assert.Equal(200, rows[0].Process.Pid);
        Assert.All(rows, r => Assert.False(r.IsGroup));

        var filtered = ProcessViewLogic.BuildRows(snap, ProcessViewMode.List, "chrome", ProcessSortColumn.Name, descending: false, static _ => false);
        Assert.Equal(3, filtered.Count);
        Assert.All(filtered, r => Assert.Equal("chrome", r.Process.Name));

        var byPid = ProcessViewLogic.BuildRows(snap, ProcessViewMode.List, "301", ProcessSortColumn.Name, false, static _ => false);
        Assert.Single(byPid);
        Assert.Equal(301, byPid[0].Process.Pid);
    }

    [Fact]
    public void ListView_PidTakesPrecedenceOverNameSubstring()
    {
        var snap = SampleTree();
        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.List, "4", ProcessSortColumn.Name, false, static _ => false);
        Assert.Single(rows);
        Assert.Equal(4, rows[0].Process.Pid);
    }

    [Fact]
    public void ApplicationsView_GroupsDescendantsUnderTopLevelAppRoot()
    {
        var snap = SampleTree();
        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, null, ProcessSortColumn.Name, false, static _ => false);

        // App roots = explorer, chrome, pwsh, node (node has a visible window of its own and a different exe),
        // and chrome's same-executable visible descendants join chrome's cluster.
        var roots = rows.Where(r => !r.IsGroup && r.Depth == 0).Select(r => r.Process.Pid).ToList();
        Assert.Contains(200, roots);
        Assert.Contains(300, roots);
        Assert.Contains(301, roots);
        Assert.DoesNotContain(201, roots);
        Assert.Contains(rows, r => r.Process.Pid == 301 && r.Depth == 0 && r.IsApplicationRoot);
        Assert.Contains(rows, r => r.Process.Pid == 201 && r.Depth == 1);
        Assert.Contains(rows, r => r.Process.Pid == 202 && r.Depth == 2);
        // Parent must precede its child inside an app cluster even if the child sorts earlier by name.
        int parentIndex = rows.FindIndex(r => !r.IsGroup && r.Process.Pid == 200);
        int childIndex = rows.FindIndex(r => !r.IsGroup && r.Process.Pid == 201);
        Assert.True(parentIndex >= 0 && childIndex > parentIndex);

        var appGroup = rows.First(r => r.IsGroup && r.Key == "group:app");
        Assert.Equal(6, appGroup.Count); // explorer + chrome(3) + pwsh + node
        Assert.Equal(0, rows.Count(r => r.Process.Pid == 300 && r.IsGroup));

        var bg = rows.First(r => r.IsGroup && r.Key == "group:bg");
        Assert.Equal(2, bg.Count); // steam + updater flat, not only the root
        Assert.Contains(rows, r => r.Process.Pid == 401 && r.Depth == 0);
        var sys = rows.First(r => r.IsGroup && r.Key == "group:sys");
        Assert.Equal(2, sys.Count);
        Assert.Equal(2, rows.Count(r => !r.IsGroup && r.Process.Category == ProcessCategory.System && (r.Process.Pid == 4 || r.Process.Pid == 500)));
    }

    [Fact]
    public void ApplicationsView_CollapsedGroupsHideChildren_AndSystemGroupCollapses()
    {
        var snap = SampleTree();
        var collapsed = new HashSet<string> { "group:app", "group:bg", "group:sys" };
        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, null, ProcessSortColumn.Name, false, collapsed.Contains);
        Assert.Equal(3, rows.Count);
        Assert.All(rows, r => Assert.True(r.IsGroup));
        Assert.All(rows, r => Assert.True(r.Collapsed));
        Assert.DoesNotContain(rows, r => !r.IsGroup);
    }

    [Fact]
    public void ApplicationsView_FilterKeepsAppContextRootWhenChildMatches()
    {
        var snap = SampleTree();
        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, "node", ProcessSortColumn.Name, false, static _ => false);
        // node is its own visible-window application now (pwsh/node are separate app roots), so filtering
        // for node no longer drags pwsh in as a parent; the remaining sample covers the standalone cluster.
        Assert.Contains(rows, r => r.Process.Pid == 301);
        Assert.DoesNotContain(rows, r => r.Process.Pid == 300);
        Assert.DoesNotContain(rows, r => r.Process.Pid == 200 || r.Process.Pid == 201);
        var appGroup = rows.First(r => r.IsGroup && r.Key == "group:app");
        Assert.Equal(1, appGroup.Count);

        // Filtering for a chrome child still keeps the chrome application context root.
        var chromeFiltered = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, "201", ProcessSortColumn.Name, false, static _ => false);
        Assert.Contains(chromeFiltered, r => r.Process.Pid == 200);
        Assert.Contains(chromeFiltered, r => r.Process.Pid == 201);
        Assert.DoesNotContain(chromeFiltered, r => r.Process.Pid == 202);
    }

    [Fact]
    public void ApplicationsView_FilterOnBackgroundChild_DoesNotPullItsRoot()
    {
        var snap = SampleTree();
        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, "updater", ProcessSortColumn.Name, false, static _ => false);
        var bg = rows.First(r => r.IsGroup && r.Key == "group:bg");
        Assert.Equal(1, bg.Count);
        Assert.Contains(rows, r => r.Process.Pid == 401);
        Assert.DoesNotContain(rows, r => r.Process.Pid == 400 || r.Process.Pid == 4);
    }

    [Fact]
    public void TreeView_IndentsChildren_AndKeepsAncestorsForMatches()
    {
        var snap = SampleTree();
        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Tree, null, ProcessSortColumn.Name, false, static _ => false);
        Assert.Equal(10, rows.Count);
        var chrome = rows.First(r => r.Process.Pid == 200);
        var chromeChild = rows.First(r => r.Process.Pid == 201);
        var chromeGrandchild = rows.First(r => r.Process.Pid == 202);
        Assert.Equal(0, chrome.Depth);
        Assert.Equal(1, chromeChild.Depth);
        Assert.Equal(2, chromeGrandchild.Depth);
        Assert.True(rows.IndexOf(chrome) < rows.IndexOf(chromeChild));
        Assert.True(rows.IndexOf(chromeChild) < rows.IndexOf(chromeGrandchild));

        var filtered = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Tree, "node", ProcessSortColumn.Name, false, static _ => false);
        Assert.Contains(filtered, r => r.Process.Pid == 300);
        Assert.Contains(filtered, r => r.Process.Pid == 301);
        Assert.DoesNotContain(filtered, r => r.Process.Pid == 200);
    }

    [Fact]
    public void TreeView_HandlesCyclesWithoutInfiniteRecursion()
    {
        var meta = ProcessCatalog.Get("loop");
        var a = new ProcessInfo(1, 2, 1, "loop", meta, ProcessCategory.Background, 1, 1, 1, 0, 0, 1, 1, 0x20, 0);
        var b = new ProcessInfo(2, 1, 1, "loop", meta, ProcessCategory.Background, 1, 1, 1, 0, 0, 1, 1, 0x20, 0);
        var rows = ProcessViewLogic.BuildRows(Snapshot(a, b), ProcessViewMode.Tree, null, ProcessSortColumn.Name, false, static _ => false);
        Assert.Equal(2, rows.Count);

        var apps = ProcessViewLogic.BuildRows(Snapshot(a, b), ProcessViewMode.Applications, null, ProcessSortColumn.Name, false, static _ => false);
        Assert.Equal(2, apps.Count(r => !r.IsGroup));
    }

    [Fact]
    public void GpuColumn_SortsDescending_AndClusterAggregatesGpu()
    {
        var meta = ProcessCatalog.Get("renderer");
        var a = new ProcessInfo(1, 0, 1, "renderer", meta, ProcessCategory.Application, 1, 100, 50, 0, 0, 1, 1, 0x20, 0, 4.5);
        var b = new ProcessInfo(2, 1, 1, "renderer", meta, ProcessCategory.Application, 1, 100, 50, 0, 0, 1, 1, 0x20, 0, 19.5);
        var c = new ProcessInfo(3, 0, 1, "other", meta, ProcessCategory.Background, 1, 100, 50, 0, 0, 1, 1, 0x20, 0, 7.0);
        var snap = Snapshot(a, b, c);
        var list = ProcessViewLogic.BuildRows(snap, ProcessViewMode.List, null, ProcessSortColumn.Gpu, descending: true, static _ => false);
        Assert.Equal(2, list[0].Process.Pid);
        Assert.Equal(19.5, list[0].GpuPercent);
        Assert.Equal(3, list[1].Process.Pid);
        var apps = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, null, ProcessSortColumn.Name, false, static _ => false);
        var group = apps.First(r => r.IsGroup && r.Key == "group:app");
        Assert.Equal(24.0, group.GpuPercent, 6);
        Assert.Contains(apps, r => r.Process.Pid == 2 && r.GpuPercent == 19.5 && r.Depth == 1);
    }

    [Fact]
    public void GroupTotals_MatchApplicationParentAggregates()
    {
        var snap = SampleTree();
        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, null, ProcessSortColumn.Name, false, static _ => false);
        var appIndex = rows.FindIndex(r => r.IsGroup && r.Key == "group:app");
        var appGroup = rows[appIndex];
        var groupRows = new List<ProcessRow>();
        for (int i = appIndex + 1; i < rows.Count && !rows[i].IsGroup; i++) groupRows.Add(rows[i]);
        var parents = groupRows.FindAll(r => r.IsApplicationRoot);
        Assert.Equal(6, parents.Sum(p => p.MemberCount));
        Assert.Equal(parents.Sum(p => p.CpuPercent), appGroup.CpuPercent, 6);
        // The application parent rows already carry the aggregated subtree sums, while child rows are
        // individual processes; summing every displayed row would double-count children.
        Assert.Equal(parents.Sum(p => p.MemoryBytes), appGroup.MemoryBytes);
        Assert.Equal(parents.Sum(p => p.CommitBytes), appGroup.CommitBytes);
    }

    [Fact]
    public void ApplicationsView_ParentRowShowsAggregatedPrivateWorkingSet_AndSortsByRealAppSize()
    {
        var snap = SampleTree();
        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, null, ProcessSortColumn.Memory, descending: true, static _ => false);
        var firstApp = rows.First(r => !r.IsGroup);
        Assert.True(firstApp.IsApplicationRoot);
        Assert.Equal(200, firstApp.Process.Pid); // chrome cluster 1150 MB > explorer 200 MB > pwsh/node 200 MB
        Assert.Equal(3, firstApp.MemberCount);
        Assert.True(firstApp.HasChildren);
        var chromeMembers = snap.Processes.Where(p => p.Pid is 200 or 201 or 202).ToArray();
        Assert.Equal(chromeMembers.Sum(p => p.EffectivePrivateWorkingSetBytes), firstApp.MemoryBytes);
        Assert.Equal(chromeMembers.Sum(p => p.CommitBytes), firstApp.CommitBytes);
        Assert.True(firstApp.MemoryBytes < chromeMembers.Sum(p => p.WorkingSetBytes)); // not full working set
        // Child rows still display individual memory values.
        var child = rows.First(r => !r.IsGroup && r.Process.Pid == 201);
        Assert.Equal(snap.FindProcess(201)!.Value.EffectivePrivateWorkingSetBytes, child.MemoryBytes);
        Assert.Equal(1, child.MemberCount);
    }

    [Fact]
    public void ApplicationsView_CollapsedAppParent_HidesChildrenButKeepsAggregateMemory()
    {
        var snap = SampleTree();
        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, null, ProcessSortColumn.Name, false,
            static key => key == "app:200");
        var root = rows.First(r => !r.IsGroup && r.Process.Pid == 200);
        Assert.True(root.IsApplicationRoot);
        Assert.True(root.Collapsed);
        Assert.True(root.HasChildren);
        Assert.Equal(3, root.MemberCount);
        Assert.DoesNotContain(rows, r => !r.IsGroup && (r.Process.Pid == 201 || r.Process.Pid == 202));
        var chromeMembers = snap.Processes.Where(p => p.Pid is 200 or 201 or 202).ToArray();
        Assert.Equal(chromeMembers.Sum(p => p.EffectivePrivateWorkingSetBytes), root.MemoryBytes);
    }

    static ProcessInfo PT(int pid, int parent, string name, ProcessCategory cat, long createTime, long privateWsMb = 100)
    {
        var meta = ProcessCatalog.Get(name);
        long privateWs = privateWsMb * 1048576L;
        long commit = (long)(privateWs * 1.2);
        long fullWs = (long)(privateWs * 1.35);
        return new ProcessInfo(pid, parent, 1, name, meta, cat, 1, fullWs, commit, 0, 0, 5, 10, 0x20, createTime, 0, privateWs);
    }

    [Fact]
    public void ApplicationsView_SeparatesShellLaunchedApps_AndAttachesHelpersToNearestAppRoot()
    {
        var snap = Snapshot(
            PT(100, 0, "explorer", ProcessCategory.Application, 1000, 200),
            PT(200, 100, "QQ", ProcessCategory.Application, 2000, 400),
            PT(201, 200, "QQHelper", ProcessCategory.Background, 2500, 50),
            PT(300, 100, "octopus", ProcessCategory.Application, 3000, 800),
            PT(400, 100, "WindowsTerminal", ProcessCategory.Application, 4000, 100),
            PT(401, 400, "pwsh", ProcessCategory.Background, 4500, 50),
            PT(402, 401, "node", ProcessCategory.Background, 5000, 120));

        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, null, ProcessSortColumn.Name, false, static _ => false);
        var appRoots = rows.Where(r => !r.IsGroup && r.IsApplicationRoot).Select(r => r.Process.Pid).ToHashSet();
        Assert.Equal(new HashSet<int> { 100, 200, 300, 400 }, appRoots);
        Assert.DoesNotContain(rows, r => r.Process.Pid is 201 or 401 or 402 && r.IsApplicationRoot);

        var explorer = rows.Single(r => r.Process.Pid == 100 && r.IsApplicationRoot);
        Assert.Equal(1, explorer.MemberCount);
        Assert.Equal(PT(100, 0, "explorer", ProcessCategory.Application, 1000, 200).EffectivePrivateWorkingSetBytes, explorer.MemoryBytes);

        var qq = rows.Single(r => r.Process.Pid == 200 && r.IsApplicationRoot);
        Assert.Equal(2, qq.MemberCount);
        Assert.Equal((400L + 50L) * 1048576L, qq.MemoryBytes);
        Assert.Contains(rows, r => r.Process.Pid == 201 && !r.IsApplicationRoot && r.Process.Category == ProcessCategory.Background);

        var terminal = rows.Single(r => r.Process.Pid == 400 && r.IsApplicationRoot);
        Assert.Equal(3, terminal.MemberCount);
        Assert.Equal((100L + 50L + 120L) * 1048576L, terminal.MemoryBytes);
        Assert.Contains(rows, r => r.Process.Pid == 402 && !r.IsApplicationRoot);

        Assert.True(ProcessViewLogic.TryGetApplicationCluster(snap, 100, out var explorerMembers, out _));
        Assert.Equal(100, Assert.Single(explorerMembers).Pid);
        Assert.True(ProcessViewLogic.TryGetApplicationCluster(snap, 400, out var terminalMembers, out var terminalAggregate));
        Assert.Equal(new[] { 400, 401, 402 }, terminalMembers.Select(p => p.Pid).OrderBy(pid => pid).ToArray());
        Assert.Equal((100L + 50L + 120L) * 1048576L, terminalAggregate.PrivateWorkingSetBytes);
    }

    [Fact]
    public void ApplicationsView_RejectsStaleParentPidFromReuse_ByCreateTime()
    {
        // Windows reuses PIDs: these orphans were created while PID 500 belonged to an earlier (now exited)
        // launcher; the current explorer.exe with PID 500 was created later and must not adopt them.
        var snap = Snapshot(
            PT(500, 0, "explorer", ProcessCategory.Application, 5000, 300),
            PT(600, 500, "QQ", ProcessCategory.Application, 1000, 700),
            PT(601, 500, "orphanHelper", ProcessCategory.Background, 900, 40));
        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, null, ProcessSortColumn.Name, false, static _ => false);
        var explorer = rows.Single(r => r.Process.Pid == 500 && r.IsApplicationRoot);
        var qq = rows.Single(r => r.Process.Pid == 600 && r.IsApplicationRoot);
        Assert.Equal(1, explorer.MemberCount);
        Assert.Equal(300L * 1048576L, explorer.MemoryBytes);
        Assert.Equal(1, qq.MemberCount);
        Assert.Equal(700L * 1048576L, qq.MemoryBytes);
        var bg = rows.Single(r => r.IsGroup && r.Key == "group:bg");
        Assert.Equal(1, bg.Count);
        Assert.Contains(rows, r => r.Process.Pid == 601 && !r.IsApplicationRoot);
        Assert.True(ProcessViewLogic.TryGetApplicationCluster(snap, 500, out var members, out _));
        Assert.Equal(500, Assert.Single(members).Pid);

        var tree = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Tree, null, ProcessSortColumn.Name, false, static _ => false);
        Assert.All(tree, r => Assert.Equal(0, r.Depth));
    }

    [Fact]
    public void ApplicationsView_ParentAggregate_EqualsRootSelfPlusChildrenRows()
    {
        var snap = SampleTree();
        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, null, ProcessSortColumn.Memory, true, static _ => false);
        var chromeRoot = rows.First(r => !r.IsGroup && r.Process.Pid == 200 && r.IsApplicationRoot);
        var chromeChildren = rows.Where(r => !r.IsGroup && !r.IsApplicationRoot &&
            (r.Process.Pid == 201 || r.Process.Pid == 202)).ToArray();
        Assert.Equal(2, chromeChildren.Length);
        long self = chromeRoot.Process.EffectivePrivateWorkingSetBytes;
        Assert.Equal(chromeRoot.MemoryBytes, self + chromeChildren.Sum(r => r.MemoryBytes));
        Assert.Equal(3, chromeRoot.MemberCount); // root + two children; aggregate includes the root itself

        // Tooltip helper used by the process table must show the exact self/children breakdown.
        string tip = ProcessPage.BuildApplicationMemoryTip(chromeRoot);
        Assert.Contains("主进程自身", tip);
        Assert.Contains("其余 2 个子进程合计", tip);
    }

    [Fact]
    public void MemoryColumn_UsesPrivateWorkingSet_NotFullWorkingSet()
    {
        var meta = ProcessCatalog.Get("memtest");
        var a = new ProcessInfo(1, 0, 1, "memtest", meta, ProcessCategory.Application, 1, 1000, 800, 0, 0, 1, 1, 0x20, 0, 0, 400);
        var b = new ProcessInfo(2, 1, 1, "memtest", meta, ProcessCategory.Application, 2, 500, 420, 0, 0, 1, 1, 0x20, 0, 0, 200);
        var snap = Snapshot(a, b);
        var list = ProcessViewLogic.BuildRows(snap, ProcessViewMode.List, null, ProcessSortColumn.Name, false, static _ => false);
        Assert.Equal(400, list[0].MemoryBytes);
        Assert.Equal(800, list[0].CommitBytes);
        Assert.Equal(1000, list[0].WorkingSetBytes);
        var apps = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, null, ProcessSortColumn.Memory, true, static _ => false);
        var parent = apps.First(r => r.IsApplicationRoot);
        Assert.Equal(600, parent.MemoryBytes);
        Assert.Equal(1220, parent.CommitBytes);
        Assert.Equal(1500, parent.WorkingSetBytes);
        Assert.Equal(2, parent.MemberCount);
    }
}
