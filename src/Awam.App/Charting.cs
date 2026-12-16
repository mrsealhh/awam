using System;
using System.Collections.Generic;
using AwAUI;
using AwAUI.Graphics;
using AwAUI.UI;
using Color = AwAUI.Color;

namespace Awam.App;

public sealed class ChartSeries
{
    public ChartSeries(string name, float[] values, Color color)
    {
        Name = name;
        Values = values;
        Color = color;
    }

    public string Name { get; }
    public float[] Values { get; }
    public Color Color { get; }
}

public sealed class ChartPalette
{
    public Color Cpu { get; init; }
    public Color Memory { get; init; }
    public Color Disk { get; init; }
    public Color Net { get; init; }
    public Color Gpu { get; init; }
    public Color Grid { get; init; }
    public Color GridStrong { get; init; }
    public Color Cursor { get; init; }
    public Color Selection { get; init; }

    public static ChartPalette Dark { get; } = new()
    {
        Cpu = Color.Parse("#46cff4"),
        Memory = Color.Parse("#9b8cff"),
        Disk = Color.Parse("#f4b446"),
        Net = Color.Parse("#4fd18b"),
        Gpu = Color.Parse("#ff7aa8"),
        Grid = Color.Parse("#2f2f2f"),
        GridStrong = Color.Parse("#3a3a3a"),
        Cursor = Color.Parse("#f1f2f6"),
        Selection = Color.Parse("#4cc2ff"),
    };

    public static ChartPalette Light { get; } = new()
    {
        Cpu = Color.Parse("#0a8bbd"),
        Memory = Color.Parse("#6a52ec"),
        Disk = Color.Parse("#c27a00"),
        Net = Color.Parse("#1f9d55"),
        Gpu = Color.Parse("#d6336c"),
        Grid = Color.Parse("#e1e1e1"),
        GridStrong = Color.Parse("#cccccc"),
        Cursor = Color.Parse("#1b1c22"),
        Selection = Color.Parse("#0067c0"),
    };
}

/// <summary>Mutable hover state updated from pointer handlers. Never touches reactive State, so moving the pointer rebuilds zero components.</summary>
public sealed class ChartHover
{
    public bool Visible;
    public float Ratio;

    public void Update(float ratio)
    {
        Ratio = Math.Clamp(ratio, 0f, 1f);
        Visible = true;
    }

    public void Clear() => Visible = false;
}

/// <summary>Pure DrawingContext renderers for the custom vector charts. No JS, no WebView, no per-point heap allocations.</summary>
public static class ChartRenderer
{
    static readonly Stroke s_line = new(1.8f, StrokeCap.Round, StrokeJoin.Round);
    static readonly Stroke s_lineStrong = new(2.1f, StrokeCap.Round, StrokeJoin.Round);
    static readonly Stroke s_lineThin = new(1.35f, StrokeCap.Round, StrokeJoin.Round);

    static readonly GradientStop[] s_areaStops = new GradientStop[2];

    public static Rect PlotArea(in Rect box, float insetTop = 4f, float insetBottom = 3f)
    {
        return Rect.FromLTRB(box.Left + 1f, box.Top + insetTop, Math.Max(box.Left + 2f, box.Right - 1f), Math.Max(box.Top + insetTop + 1f, box.Bottom - insetBottom));
    }

    static Point MapPoint(int index, int count, float value, in Rect plot, float yMax)
    {
        float x = count <= 1 ? plot.Left + plot.Width * 0.5f : plot.Left + plot.Width * index / (count - 1f);
        float norm = yMax > 0 ? Math.Clamp(value / yMax, 0f, 1f) : 0f;
        float y = plot.Bottom - norm * plot.Height;
        return new Point(x, y);
    }

