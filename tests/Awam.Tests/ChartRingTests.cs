using System;
using System.Linq;
using Awam.App;
using AwAUI;
using AwAUI.Graphics;
using AwAUI.Render;

namespace Awam.Tests;

public class ChartRingTests
{
    [Fact]
    public void IrregularSamples_ReuseTexturesBetweenTicks_AndOnlyRefreshTheTail()
    {
        using var cache = new ChartPaintCache(8 << 20);
        var plot = new Rect(3, 5, 900, 50);
        var stroke = new Stroke(2, StrokeCap.Round, StrokeJoin.Round);
        var geometry = cache.Series(0);
        long[] times = [0, 997, 2006, 3001];
        float[] values = [14, 55, 32, 27];
        DisplayList Draw(float shift)
        {
            var scroll = new ChartScroll(times[^1], 60_000, 1000, true) { SampleTimes = times };
            Assert.True(geometry.Ensure(values, plot, 100, true, true, true, scroll));
            using var dc = new DrawingContext();
            Assert.True(cache.Raster!.TryDraw(dc, geometry, plot, ChartPalette.Dark.Cpu, stroke, shift, 1, scroll, 0.3f, 0));
            return Assert.Single(dc.Finish().Resources.OfType<DisplayList>());
        }
        var original = Draw(-12.3f);
        var tiles = original.Resources.OfType<Bitmap>().Distinct().ToArray();
        Assert.True(tiles.Length > 1);
        var versions = tiles.Select(b => b.Version).ToArray();
        Assert.Same(original, Draw(-3.7f));
        Assert.Equal(versions, tiles.Select(b => b.Version));
        times = [.. times, 3989];
        values = [.. values, 91];
        var advanced = Draw(-14.9f);
        Assert.NotSame(original, advanced);
        Assert.All(tiles, b => Assert.Contains(b, advanced.Resources));
        Assert.InRange(tiles.Where((b, i) => b.Version != versions[i]).Count(), 1, tiles.Length - 1);
        cache.Dispose();
        Assert.All(tiles, b => Assert.True(b.IsDisposed));
    }

    // Use a time grid with exactly integral device-pixel movement. A cold render
    // then gives a pixel reference even if a sample crosses a texture boundary.
    [Theory]
    [InlineData(120, 1f)]
    [InlineData(240, 1.25f)]
    [InlineData(480, 2f)]
    public void ScrollingThroughWrap_MatchesColdRender(int width, float scale)
    {
        var renderer = new SoftwareRenderBackend { RasterThreads = 1 };
        var size = new PixelSize((int)(width * scale), (int)(48 * scale));
        var bounds = new Rect(0, 0, width, 48);
        var color = ChartPalette.Dark.Cpu;
        using var target = (BitmapRenderTarget)renderer.CreateOffscreenTarget(size, scale);
        using var expected = (BitmapRenderTarget)renderer.CreateOffscreenTarget(size, scale);
        using var cache = new ChartPaintCache(8 << 20);
        var stroke = new Stroke(1.8f, StrokeCap.Round, StrokeJoin.Round);
        var values = Enumerable.Range(0, 156).Select(i => i % 37 == 0 ? float.NaN : (float)(14 + i * 29 % 72)).ToArray();
        for (int frame = 0; frame < 85; frame++)
        {
            long[] times = Enumerable.Range(frame, 68).Select(i => i * 1000L).ToArray();
            var samples = values[frame..(frame + times.Length)];
            if (frame == 78) samples[22] = 96;
            if (frame == 81) color = ChartPalette.Light.Memory;
            var timeline = new ChartScroll(times[^1], 60_000, 1000, true) { SampleTimes = times };
            float max = frame == 83 ? 200 : 100;
            float shift = (frame % 4 - 2) * 0.37f / scale;
            void Draw(ChartPaintCache current, BitmapRenderTarget surface)
            {
                using var dc = new DrawingContext();
                var geometry = current.Series(0);
                Assert.True(geometry.Ensure(samples, bounds, max, true, true, true, timeline));
                Assert.True(current.Raster!.TryDraw(dc, geometry, bounds, color, stroke, shift, scale, timeline, 0.3f, 0));
                surface.Render(dc.Finish(), new RenderOptions(default));
            }
            Draw(cache, target);
            if (frame % 5 != 0 && frame < 57) continue;
            using var fresh = new ChartPaintCache(8 << 20);
            Draw(fresh, expected);
            int worst = 0, worstX = 0, worstY = 0;
            for (int y = 0; y < size.Height; y++)
            {
                var a = target.Bitmap.GetRow(y);
                var b = expected.Bitmap.GetRow(y);
                for (int j = 3; j < a.Length; j += 4)
                {
                    int error = Math.Abs(a[j] - b[j]);
                    if (error > worst) (worst, worstX, worstY) = (error, j / 4, y);
                }
            }
            Assert.True(worst <= 14, $"Frame {frame}: alpha error {worst} at {worstX},{worstY}");
        }
    }
}
