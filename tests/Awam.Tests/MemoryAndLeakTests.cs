using System;
using System.Linq;
using Awam.App;
using Awam.Core;

namespace Awam.Tests;

public class MemoryAndLeakTests
{
    static readonly DateTimeOffset T0 = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    const long MB = 1024 * 1024;

    static ProcessInfo Process(int pid, long created, long commitBytes, int handles = 200)
    {
        var meta = ProcessCatalog.Get("leak.exe");
        return new ProcessInfo(pid, 0, 1, "leak.exe", meta, ProcessCategory.Background, 0.5,
            commitBytes, commitBytes, 0, 0, 4, handles, 0x20, created, 0, (long)(commitBytes * 0.8));
    }

    static MonitorSnapshot Snapshot(DateTimeOffset timestamp, params ProcessInfo[] processes) => new()
    {
        Timestamp = timestamp,
        IsEmpty = false,
        IsDemo = false,
        Processes = processes,
        MemoryTotalBytes = 32L * 1024 * MB,
        TotalProcesses = processes.Length,
    };

    [Fact]
    public void LeakTracker_FlagsSustainedCommitGrowth_AfterTenMinutes_NotBefore()
    {
        var tracker = new LeakTracker();
        long created = 12345;
        for (int i = 0; i <= 20; i++)
        {
            long commit = 512 * MB + i * 17 * MB;
            var snap = Snapshot(T0.AddSeconds(i * 30), Process(42, created, commit));
            tracker.Observe(snap);
            if (i < 20) Assert.Null(tracker.Find(snap.Processes[0]));
        }

        var finding = tracker.Find(Snapshot(T0.AddSeconds(600), Process(42, created, 512 * MB + 20 * 17 * MB)).Processes[0]);
        Assert.NotNull(finding);
        Assert.Equal(LeakKind.Memory, finding!.Kind);
        Assert.Equal(42, finding.Pid);
        Assert.Equal(512 * MB, finding.Baseline);
        Assert.Equal(512 * MB + 20 * 17 * MB, finding.Current);
        Assert.Equal(17 * 16 * MB, finding.Growth); // rise between first and last segment floor
        Assert.InRange(finding.ObservedMinutes, 10.0, 10.1);
        Assert.False(finding.Simulated);
    }

    [Fact]
    public void LeakTracker_RejectsFlatSeries_AndSingleStepGrowth()
    {
        var flat = new LeakTracker();
        long created = 777;
        for (int i = 0; i <= 20; i++)
        {
            var snap = Snapshot(T0.AddSeconds(i * 30), Process(10, created, 640 * MB));
            flat.Observe(snap);
        }
        Assert.Empty(flat.Findings);

        var step = new LeakTracker();
        for (int i = 0; i <= 20; i++)
        {
            long commit = (i < 10 ? 512 : 900) * MB;
            var snap = Snapshot(T0.AddSeconds(i * 30), Process(11, created, commit));
            step.Observe(snap);
        }
        // A one-off step (e.g. cache warm-up) fails the linear-trend gate even though its low-point floors rise.
        Assert.Empty(step.Findings);
    }

    [Fact]
    public void LeakTracker_ReportsExtremeHandleCount_Immediately()
    {
        var tracker = new LeakTracker();
        var p = Process(99, 5, 100 * MB, handles: 150_000);
        var snap = Snapshot(T0, p);
        tracker.Observe(snap);
        var finding = tracker.Find(snap.Processes[0]);
        Assert.NotNull(finding);
        Assert.Equal(LeakKind.Handles, finding!.Kind);
        Assert.Equal(150_000, finding.Current);
        Assert.Equal(LeakTrigger.ExtremeHandles, finding.Trigger);
        Assert.Equal(finding.Current, finding.Baseline);
        Assert.Equal(0, finding.Growth);
        string tip = ProcessPage.LeakTooltip(finding);
        Assert.Contains("句柄数异常偏高", tip);
        Assert.DoesNotContain("持续上升", tip);
        Assert.DoesNotContain("+0", tip);
    }

    [Fact]
    public void DemoStore_ExposesExplicitSimulatedMemoryLeak_ForLeakBadgeVisuals()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var snap = store.Snapshot.Peek();
        var teams = snap.FindProcess(15420);
        Assert.NotNull(teams);
        var leak = store.GetLeak(teams!.Value);
        Assert.NotNull(leak);
        Assert.Equal(LeakKind.Memory, leak!.Kind);
        Assert.True(leak.Simulated);
        Assert.True(leak.Growth > 0);
        Assert.Single(store.LeakFindings);
        var other = snap.Processes.First(p => p.Pid != 15420);
        Assert.Null(store.GetLeak(other));
    }

    [Fact]
    public void DemoMemoryMetrics_DistinguishPrivateWorkingSet_Commit_AndFullWorkingSet()
    {
        var snap = DemoSnapshotFactory.Create(42, T0, seed: 7);
        Assert.All(snap.Processes, p =>
        {
            Assert.True(p.EffectivePrivateWorkingSetBytes > 0);
            Assert.True(p.EffectivePrivateWorkingSetBytes < p.CommitBytes);
            Assert.True(p.CommitBytes < p.WorkingSetBytes);
        });
        var root = snap.FindProcess(11020)!.Value;
        var children = snap.Processes.Where(p => p.Pid is 11020 or 12040 or 13480 or 15120).ToArray();
        var aggregate = ProcessViewLogic.Aggregate(children);
        Assert.Equal(children.Sum(p => p.EffectivePrivateWorkingSetBytes), aggregate.PrivateWorkingSetBytes);
        Assert.True(aggregate.PrivateWorkingSetBytes < aggregate.WorkingSetBytes);
    }
}
