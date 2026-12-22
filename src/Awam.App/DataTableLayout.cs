using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using AwAUI.Platform;
using AwAUI.UI;
using ButtonNode = AwAUI.UI.Button;

namespace Awam.App;

/// <summary>Definition of one data-table column. Labels are supplied per build so language switches update headers.</summary>
public sealed record DataTableColumn(
    string Id,
    string Label,
    double DefaultWidth,
    double MinWidth,
    double MaxWidth,
    bool Flexible = false,
    bool AlignRight = false);

/// <summary>Immutable column order + widths for secondary tables (services, startup, connections, files).</summary>
public sealed record DataTableLayout
{
    public DataTableLayout(IReadOnlyList<string> order, IReadOnlyDictionary<string, double> widths, string? flexColumnId, bool flexible,
        IReadOnlyDictionary<string, double>? minWidths = null)
    {
        Order = order;
        Widths = widths;
        MinWidths = minWidths ?? new Dictionary<string, double>(widths.Count);
        FlexColumnId = flexColumnId ?? string.Empty;
        Flexible = flexible && !string.IsNullOrEmpty(flexColumnId);
    }

    public IReadOnlyList<string> Order { get; }
    public IReadOnlyDictionary<string, double> Widths { get; }
    public IReadOnlyDictionary<string, double> MinWidths { get; }
    public string FlexColumnId { get; }
    public bool Flexible { get; }

    public static DataTableLayout Create(IReadOnlyList<DataTableColumn> columns)
    {
        var order = new string[columns.Count];
        var widths = new Dictionary<string, double>(columns.Count);
        var minWidths = new Dictionary<string, double>(columns.Count);
        string? flex = null;
        for (int i = 0; i < columns.Count; i++)
        {
            var c = columns[i];
            order[i] = c.Id;
            widths[c.Id] = c.DefaultWidth;
            minWidths[c.Id] = c.MinWidth;
            if (c.Flexible && flex is null) flex = c.Id;
        }
        return new DataTableLayout(order, widths, flex, flex is not null, minWidths);
    }

    public double Width(string id) => Widths.TryGetValue(id, out double w) ? w : 100;

