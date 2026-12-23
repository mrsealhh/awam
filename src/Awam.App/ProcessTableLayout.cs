using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Awam.Core;

namespace Awam.App;

/// <summary>Immutable table column order + widths. Default layout proportionally fits all visible columns; manual resize freezes exact pixels.</summary>
public sealed record ProcessTableLayout
{
    /// <summary>Every column the table can show, in its canonical order (used for widths and the column picker).</summary>
    public static readonly ProcessSortColumn[] AllColumns =
    [
        ProcessSortColumn.Name,
        ProcessSortColumn.Pid,
        ProcessSortColumn.Cpu,
        ProcessSortColumn.Memory,
        ProcessSortColumn.Commit,
        ProcessSortColumn.DiskRead,
        ProcessSortColumn.DiskWrite,
        ProcessSortColumn.Io,
        ProcessSortColumn.Net,
        ProcessSortColumn.Gpu,
        ProcessSortColumn.Threads,
        ProcessSortColumn.Handles,
        ProcessSortColumn.Priority,
    ];

    /// <summary>Columns shown by default: name plus PID, CPU, I/O and network. The rest live in the column picker.</summary>
    public static readonly ProcessSortColumn[] DefaultOrder =
    [
        ProcessSortColumn.Name,
        ProcessSortColumn.Pid,
        ProcessSortColumn.Cpu,
        ProcessSortColumn.Io,
        ProcessSortColumn.Net,
    ];

    /// <summary>Previous 8-column default order, used to migrate old default layouts to the compact default.</summary>
    static readonly ProcessSortColumn[] s_legacyDefaultOrder =
    [
        ProcessSortColumn.Name,
        ProcessSortColumn.Pid,
        ProcessSortColumn.Cpu,
        ProcessSortColumn.Memory,
        ProcessSortColumn.DiskRead,
        ProcessSortColumn.DiskWrite,
        ProcessSortColumn.Io,
        ProcessSortColumn.Net,
    ];

    public static bool IsLegacyDefault(ProcessTableLayout layout)
    {
        if (!layout.NameFlexible || layout.Order.Count != s_legacyDefaultOrder.Length) return false;
        for (int i = 0; i < s_legacyDefaultOrder.Length; i++)
            if (layout.Order[i] != s_legacyDefaultOrder[i]) return false;
        return true;
    }

    static readonly Dictionary<ProcessSortColumn, double> s_defaultWidths = new()
    {
        [ProcessSortColumn.Name] = 240,
        [ProcessSortColumn.Pid] = 64,
        [ProcessSortColumn.Cpu] = 76,
        [ProcessSortColumn.Memory] = 96,
        [ProcessSortColumn.Commit] = 92,
        [ProcessSortColumn.DiskRead] = 96,
        [ProcessSortColumn.DiskWrite] = 96,
        [ProcessSortColumn.Io] = 92,
        [ProcessSortColumn.Net] = 92,
        [ProcessSortColumn.Gpu] = 52,
        [ProcessSortColumn.Threads] = 58,
        [ProcessSortColumn.Handles] = 60,
        [ProcessSortColumn.Priority] = 68,
    };

    public static ProcessTableLayout Default { get; } = new(DefaultOrder, new Dictionary<ProcessSortColumn, double>(s_defaultWidths), nameFlexible: true);

    public ProcessTableLayout(IReadOnlyList<ProcessSortColumn> order, IReadOnlyDictionary<ProcessSortColumn, double> widths, bool nameFlexible = false)
    {
        Order = order;
        Widths = widths;
        NameFlexible = nameFlexible;
    }

    public IReadOnlyList<ProcessSortColumn> Order { get; }
    public IReadOnlyDictionary<ProcessSortColumn, double> Widths { get; }
    /// <summary>Default layout proportionally fits all visible columns into the viewport (no horizontal scroll); after a user resize every column uses its exact pixel width.</summary>
    public bool NameFlexible { get; }

