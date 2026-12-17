using System;
using System.Globalization;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI;
using AwAUI.UI;

namespace Awam.Tests;

/// <summary>Guards for the AwAUI high-performance guide: windowed long tables, cached chart geometry, idle tickers.</summary>
public class RenderPerformanceTests
{
    static MonitorSnapshot LargeSnapshot(int count)
    {
        var meta = ProcessCatalog.Get("worker");
        var processes = new ProcessInfo[count];
        for (int i = 0; i < count; i++)
        {
            int pid = 1000 + i;
            // Strictly decreasing CPU so the default list sort is deterministic: row i == pid 1000 + i.
            processes[i] = new ProcessInfo(pid, 0, 1, "worker", meta, ProcessCategory.Application, 90 - i * 0.25,
                64L << 20, 60L << 20, 0, 0, 4, 10, 0x20, i, 0, 48L << 20);
        }
        return new MonitorSnapshot
        {
            IsEmpty = false,
            Timestamp = DateTimeOffset.UtcNow,
            Processes = processes,
            TotalProcesses = count,
            MemoryTotalBytes = 32L << 30,
        };
    }

    static Element[] RenderedRows(HeadlessSession session) =>
        session.Descendants().Where(e => e.GetAttribute("data-process-id") is not null).ToArray();

    [Fact]
    public void ProcessTable_Over100Rows_RendersOnlyTheScrollWindow_WithExactScrollHeight()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 4);
        store.SetViewMode(ProcessViewMode.List);
        store.SetSort(ProcessSortColumn.Cpu);
        if (!store.SortDescending.Peek()) store.SetSort(ProcessSortColumn.Cpu);
        store.Snapshot.Value = LargeSnapshot(300);
        session.Settle(6);

        var body = session.Descendants().First(e => e.GetAttribute("data-row-count") == "300");
        Assert.NotNull(body.GetAttribute("data-window"));
        var rows = RenderedRows(session);
        int visibleRows = (int)Math.Ceiling(body.GetBoundingClientRect().Height / ProcessPage.RowPitch);
        Assert.InRange(rows.Length, visibleRows, visibleRows + 20);

        // Fixed row pitch keeps the spacer math exact (CSS .table-card .trow must stay at RowPitch).
        Assert.Equal(ProcessPage.RowPitch, rows[1].BoundingRect.Top - rows[0].BoundingRect.Top, 0.5f);
        var scroll = body.ScrollController!;
        Assert.Equal(300 * ProcessPage.RowPitch, scroll.ContentSize.Height, 1.0);

        // Scrolling to the middle rebuilds the window around the new offset.
        scroll.JumpTo(0, 150 * ProcessPage.RowPitch);
        session.Settle(6);
        var scrolled = RenderedRows(session);
        Assert.Contains(scrolled, e => e.GetAttribute("data-process-id") == "1150");
        Assert.DoesNotContain(scrolled, e => e.GetAttribute("data-process-id") == "1000");
        Assert.Equal(300 * ProcessPage.RowPitch, scroll.ContentSize.Height, 1.0);
        var row150 = scrolled.First(e => e.GetAttribute("data-process-id") == "1150");
        var rect = row150.GetBoundingClientRect();
        var viewport = body.GetBoundingClientRect();
        Assert.InRange(rect.Top, viewport.Top - 1, viewport.Top + ProcessPage.RowPitch + 1);

        // An unaligned final window must still materialize the last process.
        scroll.JumpTo(0, scroll.ContentSize.Height);
        session.Settle(6);
        var last = RenderedRows(session).Single(e => e.GetAttribute("data-process-id") == "1299");
        Assert.InRange(last.GetBoundingClientRect().Bottom, viewport.Bottom - 1, viewport.Bottom + 1);
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ProcessTable_AtOrBelowThreshold_RendersEveryRow()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 4);
        store.SetViewMode(ProcessViewMode.List);
        store.Snapshot.Value = LargeSnapshot(ProcessPage.VirtualizeThreshold);
        session.Settle(6);
        Assert.Equal(ProcessPage.VirtualizeThreshold, RenderedRows(session).Length);
        Assert.DoesNotContain(session.Descendants(), e => e.GetAttribute("data-window") is not null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LiveCpuPlots_RefreshTheStrokeAfterSampleThemeAndPauseChanges(bool tray)
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.PerformanceDevice.Value = 1;
        store.PerformanceShowCores.Value = false;
        if (tray) store.ShowTrayCard(default);
        void Publish(float usage)
        {
            long end = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            store.History.Clear();
            for (int i = 65; i >= 0; i--)
                store.History.Append(new HistorySample(end - i * 1000L, usage, 50, 1, 1, 10));
            store.Snapshot.Value = store.Snapshot.Peek() with { CpuPercent = usage };
        }

        Publish(20);
        using var session = HeadlessSession.Start(store, AwamPage.Performance, light: true, frames: 6, trayCard: tray);
        // Sample a column inside the CPU trace, away from the tip, label and grid lines.
        (int Y, float Red) Stroke()
        {
            var plots = session.Descendants().OfType<DrawingSurfaceElement>()
                .Select(e => e.GetBoundingClientRect()).Where(r => r.Width > 0 && r.Height > 0);
            var box = tray ? plots.OrderBy(r => r.Top).ThenBy(r => r.Left).First() : plots.MaxBy(r => r.Width);
            int x = (int)(box.Left + box.Width * 0.43f);
            var bitmap = session.Window.Framebuffer!;
            int y = Enumerable.Range((int)box.Top + 2, (int)box.Height - 4).MaxBy(row =>
            {
                var pixel = bitmap.GetPixel(x, row);
                return pixel.B - pixel.R;
            });
            return (y, bitmap.GetPixel(x, y).R);
        }
        var low = Stroke();
        Publish(80);
        session.Settle(5);
        var high = Stroke();
        Assert.True(low.Y - high.Y > (tray ? 9 : 80));
        store.ToggleTheme();
        session.Settle(5);
        Assert.NotEqual(high.Red, Stroke().Red);
        store.SetPaused(true);
        session.Settle(3);
        store.SetPaused(false);
        Publish(35);
        session.Settle(5);
        Assert.True(Stroke().Y > high.Y + (tray ? 5 : 55));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void CoreGrid_UpdatesThePaintedCurveAndSurvivesSwitchingViews()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.PerformanceDevice.Value = 1;
        store.PerformanceShowCores.Value = true;
        store.SetReduceMotion(false);
        var end = store.History.LiveMinute().EndMs;
        void Publish(float usage)
        {
            float[] values = [usage, 100f - usage];
            store.CoreHistory.Clear();
            for (int i = 65; i >= 0; i--) store.CoreHistory.Append(values, end - i * 1000L);
            store.Snapshot.Value = store.Snapshot.Peek() with { CpuPerCore = values };
        }

        Publish(25f);
        using var session = HeadlessSession.Start(store, AwamPage.Performance, light: true, frames: 6);
        var tile = Assert.IsAssignableFrom<Element>(session.FindById("perf-core-0"));
        var box = tile.GetBoundingClientRect();
        var plot = session.Descendants().OfType<DrawingSurfaceElement>()
            .Select(e => e.GetBoundingClientRect())
            .Single(r => r.Width > 0 && r.Left >= box.Left && r.Right <= box.Right && r.Top >= box.Top && r.Bottom <= box.Bottom);
        // At the middle of the history, changing the value must move the stroke,
        // not just change the percentage label or the interpolated end marker.
        float PeakY()
        {
            int x = (int)(plot.Left + plot.Width / 2);
            return Enumerable.Range((int)plot.Top + 4, (int)plot.Height - 8).MaxBy(y =>
            {
                var pixel = session.Window.Framebuffer!.GetPixel(x, y);
                return pixel.B - pixel.R;
            });
        }
        var low = PeakY();
        Publish(75f);
        session.Settle(6);
        Assert.True(low - PeakY() > plot.Height * 0.3f);
        session.Click(session.FindById("perf-core-0")!);
        Assert.Null(session.FindById("perf-core-0"));
        session.Click(session.FindById("perf-cpu-cores")!);
        Assert.NotNull(session.FindById("perf-core-1"));
        session.Click(session.FindById("perf-cpu-total")!);
        Assert.Null(session.FindById("perf-core-1"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ChartGeometry_IsReusedAcrossFrames_AndRebuiltOnlyWhenDataChanges()
    {
        var cache = new ChartPaintCache();
        var plot = new Rect(0, 0, 200, 60);
        float[] values = [10, 20, 30, 25, 40, 35];
        var geometry = cache.Series(0);
        Assert.True(geometry.Ensure(values, plot, 100f, true, true, extend: true));
        var line = geometry.Line;
        var area = geometry.Area;
        Assert.NotNull(line);
        Assert.NotNull(area);

        // Same inputs (every animation frame): identical path instances, no rebuild.
        Assert.True(geometry.Ensure(values, plot, 100f, true, true, extend: true));
        Assert.Same(line, geometry.Line);
        Assert.Same(area, geometry.Area);
        var paint = geometry.AreaPaint(plot, Color.Parse("#338ced"), 0.3f, 0f);
        Assert.Equal(paint, geometry.AreaPaint(plot, Color.Parse("#338ced"), 0.3f, 0f));

        // New sample array (1 Hz) or a resize rebuilds.
        float[] next = [20, 30, 25, 40, 35, 50];
        Assert.True(geometry.Ensure(next, plot, 100f, true, true, extend: true));
        Assert.NotSame(line, geometry.Line);
        var resized = geometry.Line;
        Assert.True(geometry.Ensure(next, new Rect(0, 0, 320, 60), 100f, true, true, extend: true));
        Assert.NotSame(resized, geometry.Line);

        // The scroll extension overscans one plot width so a 100% translate still reaches the right edge.
        Assert.True(geometry.Line!.Bounds.Right >= 320 + 318);

        // All-NaN data reports no geometry.
        Assert.False(cache.Series(1).Ensure([float.NaN, float.NaN], plot, 100f, true, true, extend: false));

        // The grid display list is recorded once per size/palette.
        var grid = cache.Grid(plot, ChartPalette.Dark);
        Assert.Same(grid, cache.Grid(plot, ChartPalette.Dark));
        Assert.NotSame(grid, cache.Grid(plot, ChartPalette.Light));
    }

    [Fact]
    public void LiveChart_PreservesThePeakPositionAndTipAcrossSampleRollover()
    {
        var history = new HistoryStore();
        history.Append(new HistorySample(10_000, 0, 0, 0, 0, 0));
        history.Append(new HistorySample(11_000, 100, 0, 0, 0, 0));
        var before = history.LiveMinute();
        history.Append(new HistorySample(11_970, 20, 0, 0, 0, 0));
        var after = history.LiveMinute();
        var a = new ChartScroll(before.EndMs, 60_000, 1000, true) { SampleTimes = before.SampleTimes };
        var b = new ChartScroll(after.EndMs, 60_000, 1000, true) { SampleTimes = after.SampleTimes };
        Assert.Equal(a.XRatio(11_000) - a.Fraction(11_970), b.XRatio(11_000) - b.Fraction(11_970), 5);
        Assert.Equal(a.ValueAt(before.Cpu, a.Fraction(11_970)), b.ValueAt(after.Cpu, b.Fraction(11_970)), 3);
        var geometry = new ChartPaintCache().Series(0);
        Assert.True(geometry.Ensure(after.Cpu, new Rect(0, 0, 600, 100), 100, true, true, true, b));
        var line = geometry.Line;
        float last = 0f;
        for (long ms = 12_000; ms < 12_970; ms += 16)
        {
            var p = geometry.PointAt(1f, b.Fraction(ms));
            Assert.InRange(p.Y - last, -0.001f, 2.1f);
            Assert.Same(line, geometry.Line);
            last = p.Y;
        }
        Assert.Equal(80f, geometry.PointAt(1f, b.Fraction(12_970)).Y, 3);
    }

    [Fact]
    public void LiveChart_CoreTimesSurviveWrapAndPausedTipUsesLatestValue()
    {
        var cores = new CoreUsageHistory();
        for (int i = 0; i <= CoreUsageHistory.Capacity; i++) cores.Append([i % 100], 1_000L * i);
        var times = cores.GetSampleTimes();
        var values = cores.GetSeries(0);
        Assert.Equal(1_000L, times[0]);
        var paused = new ChartScroll(times[^1], 60_000, 1_000, false) { SampleTimes = times };
        Assert.Equal(0f, paused.Fraction(times[^1] + 100));
        Assert.Equal(values[^1], paused.ValueAt(values, 0));
        Assert.Equal(values[^2], paused.ValueAt(values, -1f / 60f));
        Assert.Equal(0.5f, paused.DataRatio(0.5f));
    }

    [Fact]
    public void ChartGroups_ShareOneWindowPulse_WithoutCancellingOtherWindows()
    {
        var clock = new ManualUIClock();
        var main = new UIRoot { Clock = clock };
        var tray = new UIRoot { Clock = clock };
        using var overview = new ChartMotionTicker();
        using var detail = new ChartMotionTicker();
        using var card = new ChartMotionTicker();
        overview.Begin(main);
        overview.TrackSparkline([30, 31], 100);
        detail.Begin(main);
        detail.Track();
        Assert.Equal(1, clock.PendingCount);
        card.Begin(tray);
        card.Track();
        Assert.Equal(2, clock.PendingCount);
        clock.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(2, clock.PendingCount);
        detail.Dispose();
        Assert.True(overview.IsAnimating);
        Assert.Equal(2, clock.PendingCount);
        overview.Dispose();
        Assert.True(card.IsAnimating);
        Assert.Equal(1, clock.PendingCount);
        clock.Advance(TimeSpan.FromMilliseconds(100));
        Assert.True(card.IsAnimating);
    }

    [Fact]
    public void LiveMinute_SharesOneSampleAndDoesNotMutateOlderSnapshots()
    {
        var history = new HistoryStore();
        history.Append(new HistorySample(1_000, 42, 0, 0, 0, 0));
        var first = history.LiveMinute();
        Assert.Same(first, history.LiveMinute());
        history.AppendMany([new HistorySample(2_000, 81, 0, 0, 0, 0)]);
        Assert.Equal(2_000L, history.LiveMinute().EndMs);
        Assert.Single(first.Cpu);
        Assert.Equal(42f, first.Cpu[0]);
        history.Clear();
        Assert.Empty(history.LiveMinute().Cpu);
        history.Append(new HistorySample(1_000, 10, 0, 0, 0, 0));
        Assert.Equal(10f, history.LiveMinute().Cpu[0]);
    }

    [Fact]
    public void ChartTicker_AdaptsToMotionWithoutStallingWhenASpikeEnds()
    {
        var clock = new ManualUIClock();
        var root = new UIRoot { Clock = clock };
        using var ticker = new ChartMotionTicker();
        var scroll = new ChartScroll(0, 60_000, 1000, false);
        ticker.Begin(root, scroll);
        ticker.TrackSparkline([20, 21], 100);
        var steady = clock.NextDue!.Value;
        ticker.TrackSparkline([10, 90], 100);
        var fast = clock.NextDue!.Value;
        Assert.True(fast < steady);
        ticker.TrackDetail(new Ref<Element>(), [new ChartSeries("CPU", [10, 90], default)], 100);
        var detail = clock.NextDue!.Value;
        Assert.True(detail < fast);
        Assert.Equal(1, clock.PendingCount);

        // The pending fast tick must not delay the next steady paint by another full period.
        ticker.Begin(root, scroll);
        ticker.TrackSparkline([90, 90], 100);
        clock.Advance(detail);
        Assert.Equal(steady, clock.NextDue);
        clock.Advance(steady - detail);
        Assert.Equal(steady + steady, clock.NextDue);
    }

    [Fact]
    public void ChartTicker_StopsAfterTheScrollClamps_AndRestartsOnNewData()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 4);
        using var ticker = new ChartMotionTicker();
        var root = session.Host.Root;
        var stale = new ChartScroll(1000, 60_000, 1000, true) { SampleTimes = [0, 1000] };
        ticker.Begin(root, stale);
        Assert.Null(ticker.TrackSparkline([], 100));
        Assert.Null(ticker.TrackSparkline([50], 100));
        Assert.False(ticker.IsAnimating);
        ticker.TrackSparkline([25, 80], 100);
        session.Settle(10);
        Assert.False(ticker.IsAnimating);

        ticker.Begin(root, stale with { FrameEndMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        ticker.TrackSparkline([80, 81], 100);
        session.Settle(8);
        Assert.True(ticker.IsAnimating);
        ticker.Active = false;
        ticker.Begin(root, stale);
        Assert.False(ticker.IsAnimating);
        Assert.Null(ticker.TrackSparkline([25, 80], 100));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ChartTicker_ReleasesItsTimer_WhenNothingShouldAnimate()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Performance, light: true, frames: 4);
        bool visible = true;
        using var ticker = new ChartMotionTicker(() => visible);
        ticker.Begin(session.Host.Root);
        session.Settle(4);
        Assert.False(ticker.IsAnimating); // nothing tracked: the first tick releases the timer

        ticker.Begin(session.Host.Root); // components call Begin, then Track while building
        ticker.Track();
        Assert.True(ticker.IsAnimating);
        session.Settle(2);
        Assert.True(ticker.IsAnimating);

        visible = false; // window hidden / minimized
        session.Settle(4);
        Assert.False(ticker.IsAnimating);
        session.Settle(10);
        Assert.False(ticker.IsAnimating); // no idle polling

        visible = true;
        ChartMotionTicker.WakeAll(); // window shown / restored
        Assert.True(ticker.IsAnimating);
        Assert.Equal(0, session.ErrorCount);
        _ = CultureInfo.InvariantCulture;
    }
}

public class NavIndicatorTests
{
    [Fact]
    public void TabSwitch_UpdatesActiveClassImmediately_WithStaticUnderlineAndNoAnimationTimer()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);
        Element Tab(string id) => session.FindById(id)!;

        // Static per-tab underline: no shared sliding overlay / spring timer exists.
        Assert.Null(session.FindById("nav-indicator"));
        Assert.Contains("is-active", Tab("nav-processes").GetAttribute("class") ?? "");

        // Every tab click swaps the active class and page in the same frame; exactly one tab stays active.
        foreach (var (id, page) in new[]
                 {
                     ("nav-performance", AwamPage.Performance),
                     ("nav-history", AwamPage.History),
                     ("nav-services", AwamPage.Services),
                     ("nav-processes", AwamPage.Processes),
                 })
        {
            session.Click(Tab(id));
            Assert.Equal(page, store.Page.Peek());
            Assert.Contains("is-active", Tab(id).GetAttribute("class") ?? "");
            var active = session.Descendants().Count(e =>
            {
                var cls = (e.GetAttribute("class") ?? "").Split(' ');
                return cls.Contains("nav-item") && cls.Contains("is-active");
            });
            Assert.Equal(1, active);
        }
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void TabSwitch_WithReducedMotion_UsesTheSameInstantStaticUnderline()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.SetReduceMotion(true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);
        session.Click(session.FindById("nav-history")!);
        Assert.Equal(AwamPage.History, store.Page.Peek());
        Assert.Contains("is-active", session.FindById("nav-history")!.GetAttribute("class") ?? "");
        Assert.Null(session.FindById("nav-indicator"));
        Assert.Equal(0, session.ErrorCount);
    }
}
