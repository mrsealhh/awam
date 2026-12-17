using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Awam.App;
using Awam.Core;

namespace Awam.Tests;

public class V016StartupTests
{
    sealed class CountingSampler : IMonitorSampler
    {
        public int Calls;
        public bool Disposed;
        public string Name => "counting";
        public bool IsDemo => false;
        public MonitorSnapshot Sample(DateTimeOffset timestamp)
        {
            Calls++;
            return DemoSnapshotFactory.Create(Calls, timestamp) with { IsDemo = false };
        }
        public void Dispose() => Disposed = true;
    }

    [Fact]
    public void DeferredSampler_DoesNotCreateOrProbeInnerUntilSample()
    {
        int created = 0;
        var inner = new CountingSampler();
        var deferred = new DeferredSystemSampler(() =>
        {
            created++;
            return inner;
        });

        // IsDemo / InnerSampler are synchronous and must never force creation.
        Assert.False(deferred.IsDemo);
        Assert.Null(deferred.InnerSampler);
        Assert.Equal(0, created);

        var first = deferred.Sample(DateTimeOffset.UnixEpoch);
        Assert.False(first.IsEmpty);
        Assert.Equal(1, created);
        Assert.Same(inner, deferred.InnerSampler);
        Assert.Equal(1, inner.Calls);

        deferred.Sample(DateTimeOffset.UnixEpoch.AddSeconds(1));
        Assert.Equal(1, created);
        Assert.Equal(2, inner.Calls);

        deferred.Dispose();
        Assert.True(inner.Disposed);

        // Disposed before first use: sample returns an empty non-demo snapshot without touching the factory.
        int lateCreated = 0;
        var late = new DeferredSystemSampler(() =>
        {
            lateCreated++;
            return new CountingSampler();
        });
        late.Dispose();
        var empty = late.Sample(DateTimeOffset.UnixEpoch);
        Assert.True(empty.IsEmpty);
        Assert.False(empty.IsDemo);
        Assert.Equal(0, lateCreated);
    }

    [Fact]
    public void DeferredSampler_StartWarmup_CreatesInnerInBackground_WithoutSample()
    {
        int created = 0;
        var inner = new CountingSampler();
        using var deferred = new DeferredSystemSampler(() =>
        {
            Interlocked.Increment(ref created);
            return inner;
        });
        deferred.StartWarmup();
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (DateTime.UtcNow < deadline && deferred.InnerSampler is null) Thread.Sleep(10);
        Assert.Same(inner, deferred.InnerSampler);
        Assert.Equal(1, created);
        Assert.Equal(0, inner.Calls); // warmup must not sample the engine

        var first = deferred.Sample(DateTimeOffset.UnixEpoch);
        Assert.False(first.IsEmpty);
        Assert.Equal(1, created);
        Assert.Equal(1, inner.Calls);
        deferred.StartWarmup();
        Thread.Sleep(30);
        Assert.Equal(1, created); // idempotent
    }

    [Fact]
    public void HardwareCollector_DirectAdaptersMatchManagedEnumeration()
    {
        if (!OperatingSystem.IsWindows()) return;
        var hw = SystemSamplerFactory.CollectHardware();
        Assert.False(string.IsNullOrWhiteSpace(hw.CpuName));
        Assert.True(hw.LogicalCores > 0);
        var expected = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .Where(ni => ni.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up
                && ni.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback
                && ni.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Tunnel)
            .Take(4)
            .ToArray();
        // GetAdaptersAddresses hides duplicate NDIS lightweight-filter pseudo adapters (e.g. Tnfcap packet
        // driver) that NetworkInterface still reports, so the native list is a coherent subset of up adapters.
        Assert.True(hw.Adapters.Length <= expected.Length);
        if (expected.Length > 0) Assert.NotEmpty(hw.Adapters);
        foreach (var adapter in hw.Adapters)
        {
            Assert.False(string.IsNullOrWhiteSpace(adapter.Name));
            Assert.False(string.IsNullOrWhiteSpace(adapter.Description));
            Assert.True(adapter.LinkSpeedBps >= 0);
            Assert.False(string.IsNullOrWhiteSpace(adapter.Addresses));
            Assert.Contains(expected, ni => string.Equals(ni.Name, adapter.Name, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void CreateDefault_Live_DefersSamplerContract_AndPublishesFirstSnapshotAsynchronously()
    {
        if (!OperatingSystem.IsWindows()) return;
        // State<T> captures the creating thread's dispatcher. Test worker threads may retain a stale
        // headless dispatcher from an earlier test; clear it so background samples commit to this store.
        var previousDispatcher = AwAUI.UI.Reactive.CurrentThreadDispatcher;
        AwAUI.UI.Reactive.CurrentThreadDispatcher = null;
        var sw = Stopwatch.StartNew();
        using var store = AwamStore.CreateDefault(demo: false);
        sw.Stop();
        AwAUI.UI.Reactive.CurrentThreadDispatcher = previousDispatcher;
        Assert.True(sw.ElapsedMilliseconds < 250, $"CreateDefault blocked the caller for {sw.ElapsedMilliseconds} ms");
        Assert.False(store.IsDemo.Peek());
        Assert.False(store.Engine.Sampler.IsDemo);
        var deferred = Assert.IsType<DeferredSystemSampler>(store.Engine.Sampler);
        Assert.True(store.Snapshot.Peek().IsEmpty);
        // Hardware may already have completed via the background task (now sub-millisecond native enumeration);
        // either way reading it must never force the deferred sampler or block the caller.
        Assert.NotNull(store.Hardware);
        Assert.NotNull(SystemSamplerFactory.GetHardware(false, deferred));

        // Warmup builds the native sampler in the background even before the engine starts.
        var warmDeadline = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < warmDeadline && deferred.InnerSampler is null) Thread.Sleep(20);
        Assert.NotNull(deferred.InnerSampler);
        Assert.True(store.Snapshot.Peek().IsEmpty);

        var sampleWatch = Stopwatch.StartNew();
        store.Start();
        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < deadline && (store.Snapshot.Peek().IsEmpty || !store.HardwareReady))
            Thread.Sleep(15);
        sampleWatch.Stop();
        var snap = store.Snapshot.Peek();
        Assert.False(snap.IsEmpty, $"no live snapshot: engineError={store.Engine.LastError ?? "none"}, hardwareReady={store.HardwareReady}, inner={deferred.InnerSampler?.GetType().Name ?? "null"}, sampleCount={store.Engine.SampleCount}, lastSnapshot={(store.Engine.LastSnapshot is { } ls ? ls.Sequence + ":empty=" + ls.IsEmpty + ":ops=" + ls.Processes.Length : "null")}, running={store.IsRunning}");
        Assert.True(sampleWatch.ElapsedMilliseconds < 1500, $"prewarmed first snapshot took {sampleWatch.ElapsedMilliseconds} ms");
        Assert.False(snap.IsDemo);
        Assert.True(snap.Processes.Length > 10);
        Assert.True(snap.TotalProcesses > 0);
        Assert.NotNull(deferred.InnerSampler);
        Assert.True(store.HardwareReady);
        Assert.True(store.Hardware.LogicalCores > 0);
        Assert.False(string.IsNullOrWhiteSpace(store.Hardware.CpuName));
    }
}
