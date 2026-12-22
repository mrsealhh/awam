using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Awam.App;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.Threading;
using AwAUI.UI;
using Xunit;

namespace Awam.Tests;

public class V0238MainTests
{
    static ProcessInfo Process(int pid) => new(
        pid, 0, 1, "worker.exe", ProcessCatalog.Get("worker.exe"), ProcessCategory.Application,
        1, 64L << 20, 80L << 20, 0, 0, 4, 10, 0x20, 100 + pid, 0, 48L << 20);

    static MonitorSnapshot Snapshot(int sequence, int pid) => new()
    {
        Sequence = sequence,
        Timestamp = DateTimeOffset.Now,
        IsEmpty = false,
        MemoryUsedBytes = 1L << 30,
        MemoryTotalBytes = 2L << 30,
        MemoryPercent = 50,
        Processes = [Process(pid)],
        TotalProcesses = 1,
    };

    [Fact]
    public void ProcessPage_InvalidViewportReports_NeverBlankTheRowWindow()
    {
        Assert.Equal(0, ProcessPage.ComputeViewportRows(double.NaN));
        Assert.Equal(0, ProcessPage.ComputeViewportRows(double.PositiveInfinity));
        Assert.Equal(0, ProcessPage.ComputeViewportRows(double.NegativeInfinity));
        Assert.Equal(0, ProcessPage.ComputeViewportRows(-100));
        Assert.Equal(0, ProcessPage.ComputeViewportRows(0));
        Assert.Equal(18, ProcessPage.ComputeViewportRows(18 * ProcessPage.RowPitch));
        Assert.Equal(512, ProcessPage.ComputeViewportRows(1e12));

        // A poisoned viewport row count from NaN/negative height used to yield To < From, leaving every row
        // unmaterialized while the header/title still rendered.
        var poisoned = ProcessPage.ClampRowWindow(308, 0, int.MinValue);
        Assert.Equal(0, poisoned.From);
        Assert.InRange(poisoned.To, 1, 308);
        Assert.True(poisoned.To - poisoned.From >= 20);

        var hugeOffset = ProcessPage.ClampRowWindow(308, int.MaxValue, 18);
        Assert.True(hugeOffset.From >= 0 && hugeOffset.To == 308);
        Assert.True(hugeOffset.To > hugeOffset.From);

        Assert.Equal(308, ProcessPage.ClampRowWindow(308, int.MaxValue, int.MaxValue).To);
        Assert.Equal((0, 0), ProcessPage.ClampRowWindow(0, 0, 18));
        Assert.Equal((0, 50), ProcessPage.ClampRowWindow(50, 200, 18));
        Assert.Equal(0, ProcessPage.ComputeWindowStart(double.NaN));
        Assert.Equal(0, ProcessPage.ComputeWindowStart(double.PositiveInfinity));
        Assert.Equal(0, ProcessPage.ComputeWindowStart(-500));
        Assert.True(ProcessPage.ComputeWindowStart(1e18) >= 0);
    }

    [Fact]
    public void DataTableWindow_InvalidViewportReports_AreIgnoredAndStayNonEmpty()
    {
        var columns = new[]
        {
            new DataTableColumn("name", "Name", 200, 80, 600),
            new DataTableColumn("state", "State", 120, 60, 300),
        };
        var state = new DataTableLayoutState("test", DataTableLayout.Create(columns));
        state.UpdateWindow(0, 700);
        int validTo = state.RowWindow(300).To;
        Assert.True(validTo >= 19);

        foreach (double height in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1, 0 })
        {
            state.UpdateWindow(double.NaN, height);
            var window = state.RowWindow(300);
            Assert.True(window.From >= 0);
            Assert.True(window.To > window.From);
            Assert.Equal(validTo, window.To);
        }

        var poisoned = DataTableLayoutState.ComputeRowWindow(300, double.PositiveInfinity, int.MinValue);
        Assert.True(poisoned.From >= 0);
        Assert.True(poisoned.To > poisoned.From);
        Assert.True(poisoned.To <= 300);

