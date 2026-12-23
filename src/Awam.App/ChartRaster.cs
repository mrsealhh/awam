using System;
using AwAUI;
using AwAUI.Graphics;
using AwAUI.Render;

namespace Awam.App;

// A stationary ring in device pixels. Only changed tiles get a new GPU texture
// version. Between samples a single transform scrolls the retained image quads.
internal sealed class ChartRaster(int byteBudget) : IDisposable
{
    static readonly SoftwareRenderBackend s_raster = new() { RasterThreads = 1 };
    BitmapRenderTarget[] _tiles = [];
    DisplayList? _strip;
    ChartScroll _previous;
    float[]? _values;
    Style _style;
    double _offset;
    long _bufferBytes;

    public bool HasBuffer => _tiles.Length > 0;
    public long BufferBytes => _bufferBytes;
    internal int FullRedraws { get; private set; }
    internal int AppendRedraws { get; private set; }

    readonly record struct Style(Rect Plot, float Scale, float YMax, Color Color, Stroke Stroke,
        float TopAlpha, float BottomAlpha, long WindowMs, long IntervalMs);

    public bool TryDraw(DrawingContext dc, SeriesGeometry geometry, Rect plot, Color color, Stroke stroke,
        float shift, float scale, ChartScroll timeline, float topAlpha, float bottomAlpha)
    {
        if (!timeline.Enabled || !geometry.Timed || timeline.SampleTimes is not { Length: > 0 } times ||
            timeline.WindowMs <= 0 || timeline.MaxElapsedMs <= 0 || !float.IsFinite(scale) || scale <= 0 ||
            plot.IsEmpty || !plot.IsFinite || times[^1] != timeline.FrameEndMs)
        {
            ReleaseBuffer();
            return false;
        }

        var style = new Style(plot, scale, geometry.YMax, color, stroke, topAlpha, bottomAlpha,
            timeline.WindowMs, timeline.MaxElapsedMs);
        if (_strip is null || style != _style || !ReferenceEquals(geometry.Values, _values) || timeline != _previous)
        {
            if (!Update(geometry, style, timeline)) return false;
        }

        dc.Save();
        dc.ClipRect(plot, false);
        dc.Translate(plot.Left - shift, plot.Top);
        dc.DrawDisplayList(_strip!);
        dc.Restore();
        return true;
    }

