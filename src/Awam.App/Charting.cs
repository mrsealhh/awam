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
        Cpu = Color.Parse("#338ced"),
        Memory = Color.Parse("#e24d8b"),
        Disk = Color.Parse("#d28e05"),
        Net = Color.Parse("#00a888"),
        Gpu = Color.Parse("#9887ef"),
        Grid = Color.Parse("#2c2c30"),
        GridStrong = Color.Parse("#3a3a3f"),
        Cursor = Color.Parse("#e8f1ff"),
        Selection = Color.Parse("#4aa8ff"),
    };

    public static ChartPalette Light { get; } = new()
    {
        Cpu = Color.Parse("#257de0"),
        Memory = Color.Parse("#ee7fac"),
        Disk = Color.Parse("#f2a600"),
        Net = Color.Parse("#00b894"),
        Gpu = Color.Parse("#6a4ce2"),
        Grid = Color.Parse("#e6e8ec"),
        GridStrong = Color.Parse("#d6d9df"),
        Cursor = Color.Parse("#10233b"),
        Selection = Color.Parse("#1677d2"),
    };

    /// <summary>Windows Task Manager–style palette: solid Windows blue charts over pale blue-gray graph paper.</summary>
    public static ChartPalette WindowsLight { get; } = new()
    {
        Cpu = Color.Parse("#0067c0"),
        Memory = Color.Parse("#9b4f96"),
        Disk = Color.Parse("#2e9b3e"),
        Net = Color.Parse("#c27230"),
        Gpu = Color.Parse("#0067c0"),
        Grid = Color.Parse("#d7e5f3"),
        GridStrong = Color.Parse("#b5cde3"),
        Cursor = Color.Parse("#1a1a1a"),
        Selection = Color.Parse("#0067c0"),
    };

    public static ChartPalette WindowsDark { get; } = new()
    {
        Cpu = Color.Parse("#4cc2ff"),
        Memory = Color.Parse("#d48bd0"),
        Disk = Color.Parse("#6ccb5f"),
        Net = Color.Parse("#e0a060"),
        Gpu = Color.Parse("#4cc2ff"),
        Grid = Color.Parse("#2d3b4a"),
        GridStrong = Color.Parse("#3f5062"),
        Cursor = Color.Parse("#f2f6fa"),
        Selection = Color.Parse("#4cc2ff"),
    };
}

