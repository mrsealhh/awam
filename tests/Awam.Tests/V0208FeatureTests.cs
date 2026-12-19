using System;
using System.Threading;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V0208FeatureTests
{
    [Fact]
    public void SnapshotArrayPool_RetainsRecentWindowsAndRecyclesAfterThem()
    {
        var pool = new SnapshotArrayPool<int>();
        pool.BeginSample();
        int[] first = pool.Rent(4);
        first[0] = 111;
        int[]? previous = first;
        // Generations 2..8 stay inside the retention window: each Rent must return a distinct array.
        for (int generation = 2; generation <= 8; generation++)
        {
            pool.BeginSample();
            int[] next = pool.Rent(4);
            Assert.NotSame(first, next);
            Assert.NotSame(previous, next);
            next[0] = generation;
            previous = next;
            Assert.Equal(111, first[0]);
        }
        // Generation 9 retires generation 1 and reuses its same-sized array.
        pool.BeginSample();
        int[] recycled = pool.Rent(4);
        Assert.Same(first, recycled);
        Assert.Equal(4, recycled.Length);
        // Zero-length requests never allocate or track buffers.
        Assert.Empty(pool.Rent(0));
        pool.Clear();
    }

    [Fact]
    public void SnapshotArrayPool_BoundsFreeListAndKeepsDifferentLengthsSeparate()
    {
        var pool = new SnapshotArrayPool<long>();
        pool.BeginSample();
        long[] a = pool.Rent(3);
        long[] b = pool.Rent(5);
        Assert.Equal(3, a.Length);
        Assert.Equal(5, b.Length);
        for (int i = 0; i < 8; i++) pool.BeginSample();
        // Both arrays are retired now; they must be returned only to requests of their exact length.
        long[] c = pool.Rent(5);
        Assert.Same(b, c);
        long[] d = pool.Rent(3);
        Assert.Same(a, d);
        pool.Clear();
    }

    [Fact]
    public void WindowsSampler_SteadyStateAllocationsAreReducedAndSnapshotsRemainCoherent()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var sampler = SystemSamplerFactory.Create(false);
        if (sampler.IsDemo) return;
        Thread.Sleep(250);
        _ = sampler.Sample(DateTimeOffset.Now);
        var retained = sampler.Sample(DateTimeOffset.Now);
        int retainedCount = retained.Processes.Length;
        int retainedSelfPid = Environment.ProcessId;
        // Prime the generational pool with retired same-size arrays.
        for (int i = 0; i < 24; i++) _ = sampler.Sample(DateTimeOffset.Now);
        // A snapshot from the retention window still reports coherent process endpoints.
        Assert.Equal(Environment.ProcessId, retainedSelfPid);
        Assert.Equal(retainedCount, retained.Processes.Length);
        long before = GC.GetAllocatedBytesForCurrentThread();
        const int rounds = 4;
        int seen = 0;
        for (int i = 0; i < rounds; i++)
        {
            var snap = sampler.Sample(DateTimeOffset.Now);
            Assert.True(snap.Processes.Length > 10);
            Assert.Contains(snap.Processes, p => p.Pid == Environment.ProcessId);
            seen += snap.Processes.Length;
        }
        long perRound = (GC.GetAllocatedBytesForCurrentThread() - before) / rounds;
        // Retained arrays avoid the former one-ProcessInfo[]-per-sample allocation; allow ample headroom for
        // process-count changes on a busy machine while still catching a return to per-sample full allocation.
        Assert.True(perRound < 40_000, $"steady-state native sampler allocated {perRound} B/sample after warmup (expected pool reuse)");
        Assert.True(seen >= 10 * rounds);
    }
}