    bool Update(SeriesGeometry geometry, Style style, ChartScroll timeline)
    {
        float scale = style.Scale;
        var plot = style.Plot;
        double width = (double)plot.Width * scale;
        double pixelsPerMs = width / timeline.WindowMs;
        int guard = (int)Math.Ceiling(style.Stroke.Width * scale / 2) + 2;
        int pad = (int)Math.Ceiling(pixelsPerMs * timeline.MaxElapsedMs) + guard;
        int height = (int)Math.Ceiling(plot.Height * scale);
        // Small charts need few quads. Allow a texel on both sides of each
        // tile for bilinear filtering without softening the shared edge twice.
        int count = width >= 800 ? 5 : 2;
        int tileWidth = (int)Math.Ceiling((width + 2 * pad) / count);
        int length = tileWidth * count;
        var size = new PixelSize(tileWidth + 2, height);
        if (height < 1 || tileWidth < 1 || (long)size.Width * height * count > byteBudget / 4)
        {
            ReleaseBuffer();
            return false;
        }
        if (_tiles.Length != count || _tiles[0].PixelSize != size || _tiles[0].Scale != scale)
        {
            ReleaseBuffer();
            _tiles = new BitmapRenderTarget[count];
            for (int i = 0; i < count; i++)
                _tiles[i] = (BitmapRenderTarget)s_raster.CreateOffscreenTarget(size, scale);
            _bufferBytes = (long)size.Width * size.Height * count * 4;
        }

        var times = timeline.SampleTimes!;
        bool append = _strip is not null && _style == style && CanAppend(times, geometry.Values, timeline);
        if (append && timeline.FrameEndMs == _previous.FrameEndMs)
        {
            _values = geometry.Values;
            _previous = timeline;
            return true;
        }
        if (append) AppendRedraws++;
        else FullRedraws++;
        double advance = append ? (timeline.FrameEndMs - _previous.FrameEndMs) * pixelsPerMs : 0;
        _offset = append ? (_offset + advance) % length : 0;
        int first = (int)_offset;
        int end = first + length;
        int dirty = append ? Math.Max(first, (int)Math.Floor(_offset + pad + width - advance) - guard) : first;
        // Include the segment crossing the dirty boundary and the join before it.
        int start = 0;
        if (append)
        {
            long from = timeline.FrameEndMs - (long)Math.Ceiling((_offset + pad + width - dirty + guard) / pixelsPerMs);
            int index = Array.BinarySearch(times, from);
            start = Math.Max(0, (index < 0 ? ~index : index) - 2);
        }
        var (line, area, _) = geometry.TimedPaths(start);
        var paint = geometry.AreaPaint(plot, style.Color, style.TopAlpha, style.BottomAlpha);
        // Work in unwrapped coordinates. Both sides of a seam receive the same
        // texels; only the dirty columns of each render target are cleared.
        for (int i = (dirty - 1) / tileWidth; i * tileWidth - 1 < end; i++)
        {
            int x = i * tileWidth - 1;
            int left = Math.Max(dirty, x);
            int right = Math.Min(end, x + size.Width);
            if (left >= right) continue;
            using var recorder = new DrawingContext();
            recorder.Translate((float)((_offset + pad - x) / scale) - plot.Left, -plot.Top);
            if (area is not null) recorder.FillPath(area, paint);
            if (line is not null) recorder.StrokePath(line, style.Color, style.Stroke);
            var target = _tiles[i % count];
            target.Render(recorder.Finish(), new RenderOptions(default, new PixelRect(left - x, 0, right - left, height)));
            target.Bitmap.Invalidate();
        }

        using var strip = new DrawingContext();
        for (int i = first / tileWidth; i * tileWidth < end; i++)
        {
            float x = (float)((i * tileWidth - _offset - pad) / scale);
            float next = (float)(((i + 1) * tileWidth - _offset - pad) / scale);
            strip.Save();
            strip.ClipRect(Rect.FromLTRB(x, 0, next, plot.Height), false);
            strip.DrawImage(_tiles[i % count].Bitmap, new Rect(x - 1f / scale, 0, size.Width / scale, height / scale), ImageSampling.Linear);
            strip.Restore();
        }
        _strip = strip.Finish();
        _style = style;
        _values = geometry.Values;
        _previous = timeline;
        return true;
    }

    bool CanAppend(long[] times, float[] values, ChartScroll timeline)
    {
        long elapsed = timeline.FrameEndMs - _previous.FrameEndMs;
        if (elapsed < 0 || elapsed >= timeline.WindowMs) return false;
        var old = _previous.SampleTimes!;
        int skip = Array.BinarySearch(old, times[0]);
        if (skip < 0 || old.Length - skip > times.Length) return false;
        // A trimmed oldest sample is already baked into the retained strip on the left; it simply exits the
        // viewport with the next scroll offset. Demanding its erasure here forced a full tile rebuild every
        // second for rolling 60 s device windows (whose oldest sample sits exactly on the lag edge).
        int shared = old.Length - skip;
        return old.AsSpan(skip).SequenceEqual(times.AsSpan(0, shared)) &&
            _values.AsSpan(skip).SequenceEqual(values.AsSpan(0, shared));
    }

    public void Dispose() => ReleaseBuffer();

    public void Clear() => ReleaseBuffer();

    public void ReleaseBuffer()
    {
        foreach (var tile in _tiles) tile.Dispose();
        _tiles = [];
        _strip = null;
        _previous = default;
        _values = null;
        _style = default;
        _offset = 0;
        _bufferBytes = 0;
    }
}