    static bool IsFinitePoint(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

    static VectorPath? BuildLinePath(float[] values, in Rect plot, float yMax, bool smooth, out int firstIndex, out int lastIndex)
    {
        int n = values.Length;
        firstIndex = -1;
        lastIndex = -1;
        for (int i = 0; i < n; i++)
        {
            if (!IsFinitePoint(values[i])) continue;
            if (firstIndex < 0) firstIndex = i;
            lastIndex = i;
        }
        if (firstIndex < 0) return null;
        var pb = new PathBuilder();
        // Build contiguous runs of finite values (normally one run; NaN prefix marks missing buckets).
        int i0 = 0;
        while (i0 < n)
        {
            while (i0 < n && !IsFinitePoint(values[i0])) i0++;
            if (i0 >= n) break;
            int start = i0;
            while (i0 + 1 < n && IsFinitePoint(values[i0 + 1])) i0++;
            int end = i0;
            var p = MapPoint(start, n, values[start], plot, yMax);
            pb.MoveTo(p);
            if (end == start) { i0 = end + 1; continue; }
            if (!smooth || end - start < 2)
            {
                for (int i = start + 1; i <= end; i++)
                    pb.LineTo(MapPoint(i, n, values[i], plot, yMax));
            }
            else
            {
                for (int i = start; i < end; i++)
                {
                    var p0 = MapPoint(Math.Max(start, i - 1), n, values[Math.Max(start, i - 1)], plot, yMax);
                    var p1 = MapPoint(i, n, values[i], plot, yMax);
                    var p2 = MapPoint(i + 1, n, values[i + 1], plot, yMax);
                    var p3 = MapPoint(Math.Min(end, i + 2), n, values[Math.Min(end, i + 2)], plot, yMax);
                    var c1 = new Point(p1.X + (p2.X - p0.X) / 6f, p1.Y + (p2.Y - p0.Y) / 6f);
                    var c2 = new Point(p2.X - (p3.X - p1.X) / 6f, p2.Y - (p3.Y - p1.Y) / 6f);
                    pb.CubicTo(c1, c2, p2);
                }
            }
            i0 = end + 1;
        }
        return pb.ToPathShared();
    }

    static VectorPath? BuildAreaPath(float[] values, in Rect plot, float yMax, bool smooth)
    {
        // Build a closed area path over the same finite range as BuildLinePath.
        int n = values.Length;
        int start = -1, end = -1;
        for (int i = 0; i < n; i++)
        {
            if (!IsFinitePoint(values[i])) continue;
            if (start < 0) start = i;
            end = i;
        }
        var pb = new PathBuilder();
        var first = MapPoint(start, n, values[start], plot, yMax);
        pb.MoveTo(new Point(first.X, plot.Bottom));
        pb.LineTo(first);
        if (!smooth || end - start < 2)
        {
            for (int i = start + 1; i <= end; i++) pb.LineTo(MapPoint(i, n, values[i], plot, yMax));
        }
        else
        {
            for (int i = start; i < end; i++)
            {
                var p0 = MapPoint(Math.Max(start, i - 1), n, values[Math.Max(start, i - 1)], plot, yMax);
                var p1 = MapPoint(i, n, values[i], plot, yMax);
                var p2 = MapPoint(i + 1, n, values[i + 1], plot, yMax);
                var p3 = MapPoint(Math.Min(end, i + 2), n, values[Math.Min(end, i + 2)], plot, yMax);
                pb.CubicTo(new Point(p1.X + (p2.X - p0.X) / 6f, p1.Y + (p2.Y - p0.Y) / 6f),
                    new Point(p2.X - (p3.X - p1.X) / 6f, p2.Y - (p3.Y - p1.Y) / 6f), p2);
            }
        }
        pb.LineTo(new Point(MapPoint(end, n, values[end], plot, yMax).X, plot.Bottom));
        pb.Close();
        return pb.ToPathShared();
    }

    public static void DrawSparkline(DrawingContext dc, Rect bounds, float[] values, Color color, float yMax, Color baseline, Color gridStrong)
    {
        var plot = PlotArea(bounds, 5f, 3f);
        // subtle bottom baseline
        dc.FillRect(Rect.FromLTRB(plot.Left, plot.Bottom, plot.Right, plot.Bottom + 1f), baseline);
        if (values.Length == 0) return;
        if (yMax <= 0) yMax = 1f;
        int n = values.Length;
        int first = -1, last = -1;
        for (int i = 0; i < n; i++)
            if (IsFinitePoint(values[i])) { if (first < 0) first = i; last = i; }
        if (first < 0) return;

        var area = BuildAreaPath(values, plot, yMax, smooth: n <= 96);
        if (area is not null)
        {
            s_areaStops[0] = new GradientStop(0f, color.WithAlpha(0.30f));
            s_areaStops[1] = new GradientStop(1f, color.WithAlpha(0.0f));
            var brush = new LinearGradientBrush(new Point(plot.Left, plot.Top), new Point(plot.Left, plot.Bottom), s_areaStops);
            dc.FillPath(area, new Paint(brush));
        }
        var line = BuildLinePath(values, plot, yMax, smooth: n <= 72, out _, out _);
        if (line is not null) dc.StrokePath(line, color, s_line);
        if (last >= 0)
        {
            var p = MapPoint(last, n, values[last], plot, yMax);
            dc.FillRoundRect(new RoundRect(new Rect(p.X - 2.5f, p.Y - 2.5f, 5f, 6f), 2.5f), color);
            dc.FillRoundRect(new RoundRect(new Rect(p.X - 4.5f, p.Y - 4.5f, 9f, 10f), 4.5f), color.WithAlpha(0.22f));
        }
        _ = gridStrong;
    }

    public static void DrawLines(DrawingContext dc, Rect bounds, ChartSeries[] series, float yMax, ChartPalette palette, float strokeWidth = 2f, bool grid = true, bool smooth = true, bool endDots = true, ChartHover? hover = null, float cursorValue = float.NaN)
    {
        var plot = PlotArea(bounds, 8f, 6f);
        if (yMax <= 0) yMax = 1f;
        if (grid)
        {
            const int rows = 4;
            for (int r = 0; r <= rows; r++)
            {
                float y = MathF.Round(plot.Top + plot.Height * r / rows);
                dc.FillRect(new Rect(plot.Left, y, plot.Width, 1f), r == rows ? palette.GridStrong.WithAlpha(0.85f) : palette.Grid.WithAlpha(0.70f));
            }
            const int cols = 8;
            for (int c = 1; c < cols; c++)
            {
                float x = MathF.Round(plot.Left + plot.Width * c / cols);
                dc.FillRect(new Rect(x, plot.Top, 1f, plot.Height), palette.Grid.WithAlpha(0.36f));
            }
        }

        if (series.Length == 0) return;
        int n = series[0].Values.Length;
        if (n == 1)
        {
            // Single-point series: render a dot; no line path is possible.
            foreach (var s in series)
            {
                if (s.Values.Length == 0 || !IsFinitePoint(s.Values[0])) continue;
                var p = MapPoint(0, 1, s.Values[0], plot, yMax);
                dc.FillRoundRect(new RoundRect(new Rect(p.X - 3.5f, p.Y - 3.5f, 7f, 7f), 3.5f), s.Color);
            }
            return;
        }

        var stroke = strokeWidth >= 2f ? s_lineStrong : strokeWidth >= 1.7f ? s_line : s_lineThin;
        float alphaFill = series.Length > 1 ? 0.13f : 4f / 17f;
        foreach (var s in series)
        {
            if (alphaFill > 0)
            {
                var area = BuildAreaPath(s.Values, plot, yMax, smooth);
                if (area is not null)
                {
                    s_areaStops[0] = new GradientStop(0f, s.Color.WithAlpha(alphaFill));
                    s_areaStops[1] = new GradientStop(1f, s.Color.WithAlpha(0.0f));
                    var brush = new LinearGradientBrush(new Point(plot.Left, plot.Top), new Point(plot.Left, plot.Bottom), s_areaStops);
                    dc.FillPath(area, new Paint(brush));
                }
            }
            var line = BuildLinePath(s.Values, plot, yMax, smooth, out _, out int last);
            if (line is not null) dc.StrokePath(line, s.Color, stroke);
            if (endDots && last >= 0)
            {
                var p = MapPoint(last, n, s.Values[last], plot, yMax);
                dc.FillRoundRect(new RoundRect(new Rect(p.X - 5f, p.Y - 5f, 10f, 11f), 5f), s.Color.WithAlpha(0.22f));
                dc.FillRoundRect(new RoundRect(new Rect(p.X - 3f, p.Y - 3f, 6f, 7f), 3f), s.Color);
            }
        }

        // Crosshair hover drawn on top of the static data layer. Pointer moves only invalidate paint.
        if (hover is { Visible: true } && series.Length > 0)
        {
            int index = Math.Clamp((int)MathF.Round(hover.Ratio * (n - 1)), 0, n - 1);
            float x = MathF.Round(MapPoint(index, n, 0, plot, yMax).X);
            dc.FillRect(new Rect(x, plot.Top, 1f, plot.Height), palette.Cursor.WithAlpha(0.42f));
            foreach (var s in series)
            {
                if (s.Values.Length != n || !IsFinitePoint(s.Values[index])) continue;
                var p = MapPoint(index, n, s.Values[index], plot, yMax);
                dc.FillRoundRect(new RoundRect(new Rect(p.X - 5.5f, p.Y - 5.5f, 11f, 12f), 5.5f), Color.Parse("#111923"));
                dc.FillRoundRect(new RoundRect(new Rect(p.X - 3.5f, p.Y - 3.5f, 7f, 8f), 3.5f), s.Color);
            }
        }

        if (IsFinitePoint(cursorValue))
        {
            float x = Math.Clamp(cursorValue, 0f, 1f) * plot.Width + plot.Left;
            x = MathF.Round(x);
            dc.FillRect(new Rect(x - 1f, plot.Top, 2f, plot.Height), palette.Selection.WithAlpha(0.82f));
            float top = plot.Top + 2f;
            dc.FillRoundRect(new RoundRect(new Rect(x - 4f, top, 8f, 8f), 4f), palette.Selection);
        }
    }

    /// <summary>Creates a live hoverable line chart. Pointer moves invalidate only this surface; clicks optionally switch state.</summary>
    public static DrawingSurface InteractiveChart(
        ChartSeries[] series,
        float yMax,
        ChartPalette palette,
        float strokeWidth = 2f,
        bool grid = true,
        bool smooth = true,
        bool endDots = true,
        float selectedRatio = float.NaN,
        Action<float>? onClick = null,
        string className = "chart-main")
    {
        var hover = new ChartHover();
        var chartRef = new Ref<Element>();
        DrawingSurface? surface = null;

        void Invalidate()
        {
            if (chartRef.Current is DrawingSurfaceElement ds) ds.InvalidatePaint();
        }

        surface = new DrawingSurface
        {
            Ref = chartRef,
            Class = className,
            Draw = ctx => DrawLines(ctx.DrawingContext, ctx.ContentBox, series, yMax, palette, strokeWidth, grid, smooth, endDots, hover, selectedRatio),
            OnPointerMove = e =>
            {
                var el = chartRef.Current;
                if (el is null) return;
                var r = el.GetBoundingClientRect();
                if (r.Width <= 0) return;
                hover.Update((float)((e.Position.X - r.Left) / r.Width));
                Invalidate();
            },
            OnPointerLeave = _ =>
            {
                hover.Clear();
                Invalidate();
            },
        };
        if (onClick is not null)
        {
            surface.OnClick = e =>
            {
                var el = chartRef.Current;
                if (el is null) return;
                var r = el.GetBoundingClientRect();
                if (r.Width <= 0) return;
                float ratio = Math.Clamp((float)((e.Position.X - r.Left) / r.Width), 0f, 1f);
                onClick(ratio);
            };
        }
        return surface;
    }

    public static float NiceMax(float max, float floor = 1f)
    {
        if (!float.IsFinite(max) || max <= 0) return floor;
        double value = Math.Max(max * 1.15, floor);
        double exponent = Math.Pow(10, Math.Floor(Math.Log10(value)));
        double fraction = value / exponent;
        double nice = fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 5 ? 5 : 10;
        return (float)(nice * exponent);
    }
}