/// <summary>Continuous right-edge scroll phase for live curves: elapsed time since the newest sample / window duration.</summary>
public readonly record struct ChartScroll(long FrameEndMs, long WindowMs, long MaxElapsedMs, bool Enabled)
{
    // Reuse the same clock for every series in a live frame. Only the viewport moves.
    public long[]? SampleTimes { get; init; }

    public float XRatio(long stamp) => 1f + (float)((stamp - FrameEndMs) / (double)WindowMs);

    // Same cubic as the vector path: linear in time, horizontal tangents at the samples.
    public float ValueAt(float[] values, float relativeToEnd)
    {
        if (SampleTimes is not { Length: > 0 } times || times.Length != values.Length) return float.NaN;
        long stamp = FrameEndMs + (long)Math.Round(relativeToEnd * WindowMs);
        int i = Array.BinarySearch(times, stamp);
        if (i >= 0) return values[i];
        i = ~i;
        if (i == 0) return float.NaN;
        if (i == times.Length) return values[^1];
        float t = (stamp - times[i - 1]) / (float)(times[i] - times[i - 1]);
        return values[i - 1] + (values[i] - values[i - 1]) * (t * t * (3f - 2f * t));
    }

    public float DataRatio(float screenRatio) => Math.Clamp(screenRatio + Fraction(), 0f, 1f);

    public float Fraction() => Fraction(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    public float Fraction(long nowMs)
    {
        if (!Enabled || WindowMs <= 0) return 0f;
        long elapsed = nowMs - FrameEndMs;
        if (SampleTimes is not null)
        {
            // Play one sample behind the labels. At rollover the old and new frame then
            // project a timestamp to exactly the same screen coordinate, even with jitter.
            long lag = Math.Max(0, MaxElapsedMs);
            return (float)(Math.Clamp(elapsed - lag, -lag, lag) / (double)WindowMs);
        }
        if (elapsed <= 0) return 0f;
        if (MaxElapsedMs > 0 && elapsed > MaxElapsedMs) elapsed = MaxElapsedMs;
        return (float)Math.Clamp(elapsed / (double)WindowMs, 0.0, 1.0);
    }
}

/// <summary>Groups on one UI root share a timer, so coincident updates request a single window frame.</summary>
public sealed class ChartMotionTicker : IDisposable
{
    static readonly List<ChartMotionTicker> s_live = [];
    readonly List<Surface> _surfaces = [with(capacity: 16)];
    readonly Func<bool>? _isActive;
    UIRoot? _root;
    WindowPulse? _pulse;
    long _dueMs;
    bool _pending;
    bool _disposed;
    long _stopAtMs;
    const int SlowHistoryMs = 250;
    const int SmallChartMs = 100;
    const int DetailChartMs = 32;
    bool _longHistory;
    bool _smooth;
    long _elapsedMs;
    long _intervalMs = 1000;
    int _scheduledMs;

    readonly record struct Surface(Ref<Element> Reference, int PeriodMs, Func<bool>? Enabled, long NextDueMs);

    public ChartMotionTicker(Func<bool>? isActive = null)
    {
        _isActive = isActive;
        lock (s_live) s_live.Add(this);
    }

    public bool Active { get; set; } = true;
    public bool IsAnimating => _pending;
    public int FrameCount { get; private set; }

    public static void WakeAll()
    {
        lock (s_live)
            for (int i = 0; i < s_live.Count; i++) s_live[i].Wake();
    }

    public void Begin(UIRoot? root, ChartScroll scroll = default)
    {
        _surfaces.Clear();
        if (_disposed) return;
        if (!ReferenceEquals(_root, root) || !ReferenceEquals(_pulse?.Clock, root?.Clock))
        {
            Stop();
            _root = root;
            _pulse = root?.Clock is { } clock ? WindowPulse.For(root, clock) : null;
        }
        _elapsedMs = 0;
        _intervalMs = Math.Max(1, scroll.MaxElapsedMs);
        // Once Fraction clamps, the picture cannot change until the next sample.
        _stopAtMs = scroll.Enabled && scroll.MaxElapsedMs > 0
            ? scroll.FrameEndMs + _intervalMs * (scroll.SampleTimes is null ? 1 : 2) : 0;
        _longHistory = scroll.WindowMs > 60_000;
        _smooth = false;
        if (!ShouldAnimate()) Stop();
    }

    // Detail charts use ~30 fps for quiet motion and 60 fps when the trace is moving vertically;
    // small overview sparklines stay at ~10 fps. Surface due times are independent so mixed
    // cadences never skip each other's frames.
    int Period(float[] values, float max, bool detail)
    {
        if (_longHistory) return SlowHistoryMs;
        int relaxed = detail ? DetailChartMs : SmallChartMs;
        if (values.Length < 2 || max <= 0) return relaxed;

        // Estimate vertical travel at the relaxed cadence. Most sparklines are
        // only 36–48 px high; reserve extra frames for visible movement.
        float delta = Math.Abs(values[^1] - values[^2]) / max;
        int height = detail ? 240 : 48;
        double pixelsPerFrame = delta * height * relaxed / _intervalMs;
        return double.IsFinite(pixelsPerFrame) && pixelsPerFrame > 1.25 ? relaxed / 2 : relaxed;
    }

    public Ref<Element>? TrackSparkline(float[] values, float max, Func<bool>? enabled = null)
    {
        if (!Active || values.Length < 2) return null;
        var reference = new Ref<Element>();
        Add(reference, Period(values, max, false), enabled);
        return reference;
    }

    public void TrackDetail(Ref<Element> reference, ChartSeries[] series, float max, Func<bool>? enabled = null)
    {
        int period = int.MaxValue;
        foreach (var line in series)
            if (line.Values.Length > 1) period = Math.Min(period, Period(line.Values, max, true));
        if (period != int.MaxValue && Active) Add(reference, period, enabled);
    }

    public Ref<Element> Track()
    {
        var reference = new Ref<Element>();
        Track(reference);
        return reference;
    }

    public void Track(Ref<Element> reference, Func<bool>? enabled = null) => Add(reference, DetailChartMs, enabled);

    void Add(Ref<Element> reference, int ms, Func<bool>? enabled = null)
    {
        long due = _elapsedMs + ms;
        _surfaces.Add(new Surface(reference, ms, enabled, due));
        if (ms <= 34) _smooth = true;
        if (_pending && due < _elapsedMs + _scheduledMs) Stop();
        Wake();
    }

    /// <summary>Detail charts opt into host frame-synced painting so scroll stays vsync-smooth.</summary>
    internal bool WantsSmoothFrames => Active && _smooth;

    bool ShouldAnimate() => Active && (_isActive is null || _isActive());

    void Stop()
    {
        if (!_pending) return;
        _pending = false;
        _pulse!.Cancel(this);
    }

    void Wake()
    {
        if (!_disposed && !_pending && _surfaces.Count > 0 && ShouldAnimate()) Schedule();
    }

    void Schedule()
    {
        if (_pulse is null) return;
        long next = long.MaxValue;
        for (int i = 0; i < _surfaces.Count; i++)
            if (_surfaces[i].NextDueMs < next) next = _surfaces[i].NextDueMs;
        long delay = next == long.MaxValue ? int.MaxValue : Math.Max(1, next - _elapsedMs);
        _scheduledMs = (int)Math.Min(int.MaxValue, delay);
        _pending = true;
        _pulse.Schedule(this, _scheduledMs);
    }

    void OnTick()
    {
        _pending = false;
        if (_disposed || _root is null || _surfaces.Count == 0 || !ShouldAnimate()) return;
        bool last = _stopAtMs != 0 && DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() >= _stopAtMs;
        _elapsedMs += _scheduledMs;
        var viewport = _root.ViewportSize;
        for (int i = 0; i < _surfaces.Count; i++)
        {
            var item = _surfaces[i];
            if (!last && item.NextDueMs > _elapsedMs) continue;
            if (!last)
            {
                long next = item.NextDueMs + item.PeriodMs;
                if (next <= _elapsedMs) next = _elapsedMs + item.PeriodMs;
                _surfaces[i] = item with { NextDueMs = next };
            }
            if (item.Enabled is { } enabled && !enabled()) continue;
            if (item.Reference.Current is not DrawingSurfaceElement surface || !surface.IsAttached) continue;
            var r = surface.GetBoundingClientRect();
            if (r.Bottom <= 0 || r.Right <= 0 || r.Top >= viewport.Height || r.Left >= viewport.Width) continue;
            surface.InvalidatePaint();
            FrameCount++;
        }
        if (!last) Schedule();
    }

    // Chart groups have independent lifetimes and cadences. Use a weak key so a
    // retired window (including the tray popup) is never kept alive by its timer.
    sealed class WindowPulse
    {
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UIRoot, WindowPulse> s_windows = new();
        readonly List<ChartMotionTicker> _waiting = new(3);
        readonly Action _tick;
        readonly UIRoot _root;
        UIHost? _host;
        IDisposable? _timer;
        long _next;
        bool _dispatching;
        bool _frameSubscribed;
        bool _frameRequested;

        public UIClock Clock { get; }
        long Now => Clock.Now.Ticks / TimeSpan.TicksPerMillisecond;

        WindowPulse(UIRoot root, UIClock clock)
        {
            _root = root;
            _host = root.Host;
            Clock = clock;
            _tick = Dispatch;
        }

        public static WindowPulse For(UIRoot root, UIClock clock)
        {
            if (s_windows.TryGetValue(root, out var pulse))
            {
                if (pulse.Clock == clock) return pulse;
                pulse.Detach();
            }
            pulse = new(root, clock);
            s_windows.AddOrUpdate(root, pulse);
            return pulse;
        }

        bool CanUseFrames()
        {
            _host ??= _root.Host;
            return _host is not null && Clock is not ManualUIClock;
        }

        bool WantsFrames()
        {
            if (!CanUseFrames()) return false;
            for (int i = 0; i < _waiting.Count; i++)
                if (_waiting[i].WantsSmoothFrames) return true;
            return false;
        }

        void Detach()
        {
            if (_frameSubscribed && _host is not null) _host.FrameCompleted -= OnFrameCompleted;
            _frameSubscribed = false;
            _frameRequested = false;
            _timer?.Dispose();
            _timer = null;
            _next = long.MaxValue;
        }

        public void Schedule(ChartMotionTicker ticker, int delay)
        {
            ticker._dueMs = Now + delay;
            _waiting.Add(ticker);
            if (!_dispatching) Arm();
        }

        public void Cancel(ChartMotionTicker ticker)
        {
            _waiting.Remove(ticker);
            if (!_dispatching) Arm();
        }

        void Arm()
        {
            if (WantsFrames())
            {
                _timer?.Dispose();
                _timer = null;
                _next = long.MaxValue;
                if (_host is { } host)
                {
                    if (!_frameSubscribed)
                    {
                        host.FrameCompleted += OnFrameCompleted;
                        _frameSubscribed = true;
                    }
                    if (_waiting.Count > 0 && !_frameRequested)
                    {
                        _frameRequested = true;
                        host.RequestFrame();
                    }
                }
                return;
            }
            if (_frameSubscribed && _host is not null)
            {
                _host.FrameCompleted -= OnFrameCompleted;
                _frameSubscribed = false;
                _frameRequested = false;
            }
            long earliest = long.MaxValue;
            foreach (var item in _waiting) earliest = Math.Min(earliest, item._dueMs);
            if (_timer is not null && earliest == _next) return;
            _timer?.Dispose();
            _timer = null;
            _next = earliest;
            if (_waiting.Count > 0)
                _timer = Clock.Schedule(TimeSpan.FromMilliseconds(Math.Max(0, earliest - Now)), _tick);
        }

        void OnFrameCompleted(UIHost host)
        {
            _frameRequested = false;
            if (_dispatching || _waiting.Count == 0) return;
            _dispatching = true;
            long now = Now;
            try
            {
                // Frame callbacks are the vsync pulse for animated detail charts. Paint every surface
                // due on this refresh; small charts without a smooth surface stay on the UI clock.
                for (int i = _waiting.Count - 1; i >= 0; --i)
                {
                    var item = _waiting[i];
                    if (item._dueMs > now + 1) continue;
                    _waiting.RemoveAt(i);
                    item.OnTick();
                }
            }
            finally
            {
                _dispatching = false;
                Arm();
            }
        }

        void Dispatch()
        {
            _timer = null;
            _dispatching = true;
            // A few milliseconds of skew are still in the same display refresh.
            // Remove each due group before it schedules its next period.
            long cutoff = Math.Max(_next, Now) + 3;
            try
            {
                for (int i = _waiting.Count - 1; i >= 0; --i)
                {
                    var item = _waiting[i];
                    if (item._dueMs > cutoff) continue;
                    _waiting.RemoveAt(i);
                    item.OnTick();
                }
            }
            finally
            {
                _dispatching = false;
                Arm();
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        _surfaces.Clear();
        lock (s_live) s_live.Remove(this);
    }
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

/// <summary>
/// Per-surface paint cache. Line/area <see cref="VectorPath"/>s, the gradient paint and the static grid
/// <see cref="DisplayList"/> are rebuilt only when the data array, plot size or scale changes (the 1 Hz sampling
/// cadence); the ~30 fps scroll animation replays them with a translate and allocates nothing.
/// Data arrays are treated as immutable snapshots (history queries and core series return fresh copies).
/// </summary>
public sealed class ChartPaintCache : IDisposable
{
    public ChartPaintCache() { }
    internal ChartPaintCache(int byteBudget) => Raster = new ChartRaster(byteBudget);
    internal ChartRaster? Raster { get; }
    public bool HasBuffer => Raster?.HasBuffer == true;
    public long BufferBytes => Raster?.BufferBytes ?? 0;
    public bool HasCachedState => _grid is not null || _series.Length > 0 || HasBuffer;
    public void Clear()
    {
        Raster?.Clear();
        _series = [];
        _grid = null;
        _gridPlot = default;
        _gridPalette = null;
    }
    public void Dispose()
    {
        Clear();
        Raster?.Dispose();
    }

    SeriesGeometry[] _series = [];
    DisplayList? _grid;
    Rect _gridPlot;
    ChartPalette? _gridPalette;

    public SeriesGeometry Series(int index)
    {
        if (index >= _series.Length)
        {
            int oldLength = _series.Length;
            Array.Resize(ref _series, index + 1);
            for (int i = oldLength; i < _series.Length; i++) _series[i] = new SeriesGeometry();
        }
        return _series[index];
    }

    public DisplayList Grid(in Rect plot, ChartPalette palette)
    {
        if (_grid is null || _gridPlot != plot || !ReferenceEquals(_gridPalette, palette))
        {
            _grid = ChartRenderer.RecordGrid(plot, palette);
            _gridPlot = plot;
            _gridPalette = palette;
        }
        return _grid;
    }
}

public sealed class SeriesGeometry
{
    float[]? _values;
    ChartScroll _timeline;
    public bool Timed => _timeline.SampleTimes is not null;
    internal float[] Values => _values!;
    internal float YMax => _yMax;

    public Point PointAt(float ratio, float offset)
    {
        float value = _timeline.ValueAt(_values!, ratio - 1f + offset);
        if (!float.IsFinite(value)) return new Point(_plot.Right, _plot.Bottom - _plot.Height * Math.Clamp(_values![0] / _yMax, 0f, 1f));
        return new Point(_plot.Left + ratio * _plot.Width, _plot.Bottom - _plot.Height * Math.Clamp(value / _yMax, 0f, 1f));
    }
    Rect _plot;
    float _yMax;
    bool _smoothArea, _smoothLine, _extend, _hasData;
    Paint _areaPaint;
    Color _paintColor;
    float _paintTopAlpha;
    bool _hasPaint;

    VectorPath? _area, _line;
    Point _lastPoint;
    public VectorPath? Area { get { EnsureFullPaths(); return _area; } }
    public VectorPath? Line { get { EnsureFullPaths(); return _line; } }
    public Point LastPoint { get { EnsureFullPaths(); return _lastPoint; } }

    // Rasterized live plots usually only need the last few segments. Keep the full
    // paths lazy for the vector fallback and for callers inspecting the geometry.
    void EnsureFullPaths()
    {
        if (Timed && _hasData && _line is null)
            (_line, _area, _lastPoint) = TimedPaths(0);
    }

    /// <summary>Returns false when the series has no finite samples. Rebuilds paths only when an input changed.</summary>
    public bool Ensure(float[] values, in Rect plot, float yMax, bool smoothArea, bool smoothLine, bool extend, ChartScroll timeline = default)
    {
        if (timeline.SampleTimes?.Length != values.Length || timeline.WindowMs <= 0) timeline = default;
        if (_timeline == timeline && ReferenceEquals(values, _values) && plot == _plot && yMax == _yMax && smoothArea == _smoothArea && smoothLine == _smoothLine && extend == _extend)
            return _hasData;
        _timeline = timeline;
        _values = values;
        _plot = plot;
        _yMax = yMax;
        _smoothArea = smoothArea;
        _smoothLine = smoothLine;
        _extend = extend;
        if (timeline.SampleTimes is not null)
        {
            _line = _area = null;
            _lastPoint = default;
            _hasData = Array.FindLastIndex(values, float.IsFinite) >= 0;
            return _hasData;
        }
        // Overscan the right-edge extension by one plot width so a translate of up to 100% still reaches the edge.
        float extendToX = extend ? plot.Right + plot.Width : float.NaN;
        _line = ChartRenderer.LinePath(values, plot, yMax, smoothLine, out int last, extendToX);
        _hasData = _line is not null && last >= 0;
        _area = _hasData ? ChartRenderer.AreaPath(values, plot, yMax, smoothArea, extendToX) : null;
        _lastPoint = _hasData ? ChartRenderer.Map(last, values.Length, values[last], plot, yMax) : default;
        return _hasData;
    }

    // Construct stroke and fill together once per sample, never in the frame timer.
    internal (VectorPath? Line, VectorPath? Area, Point Last) TimedPaths(int start)
    {
        var times = _timeline.SampleTimes!;
        var values = Values;
        var plot = _plot;
        var yMax = _yMax;
        Point lastPoint = default;
        var line = new PathBuilder();
        var area = new PathBuilder();
        bool connected = false;
        bool hasData = false;
        for (int i = start; i < values.Length; i++)
        {
            if (!float.IsFinite(values[i])) { connected = false; continue; }
            float x = plot.Left + plot.Width * _timeline.XRatio(times[i]);
            var p = new Point(x, plot.Bottom - plot.Height * Math.Clamp(values[i] / yMax, 0f, 1f));
            if (!connected)
            {
                line.MoveTo(p);
                area.MoveTo(new Point(x, plot.Bottom));
                area.LineTo(p);
            }
            else
            {
                float dx = (x - lastPoint.X) / 3f;
                var c1 = new Point(lastPoint.X + dx, lastPoint.Y);
                var c2 = new Point(x - dx, p.Y);
                line.CubicTo(c1, c2, p);
                area.CubicTo(c1, c2, p);
            }
            lastPoint = p;
            hasData = connected = true;
            if (i + 1 == values.Length || !float.IsFinite(values[i + 1]))
            {
                if (i + 1 == values.Length)
                {
                    var tail = new Point(plot.Right + plot.Width * Math.Clamp(_timeline.MaxElapsedMs / (float)_timeline.WindowMs, 0f, 1f), p.Y);
                    line.LineTo(tail);
                    area.LineTo(tail);
                    x = tail.X;
                }
                area.LineTo(new Point(x, plot.Bottom));
                area.Close();
            }
        }
        return hasData ? (line.ToPathShared(), area.ToPathShared(), lastPoint) : default;
    }

    public Paint AreaPaint(in Rect plot, Color color, float topAlpha, float bottomAlpha)
    {
        _ = plot;
        _ = bottomAlpha;
        // Solid tinted area fill (no top-to-bottom gradient fading into the white page background).
        if (!_hasPaint || color != _paintColor || topAlpha != _paintTopAlpha)
        {
            _areaPaint = new Paint(color.WithAlpha(topAlpha));
            _paintColor = color;
            _paintTopAlpha = topAlpha;
            _hasPaint = true;
        }
        return _areaPaint;
    }
}

/// <summary>Pure DrawingContext renderers for the custom vector charts. No JS, no WebView, no per-point heap allocations.</summary>
public static class ChartRenderer
{
    static readonly Stroke s_line = new(1.8f, StrokeCap.Round, StrokeJoin.Round);
    static readonly Stroke s_lineStrong = new(2.1f, StrokeCap.Round, StrokeJoin.Round);
    static readonly Stroke s_lineThin = new(1.35f, StrokeCap.Round, StrokeJoin.Round);
    static readonly Stroke s_widgetLine = new(1.35f, StrokeCap.Round, StrokeJoin.Round);
    static readonly Stroke s_sparkThin = new(1.0f, StrokeCap.Round, StrokeJoin.Round);


    public static Rect PlotArea(in Rect box, float insetTop = 4f, float insetBottom = 3f)
    {
        return Rect.FromLTRB(box.Left + 1f, box.Top + insetTop, Math.Max(box.Left + 2f, box.Right - 1f), Math.Max(box.Top + insetTop + 1f, box.Bottom - insetBottom));
    }

    static Point MapPoint(int index, int count, float value, in Rect plot, float yMax, float xShift = 0f)
    {
        float x = count <= 1 ? plot.Left + plot.Width * 0.5f : plot.Left + plot.Width * index / (count - 1f);
        x -= xShift;
        float norm = yMax > 0 ? Math.Clamp(value / yMax, 0f, 1f) : 0f;
        float y = plot.Bottom - norm * plot.Height;
        return new Point(x, y);
    }

    static bool IsFinitePoint(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

    static VectorPath? BuildLinePath(float[] values, in Rect plot, float yMax, bool smooth, out int firstIndex, out int lastIndex, float xShift = 0f, float extendToX = float.NaN)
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
            var p = MapPoint(start, n, values[start], plot, yMax, xShift);
            pb.MoveTo(p);
            if (end > start)
            {
                if (!smooth || end - start < 2)
                {
                    for (int i = start + 1; i <= end; i++)
                        pb.LineTo(MapPoint(i, n, values[i], plot, yMax, xShift));
                }
                else
                {
                    for (int i = start; i < end; i++)
                    {
                        var p0 = MapPoint(Math.Max(start, i - 1), n, values[Math.Max(start, i - 1)], plot, yMax, xShift);
                        var p1 = MapPoint(i, n, values[i], plot, yMax, xShift);
                        var p2 = MapPoint(i + 1, n, values[i + 1], plot, yMax, xShift);
                        var p3 = MapPoint(Math.Min(end, i + 2), n, values[Math.Min(end, i + 2)], plot, yMax, xShift);
                        var c1 = new Point(p1.X + (p2.X - p0.X) / 6f, p1.Y + (p2.Y - p0.Y) / 6f);
                        var c2 = new Point(p2.X - (p3.X - p1.X) / 6f, p2.Y - (p3.Y - p1.Y) / 6f);
                        pb.CubicTo(c1, c2, p2);
                    }
                }
                if (!float.IsNaN(extendToX) && end == lastIndex)
                {
                    var tail = MapPoint(end, n, values[end], plot, yMax, xShift);
                    pb.LineTo(new Point(extendToX, tail.Y));
                }
            }
            i0 = end + 1;
        }
        return pb.ToPathShared();
    }

    static VectorPath? BuildAreaPath(float[] values, in Rect plot, float yMax, bool smooth, float xShift = 0f, float extendToX = float.NaN)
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
        if (start < 0) return null;
        var pb = new PathBuilder();
        var first = MapPoint(start, n, values[start], plot, yMax, xShift);
        pb.MoveTo(new Point(first.X, plot.Bottom));
        pb.LineTo(first);
        if (!smooth || end - start < 2)
        {
            for (int i = start + 1; i <= end; i++) pb.LineTo(MapPoint(i, n, values[i], plot, yMax, xShift));
        }
        else
        {
            for (int i = start; i < end; i++)
            {
                var p0 = MapPoint(Math.Max(start, i - 1), n, values[Math.Max(start, i - 1)], plot, yMax, xShift);
                var p1 = MapPoint(i, n, values[i], plot, yMax, xShift);
                var p2 = MapPoint(i + 1, n, values[i + 1], plot, yMax, xShift);
                var p3 = MapPoint(Math.Min(end, i + 2), n, values[Math.Min(end, i + 2)], plot, yMax, xShift);
                pb.CubicTo(new Point(p1.X + (p2.X - p0.X) / 6f, p1.Y + (p2.Y - p0.Y) / 6f),
                    new Point(p2.X - (p3.X - p1.X) / 6f, p2.Y - (p3.Y - p1.Y) / 6f), p2);
            }
        }
        var tail = MapPoint(end, n, values[end], plot, yMax, xShift);
        if (!float.IsNaN(extendToX))
        {
            pb.LineTo(new Point(extendToX, tail.Y));
            pb.LineTo(new Point(extendToX, plot.Bottom));
        }
        else
        {
            pb.LineTo(new Point(tail.X, plot.Bottom));
        }
        pb.Close();
        return pb.ToPathShared();
    }

    public static void DrawSparkline(DrawingContext dc, Rect bounds, float[] values, Color color, float yMax, Color baseline, Color gridStrong, float scrollFraction = 0f, ChartPaintCache? cache = null, ChartScroll timeline = default, float scale = 1f, bool endMarker = true)
    {
        _ = gridStrong;
        var plot = PlotArea(bounds, 5f, 3f);
        // subtle bottom baseline
        dc.FillRect(Rect.FromLTRB(plot.Left, plot.Bottom, plot.Right, plot.Bottom + 1f), baseline);
        if (values.Length == 0) return;
        if (yMax <= 0) yMax = 1f;
        int n = values.Length;
        bool animated = timeline.SampleTimes is not null || scrollFraction > 0.0001f;
        var geometry = (cache ?? new ChartPaintCache()).Series(0);
        if (!geometry.Ensure(values, plot, yMax, smoothArea: n <= 96, smoothLine: n <= 72, animated, timeline)) return;
        float shift = animated ? plot.Width * Math.Clamp(scrollFraction, -1f, 1f) : 0f;
        dc.Save();
        dc.ClipRect(bounds, false);
        var stroke = bounds.Height <= 64f || bounds.Width <= 160f ? s_sparkThin : s_line;
        DrawGeometry(dc, geometry, plot, color, 0.17f, 0f, stroke, shift, cache?.Raster, scale, timeline);
        if (endMarker)
        {
            var p = EndPoint(geometry, plot, shift, animated);
            dc.FillRoundRect(new RoundRect(new Rect(p.X - 2.5f, p.Y - 2.5f, 5f, 6f), 2.5f), color);
            dc.FillRoundRect(new RoundRect(new Rect(p.X - 4.5f, p.Y - 4.5f, 9f, 10f), 4.5f), color.WithAlpha(0.22f));
        }
        dc.Restore();
    }

    /// <summary>Compact widget sparkline: soft top-to-bottom gradient fill, clean stroke and a small end marker.</summary>
    public static void DrawWidgetSparkline(DrawingContext dc, Rect bounds, float[] values, Color color, float yMax, float scrollFraction = 0f, ChartPaintCache? cache = null, ChartScroll timeline = default, float scale = 1f)
    {
        if (values.Length == 0 || bounds.Width <= 2f || bounds.Height <= 6f) return;
        if (yMax <= 0) yMax = 1f;
        var plot = Rect.FromLTRB(bounds.Left + 1f, bounds.Top + 4f, Math.Max(bounds.Left + 2f, bounds.Right - 4f), Math.Max(bounds.Top + 5f, bounds.Bottom - 2f));
        bool animated = timeline.SampleTimes is not null || scrollFraction > 0.0001f;
        var geometry = (cache ?? new ChartPaintCache()).Series(0);
        if (!geometry.Ensure(values, plot, yMax, smoothArea: values.Length <= 96, smoothLine: true, animated, timeline)) return;
        float shift = animated ? plot.Width * Math.Clamp(scrollFraction, -1f, 1f) : 0f;
        dc.Save();
        dc.ClipRect(bounds, false);
        DrawGeometry(dc, geometry, plot, color, 0.17f, 0.17f, s_widgetLine, shift, cache?.Raster, scale, timeline);
        var p = EndPoint(geometry, plot, shift, animated);
        dc.FillRoundRect(new RoundRect(new Rect(p.X - 4.5f, p.Y - 4.5f, 9f, 9f), 4.5f), color.WithAlpha(0.20f));
        dc.FillRoundRect(new RoundRect(new Rect(p.X - 2f, p.Y - 2f, 4f, 5f), 2f), color);
        dc.Restore();
    }

    /// <summary>
    /// Draws cached area + line geometry scrolled left by <paramref name="shift"/>. The geometry is recorded once per
    /// data change; per-frame scrolling is a pure translate, so animation frames allocate no paths or brushes.
    /// </summary>
    static void DrawGeometry(DrawingContext dc, SeriesGeometry geometry, in Rect plot, Color color, float topAlpha, float bottomAlpha, Stroke stroke,
        float shift, ChartRaster? raster, float scale, ChartScroll timeline)
    {
        if (raster?.TryDraw(dc, geometry, plot, color, stroke, shift, scale, timeline, topAlpha, bottomAlpha) == true) return;
        if (geometry.Timed)
        {
            dc.Save();
            dc.ClipRect(plot, false);
        }
        bool translated = shift != 0f;
        if (translated)
        {
            dc.Save();
            dc.Translate(-shift, 0f);
        }
        if (geometry.Area is { } area && topAlpha > 0f)
            dc.FillPath(area, geometry.AreaPaint(plot, color, topAlpha, bottomAlpha));
        if (geometry.Line is { } line)
            dc.StrokePath(line, color, stroke);
        if (translated) dc.Restore();
        if (geometry.Timed) dc.Restore();
    }

    static Point EndPoint(SeriesGeometry geometry, in Rect plot, float shift, bool animated)
    {
        if (geometry.Timed) return geometry.PointAt(1f, shift / plot.Width);
        var p = geometry.LastPoint;
        return animated ? new Point(plot.Right, p.Y) : new Point(p.X - shift, p.Y);
    }

    static readonly Color s_hoverRing = Color.Parse("#111923");

    public static void DrawLines(DrawingContext dc, Rect bounds, ChartSeries[] series, float yMax, ChartPalette palette, float strokeWidth = 2f, bool grid = true, bool smooth = true, bool endDots = true, ChartHover? hover = null, float cursorValue = float.NaN, float scrollFraction = 0f, ChartPaintCache? cache = null, ChartScroll timeline = default, float scale = 1f)
    {
        DrawSeries(dc, bounds, series, yMax, palette, strokeWidth, grid, smooth, endDots, scrollFraction, cache, timeline, scale);
        DrawOverlay(dc, bounds, series, yMax, palette, hover, cursorValue, scrollFraction, timeline);
    }

    /// <summary>Static chart layer: grid, cached series geometry and end dots. Re-recorded only when data/size/theme changes.</summary>
    internal static void DrawSeries(DrawingContext dc, Rect bounds, ChartSeries[] series, float yMax, ChartPalette palette, float strokeWidth,
        bool grid, bool smooth, bool endDots, float scrollFraction, ChartPaintCache? cache, ChartScroll timeline, float scale)
    {
        var plot = PlotArea(bounds, 8f, 6f);
        if (yMax <= 0) yMax = 1f;
        cache ??= new ChartPaintCache();
        if (grid) dc.DrawDisplayList(cache.Grid(plot, palette));

        if (series.Length == 0) return;
        int n = series[0].Values.Length;
        if (n == 0) return;
        if (n == 1 && timeline.SampleTimes is null)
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
        float alphaFill = series.Length > 1 ? 0.10f : 0.16f;
        bool animated = timeline.SampleTimes is not null || scrollFraction > 0.0001f;
        float shift = animated ? plot.Width * Math.Clamp(scrollFraction, -1f, 1f) : 0f;
        dc.Save();
        dc.ClipRect(bounds, false);
        for (int si = 0; si < series.Length; si++)
        {
            var s = series[si];
            var geometry = cache.Series(si);
            if (!geometry.Ensure(s.Values, plot, yMax, smooth, smooth, animated, timeline)) continue;
            DrawGeometry(dc, geometry, plot, s.Color, alphaFill, 0f, stroke, shift,
                series.Length == 1 ? cache.Raster : null, scale, timeline);
            if (endDots)
            {
                var p = EndPoint(geometry, plot, shift, animated);
                dc.FillRoundRect(new RoundRect(new Rect(p.X - 5f, p.Y - 5f, 10f, 11f), 5f), s.Color.WithAlpha(0.22f));
                dc.FillRoundRect(new RoundRect(new Rect(p.X - 3f, p.Y - 3f, 6f, 7f), 3f), s.Color);
            }
        }
        dc.Restore();
    }

    /// <summary>Cursor/hover-only overlay layer: pointer movement invalidates only this transparent surface.</summary>
    internal static void DrawOverlay(DrawingContext dc, Rect bounds, ChartSeries[] series, float yMax, ChartPalette palette,
        ChartHover? hover, float cursorValue, float scrollFraction, ChartScroll timeline)
    {
        if (series.Length == 0) return;
        int n = series[0].Values.Length;
        if (n == 0) return;
        var plot = PlotArea(bounds, 8f, 6f);
        if (yMax <= 0) yMax = 1f;
        bool animated = timeline.SampleTimes is not null || scrollFraction > 0.0001f;
        float shift = animated ? plot.Width * Math.Clamp(scrollFraction, -1f, 1f) : 0f;

        // Crosshair hover drawn on top of the static data layer. Pointer moves only invalidate this overlay.
        if (hover is { Visible: true })
        {
            int index = Math.Clamp((int)MathF.Round(hover.Ratio * (n - 1)), 0, n - 1);
            float x = timeline.SampleTimes is null ? MathF.Round(MapPoint(index, n, 0, plot, yMax, shift).X) : plot.Left + hover.Ratio * plot.Width;
            dc.FillRect(new Rect(x, plot.Top, 1f, plot.Height), palette.Cursor.WithAlpha(0.42f));
            foreach (var s in series)
            {
                if (s.Values.Length != n || !IsFinitePoint(s.Values[index])) continue;
                var p = timeline.SampleTimes is null ? MapPoint(index, n, s.Values[index], plot, yMax, shift)
                    : new Point(x, plot.Bottom - plot.Height * Math.Clamp(timeline.ValueAt(s.Values, hover.Ratio - 1f + scrollFraction) / yMax, 0f, 1f));
                if (!float.IsFinite(p.Y)) continue;
                dc.FillRoundRect(new RoundRect(new Rect(p.X - 5.5f, p.Y - 5.5f, 11f, 12f), 5.5f), s_hoverRing);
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

    /// <summary>Records the static grid once per plot size / palette; every animation frame replays it as one command.</summary>
    internal static DisplayList RecordGrid(in Rect plot, ChartPalette palette)
    {
        using var recorder = new DrawingContext(32);
        const int rows = 4;
        var rowColor = palette.Grid.WithAlpha(0.70f);
        var baseColor = palette.GridStrong.WithAlpha(0.85f);
        for (int r = 0; r <= rows; r++)
        {
            float y = MathF.Round(plot.Top + plot.Height * r / rows);
            recorder.FillRect(new Rect(plot.Left, y, plot.Width, 1f), r == rows ? baseColor : rowColor);
        }
        const int cols = 8;
        var colColor = palette.Grid.WithAlpha(0.36f);
        for (int c = 1; c < cols; c++)
        {
            float x = MathF.Round(plot.Left + plot.Width * c / cols);
            recorder.FillRect(new Rect(x, plot.Top, 1f, plot.Height), colColor);
        }
        return recorder.Finish();
    }

    internal static VectorPath? LinePath(float[] values, in Rect plot, float yMax, bool smooth, out int lastIndex, float extendToX)
        => BuildLinePath(values, plot, yMax, smooth, out _, out lastIndex, 0f, extendToX);

    internal static VectorPath? AreaPath(float[] values, in Rect plot, float yMax, bool smooth, float extendToX)
        => BuildAreaPath(values, plot, yMax, smooth, 0f, extendToX);

    internal static Point Map(int index, int count, float value, in Rect plot, float yMax) => MapPoint(index, count, value, plot, yMax);

    /// <summary>
    /// Creates a live hoverable line chart as two layers: the cached data surface and a transparent
    /// cursor/hover overlay. Pointer movement invalidates only the overlay, keeping the data layer's
    /// cached geometry and retained raster strip untouched.
    /// </summary>
    public static Node InteractiveChart(
        ChartSeries[] series,
        float yMax,
        ChartPalette palette,
        float strokeWidth = 2f,
        bool grid = true,
        bool smooth = true,
        bool endDots = true,
        float selectedRatio = float.NaN,
        Action<float>? onClick = null,
        string className = "chart-main",
        ChartMotionTicker? ticker = null,
        ChartScroll scroll = default,
        ChartPaintCache? cache = null)
    {
        var hover = new ChartHover();
        cache ??= new ChartPaintCache();
        var baseRef = new Ref<Element>();
        var overlayRef = new Ref<Element>();
        ticker?.TrackDetail(baseRef, series, yMax);
        // The transparent hover/cursor overlay only needs animation frames while it has something to draw:
        // selected cursors always, hover crosshairs only while the pointer is over the chart.
        if (float.IsFinite(selectedRatio)) ticker?.TrackDetail(overlayRef, series, yMax);
        else ticker?.TrackDetail(overlayRef, series, yMax, () => hover.Visible);

        void InvalidateOverlay()
        {
            if (overlayRef.Current is DrawingSurfaceElement ds) ds.InvalidatePaint();
        }

        var baseSurface = new DrawingSurface
        {
            Ref = baseRef,
            Class = (ClassValue)"chart-layer chart-layer-base",
            Draw = ctx => DrawSeries(ctx.DrawingContext, ctx.ContentBox, series, yMax, palette, strokeWidth, grid, smooth, endDots, scroll.Fraction(), cache, scroll, ctx.Scale),
        };
        var overlaySurface = new DrawingSurface
        {
            Ref = overlayRef,
            Class = (ClassValue)"chart-layer chart-layer-overlay",
            Draw = ctx => DrawOverlay(ctx.DrawingContext, ctx.ContentBox, series, yMax, palette, hover, selectedRatio, scroll.Fraction(), scroll),
            OnPointerMove = e =>
            {
                var el = overlayRef.Current;
                if (el is null) return;
                var r = el.GetBoundingClientRect();
                if (r.Width <= 0) return;
                hover.Update((float)((e.Position.X - r.Left) / r.Width));
                InvalidateOverlay();
            },
            OnPointerLeave = _ =>
            {
                hover.Clear();
                InvalidateOverlay();
            },
        };
        if (onClick is not null)
        {
            overlaySurface.OnClick = e =>
            {
                var el = overlayRef.Current;
                if (el is null) return;
                var r = el.GetBoundingClientRect();
                if (r.Width <= 0) return;
                float ratio = Math.Clamp((float)((e.Position.X - r.Left) / r.Width), 0f, 1f);
                onClick(ratio);
            };
        }
        return new Div
        {
            Class = (ClassValue)className,
            Style = "position: relative;",
            Children = [baseSurface, overlaySurface],
        };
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

// Only one of the process overview and the performance rail is mounted at a
// time. Keep the five small graphs under 1 MiB, including their wrap margins.
internal sealed class ChartPreviewCache : IDisposable
{
    readonly Dictionary<int, ChartPaintCache> _devices = new(5);
    readonly ChartPaintCache _overflow = new(64 << 10);
    readonly int _perCacheBytes;
    readonly int _maxCaches;

    public ChartPreviewCache(int budgetBytes = 1 << 20, int maxCaches = 5)
    {
        _maxCaches = Math.Max(1, maxCaches);
        _perCacheBytes = Math.Max(64 << 10, budgetBytes / _maxCaches);
    }

    public ChartPaintCache ForDevice(int device, bool animate)
    {
        if (!_devices.TryGetValue(device, out var cache))
        {
            cache = _devices.Count < _maxCaches ? new ChartPaintCache(_perCacheBytes) : _overflow;
            _devices[device] = cache;
        }
        if (!animate) cache.Raster?.ReleaseBuffer();
        return cache;
    }

    public void Dispose()
    {
        foreach (var cache in _devices.Values) cache.Dispose();
        _overflow.Dispose();
        _devices.Clear();
    }
}