        var bottom = DataTableLayoutState.ComputeRowWindow(300, 1e12, 18);
        Assert.True(bottom.To > bottom.From);
        Assert.Equal(300, bottom.To);
    }

    [Fact]
    public void InteractiveChart_UsesSeparateDataAndHoverOverlayLayers()
    {
        var chart = ChartRenderer.InteractiveChart(
            [new ChartSeries("CPU", [10f, 20f, 30f], ChartPalette.Light.Cpu)],
            100f,
            ChartPalette.Light,
            onClick: static _ => { });
        var wrapper = Assert.IsType<Div>(chart);
        var layers = wrapper.Children.OfType<DrawingSurface>().ToArray();
        Assert.Equal(2, layers.Length);
        Assert.Contains("chart-layer-base", layers[0].Class.Text);
        Assert.Contains("chart-layer-overlay", layers[1].Class.Text);
        Assert.NotNull(layers[0].Draw);
        Assert.NotNull(layers[1].Draw);
        Assert.NotNull(layers[1].OnPointerMove);
        Assert.NotNull(layers[1].OnPointerLeave);
        Assert.NotNull(layers[1].OnClick);
        Assert.Null(layers[0].OnPointerMove);
    }

    [Fact]
    public void Footer_LiveStatsUpdateThroughDirectBindings_WithoutRebuildingComponent()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var footer = new FooterView();
        using var session = HeadlessSession.StartRoot(store, Context.ProvideStore(store, footer), frames: 4);
        Assert.Equal(0, session.ErrorCount);
        int initialBuilds = footer.BuildCount;

        store.Snapshot.Value = store.Snapshot.Peek() with
        {
            IsEmpty = false,
            TotalProcesses = 12345,
            TotalThreads = 67890,
        };
        session.Settle(3);
        Assert.Equal(initialBuilds, footer.BuildCount);
        Assert.Contains("12,345", session.FindById("footer-stat-processes")!.TextContent);
        Assert.Contains("67,890", session.FindById("footer-stat-threads")!.TextContent);
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void HealthStatus_ComputedWarning_SkipsRebuildWhenWarningIsUnchanged()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var health = new HealthStatusView();
        using var session = HeadlessSession.StartRoot(store, Context.ProvideStore(store, health), frames: 3);
        Assert.Equal(0, session.ErrorCount);
        int buildsWithoutWarning = health.BuildCount;

        store.Snapshot.Value = store.Snapshot.Peek() with { IsEmpty = false, Warning = null };
        session.Settle(3);
        Assert.Equal(buildsWithoutWarning, health.BuildCount);
        Assert.Null(session.FindById("sampling-warning"));

        store.Snapshot.Value = store.Snapshot.Peek() with { Warning = "采样超时警告" };
        session.Settle(3);
        Assert.NotNull(session.FindById("sampling-warning"));
        Assert.Contains("采样超时警告", session.FindById("sampling-warning-text")!.TextContent);
        int buildsWithWarning = health.BuildCount;

        store.Snapshot.Value = store.Snapshot.Peek() with { Warning = "采样超时警告", TotalProcesses = 7 };
        session.Settle(3);
        Assert.Equal(buildsWithWarning, health.BuildCount);

        store.Snapshot.Value = store.Snapshot.Peek() with { Warning = null };
        session.Settle(3);
        Assert.Null(session.FindById("sampling-warning"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void Store_QueuedSnapshotPublication_CoalescesToLatestOnUiDispatcher()
    {
        var previousDispatcher = Reactive.CurrentThreadDispatcher;
        Reactive.CurrentThreadDispatcher = null;
        var sampler = new GatedSampler();
        var engine = new MonitorEngine(sampler, new HistoryStore(capacity: 64, topCapacity: 8))
        {
            Interval = TimeSpan.FromMilliseconds(20),
        };
        var dispatcher = new QueuedDispatcher();
        AwamStore? store = null;
        try
        {
            store = new AwamStore(engine, DemoSnapshotFactory.DemoHardware, primeSnapshot: false);
            store.AttachDispatcher(dispatcher);
            store.SampleStallTimeoutOverride = TimeSpan.FromSeconds(30);
            store.Start();
            for (int expected = 1; expected <= 3; expected++)
            {
                sampler.Release();
                Assert.True(SpinWait.SpinUntil(() => store.PendingUiSnapshot is { } pending && pending.Sequence == expected, 3000),
                    $"sample {expected} was not queued for the UI dispatcher");
            }
            Assert.Equal(1, dispatcher.PostCount);
            Assert.True(store.Snapshot.Peek().IsEmpty, "snapshot should not be published from the sampling thread");

            dispatcher.RunAll();
            Assert.Equal(3, store.Snapshot.Peek().Sequence);
            Assert.NotNull(store.Snapshot.Peek().FindProcess(1003));
            Assert.Equal(1, dispatcher.PostCount);
            Assert.Null(store.PendingUiSnapshot);
        }
        finally
        {
            sampler.Release();
            store?.Dispose();
            engine.Dispose();
            Reactive.CurrentThreadDispatcher = previousDispatcher;
        }
    }

    [Fact]
    public void Store_Watchdog_RebuildsStalledLiveEngineAndPublishesRecoveredSnapshot()
    {
        var previousDispatcher = Reactive.CurrentThreadDispatcher;
        Reactive.CurrentThreadDispatcher = InlineDispatcher.Instance;
        var stalled = new StallingSampler();
        var oldEngine = new MonitorEngine(stalled, new HistoryStore(capacity: 64, topCapacity: 8))
        {
            Interval = TimeSpan.FromMilliseconds(30),
        };
        var recovered = new RecoveredSampler();
        AwamStore? store = null;
        try
        {
            store = new AwamStore(oldEngine, DemoSnapshotFactory.DemoHardware, primeSnapshot: false);
            store.SamplerRecoveryFactory = () => recovered;
            store.SampleStallTimeoutOverride = TimeSpan.FromMilliseconds(150);
            store.Start();
            Assert.True(stalled.Entered.Wait(2000), "stalled sampler was not entered");

            Assert.True(SpinWait.SpinUntil(() => store.SampleStallRecoveries == 1 && !ReferenceEquals(store.Engine, oldEngine), 4000),
                "watchdog did not replace the stalled sampling engine");
            Assert.True(SpinWait.SpinUntil(() => store.Snapshot.Peek().FindProcess(recovered.Pid) is not null, 3000),
                "recovered sampler snapshot was not published");
            Assert.True(recovered.Calls > 0);
            Assert.Equal(1, store.SampleStallRecoveries);
        }
        finally
        {
            stalled.Release();
            store?.Dispose();
            oldEngine.Dispose();
            Reactive.CurrentThreadDispatcher = previousDispatcher;
        }
    }

    sealed class GatedSampler : IMonitorSampler
    {
        readonly AutoResetEvent _gate = new(false);
        int _calls;
        public string Name => "gated";
        public bool IsDemo => false;

        public void Release() => _gate.Set();

        public MonitorSnapshot Sample(DateTimeOffset timestamp)
        {
            _gate.WaitOne(3000);
            int call = Interlocked.Increment(ref _calls);
            return Snapshot(call, 1000 + call);
        }

        public void Dispose() { }
    }

    sealed class StallingSampler : IMonitorSampler
    {
        readonly ManualResetEventSlim _release = new(false);
        public readonly ManualResetEventSlim Entered = new(false);
        public string Name => "stalling";
        public bool IsDemo => false;

        public MonitorSnapshot Sample(DateTimeOffset timestamp)
        {
            Entered.Set();
            _release.Wait(5000);
            return Snapshot(1, 2001);
        }

        public void Release() => _release.Set();
        public void Dispose() { }
    }

    sealed class RecoveredSampler : IMonitorSampler
    {
        public int Pid => 3001;
        int _calls;
        public int Calls => Volatile.Read(ref _calls);
        public string Name => "recovered";
        public bool IsDemo => false;

        public MonitorSnapshot Sample(DateTimeOffset timestamp)
        {
            int call = Interlocked.Increment(ref _calls);
            return Snapshot(call, Pid);
        }

        public void Dispose() { }
    }

    sealed class QueuedDispatcher : IDispatcher
    {
        readonly Queue<Action> _queue = new();
        public int PostCount { get; private set; }
        public bool CheckAccess() => false;
        public void Post(Action action)
        {
            PostCount++;
            _queue.Enqueue(action);
        }

        public void RunAll()
        {
            while (_queue.Count > 0) _queue.Dequeue()();
        }
    }

    sealed class InlineDispatcher : IDispatcher
    {
        public static readonly InlineDispatcher Instance = new();
        public bool CheckAccess() => true;
        public void Post(Action action) => action();
    }
}
