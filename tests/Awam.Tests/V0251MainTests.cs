using System;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI;
using AwAUI.Graphics;
using AwAUI.Render;
using AwAUI.UI;
using Xunit;

namespace Awam.Tests;

public class V0251MainTests
{
    [Fact]
    public void ChartRaster_RollingWindow_AppendsTailWithoutFullTileRebuild()
    {
        using var cache = new ChartPaintCache(4 << 20);
        var plot = new Rect(2, 4, 500, 96);
        var stroke = new Stroke(1.8f, StrokeCap.Round, StrokeJoin.Round);
        var geometry = cache.Series(0);
        var color = ChartPalette.WindowsLight.Gpu;

        void Draw(int start)
        {
            long[] times = Enumerable.Range(start, 60).Select(i => i * 1000L).ToArray();
            float[] values = Enumerable.Range(start, 60).Select(i => 20f + (i % 11) * 5f + (i % 3)).ToArray();
            var scroll = new ChartScroll(times[^1], 60_000, 1000, true) { SampleTimes = times };
            Assert.True(geometry.Ensure(values, plot, 100, true, true, true, scroll));
            using var dc = new DrawingContext();
            Assert.True(cache.Raster!.TryDraw(dc, geometry, plot, color, stroke, -4.5f, 1, scroll, 0.17f, 0));
        }

        Draw(0);
        Assert.Equal(1, cache.Raster!.FullRedraws);
        Assert.Equal(0, cache.Raster.AppendRedraws);

        Draw(1);
        Assert.Equal(1, cache.Raster.FullRedraws);
        Assert.Equal(1, cache.Raster.AppendRedraws);

        Draw(2);
        Assert.Equal(1, cache.Raster.FullRedraws);
        Assert.Equal(2, cache.Raster.AppendRedraws);
    }

    [Fact]
    public void ProtectedStyle_ClassicPerformanceUsesSquareBevelStylesAndWindowsPalette()
    {
        Assert.Equal(Color.Parse("#0067c0"), ChartPalette.WindowsLight.Gpu);
        Assert.Equal(Color.Parse("#0067c0"), ChartPalette.WindowsLight.Cpu);
        Assert.NotEqual(ChartPalette.Dark.Gpu, ChartPalette.WindowsDark.Gpu);
        string css = AppStyles.Css;
        Assert.Contains(".perf-classic-app .nav-item", css);
        Assert.Contains(".perf-classic .perf-device", css);
        Assert.Contains(".perf-classic .rail-item", css);
        Assert.Contains(".perf-classic .classic-engine-chart", css);
        Assert.Contains("border-radius: 0", css);
    }

    [Fact]
    public void PerformanceClassic_ListsDevicesDirectlyWithoutSectionHeadingsOrAggregateRows()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.PerformanceClassic.Value = true;
        store.PerformanceDevice.Value = 5;
        using var session = HeadlessSession.Start(store, AwamPage.Performance, light: true, frames: 6);

        Assert.NotNull(session.FindById("perf-disk-0"));
        Assert.NotNull(session.FindById("perf-net-0"));
        Assert.NotNull(session.FindById("perf-device-5"));
        Assert.Null(session.FindById("perf-device-3"));
        Assert.Null(session.FindById("perf-device-4"));
        Assert.DoesNotContain(session.Descendants(), e =>
            (e.GetAttribute("class") ?? "").Split(' ').Contains("rail-section"));
        Assert.Contains("is-active", session.FindById("perf-device-5")!.GetAttribute("class") ?? "");
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ChartTicker_DetailChartsUseHostFramesAndKeepAlignedCadences()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var clock = new StepClock(TimeSpan.FromSeconds(5));
        var surfaceRef = new Ref<Element>();
        var surface = new DrawingSurface { Ref = surfaceRef, Style = "width: 240px; height: 100px;", Draw = _ => { } };
        var root = new Div { Style = "width: 300px; height: 120px;", Children = [surface] };
        using var session = HeadlessSession.StartRoot(store, root, frames: 2, width: 300, height: 120);
        session.Host.Root.Clock = clock;

        using var ticker = new ChartMotionTicker();
        long end = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var scroll = new ChartScroll(end, 60_000, 1000, true);
        ticker.Begin(session.Host.Root, scroll);
        ticker.TrackDetail(surfaceRef, [new ChartSeries("CPU", [10, 90], default)], 100f);
        Assert.True(ticker.IsAnimating);
        Assert.True(ticker.WantsSmoothFrames);
        Assert.Equal(0, clock.Scheduled);

        clock.Advance(TimeSpan.FromMilliseconds(20));
        session.Host.RunFrame();
        Assert.True(ticker.FrameCount >= 1, "Detail chart should paint from the host frame pulse.");
        Assert.Equal(0, clock.Scheduled);
        Assert.True(ticker.IsAnimating);
    }

    [Fact]
    public void ChartTicker_FastAndRelaxedDetailSurfacesDoNotDriftIntoExtraTicks()
    {
        var clock = new ManualUIClock();
        var root = new UIRoot { Clock = clock };
        using (var fastTicker = new ChartMotionTicker())
        {
            fastTicker.Begin(root, new ChartScroll(0, 60_000, 1000, false));
            fastTicker.TrackDetail(new Ref<Element>(), [new ChartSeries("CPU", [10, 90], default)], 100f);
            Assert.Equal(TimeSpan.FromMilliseconds(16), clock.NextDue);
        }
        using var relaxedTicker = new ChartMotionTicker();
        relaxedTicker.Begin(root, new ChartScroll(0, 60_000, 1000, false));
        relaxedTicker.TrackDetail(new Ref<Element>(), [new ChartSeries("CPU", [50, 50.5f], default)], 100f);
        Assert.Equal(TimeSpan.FromMilliseconds(32), clock.NextDue);
    }

    sealed class StepClock : UIClock
    {
        TimeSpan _now;

        public StepClock(TimeSpan now) => _now = now;
        public override TimeSpan Now => _now;
        public int Scheduled { get; private set; }
        public void Advance(TimeSpan delta) => _now += delta;

        public override IDisposable Schedule(TimeSpan delay, Action callback)
        {
            Scheduled++;
            return new Noop();
        }

        sealed class Noop : IDisposable
        {
            public void Dispose() { }
        }
    }
}