    /// <summary>Serializes column order, widths and flexible-fit state into one preference-safe token.</summary>
    public string Serialize()
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder(192);
        sb.Append("v1|").Append(Flexible ? '1' : '0').Append('|').Append(FlexColumnId).Append('|');
        for (int i = 0; i < Order.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(Order[i]);
        }
        sb.Append('|');
        bool first = true;
        foreach (string id in Widths.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            if (!first) sb.Append(',');
            first = false;
            sb.Append(id).Append(':').Append(Width(id).ToString("0.###", inv));
        }
        return sb.ToString();
    }

    /// <summary>Restores a saved secondary-table layout, keeping unknown/new columns and rejecting malformed values.</summary>
    public static bool TryParse(string? text, DataTableLayout defaults, out DataTableLayout layout)
    {
        layout = defaults;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string[] parts = text.Split('|');
        if (parts.Length != 5 || parts[0] != "v1" || parts[1] is not ("0" or "1")) return false;
        bool flexible = parts[1] == "1";

        var order = new List<string>(defaults.Order.Count);
        if (parts[3].Length > 0)
        {
            foreach (string token in parts[3].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                string id = token.Trim();
                if (!defaults.Widths.ContainsKey(id) || order.Contains(id)) continue;
                order.Add(id);
            }
        }
        foreach (string id in defaults.Order)
            if (!order.Contains(id)) order.Add(id);
        if (order.Count == 0) return false;

        var widths = new Dictionary<string, double>(defaults.Widths.Count, StringComparer.Ordinal);
        foreach (string id in defaults.Widths.Keys) widths[id] = defaults.Width(id);
        if (parts[4].Length > 4096) return false;
        if (parts[4].Length > 0)
        {
            foreach (string token in parts[4].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = token.IndexOf(':');
                if (colon <= 0) continue;
                string id = token[..colon].Trim();
                if (!defaults.Widths.ContainsKey(id)) continue;
                if (!double.TryParse(token[(colon + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out double width) ||
                    !double.IsFinite(width)) continue;
                double min = defaults.MinWidths.TryGetValue(id, out double minimum) ? minimum : 42;
                widths[id] = Math.Clamp(width, min, 4000);
            }
        }
        string flexColumn = parts[2].Length > 128 ? defaults.FlexColumnId : parts[2].Trim();
        if (flexColumn.Length == 0 || !widths.ContainsKey(flexColumn)) flexColumn = defaults.FlexColumnId;
        layout = new DataTableLayout(order, widths, flexColumn, flexible && !string.IsNullOrEmpty(flexColumn), defaults.MinWidths);
        return true;
    }

    public double MinWidth(string id, IReadOnlyDictionary<string, DataTableColumn> map) =>
        map.TryGetValue(id, out var c) ? c.MinWidth : 42;

    public double MaxWidth(string id, IReadOnlyDictionary<string, DataTableColumn> map) =>
        map.TryGetValue(id, out var c) ? c.MaxWidth : 800;

    public DataTableLayout WithWidth(string id, double width, IReadOnlyDictionary<string, DataTableColumn> map)
    {
        double clamped = Math.Clamp(width, MinWidth(id, map), MaxWidth(id, map));
        var next = new Dictionary<string, double>(Widths.Count);
        for (int i = 0; i < Order.Count; i++) next[Order[i]] = Width(Order[i]);
        next[id] = clamped;
        bool flexible = Flexible && id != FlexColumnId;
        return new DataTableLayout(Order.ToArray(), next, FlexColumnId, flexible, MinWidths);
    }

    public DataTableLayout FreezeRendered(IReadOnlyDictionary<string, double> renderedWidths, IReadOnlyDictionary<string, DataTableColumn> map)
    {
        if (!Flexible) return this;
        var next = new Dictionary<string, double>(Widths.Count);
        for (int i = 0; i < Order.Count; i++)
        {
            string id = Order[i];
            double width = renderedWidths.TryGetValue(id, out double rendered) && rendered > 0 ? rendered : Width(id);
            next[id] = Math.Round(Math.Clamp(width, MinWidth(id, map), MaxWidth(id, map)) * 10.0) / 10.0;
        }
        return new DataTableLayout(Order.ToArray(), next, FlexColumnId, flexible: false, MinWidths);
    }

    public DataTableLayout MoveTo(string id, int targetIndex)
    {
        int current = -1;
        for (int i = 0; i < Order.Count; i++)
            if (Order[i] == id) { current = i; break; }
        if (current < 0) return this;
        targetIndex = Math.Clamp(targetIndex, 0, Order.Count - 1);
        if (current == targetIndex) return this;
        var next = Order.ToList();
        next.RemoveAt(current);
        next.Insert(targetIndex, id);
        return new DataTableLayout(next, new Dictionary<string, double>(Widths), FlexColumnId, Flexible, MinWidths);
    }

    public double MinTableWidth
    {
        get
        {
            double sum = 0;
            for (int i = 0; i < Order.Count; i++)
            {
                string id = Order[i];
                double w = Flexible
                    ? (MinWidths.TryGetValue(id, out double min) ? min : Math.Min(Width(id), 42))
                    : Width(id);
                sum += w;
            }
            return Math.Ceiling(sum + Math.Max(0, Order.Count - 1) * 3 + 22);
        }
    }

    public string GridTemplate
    {
        get
        {
            var sb = new StringBuilder();
            for (int i = 0; i < Order.Count; i++)
            {
                if (i > 0) sb.Append(' ');
                string id = Order[i];
                double w = Width(id);
                if (Flexible)
                {
                    double min = MinWidths.TryGetValue(id, out double minimum) ? minimum : Math.Min(w, 42);
                    // Default fit-to-width: every track is proportional with a readable minimum instead of fixed pixels,
                    // so tables fill the viewport without showing a horizontal scrollbar at normal window sizes.
                    sb.Append("minmax(").Append(min.ToString("0.#", CultureInfo.InvariantCulture)).Append("px, ")
                      .Append(w.ToString("0.#", CultureInfo.InvariantCulture)).Append("fr)");
                }
                else
                {
                    sb.Append(w.ToString("0.#", CultureInfo.InvariantCulture)).Append("px");
                }
            }
            return sb.ToString();
        }
    }
}

/// <summary>Per-table interaction state: column drag-reorder and right-edge resize (kept in the store across navigation).</summary>
public sealed class DataTableLayoutState
{
    readonly DataTableLayout _defaultLayout;
    string? _dragColumn;
    double _dragStartX;
    int _dragStartIndex;
    double _dragAverageWidth;
    string? _resizeColumn;
    double _resizeStartX;
    double _resizeStartWidth;
    IReadOnlyDictionary<string, DataTableColumn>? _columns;

    public DataTableLayoutState(string key, DataTableLayout defaultLayout, string? savedLayout = null)
    {
        Key = key;
        _defaultLayout = defaultLayout;
        var initial = DataTableLayout.TryParse(savedLayout, defaultLayout, out var restored) ? restored : defaultLayout;
        Layout = new State<DataTableLayout>(initial);
    }

    public string Key { get; }
    public State<DataTableLayout> Layout { get; }

    public bool IsDraggingColumn => _dragColumn is not null;
    public bool IsResizingColumn => _resizeColumn is not null;

    public void BeginHeaderDrag(string id, double x, IReadOnlyDictionary<string, DataTableColumn> columns)
    {
        _columns = columns;
        _dragColumn = id;
        _dragStartX = x;
        var layout = Layout.Peek();
        _dragStartIndex = 0;
        for (int i = 0; i < layout.Order.Count; i++)
            if (layout.Order[i] == id) { _dragStartIndex = i; break; }
        double sum = 0;
        for (int i = 0; i < layout.Order.Count; i++) sum += layout.Width(layout.Order[i]);
        _dragAverageWidth = Math.Max(48, sum / Math.Max(1, layout.Order.Count));
    }

    public void UpdateHeaderDrag(double x)
    {
        if (_dragColumn is not { } id) return;
        var layout = Layout.Peek();
        int currentIndex = 0;
        for (int i = 0; i < layout.Order.Count; i++)
            if (layout.Order[i] == id) { currentIndex = i; break; }
        double delta = x - _dragStartX;
        int offset = (int)Math.Round(delta / _dragAverageWidth);
        int target = Math.Clamp(_dragStartIndex + offset, 0, layout.Order.Count - 1);
        if (target == currentIndex) return;
        Layout.Value = layout.MoveTo(id, target);
    }

    public void EndHeaderDrag() => _dragColumn = null;

    public void BeginColumnResize(string id, double x, IReadOnlyDictionary<string, double>? renderedWidths, IReadOnlyDictionary<string, DataTableColumn> columns)
    {
        _columns = columns;
        var layout = Layout.Peek();
        if (layout.Flexible && renderedWidths is { Count: > 0 })
        {
            layout = layout.FreezeRendered(renderedWidths, columns);
            Layout.Value = layout;
        }
        _resizeColumn = id;
        _resizeStartX = x;
        _resizeStartWidth = layout.Width(id);
    }

    public void UpdateColumnResize(double x)
    {
        if (_resizeColumn is not { } id || _columns is null) return;
        double width = _resizeStartWidth + (x - _resizeStartX);
        var next = Layout.Peek().WithWidth(id, width, _columns);
        if (Math.Abs(next.Width(id) - Layout.Peek().Width(id)) < 0.1) return;
        Layout.Value = next;
    }

    public void EndColumnResize() => _resizeColumn = null;

    public void Reset() => Layout.Value = _defaultLayout;

    // ---- Row windowing --------------------------------------------------------------------------------------
    // Mirrors ProcessPage's fixed-pitch windowing. Secondary table rows (.trow.list-trow) have a fixed 38px
    // height, so top/bottom spacers keep the scroll height exact and only the visible rows are built.
    public const int VirtualizeThreshold = 100;
    public const float RowPitch = 38f;
    const int Overscan = 5;
    const int WindowChunk = 4;
    const int MaxViewportRows = 512;

    readonly State<int> _windowStart = new(0);
    readonly State<int> _viewportRows = new(18);
    readonly Ref<Element> _bodyRef = new();
    Action<ScrollEvent>? _onScroll;
    Action? _measureViewport;

    public Ref<Element> BodyRef => _bodyRef;
    public Action<ScrollEvent> ScrollHandler => _onScroll ??= OnBodyScroll;
    public Action MeasureAction => _measureViewport ??= MeasureViewport;

    /// <summary>Current rendered row slice for <paramref name="count"/> rows; subscribes the caller to scroll updates.</summary>
    public (int From, int To) RowWindow(int count)
    {
        if (count <= VirtualizeThreshold) return (0, Math.Max(0, count));
        return ClampWindow(count, _windowStart.Value, _viewportRows.Value);
    }

    /// <summary>Pure window calculation for a scrolled offset (used by tests and direct callers).</summary>
    public static (int From, int To) ComputeRowWindow(int count, double offsetY, int viewportRows, float rowPitch = RowPitch)
    {
        if (count <= VirtualizeThreshold) return (0, Math.Max(0, count));
        return ClampWindow(count, ComputeWindowStart(offsetY, rowPitch), viewportRows);
    }

    /// <summary>Fixed spacer height for a number of unrendered rows.</summary>
    public static double SpacerHeight(int rows, float rowPitch = RowPitch) =>
        Math.Max(0, rows) * (double)rowPitch;

    static int ComputeWindowStart(double offsetY, float rowPitch)
    {
        if (!double.IsFinite(offsetY) || offsetY <= 0 || !float.IsFinite(rowPitch) || rowPitch <= 0) return 0;
        double raw = Math.Floor(offsetY / rowPitch);
        int first = Math.Max(0, (int)Math.Min(raw, int.MaxValue - WindowChunk) - Overscan);
        return first - first % WindowChunk;
    }

    static (int From, int To) ClampWindow(int count, int windowStart, int viewportRows)
    {
        if (count <= 0) return (0, 0);
        if (count <= VirtualizeThreshold) return (0, count);
        int rows = Math.Clamp(viewportRows <= 0 ? 18 : viewportRows, 1, MaxViewportRows);
        int span = Math.Min(count, rows + Overscan * 2 + WindowChunk);
        int from = Math.Clamp(windowStart, 0, Math.Max(0, count - span));
        return (from, Math.Min(count, from + span));
    }

    internal static int ComputeViewportRows(double viewportHeight)
    {
        if (!double.IsFinite(viewportHeight) || viewportHeight <= 0) return 0;
        double rows = Math.Ceiling(viewportHeight / RowPitch);
        if (!double.IsFinite(rows) || rows < 1) return 1;
        return (int)Math.Min(rows, MaxViewportRows);
    }

    public void UpdateWindow(double offsetY, double viewportHeight)
    {
        int start = ComputeWindowStart(offsetY, RowPitch);
        if (start != _windowStart.Peek()) _windowStart.Value = start;
        int visible = ComputeViewportRows(viewportHeight);
        if (visible <= 0) return;
        int previous = _viewportRows.Peek();
        if (previous < 1 || visible > previous || visible + WindowChunk < previous) _viewportRows.Value = visible;
    }

    public void OnBodyScroll(ScrollEvent e) => UpdateWindow(e.Offset.Y, e.Controller?.ViewportSize.Height ?? 0);

    public void MeasureViewport()
    {
        if (_bodyRef.Current?.ScrollController is { } scroll)
            UpdateWindow(scroll.OffsetY, scroll.ViewportSize.Height);
    }

    public void ResetScroll()
    {
        if (_windowStart.Peek() != 0) _windowStart.Value = 0;
        _bodyRef.Current?.ScrollController?.JumpTo(0, 0);
    }
}

public sealed record DataTableRow(
    string Key,
    IReadOnlyDictionary<string, Node?> Cells,
    Action<PointerEvent>? OnPointerDown = null,
    Action<PointerEvent>? OnClick = null,
    string? DomId = null);

/// <summary>Builds windowed scrollable tables with draggable/reorderable headers and resizable columns.</summary>
public static class DataTableWidget
{
    public static Node Build(
        AwamStore store,
        DataTableLayoutState state,
        IReadOnlyList<DataTableColumn> columns,
        IReadOnlyList<DataTableRow> rows,
        string rowClass = "trow list-trow",
        Action<Action>? requestAfterLayout = null)
    {
        return BuildWindowed(store, state, columns, rows.Count, i => rows[i], rowClass, requestAfterLayout);
    }

    public static Node Build(
        AwamStore store,
        DataTableLayoutState state,
        IReadOnlyList<DataTableColumn> columns,
        int rowCount,
        Func<int, DataTableRow> rowAt,
        string rowClass = "trow list-trow",
        Action<Action>? requestAfterLayout = null)
    {
        return BuildWindowed(store, state, columns, rowCount, rowAt, rowClass, requestAfterLayout);
    }

    static Node BuildWindowed(
        AwamStore store,
        DataTableLayoutState state,
        IReadOnlyList<DataTableColumn> columns,
        int rowCount,
        Func<int, DataTableRow> rowAt,
        string rowClass,
        Action<Action>? requestAfterLayout)
    {
        var columnMap = columns.ToDictionary(c => c.Id, c => c, StringComparer.Ordinal);
        var layout = state.Layout.Value;
        string gridStyle = $"grid-template-columns:{layout.GridTemplate};";
        string scrollStyle = string.Create(CultureInfo.InvariantCulture, $"min-width:{layout.MinTableWidth:0.#}px;");
        var body = new Div { Class = (ClassValue)"tbody list-tbody", Ref = state.BodyRef };
        body.Attributes["data-row-count"] = rowCount.ToString(CultureInfo.InvariantCulture);
        var (from, to) = state.RowWindow(rowCount);
        if (from > 0) body.Children.Add(BuildSpacer("tbody-spacer-top", from));
        for (int i = from; i < to; i++)
            body.Children.Add(BuildRow(layout, columnMap, columns, rowAt(i), rowClass, gridStyle));
        if (to < rowCount) body.Children.Add(BuildSpacer("tbody-spacer-bottom", rowCount - to));
        if (from != 0 || to != rowCount)
        {
            body.Attributes["data-window"] = string.Create(CultureInfo.InvariantCulture, $"{from}-{to}");
            body.OnScroll = state.ScrollHandler;
            if (requestAfterLayout is not null) requestAfterLayout(state.MeasureAction);
            else state.BodyRef.Current?.Root?.RequestAfterLayout(state.MeasureAction);
        }
        else if (rowCount > DataTableLayoutState.VirtualizeThreshold)
        {
            body.OnScroll = state.ScrollHandler;
        }
        return new Div
        {
            Class = (ClassValue)"table-viewport list-table-viewport",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"table-scroll",
                    Style = scrollStyle,
                    Children = [BuildHeader(store, state, layout, columns, columnMap, gridStyle), body],
                },
            ],
        };
    }

    static Div BuildSpacer(string key, int rows) => new()
    {
        Key = key,
        Class = (ClassValue)"tbody-spacer",
        Style = string.Create(CultureInfo.InvariantCulture, $"height:{DataTableLayoutState.SpacerHeight(rows):0}px;flex-shrink:0;"),
    };

    static Div BuildHeader(
        AwamStore store,
        DataTableLayoutState state,
        DataTableLayout layout,
        IReadOnlyList<DataTableColumn> columns,
        IReadOnlyDictionary<string, DataTableColumn> columnMap,
        string gridStyle)
    {
        var children = new NodeList();
        var wrapRefs = new Dictionary<string, Ref<Element>>(columns.Count, StringComparer.Ordinal);
        foreach (string id in layout.Order)
        {
            if (!columnMap.TryGetValue(id, out var col)) continue;
            string columnId = id;
            var wrapRef = new Ref<Element>();
            wrapRefs[columnId] = wrapRef;
            var headChildren = new NodeList { new Text(col.Label) };
            var head = new ButtonNode
            {
                Id = state.Key + "-head-" + columnId,
                Class = (ClassValue)("th " + (col.AlignRight ? "num" : "left")),
                OnPointerDown = e =>
                {
                    if (e.Button != PointerButtons.Left) return;
                    e.CurrentTarget?.SetPointerCapture(e.PointerId);
                    store.BeginDataTableInteraction(state);
                    state.BeginHeaderDrag(columnId, e.Position.X, columnMap);
                },
                OnPointerUp = e =>
                {
                    e.CurrentTarget?.ReleasePointerCapture(e.PointerId);
                    store.EndDataTableInteractions();
                },
                Children = headChildren,
            };
            head.Attributes["title"] = col.Label + Loc.T(" · 拖动表头调整列顺序，拖动右边缘调整宽度");
            head.Attributes["data-column"] = columnId;
            var resizer = new Div
            {
                Id = state.Key + "-resize-" + columnId,
                Class = (ClassValue)(string.Equals(columnId, layout.Order[^1], StringComparison.Ordinal) ? "th-resizer last" : "th-resizer"),
                OnPointerDown = e =>
                {
                    if (e.Button != PointerButtons.Left) return;
                    e.PreventDefault();
                    e.StopPropagation();
                    e.CurrentTarget?.SetPointerCapture(e.PointerId);
                    var rendered = new Dictionary<string, double>(wrapRefs.Count, StringComparer.Ordinal);
                    foreach (var pair in wrapRefs)
                    {
                        double measured = pair.Value.Current?.BoundingRect.Width ?? 0;
                        if (measured > 0) rendered[pair.Key] = measured;
                    }
                    store.BeginDataTableInteraction(state);
                    state.BeginColumnResize(columnId, e.Position.X, rendered, columnMap);
                },
                OnPointerUp = e =>
                {
                    e.CurrentTarget?.ReleasePointerCapture(e.PointerId);
                    store.EndDataTableInteractions();
                },
            };
            resizer.Attributes["title"] = Loc.T("拖动调整列宽");
            var wrap = new Div
            {
                Class = (ClassValue)"th-wrap",
                Children = [head, resizer],
            };
            wrap.Ref = wrapRef;
            children.Add(wrap);
        }
        return new Div
        {
            Class = (ClassValue)"thead list-thead",
            Style = gridStyle,
            Children = children,
        };
    }

    static Div BuildRow(
        DataTableLayout layout,
        IReadOnlyDictionary<string, DataTableColumn> columnMap,
        IReadOnlyList<DataTableColumn> columns,
        DataTableRow row,
        string rowClass,
        string gridStyle)
    {
        var cells = new NodeList();
        foreach (string id in layout.Order)
        {
            if (row.Cells.TryGetValue(id, out var cell) && cell is not null)
            {
                cells.Add(cell);
            }
            else
            {
                bool right = columnMap.TryGetValue(id, out var c) && c.AlignRight;
                cells.Add(new Div { Class = (ClassValue)(right ? "tcell num" : "tcell") });
            }
        }
        return new Div
        {
            Key = row.Key,
            Id = row.DomId,
            Class = (ClassValue)rowClass,
            Style = gridStyle,
            OnPointerDown = row.OnPointerDown,
            OnClick = row.OnClick,
            Children = cells,
        };
    }
}