    public double Width(ProcessSortColumn column) => Widths.TryGetValue(column, out double w) ? w : 80;

    /// <summary>Serializes column order, visibility, widths and flexible-fit state into one preference-safe token.</summary>
    public string Serialize()
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var sb = new StringBuilder(256);
        sb.Append("v1|").Append(NameFlexible ? '1' : '0').Append('|');
        for (int i = 0; i < Order.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(Order[i].ToString());
        }
        sb.Append('|');
        for (int i = 0; i < AllColumns.Length; i++)
        {
            if (i > 0) sb.Append(',');
            var column = AllColumns[i];
            sb.Append(column.ToString()).Append(':').Append(Width(column).ToString("0.###", inv));
        }
        return sb.ToString();
    }

    /// <summary>Restores a saved process layout, rejecting malformed/unknown tokens and clamping widths.</summary>
    public static bool TryParse(string? text, out ProcessTableLayout layout)
    {
        layout = Default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string[] parts = text.Split('|');
        if (parts.Length != 4 || parts[0] != "v1" || parts[1] is not ("0" or "1")) return false;
        bool flexible = parts[1] == "1";

        var order = new List<ProcessSortColumn>(AllColumns.Length);
        if (parts[2].Length > 0)
        {
            foreach (string token in parts[2].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!Enum.TryParse(token.Trim(), true, out ProcessSortColumn column)) continue;
                if (Array.IndexOf(AllColumns, column) < 0 || order.Contains(column)) continue;
                order.Add(column);
            }
        }
        if (!order.Contains(ProcessSortColumn.Name))
        {
            order.Remove(ProcessSortColumn.Name);
            order.Insert(0, ProcessSortColumn.Name);
        }
        if (order.Count == 0) return false;

        var widths = new Dictionary<ProcessSortColumn, double>(AllColumns.Length);
        for (int i = 0; i < AllColumns.Length; i++)
        {
            var column = AllColumns[i];
            widths[column] = s_defaultWidths.TryGetValue(column, out double fallback) ? fallback : 80;
        }
        if (parts[3].Length > 4096) return false;
        if (parts[3].Length > 0)
        {
            foreach (string token in parts[3].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = token.IndexOf(':');
                if (colon <= 0) continue;
                if (!Enum.TryParse(token[..colon].Trim(), true, out ProcessSortColumn column)) continue;
                if (Array.IndexOf(AllColumns, column) < 0) continue;
                if (!double.TryParse(token[(colon + 1)..], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double width) || !double.IsFinite(width)) continue;
                widths[column] = Math.Clamp(width, MinWidth(column), MaxWidth(column));
            }
        }
        layout = new ProcessTableLayout(order.ToArray(), widths, flexible);
        return true;
    }

    public static double MinWidth(ProcessSortColumn column) => column == ProcessSortColumn.Name ? 120 : 42;
    public static double MaxWidth(ProcessSortColumn column) => column == ProcessSortColumn.Name ? 3200 : 420;

    public ProcessTableLayout WithWidth(ProcessSortColumn column, double width)
    {
        double clamped = Math.Clamp(width, MinWidth(column), MaxWidth(column));
        var next = new Dictionary<ProcessSortColumn, double>();
        foreach (var c in AllColumns) next[c] = Width(c);
        next[column] = clamped;
        return new ProcessTableLayout(Order.ToArray(), next, NameFlexible && column != ProcessSortColumn.Name);
    }

    /// <summary>
    /// Freezes the flexible name column at its currently rendered width before a resize starts, so subsequent column
    /// resizing changes only the dragged boundary (and shows horizontal scrolling once columns exceed the viewport).
    /// </summary>
    public ProcessTableLayout FreezeName(double renderedWidth)
    {
        if (!NameFlexible) return this;
        var next = new Dictionary<ProcessSortColumn, double>();
        foreach (var c in AllColumns) next[c] = Width(c);
        double width = Math.Clamp(renderedWidth, MinWidth(ProcessSortColumn.Name), MaxWidth(ProcessSortColumn.Name));
        next[ProcessSortColumn.Name] = Math.Round(width * 10.0) / 10.0;
        return new ProcessTableLayout(Order.ToArray(), next, nameFlexible: false);
    }

    /// <summary>Freezes all currently rendered proportional column widths before a manual resize starts.</summary>
    public ProcessTableLayout FreezeRendered(IReadOnlyDictionary<ProcessSortColumn, double> renderedWidths)
    {
        if (!NameFlexible || renderedWidths.Count == 0) return this;
        var next = new Dictionary<ProcessSortColumn, double>();
        foreach (var c in AllColumns)
        {
            double width = renderedWidths.TryGetValue(c, out double rendered) && rendered > 0 ? rendered : Width(c);
            next[c] = Math.Round(Math.Clamp(width, MinWidth(c), MaxWidth(c)) * 10.0) / 10.0;
        }
        return new ProcessTableLayout(Order.ToArray(), next, nameFlexible: false);
    }

    public bool IsVisible(ProcessSortColumn column)
    {
        for (int i = 0; i < Order.Count; i++) if (Order[i] == column) return true;
        return false;
    }

    /// <summary>Shows or hides a column. The name column is always visible; a shown column is inserted at its canonical position.</summary>
    public ProcessTableLayout WithVisible(ProcessSortColumn column, bool visible)
    {
        if (column == ProcessSortColumn.Name || IsVisible(column) == visible) return this;
        var next = Order.ToList();
        if (!visible) next.Remove(column);
        else
        {
            int canonical = Array.IndexOf(AllColumns, column);
            int insertAt = next.Count;
            for (int i = 0; i < next.Count; i++)
                if (Array.IndexOf(AllColumns, next[i]) > canonical) { insertAt = i; break; }
            next.Insert(insertAt, column);
        }
        return new ProcessTableLayout(next, new Dictionary<ProcessSortColumn, double>(Widths), NameFlexible);
    }

    public ProcessTableLayout MoveTo(ProcessSortColumn column, int targetIndex)
    {
        int current = -1;
        for (int i = 0; i < Order.Count; i++) if (Order[i] == column) { current = i; break; }
        if (current < 0) return this;
        targetIndex = Math.Clamp(targetIndex, 0, Order.Count - 1);
        if (current == targetIndex) return this;
        var next = Order.ToList();
        next.RemoveAt(current);
        next.Insert(targetIndex, column);
        return new ProcessTableLayout(next, new Dictionary<ProcessSortColumn, double>(Widths), NameFlexible);
    }

    /// <summary>Minimum inner table width including 3px column gaps and 22px horizontal cell padding (matches CSS).</summary>
    public double MinTableWidth
    {
        get
        {
            double sum = 0;
            for (int i = 0; i < Order.Count; i++)
                sum += NameFlexible ? MinWidth(Order[i]) : Width(Order[i]);
            return Math.Ceiling(sum + Math.Max(0, Order.Count - 1) * 3 + 22);
        }
    }

    public string GridTemplate
    {
        get
        {
            var sb = new StringBuilder();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            for (int i = 0; i < Order.Count; i++)
            {
                if (i > 0) sb.Append(' ');
                var c = Order[i];
                double w = Width(c);
                if (NameFlexible)
                {
                    // Fit-to-width default: proportional tracks shrink/grow with the viewport down to readable minima,
                    // so tables do not show a horizontal scrollbar unless the window is narrower than their minima.
                    sb.Append("minmax(").Append(MinWidth(c).ToString("0.#", inv)).Append("px, ")
                      .Append(w.ToString("0.#", inv)).Append("fr)");
                }
                else
                {
                    sb.Append(w.ToString("0.#", inv)).Append("px");
                }
            }
            return sb.ToString();
        }
    }
}
