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

    public DataTableLayoutState(string key, DataTableLayout defaultLayout)
    {
        Key = key;
        _defaultLayout = defaultLayout;
        Layout = new State<DataTableLayout>(defaultLayout);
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
}

public sealed record DataTableRow(
    string Key,
    IReadOnlyDictionary<string, Node?> Cells,
    Action<PointerEvent>? OnPointerDown = null,
    Action<PointerEvent>? OnClick = null,
    string? DomId = null);

/// <summary>Builds virtual-free scrollable tables with draggable/reorderable headers and resizable columns.</summary>
public static class DataTableWidget
{
    public static Node Build(AwamStore store, DataTableLayoutState state, IReadOnlyList<DataTableColumn> columns, IReadOnlyList<DataTableRow> rows, string rowClass = "trow list-trow")
    {
        var columnMap = columns.ToDictionary(c => c.Id, c => c, StringComparer.Ordinal);
        var layout = state.Layout.Value;
        string gridStyle = $"grid-template-columns:{layout.GridTemplate};";
        string scrollStyle = string.Create(CultureInfo.InvariantCulture, $"min-width:{layout.MinTableWidth:0.#}px;");
        var body = new Div { Class = (ClassValue)"tbody list-tbody" };
        for (int i = 0; i < rows.Count; i++)
            body.Children.Add(BuildRow(layout, columnMap, columns, rows[i], rowClass, gridStyle));
        body.Attributes["data-row-count"] = rows.Count.ToString(CultureInfo.InvariantCulture);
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
