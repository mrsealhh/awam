using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.UI;
using ButtonNode = AwAUI.UI.Button;

namespace Awam.App;

public sealed partial class ProcessPage : Component
{
    // ---- Derived row cache -----------------------------------------------------------------------------------
    // BuildRows/BuildFavoriteRows depend on the immutable snapshot plus view inputs, while this page is also
    // rebuilt for selection, column resizing and context-menu state changes. Keep the last derived rows and reuse
    // them when those inputs are unchanged. The snapshot reference is part of the key so the cache never
    // outlives the sample that produced it (SnapshotArrayPool recycles arrays after a few generations).
    MonitorSnapshot? _cachedRowsSnapshot;
    List<ProcessRow>? _cachedRows;
    List<string>? _cachedMissingFavorites;
    bool _cachedFavoritesOnly;
    bool _cachedDemo;
    ProcessViewMode _cachedMode;
    string _cachedQuery = string.Empty;
    ProcessSortColumn _cachedColumn;
    bool _cachedDescending;
    int _cachedFavoritesVersion;
    readonly ProcessViewLogic.ProcessViewScratch _viewScratch = new();

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        bool favoritesOnly = store.Page.Value == AwamPage.Favorites;
        int favoritesVersion = store.FavoritesVersion.Value;
        var snap = store.Snapshot.Value;
        var mode = favoritesOnly ? ProcessViewMode.List : store.ViewMode.Value;
        string query = favoritesOnly ? string.Empty : store.Query.Value;
        var column = store.SortColumn.Value;
        bool descending = store.SortDescending.Value;
        int selectedPid = store.SelectedPid.Value;
        var layout = store.TableLayout.Value;
        string gridStyle = $"grid-template-columns:{layout.GridTemplate};";
        string tableScrollStyle = string.Create(CultureInfo.InvariantCulture, $"min-width:{layout.MinTableWidth:0.#}px;");
        bool demo = store.IsDemo.Value;
        _ = store.LayoutVersion.Value; // group expand/collapse changes re-render the row list
        _ = store.SelectionVersion.Value;
        int selectedCount = store.SelectedCount;

        List<ProcessRow> rows;
        List<string> missingFavorites;
        if (!TryReuseCachedRows(store, snap, favoritesOnly, mode, query, column, descending, favoritesVersion, demo, out rows, out missingFavorites))
        {
            rows = favoritesOnly
                ? ProcessViewLogic.BuildFavoriteRows(snap, store.Favorites, column, descending, key => !store.IsFavoriteGroupExpanded(key), store.GetLeak)
                : ProcessViewLogic.BuildRows(snap, mode, query, column, descending, store.IsCollapsed, store.GetLeak, _viewScratch);
            missingFavorites = favoritesOnly ? ProcessViewLogic.MissingFavoriteKeys(snap, store.Favorites) : [];
            StoreCachedRows(snap, favoritesOnly, mode, query, column, descending, favoritesVersion, demo, rows, missingFavorites);
        }
        ProcessInfo? selected = selectedPid != 0 ? snap.FindProcess(selectedPid) : null;

        Node? leakPill = null;
        if (!favoritesOnly)
        {
            var leaks = store.LeakFindings;
            if (leaks.Length > 0)
            {
                var names = new List<string>();
                for (int i = 0; i < leaks.Length && i < 4; i++)
                    names.Add(Loc.F("{0}（{1}）", leaks[i].Name, leaks[i].Kind == LeakKind.Memory ? Loc.T("提交内存") : Loc.T("句柄")));
                var pill = new Div
                {
                    Class = (AwAUI.UI.ClassValue)"pill warn leak-header-pill",
                    Children =
                    [
                        new Icon(UiIcons.Alert) { Size = "11px" },
                        new Text(leaks.Length.ToString(CultureInfo.InvariantCulture)),
                    ],
                };
                pill.Attributes["title"] = Loc.F("已发现疑似资源泄漏：{0}{1}", string.Join(Loc.T("、"), names), leaks.Length > 4 ? Loc.T(" 等") : "");
                leakPill = pill;
            }
        }
        var titleRow = new Div { Class = (AwAUI.UI.ClassValue)"table-title" };
        if (favoritesOnly)
        {
            int runningFavorites = store.Favorites.Count - missingFavorites.Count;
            titleRow.Children.Add(new Icon(UiIcons.StarFilled) { Size = "13px", Class = (AwAUI.UI.ClassValue)"fav-title-icon" });
            titleRow.Children.Add(new Text(store.Favorites.Count == 0 ? Loc.T("我的关注") : Loc.F("我的关注 · {0} 个程序", store.Favorites.Count)) { Class = (AwAUI.UI.ClassValue)"table-count" });
            if (store.Favorites.Count > 0)
                titleRow.Children.Add(new Text(Loc.F("{0} 个运行中", runningFavorites)) { Class = (AwAUI.UI.ClassValue)"table-filter" });
        }
        else
        {
            titleRow.Children.Add(new Text(Loc.F("{0} 个进程", snap.TotalProcesses)) { Class = (AwAUI.UI.ClassValue)"table-count" });
            if (leakPill is not null) titleRow.Children.Add(leakPill);
            if (!string.IsNullOrWhiteSpace(query))
                titleRow.Children.Add(new Text(Loc.F("筛选「{0}」", query.Trim())) { Class = (AwAUI.UI.ClassValue)"table-filter" });
        }
        titleRow.Children.Add(Ui.IconButton("locate-foreground-window", UiIcons.AppWindow,
            OperatingSystem.IsWindows() ? Loc.T("定位前台窗口") : Loc.T("当前系统不支持定位前台窗口。"),
            _ => store.LocateForegroundWindow(), "btn sm ghost icon-btn", disabled: !OperatingSystem.IsWindows(), size: "12px"));

        Node tableBody;
        if (snap.IsEmpty)
        {
            tableBody = new Div
            {
                Class = (AwAUI.UI.ClassValue)"empty-inline",
                Children =
                [
                    new Text(Loc.T("正在采集系统数据…")) { Class = (AwAUI.UI.ClassValue)"empty-title" },
                    new Text(Loc.T("原生 Windows 采样器正在读取进程、CPU、内存、磁盘、网络与 GPU 计数器。")) { Class = (AwAUI.UI.ClassValue)"empty-text" },
                ],
            };
        }
        else if (favoritesOnly && store.Favorites.Count == 0)
        {
            tableBody = new Div
            {
                Id = "favorites-empty",
                Class = (AwAUI.UI.ClassValue)"empty-inline",
                Children =
                [
                    new Icon(UiIcons.Star) { Size = "24px", Class = (AwAUI.UI.ClassValue)"fav-empty-icon" },
                    new Text(Loc.T("还没有关注的进程")) { Class = (AwAUI.UI.ClassValue)"empty-title" },
                    new Text(Loc.T("在进程表中点击进程名称右侧的星标，或右键进程选择“添加到我的关注”，即可把常用程序收藏到这里。关注按程序名保存，重启后仍然有效。")) { Class = (AwAUI.UI.ClassValue)"empty-text" },
                    Ui.Button("favorites-empty-go", Loc.T("前往进程页"), _ => store.Navigate(AwamPage.Processes), "btn primary sm"),
                ],
            };
        }
        else if (rows.Count == 0)
        {
            if (favoritesOnly)
            {
                tableBody = new Div
                {
                    Id = "favorites-empty",
                    Class = (AwAUI.UI.ClassValue)"empty-inline",
                    Children =
                    [
                        new Text(Loc.T("关注的进程当前未运行")) { Class = (AwAUI.UI.ClassValue)"empty-title" },
                        new Text(Loc.F("已关注 {0} 个程序，但当前没有匹配的进程。它们启动后会自动出现在这里。", store.Favorites.Count)) { Class = (AwAUI.UI.ClassValue)"empty-text" },
                        Ui.Button("favorites-empty-go", Loc.T("前往进程页"), _ => store.Navigate(AwamPage.Processes), "btn sm"),
                    ],
                };
            }
            else
            {
                tableBody = new Div
                {
                    Class = (AwAUI.UI.ClassValue)"empty-inline",
                    Children =
                    [
                        new Text(Loc.T("没有匹配的进程")) { Class = (AwAUI.UI.ClassValue)"empty-title" },
                        new Text(Loc.F("没有名称或 PID 包含「{0}」的进程。清除搜索条件即可查看全部进程。", query.Trim())) { Class = (AwAUI.UI.ClassValue)"empty-text" },
                        Ui.IconTextButton("clear-search-empty", UiIcons.Close, Loc.T("清除筛选"), _ => store.SetQuery(string.Empty), "btn"),
                    ],
                };
            }
        }
        else
        {
            var list = new Div { Class = (AwAUI.UI.ClassValue)"tbody", Ref = _bodyRef };
            list.Attributes["data-row-count"] = rows.Count.ToString(CultureInfo.InvariantCulture);
            var (from, to) = RowWindow(rows.Count);
            if (from > 0)
                list.Children.Add(Spacer("tbody-spacer-top", from));
            for (int i = from; i < to; i++)
                list.Children.Add(BuildRow(store, rows[i], i, rows, column, selectedPid, snap.MemoryTotalBytes, layout, gridStyle, demo));
            if (to < rows.Count)
                list.Children.Add(Spacer("tbody-spacer-bottom", rows.Count - to));
            if (from != 0 || to != rows.Count)
            {
                list.Attributes["data-window"] = string.Create(CultureInfo.InvariantCulture, $"{from}-{to}");
                list.OnScroll = _onScroll ??= OnBodyScroll;
                Root?.RequestAfterLayout(_measureViewport ??= MeasureViewport);
            }
            else if (rows.Count > VirtualizeThreshold)
            {
                list.OnScroll = _onScroll ??= OnBodyScroll;
            }
            tableBody = list;
        }

        var tableChildren = new NodeList();
        if (selectedCount > 1) tableChildren.Add(BuildSelectionBar(store, selectedCount));
        tableChildren.Add(new Div
        {
            Class = (AwAUI.UI.ClassValue)"table-viewport",
            Children =
            [
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"table-scroll",
                    Style = tableScrollStyle,
                    Children =
                    [
                        BuildHeader(store, snap, titleRow, column, descending, layout, gridStyle),
                        tableBody,
                    ],
                },
            ],
        });
        var tableCard = new Div
        {
            Class = (AwAUI.UI.ClassValue)"card table-card",
            Children = tableChildren,
        };

        // Single selection shows process details; otherwise the restored local hardware panel fills the side pane.
        bool hardwareVisible = store.ShowHardwarePanel.Value;
        Node? side = selected is not null && selectedCount <= 1
            ? new ProcessDetailPanel()
            : hardwareVisible ? new HardwarePanel() : null;

        Node mainChildren = tableCard;
        if (favoritesOnly)
        {
            var favChildren = new NodeList();
            if (store.Favorites.Count > 0 && missingFavorites.Count > 0)
            {
                var chips = new NodeList();
                for (int i = 0; i < missingFavorites.Count; i++)
                {
                    string key = missingFavorites[i];
                    string label = Formatting.ExeLabel(key);
                    chips.Add(new Div
                    {
                        Class = (AwAUI.UI.ClassValue)"fav-missing-chip",
                        Children =
                        [
                            new Text(label),
                            Ui.IconButton("favorites-missing-remove-" + i.ToString(CultureInfo.InvariantCulture), UiIcons.Close, Loc.F("移除关注 {0}", label),
                                _ => store.RemoveFavorite(key), "fav-chip-x", size: "10px"),
                        ],
                    });
                }
                favChildren.Add(new Div
                {
                    Id = "favorites-missing",
                    Class = (AwAUI.UI.ClassValue)"fav-missing",
                    Children =
                    [
                        new Icon(UiIcons.Star) { Size = "12px", Class = (AwAUI.UI.ClassValue)"fav-missing-icon" },
                        new Text(Loc.F("未运行（{0}）", missingFavorites.Count)) { Class = (AwAUI.UI.ClassValue)"fav-missing-label" },
                        new Div { Class = (AwAUI.UI.ClassValue)"fav-missing-chips", Children = chips },
                    ],
                });
            }
            favChildren.Add(tableCard);
            mainChildren = new Div { Class = (AwAUI.UI.ClassValue)"fav-main", Children = favChildren };
        }
        var pageChildren = new NodeList { mainChildren };
        if (side is not null) pageChildren.Add(side);
        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"page",
            Children = pageChildren,
        };
    }

    static readonly List<ProcessRow> s_noRows = [];
    static readonly List<string> s_noMissingFavorites = [];

    bool TryReuseCachedRows(
        AwamStore store,
        MonitorSnapshot snap,
        bool favoritesOnly,
        ProcessViewMode mode,
        string query,
        ProcessSortColumn column,
        bool descending,
        int favoritesVersion,
        bool demo,
        out List<ProcessRow> rows,
        out List<string> missingFavorites)
    {
        if (_cachedRows is { } cachedRows &&
            _cachedMissingFavorites is { } cachedMissing &&
            ReferenceEquals(_cachedRowsSnapshot, snap) &&
            _cachedFavoritesOnly == favoritesOnly &&
            _cachedDemo == demo &&
            _cachedMode == mode &&
            string.Equals(_cachedQuery, query, StringComparison.Ordinal) &&
            _cachedColumn == column &&
            _cachedDescending == descending &&
            _cachedFavoritesVersion == favoritesVersion &&
            CollapseStateMatches(store, cachedRows, favoritesOnly, query))
        {
            rows = cachedRows;
            missingFavorites = cachedMissing;
            return true;
        }
        rows = s_noRows;
        missingFavorites = s_noMissingFavorites;
        return false;
    }

    /// <summary>
    /// Collapse toggles mutate private sets in AwamStore and share LayoutVersion with column layout/icon refreshes.
    /// Validate only the group/application rows present in the cached result so collapse changes invalidate the
    /// cache without giving up reuse on column resizes or selection/menu rebuilds.
    /// </summary>
    static bool CollapseStateMatches(AwamStore store, List<ProcessRow> rows, bool favoritesOnly, string query)
    {
        bool hasQuery = !string.IsNullOrWhiteSpace(query);
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.IsGroup)
            {
                if (row.Collapsed != store.IsCollapsed(row.Key)) return false;
            }
            else if (row.IsApplicationRoot)
            {
                bool expected = favoritesOnly
                    ? row.HasChildren && !store.IsFavoriteGroupExpanded(row.Key)
                    : !hasQuery && store.IsCollapsed(row.Key);
                if (row.Collapsed != expected) return false;
            }
        }
        return true;
    }

    void StoreCachedRows(
        MonitorSnapshot snap,
        bool favoritesOnly,
        ProcessViewMode mode,
        string query,
        ProcessSortColumn column,
        bool descending,
        int favoritesVersion,
        bool demo,
        List<ProcessRow> rows,
        List<string> missingFavorites)
    {
        _cachedRowsSnapshot = snap;
        _cachedFavoritesOnly = favoritesOnly;
        _cachedDemo = demo;
        _cachedMode = mode;
        _cachedQuery = query;
        _cachedColumn = column;
        _cachedDescending = descending;
        _cachedFavoritesVersion = favoritesVersion;
        _cachedRows = rows;
        _cachedMissingFavorites = missingFavorites;
    }

    // ---- Row windowing (AwAUI perf guide §6: virtualize collections over ~100 rows) -------------------------------
    // AwAUI 0.2.19 ships no Virtualizer, so the table renders only the rows intersecting the scroll viewport (plus
    // overscan) between two fixed-height spacers. Rows have a fixed CSS pitch (.table-card .trow), so the total
    // scroll height stays exact. Scrolling rebuilds only when the window crosses a chunk boundary, not per pixel.

    public const int VirtualizeThreshold = 100;
    public const float RowPitch = 34f;
    // Keep the initial pass close to the default desktop viewport; each excess row also
    // materializes its column nodes and may schedule a native icon decode.
    const int Overscan = 5;
    const int WindowChunk = 4;
    const int MaxViewportRows = 512;

    readonly State<int> _windowStart = new(0);
    readonly State<int> _viewportRows = new(18);
    readonly Ref<Element> _bodyRef = new();
    Action<ScrollEvent>? _onScroll;
    Action? _measureViewport;

    (int From, int To) RowWindow(int count) =>
        ClampRowWindow(count, _windowStart.Value, _viewportRows.Value);

    /// <summary>
    /// Guards the virtualized row slice against a non-finite/negative/extreme viewport report. Without these
    /// bounds a single NaN/negative height can poison the viewport row count and leave the process table blank
    /// while its header and title still render.
    /// </summary>
    internal static (int From, int To) ClampRowWindow(int count, int windowStart, int viewportRows)
    {
        if (count <= 0) return (0, 0);
        if (count <= VirtualizeThreshold) return (0, count);
        int rows = Math.Clamp(viewportRows <= 0 ? 18 : viewportRows, 1, MaxViewportRows);
        int span = Math.Min(count, rows + Overscan * 2 + WindowChunk);
        int from = Math.Clamp(windowStart, 0, Math.Max(0, count - span));
        // The scroll callback already rounds to chunks. Rounding the clamped tail again
        // would leave the last few rows permanently in the bottom spacer.
        return (from, Math.Min(count, from + span));
    }

    internal static int ComputeViewportRows(double viewportHeight)
    {
        if (!double.IsFinite(viewportHeight) || viewportHeight <= 0) return 0;
        double rows = Math.Ceiling(viewportHeight / RowPitch);
        if (!double.IsFinite(rows) || rows < 1) return 1;
        return (int)Math.Min(rows, MaxViewportRows);
    }

    internal static int ComputeWindowStart(double offsetY)
    {
        if (!double.IsFinite(offsetY) || offsetY <= 0) return 0;
        double raw = Math.Floor(offsetY / RowPitch);
        int first = Math.Max(0, (int)Math.Min(raw, int.MaxValue - WindowChunk) - Overscan);
        return first - first % WindowChunk;
    }

    static Div Spacer(string key, int rows) => new()
    {
        Key = key,
        Class = (AwAUI.UI.ClassValue)"tbody-spacer",
        Style = string.Create(CultureInfo.InvariantCulture, $"height:{rows * (double)RowPitch:0}px;"),
    };

    void OnBodyScroll(ScrollEvent e) => UpdateWindow(e.Offset.Y, e.Controller?.ViewportSize.Height ?? 0);

    void MeasureViewport()
    {
        if (_bodyRef.Current?.ScrollController is { } scroll)
            UpdateWindow(scroll.OffsetY, scroll.ViewportSize.Height);
    }

    void UpdateWindow(double offsetY, double viewportHeight)
    {
        int start = ComputeWindowStart(offsetY);
        if (start != _windowStart.Peek()) _windowStart.Value = start;
        int visible = ComputeViewportRows(viewportHeight);
        if (visible <= 0) return;
        // Grow immediately, but ignore small height fluctuations when shrinking. A previously invalid
        // value is always replaced by a valid one.
        int previous = _viewportRows.Peek();
        if (previous < 1 || visible > previous || visible + WindowChunk < previous) _viewportRows.Value = visible;
    }

    Node BuildSelectionBar(AwamStore store, int count) => new Div
    {
        Id = "selection-bar",
        Class = (AwAUI.UI.ClassValue)"selection-bar",
        Children = new NodeList
        {
            new Text(Loc.F("已选 {0} 个进程", count)) { Class = (AwAUI.UI.ClassValue)"selection-title" },
            Ui.IconTextButton("batch-copy", UiIcons.Copy, Loc.T("复制所选"), _ => CopySelection(store), "btn sm"),
            Ui.Button("kill-selected", Loc.T("结束所选进程"), _ => store.RequestKillSelected(), "btn sm danger"),
            new Text(Loc.T("优先级")) { Class = (AwAUI.UI.ClassValue)"selection-label" },
            Ui.Button("batch-priority-low", Loc.T("低"), _ => store.RequestPrioritySelected(0x40, Loc.T("低")), "btn sm"),
            Ui.Button("batch-priority-normal", Loc.T("正常"), _ => store.RequestPrioritySelected(0x20, Loc.T("正常")), "btn sm"),
            Ui.Button("batch-priority-high", Loc.T("高"), _ => store.RequestPrioritySelected(0x80, Loc.T("高")), "btn sm"),
            Ui.Button("batch-eco-on", Loc.T("开启效率模式"), _ => store.RequestEfficiencySelected(true), "btn sm"),
            Ui.Button("batch-eco-off", Loc.T("关闭效率模式"), _ => store.RequestEfficiencySelected(false), "btn sm"),
            new Div { Class = (AwAUI.UI.ClassValue)"spacer" },
            Ui.Button("batch-clear", Loc.T("清除选择"), _ => store.ClearSelection(), "btn sm ghost"),
        },
    };

    static string HeaderId(ProcessSortColumn column) => column switch
    {
        ProcessSortColumn.Name => "name",
        ProcessSortColumn.Pid => "pid",
        ProcessSortColumn.Cpu => "cpu",
        ProcessSortColumn.Memory => "memory",
        ProcessSortColumn.Commit => "commit",
        ProcessSortColumn.DiskRead => "read",
        ProcessSortColumn.DiskWrite => "write",
        ProcessSortColumn.Io => "io",
        ProcessSortColumn.Net => "net",
        ProcessSortColumn.Gpu => "gpu",
        ProcessSortColumn.Threads => "threads",
        ProcessSortColumn.Handles => "handles",
        _ => "priority",
    };

    static string HeaderLabel(ProcessSortColumn column) => column switch
    {
        ProcessSortColumn.Name => Loc.T("名称"),
        ProcessSortColumn.Pid => "PID",
        ProcessSortColumn.Cpu => "CPU",
        ProcessSortColumn.Memory => Loc.T("内存"),
        ProcessSortColumn.Commit => Loc.T("提交内存"),
        ProcessSortColumn.DiskRead => Loc.T("磁盘读取"),
        ProcessSortColumn.DiskWrite => Loc.T("磁盘写入"),
        ProcessSortColumn.Io => "I/O",
        ProcessSortColumn.Net => Loc.T("网络"),
        ProcessSortColumn.Gpu => "GPU",
        ProcessSortColumn.Threads => Loc.T("线程"),
        ProcessSortColumn.Handles => Loc.T("句柄"),
        _ => Loc.T("优先级"),
    };

    static string HeaderTip(ProcessSortColumn column) => column switch
    {
        ProcessSortColumn.Name => Loc.T("按应用/进程名称排序"),
        ProcessSortColumn.Pid => Loc.T("按进程 ID 排序"),
        ProcessSortColumn.Cpu => Loc.T("按 CPU 使用率排序；应用父行显示所有子进程合计"),
        ProcessSortColumn.Memory => Loc.T("按专用工作集（进程独占且驻留物理内存的部分）排序；应用父行按子进程合计，共享页不重复计算。悬停内存单元格可查看提交内存与完整工作集。"),
        ProcessSortColumn.Commit => Loc.T("按提交内存（私有提交，包含已换页到磁盘的部分）排序；应用父行显示所有子进程合计"),
        ProcessSortColumn.DiskRead => Loc.T("按磁盘读取速率排序"),
        ProcessSortColumn.DiskWrite => Loc.T("按磁盘写入速率排序"),
        ProcessSortColumn.Io => Loc.T("按进程 I/O 总速率排序（读取 + 写入 + 其他）"),
        ProcessSortColumn.Net => Loc.T("按进程网络总速率排序（接收 + 发送）"),
        ProcessSortColumn.Gpu => Loc.T("按 GPU 使用率排序"),
        ProcessSortColumn.Threads => Loc.T("按线程数排序"),
        ProcessSortColumn.Handles => Loc.T("按句柄数排序"),
        _ => Loc.T("按优先级排序"),
    };

    /// <summary>System-wide figure shown above a column label (like Task Manager), or null when a total is meaningless.</summary>
    static string? HeaderTotal(ProcessSortColumn column, MonitorSnapshot snap)
    {
        if (snap.IsEmpty) return null;
        return column switch
        {
            ProcessSortColumn.Cpu => Formatting.PercentWhole(snap.CpuPercent),
            ProcessSortColumn.Memory => Formatting.PercentWhole(snap.MemoryPercent),
            ProcessSortColumn.DiskRead => Formatting.Rate(snap.DiskReadBytesPerSec),
            ProcessSortColumn.DiskWrite => Formatting.Rate(snap.DiskWriteBytesPerSec),
            ProcessSortColumn.Io => Formatting.Rate(snap.DiskTotalBytesPerSec),
            ProcessSortColumn.Net => Formatting.Rate(snap.NetTotalBytesPerSec),
            ProcessSortColumn.Gpu => snap.GpuAvailable ? Formatting.PercentWhole(snap.GpuPercent) : null,
            ProcessSortColumn.Threads => Formatting.Count(snap.TotalThreads),
            ProcessSortColumn.Handles => Formatting.Count(snap.TotalHandles),
            _ => null,
        };
    }

    static Div BuildHeader(AwamStore store, MonitorSnapshot snap, Node titleRow, ProcessSortColumn current, bool descending, ProcessTableLayout layout, string gridStyle)
    {
        var children = new NodeList();
        var trackRefs = new Dictionary<ProcessSortColumn, Ref<Element>>(layout.Order.Count);
        foreach (var column in layout.Order)
        {
            var col = column;
            var trackRef = new Ref<Element>();
            trackRefs[col] = trackRef;
            bool active = current == col;
            bool isName = col == ProcessSortColumn.Name;
            string cls = (isName ? "th name" : "th") + (active ? " is-active" : "");
            var labelRow = new Div { Class = (AwAUI.UI.ClassValue)"th-label", Children = [new Text(HeaderLabel(col))] };
            if (active)
                labelRow.Children.Add(new Icon(descending ? UiIcons.ChevronDown : UiIcons.ChevronUp) { Size = "11px", Class = (AwAUI.UI.ClassValue)"th-arrow" });
            var headChildren = new NodeList();
            if (!isName)
            {
                string? total = HeaderTotal(col, snap);
                headChildren.Add(new Text(total ?? " ") { Class = (AwAUI.UI.ClassValue)"th-total" });
            }
            headChildren.Add(labelRow);
            var head = new ButtonNode
            {
                Id = "sort-" + HeaderId(col),
                Class = (AwAUI.UI.ClassValue)cls,
                OnClick = _ =>
                {
                    if (store.ConsumeSortSuppression()) return;
                    store.SetSort(col);
                },
                OnPointerDown = e =>
                {
                    if (e.Button != PointerButtons.Left) return;
                    e.CurrentTarget?.SetPointerCapture(e.PointerId);
                    store.BeginHeaderDrag(col, e.Position.X);
                },
                OnPointerUp = e =>
                {
                    e.CurrentTarget?.ReleasePointerCapture(e.PointerId);
                    store.EndHeaderDrag();
                },
                Children = headChildren,
            };
            head.Attributes["title"] = HeaderTip(col) + Loc.T(" · 拖动表头调整列顺序，拖动右边缘调整宽度");
            head.Attributes["data-column"] = HeaderId(col);
            var resizer = new Div
            {
                Id = "th-resize-" + HeaderId(col),
                Class = (AwAUI.UI.ClassValue)(column == layout.Order[layout.Order.Count - 1] ? "th-resizer last" : "th-resizer"),
                OnPointerDown = e =>
                {
                    if (e.Button != PointerButtons.Left) return;
                    e.PreventDefault();
                    e.StopPropagation();
                    e.CurrentTarget?.SetPointerCapture(e.PointerId);
                    double nameWidth = trackRefs.TryGetValue(ProcessSortColumn.Name, out var nameRef) && nameRef.Current is { } nameEl
                        ? nameEl.BoundingRect.Width : layout.Width(ProcessSortColumn.Name);
                    var rendered = new Dictionary<ProcessSortColumn, double>(trackRefs.Count);
                    foreach (var pair in trackRefs)
                    {
                        double measured = pair.Value.Current?.BoundingRect.Width ?? 0;
                        if (measured > 0) rendered[pair.Key] = measured;
                    }
                    store.BeginColumnResize(col, e.Position.X, nameWidth, rendered);
                },
                OnPointerUp = e =>
                {
                    e.CurrentTarget?.ReleasePointerCapture(e.PointerId);
                    store.EndColumnResize();
                },
            };
            resizer.Attributes["title"] = Loc.T("拖动调整列宽");
            var wrap = new Div
            {
                Class = (AwAUI.UI.ClassValue)(isName ? "th-wrap name" : "th-wrap"),
                Children = isName ? [titleRow, head, resizer] : [head, resizer],
            };
            wrap.Ref = trackRef;
            children.Add(wrap);
        }
        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"thead",
            Style = gridStyle,
            Children = children,
        };
    }

    static Node BuildRow(AwamStore store, ProcessRow row, int rowIndex, IReadOnlyList<ProcessRow> visibleRows, ProcessSortColumn sortColumn, int selectedPid, long totalMemory, ProcessTableLayout layout, string gridStyle, bool demo)
    {
        bool macLive = OperatingSystem.IsMacOS() && !store.IsDemo.Peek();
        void AttachPointer(ElementNode node)
        {
            node.OnPointerDown = e =>
            {
                if (e.Button != PointerButtons.Right) return;
                e.PreventDefault();
                store.OpenRowContextMenu(row, e.Position.X, e.Position.Y);
            };
        }

        var order = layout.Order;
        // Only visible columns are built (hidden columns cost no formatting, nodes or reconciliation).
        var orderedCells = new NodeList(order.Count);
        string rowClass;

        if (row.IsGroup)
        {
            for (int c = 0; c < order.Count; c++)
            {
                var column = order[c];
                orderedCells.Add(column switch
                {
                    ProcessSortColumn.Name => new Div
                    {
                        Class = (AwAUI.UI.ClassValue)"tcell name",
                        Children = BuildGroupNameChildren(row),
                    },
                    ProcessSortColumn.Cpu => NumCell(CellNum, Formatting.Percent(row.CpuPercent)),
                    ProcessSortColumn.Memory => MemoryCell(row, CellNumMono, true, macLive),
                    ProcessSortColumn.Commit => CommitCell(Formatting.Bytes(row.CommitBytes)),
                    ProcessSortColumn.DiskRead => NumCell(CellNum, Formatting.Rate(row.DiskRead)),
                    ProcessSortColumn.DiskWrite => NumCell(CellNum, Formatting.Rate(row.DiskWrite)),
                    ProcessSortColumn.Io => NumCell(CellNum, Formatting.Rate(row.Io)),
                    ProcessSortColumn.Net => NumCell(CellNum, Formatting.Rate(row.Net)),
                    ProcessSortColumn.Threads => NumCell(CellNum, Formatting.Count(row.Threads)),
                    ProcessSortColumn.Handles => NumCell(CellNum, Formatting.Count(row.Handles)),
                    ProcessSortColumn.Gpu => NumCell(CellNum, macLive ? "—" : Formatting.Percent(row.GpuPercent)),
                    _ => new Div { Class = (AwAUI.UI.ClassValue)CellNum },
                });
            }
            rowClass = "trow group";
        }
        else
        {
            var p = row.Process;
            string indent = row.Depth switch { 1 => " pindent-1", 2 => " pindent-2", >= 3 => " pindent-3", _ => "" };
            bool selected = store.IsProcessSelected(p.Pid);
            bool hasChildren = row.IsApplicationRoot && row.HasChildren;
            for (int c = 0; c < order.Count; c++)
            {
                var column = order[c];
                orderedCells.Add(column switch
                {
                    ProcessSortColumn.Name => ProcessNameCell(store, row, p, indent, hasChildren, demo),
                    ProcessSortColumn.Pid => NumCell(CellNumMono, p.Pid.ToString(CultureInfo.InvariantCulture)),
                    ProcessSortColumn.Cpu => NumCell(HeatClass(row.CpuPercent, 3, 25), Formatting.Percent(row.CpuPercent)),
                    ProcessSortColumn.Memory => MemoryCell(row, HeatClass(row.MemoryBytes / 1048576.0, 500, 2500), false, macLive),
                    ProcessSortColumn.Commit => CommitCell(Formatting.Bytes(p.CommitBytes)),
                    ProcessSortColumn.DiskRead => NumCell(RateClass(row.DiskRead), Formatting.Rate(row.DiskRead)),
                    ProcessSortColumn.DiskWrite => NumCell(RateClass(row.DiskWrite), Formatting.Rate(row.DiskWrite)),
                    ProcessSortColumn.Io => NumCell(RateClass(row.Io), Formatting.Rate(row.Io)),
                    ProcessSortColumn.Net => NumCell(RateClass(row.Net), Formatting.Rate(row.Net)),
                    ProcessSortColumn.Gpu => NumCell(HeatClass(row.GpuPercent, 3, 25), macLive ? "—" : Formatting.Percent(row.GpuPercent)),
                    ProcessSortColumn.Threads => NumCell(CellNumMono, row.Threads.ToString(CultureInfo.InvariantCulture)),
                    ProcessSortColumn.Handles => NumCell(CellNumMono, row.Handles.ToString(CultureInfo.InvariantCulture)),
                    ProcessSortColumn.Priority => NumCell(CellNum, macLive ? "—" : Formatting.Priority(p.PriorityClass)),
                    _ => new Div { Class = (AwAUI.UI.ClassValue)CellNum },
                });
            }
            rowClass = selected
                ? row.IsApplicationRoot ? "trow is-selected app-parent" : "trow is-selected"
                : row.IsApplicationRoot ? "trow app-parent" : "trow";
        }

        var div = new Div
        {
            Key = row.Key,
            Class = (AwAUI.UI.ClassValue)rowClass,
            Style = gridStyle,
            OnClick = row.IsGroup ? _ => store.ToggleGroup(row.Key) : e =>
            {
                if ((e.Modifiers & KeyModifiers.Control) != 0) store.ToggleMultiSelection(row.Process.Pid);
                else if ((e.Modifiers & KeyModifiers.Shift) != 0) store.SelectProcessRange(visibleRows, rowIndex, row.Process.Pid);
                else store.SelectProcess(row.Process.Pid);
            },
            Children = orderedCells,
        };
        AttachPointer(div);
        if (row.IsGroup)
        {
            div.Attributes["data-group"] = row.Key;
            div.Attributes["data-collapsed"] = row.Collapsed ? "true" : "false";
            return div;
        }
        if (store.IsProcessSelected(row.Process.Pid)) div.Attributes["data-selected"] = "true";
        var proc = row.Process;
        div.Attributes["data-process-id"] = proc.Pid.ToString(CultureInfo.InvariantCulture);
        div.Attributes["data-process-name"] = proc.Name;
        if (row.IsApplicationRoot)
        {
            div.Attributes["data-app-parent"] = "true";
            div.Attributes["data-member-count"] = row.MemberCount.ToString(CultureInfo.InvariantCulture);
            div.Attributes["data-collapsed"] = row.Collapsed ? "true" : "false";
            div.Attributes["data-memory-bytes"] = row.MemoryBytes.ToString(CultureInfo.InvariantCulture);
        }
        if (row.Leak is { } rowLeak)
            div.Attributes["data-leak"] = rowLeak.Kind == LeakKind.Memory ? "memory" : "handles";
        return div;
    }

    const string CellNum = "tcell num";
    const string CellNumMono = "tcell num mono";
    const string CellNumMonoZero = "tcell num mono is-zero";

    /// <summary>Pre-joined "tcell num mono heat-N" class strings: no per-cell string concatenation in the 1 Hz rebuild.</summary>
    static readonly string[] s_heatClasses =
    [
        CellNumMono,
        "tcell num mono heat-1",
        "tcell num mono heat-2",
        "tcell num mono heat-3",
        "tcell num mono heat-4",
    ];

    static string HeatClass(double value, double low, double high) => s_heatClasses[Ui.HeatLevel(value, low, high)];

    /// <summary>Rates: amber only from 0.5 MB/s, idle (below 1 KB/s) shown muted.</summary>
    static string RateClass(double bytesPerSec) =>
        bytesPerSec < 1024 ? CellNumMonoZero : HeatClass(bytesPerSec / 1048576.0, 0.5, 5);

    static Div NumCell(string cls, string text) => new()
    {
        Class = (AwAUI.UI.ClassValue)cls,
        Children = [new Text(text)],
    };

    static Div ProcessNameCell(AwamStore store, ProcessRow row, ProcessInfo p, string indent, bool hasChildren, bool demo)
    {
        Node chevron;
        if (hasChildren)
        {
            var toggle = new Div
            {
                Class = (AwAUI.UI.ClassValue)"chev app-chev",
                OnClick = e =>
                {
                    e.StopPropagation();
                    store.ToggleGroup(row.Key);
                },
                Children = [new Icon(row.Collapsed ? UiIcons.ChevronRight : UiIcons.ChevronDown) { Size = "12px" }],
            };
            toggle.Attributes["title"] = row.Collapsed ? Loc.T("展开子进程") : Loc.T("折叠子进程");
            toggle.Attributes["data-app-toggle"] = p.Pid.ToString(CultureInfo.InvariantCulture);
            chevron = toggle;
        }
        else
        {
            chevron = new Div { Class = (AwAUI.UI.ClassValue)"chev" };
        }

        var nameChildren = new NodeList(2)
        {
            new Div
            {
                Class = (AwAUI.UI.ClassValue)(indent.Length == 0 ? "pname-wrap" : "pname-wrap" + indent),
                Children =
                [
                    ProcessIcons.Node(p, demo, 20, 11),
                    new Div
                    {
                        Class = (AwAUI.UI.ClassValue)"pnames",
                        Children =
                        [
                            new Text(p.FriendlyName) { Class = (AwAUI.UI.ClassValue)"pfriendly" },
                            row.IsApplicationRoot && row.MemberCount > 1
                                ? new Div { Class = (AwAUI.UI.ClassValue)"pcount", Children = [new Text(row.MemberCount.ToString(CultureInfo.InvariantCulture))] }
                                : null,
                            new Text(Formatting.ExeLabel(p.Meta.ExeName)) { Class = (AwAUI.UI.ClassValue)"pexename" },
                        ],
                    },
                ],
            },
        };
        if (row.Leak is { } leak)
            nameChildren.Add(BuildLeakTag(leak));

        bool favorite = store.IsFavorite(p);
        var favoriteLabel = favorite ? Loc.T("从我的关注移除") : Loc.T("添加到我的关注");
        var favoriteToggle = new AwAUI.UI.Button
        {
            Id = "fav-toggle-" + p.Pid.ToString(CultureInfo.InvariantCulture),
            Class = (AwAUI.UI.ClassValue)(favorite ? "row-fav is-fav" : "row-fav"),
            OnClick = e =>
            {
                e.StopPropagation();
                store.ToggleFavorite(p);
            },
            Children = [new Icon(favorite ? UiIcons.StarFilled : UiIcons.Star) { Size = "13px" }],
        };
        favoriteToggle.Attributes["aria-label"] = favoriteLabel;
        favoriteToggle.Attributes["title"] = favoriteLabel;
        favoriteToggle.Attributes["aria-pressed"] = favorite ? "true" : "false";

        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"tcell name",
            Children =
            [
                chevron,
                new Div { Class = (AwAUI.UI.ClassValue)"spacer pname-fill", Children = nameChildren },
                favoriteToggle,
            ],
        };
    }

    static NodeList BuildGroupNameChildren(ProcessRow row)
    {
        var children = new NodeList
        {
            new Div
            {
                Class = (AwAUI.UI.ClassValue)"group-title",
                Children =
                [
                    new Icon(row.Collapsed ? UiIcons.ChevronRight : UiIcons.ChevronDown) { Size = "12px", Class = (AwAUI.UI.ClassValue)"chev" },
                    new Div { Class = (AwAUI.UI.ClassValue)(row.Key.Contains("app", StringComparison.Ordinal) ? "group-mark app" : "group-mark") },
                    new Text(Loc.T(row.Title)),
                    new Div { Class = (AwAUI.UI.ClassValue)"group-count", Children = [new Text(row.Count.ToString(CultureInfo.InvariantCulture))] },
                ],
            },
        };
        if (row.Leak is { } leak)
            children.Add(BuildLeakTag(leak));
        return children;
    }

    static Div MemoryCell(ProcessRow row, string cls, bool aggregateOnly, bool macLive)
    {
        string tip = macLive ? Loc.T("内存列采用物理内存占用量，无法读取时使用常驻内存。磁盘速率为可见进程的读写合计。") : aggregateOnly
            ? Loc.F("{0}合计（{1} 个进程）\n专用工作集：{2}（占物理内存 {3:0.0}%）\n提交内存：{4}\n完整工作集（含共享页）：{5}", Loc.T(row.Title), row.Count, Formatting.Bytes(row.MemoryBytes), row.MemoryPercent, Formatting.Bytes(row.CommitBytes), Formatting.Bytes(row.WorkingSetBytes))
            : (row.IsApplicationRoot && row.MemberCount > 1)
                ? BuildApplicationMemoryTip(row)
                : Loc.F("专用工作集（内存列）：{0}（占物理内存 {1:0.0}%）\n提交内存：{2}\n完整工作集（含共享页）：{3}", Formatting.Bytes(row.MemoryBytes), row.MemoryPercent, Formatting.Bytes(row.CommitBytes), Formatting.Bytes(row.WorkingSetBytes));
        var cell = new Div
        {
            Class = (AwAUI.UI.ClassValue)cls,
            Children = [new Text(Formatting.Bytes(row.MemoryBytes))],
        };
        cell.Attributes["title"] = tip;
        cell.Attributes["data-memory"] = row.MemoryBytes.ToString(CultureInfo.InvariantCulture);
        cell.Attributes["data-commit"] = row.CommitBytes.ToString(CultureInfo.InvariantCulture);
        return cell;
    }

    internal static string BuildApplicationMemoryTip(ProcessRow row)
    {
        long self = row.Process.EffectivePrivateWorkingSetBytes;
        long children = Math.Max(0, row.MemoryBytes - self);
        string baseTip = Loc.F("应用合计（{0} 个进程）\n专用工作集：{1}（占物理内存 {2:0.0}%）\n提交内存：{3}\n完整工作集（含共享页）：{4}", row.MemberCount, Formatting.Bytes(row.MemoryBytes), row.MemoryPercent, Formatting.Bytes(row.CommitBytes), Formatting.Bytes(row.WorkingSetBytes));
        return baseTip + "\n" + Loc.F("主进程自身：{0}\n其余 {1} 个子进程合计：{2}", Formatting.Bytes(self), Math.Max(0, row.MemberCount - 1), Formatting.Bytes(children));
    }

    static Div CommitCell(string text)
    {
        var cell = new Div
        {
            Class = (AwAUI.UI.ClassValue)"tcell num mono",
            Children = [new Text(text)],
        };
        cell.Attributes["title"] = Loc.T("提交内存（私有提交，包含已换页到磁盘的部分）");
        return cell;
    }

    static Div BuildLeakTag(LeakFinding leak)
    {
        string label = leak.Trigger == LeakTrigger.ExtremeHandles
            ? Loc.T("句柄数异常")
            : leak.Kind == LeakKind.Memory ? Loc.T("疑似内存泄漏") : Loc.T("句柄泄漏");
        var tag = new Div
        {
            Class = (AwAUI.UI.ClassValue)"leak-tag",
            Children =
            [
                new Icon(UiIcons.Alert) { Size = "10px" },
                new Text(label),
            ],
        };
        tag.Attributes["title"] = LeakTooltip(leak);
        return tag;
    }

    internal static string LeakTooltip(LeakFinding leak)
    {
        string prefix = leak.Simulated ? Loc.T("演示数据模拟：") : "";
        if (leak.Trigger == LeakTrigger.ExtremeHandles)
        {
            string current = leak.Current.ToString("N0", CultureInfo.InvariantCulture);
            string threshold = LeakTracker.ExtremeHandles.ToString("N0", CultureInfo.InvariantCulture);
            string observed = leak.ObservedMinutes.ToString("0", CultureInfo.InvariantCulture);
            return Loc.F("{0}句柄数异常偏高：{1}（安全阈值 {2}；已观察 {3} 分钟）", prefix, current, threshold, observed);
        }
        string span = Loc.F("{0} 分钟", leak.ObservedMinutes.ToString("0", CultureInfo.InvariantCulture));
        return leak.Kind == LeakKind.Memory
            ? Loc.F("{0}提交内存从 {1} 持续上升到 {2}（+{3} / 观察 {4}）", prefix, Formatting.Bytes(leak.Baseline), Formatting.Bytes(leak.Current), Formatting.Bytes(leak.Growth), span)
            : Loc.F("{0}句柄数从 {1} 持续上升到 {2}（+{3} / 观察 {4}）", prefix, leak.Baseline, leak.Current, leak.Growth, span);
    }

    void CopySelection(AwamStore store)
    {
        var clipboard = Root?.Input.Clipboard;
        var selected = store.GetSelectedProcesses();
        _ = CopySelectionAsync(store, clipboard, selected);
    }

    static async Task CopySelectionAsync(AwamStore store, Clipboard? clipboard, ProcessInfo[] selected)
    {
        string text = AwamStore.BuildSelectedProcessesClipboardText(selected);
        if (string.IsNullOrEmpty(text))
        {
            store.Notify(Loc.T("没有选中的进程。"), NoticeKind.Info);
            return;
        }
        bool ok = false;
        try
        {
            if (clipboard is not null) ok = await clipboard.SetTextAsync(text).ConfigureAwait(true);
        }
        catch
        {
            ok = false;
        }
        store.Notify(ok ? Loc.F("已复制选中的 {0} 个进程。", selected.Length) : Loc.T("复制失败：当前平台不支持剪贴板。"), ok ? NoticeKind.Success : NoticeKind.Error);
    }
}

public sealed partial class ProcessDetailPanel : Component
{
    // Detail content is replaced per tab/process and refreshed live; scroll anchoring would chase reused
    // element instances across those swaps and jump to the end. We reset to the top explicitly instead.
    readonly ScrollController _detailScroll = new() { ScrollAnchoring = false };
    int _detailScrollPid;
    int _detailScrollTab = -1;

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _ = store.FavoritesVersion.Value;
        var snap = store.Snapshot.Value;
        int pid = store.SelectedPid.Value;
        var found = snap.FindProcess(pid);
        if (found is not { } p) return new Div();

        bool macLive = OperatingSystem.IsMacOS() && !snap.IsDemo;
        bool isFavorite = store.IsFavorite(p);
        string? path = ProcessActions.TryGetPath(p.Pid);
        string parentName = p.ParentPid == 0 ? Loc.T("系统根") : snap.FindProcess(p.ParentPid)?.FriendlyName ?? $"PID {p.ParentPid}";
        bool isProtected = ProcessActions.IsProtected(p.Pid);
        ProcessInfo[] members = [];
        ProcessAggregate aggregate = default;
        bool hasCluster = p.Category == ProcessCategory.Application
            && ProcessViewLogic.TryGetApplicationCluster(snap, p.Pid, out members, out aggregate)
            && members.Length > 1;
        LeakFinding? leak = store.GetLeak(p);
        if (leak is null && hasCluster)
        {
            for (int i = 0; i < members.Length; i++)
                if (store.GetLeak(members[i]) is { } memberLeak) { leak = memberLeak; break; }
        }
        string subtitle = hasCluster
            ? Loc.F("{0} · {1} 个进程", Formatting.ExeLabel(p.Name), members.Length)
            : $"{Formatting.ExeLabel(p.Name)} · PID {p.Pid}";

        double cpu = hasCluster ? aggregate.CpuPercent : p.CpuPercent;
        long memory = hasCluster ? aggregate.PrivateWorkingSetBytes : p.EffectivePrivateWorkingSetBytes;

        var head = new Div
        {
            Class = (AwAUI.UI.ClassValue)"side-head",
            Children =
            [
                ProcessIcons.Node(p, store.IsDemo.Value, 38, 19),
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"side-headtext",
                    Children =
                    [
                        new Text(p.FriendlyName) { Class = (AwAUI.UI.ClassValue)"side-title" },
                        new Text(subtitle) { Class = (AwAUI.UI.ClassValue)"side-sub" },
                    ],
                },
                Ui.IconButton("detail-close", UiIcons.Close, Loc.T("关闭详情"), _ => store.ClearSelection(), "btn sm ghost icon-btn", size: "14px"),
            ],
        };

        var tiles = new Div
        {
            Class = (AwAUI.UI.ClassValue)"side-tiles",
            Children =
            [
                Tile("cpu", "CPU", Formatting.Percent(cpu)),
                Tile("memory", Loc.T("内存"), Formatting.Bytes(memory)),
            ],
        };

        int detailTab = store.DetailTab.Value;
        // Jump back to the top whenever the pane switches process or tab (AwAUI otherwise hands the new
        // element the previous pane's scroll offset, which made long lists like Ports/Files open at the bottom).
        if (_detailScrollPid != p.Pid || _detailScrollTab != detailTab)
        {
            _detailScrollPid = p.Pid;
            _detailScrollTab = detailTab;
            _detailScroll.JumpTo(0, 0);
        }
        var scroll = new Div
        {
            Class = (AwAUI.UI.ClassValue)"side-scroll",
            ScrollController = _detailScroll,
        };
        if (detailTab == AwamStore.DetailTabActivity)
        {
            AddActivityTab(store, scroll);
        }
        else if (detailTab == AwamStore.DetailTabHandles)
        {
            AddHandlesTab(store, scroll);
        }
        else if (detailTab == AwamStore.DetailTabFingerprint)
        {
            AddFingerprintTab(store, scroll);
        }
        else
        {
            scroll.Children.Add(tiles);
            if (leak is not null)
            {
                scroll.Children.Add(new Div
                {
                    Class = (AwAUI.UI.ClassValue)"leak-reason side-leak",
                    Children =
                    [
                        new Icon(UiIcons.Alert) { Size = "13px" },
                        new Text(ProcessPage.LeakTooltip(leak)) { Class = (AwAUI.UI.ClassValue)"detail-text" },
                    ],
                });
            }

            var resources = new NodeList
            {
                Ui.KV(macLive ? Loc.T("内存") : Loc.T("内存（专用工作集）"), Formatting.Bytes(p.EffectivePrivateWorkingSetBytes)),
                macLive ? null : Ui.KV(Loc.T("提交内存"), Formatting.Bytes(p.CommitBytes)),
                Ui.KV(Loc.T("完整工作集（含共享页）"), Formatting.Bytes(p.WorkingSetBytes)),
                Ui.KV(Loc.T("磁盘读 / 写"), $"{Formatting.Rate(p.DiskReadBytesPerSec)} / {Formatting.Rate(p.DiskWriteBytesPerSec)}"),
                snap.GpuAvailable ? Ui.KV("GPU", Formatting.Percent(p.GpuPercent)) : null,
                Ui.KV(Loc.T("线程 / 句柄"), $"{p.Threads.ToString(CultureInfo.InvariantCulture)} / {p.Handles.ToString(CultureInfo.InvariantCulture)}"),
            };
            if (hasCluster)
            {
                resources.Add(Ui.KV(Loc.T("主进程自身"), Formatting.Bytes(p.EffectivePrivateWorkingSetBytes)));
                resources.Add(Ui.KV(Loc.F("其余 {0} 个子进程合计", Math.Max(0, members.Length - 1)), Formatting.Bytes(Math.Max(0, aggregate.PrivateWorkingSetBytes - p.EffectivePrivateWorkingSetBytes))));
                resources.Add(Ui.KV(Loc.T("应用内存合计"), Formatting.Bytes(aggregate.PrivateWorkingSetBytes)));
                resources.Add(Ui.KV(Loc.T("磁盘读 / 写合计"), $"{Formatting.Rate(aggregate.DiskRead)} / {Formatting.Rate(aggregate.DiskWrite)}"));
            }
            scroll.Children.Add(Section(Loc.T("资源"), resources));
            scroll.Children.Add(Section(Loc.T("信息"), [
                Ui.KV("PID", p.Pid.ToString(CultureInfo.InvariantCulture)),
                Ui.KV(Loc.T("父进程"), $"{parentName} ({p.ParentPid})"),
                Ui.KV(Loc.T("启动时间"), Formatting.StartedAt(p.CreateTime100ns)),
                string.IsNullOrWhiteSpace(p.Meta.Description) ? null : Ui.KV(Loc.T("说明"), p.Meta.Description),
                new Text(path ?? Loc.T("无法读取完整路径（可能需要更高权限或进程已退出）。")) { Class = (AwAUI.UI.ClassValue)"detail-text side-path" },
            ]));
            scroll.Children.Add(new Text(Loc.T("右键单击进程可调整优先级、效率模式或结束进程树。")) { Class = (AwAUI.UI.ClassValue)"tip-line side-hint" });
        }

        var tabs = new Div
        {
            Class = (AwAUI.UI.ClassValue)"detail-tabs",
            Children =
            [
                DetailTabButton(store, AwamStore.DetailTabOverview, "detail-tab-overview", Loc.T("概览")),
                DetailTabButton(store, AwamStore.DetailTabActivity, "detail-tab-activity", Loc.T("端口/文件")),
                DetailTabButton(store, AwamStore.DetailTabHandles, "detail-tab-handles", Loc.T("句柄")),
                DetailTabButton(store, AwamStore.DetailTabFingerprint, "detail-tab-fingerprint", Loc.T("指纹")),
            ],
        };

        var row = new ProcessRow { Kind = ProcessRowKind.Process, Key = "pid:" + p.Pid.ToString(CultureInfo.InvariantCulture), Title = p.FriendlyName, Process = p, Members = [p] };
        var actions = new Div
        {
            Class = (AwAUI.UI.ClassValue)"side-actions",
            Children =
            [
                Ui.IconTextButton("detail-open-location", UiIcons.Folder, OperatingSystem.IsMacOS() ? Loc.T("在访达中显示") : Loc.T("打开位置"),
                    _ => store.RequestOpenFileLocation(row), "btn", disabled: string.IsNullOrEmpty(path)),
                Ui.IconTextButton("detail-favorite", isFavorite ? UiIcons.StarFilled : UiIcons.Star, isFavorite ? Loc.T("已关注") : Loc.T("关注"),
                    _ => store.ToggleFavorite(p), isFavorite ? "btn sm fav-action is-active" : "btn sm fav-action",
                    tooltip: isFavorite ? Loc.T("从我的关注移除") : Loc.T("添加到我的关注"), iconSize: "13px"),
                Ui.Button("detail-kill", Loc.T("结束任务"), _ => store.RequestKill(p, false), "btn danger-solid side-kill", disabled: isProtected,
                    tooltip: isProtected ? Loc.T("受保护的进程") : null),
            ],
        };

        return new Div
        {
            Id = "process-detail-panel",
            Class = (AwAUI.UI.ClassValue)"card side-card",
            Children = [head, tabs, scroll, actions],
        };
    }

    static Node DetailTabButton(AwamStore store, int tab, string id, string label)
    {
        var button = new ButtonNode
        {
            Id = id,
            Class = (AwAUI.UI.ClassValue)("detail-tab" + (store.DetailTab.Peek() == tab ? " is-active" : "")),
            OnClick = _ => store.SelectDetailTab(tab),
            Children = [new Text(label)],
        };
        button.Attributes["data-detail-tab"] = tab.ToString(CultureInfo.InvariantCulture);
        return button;
    }

    static void AddRetryMessage(AwamStore store, Div scroll, string message, string retryId)
    {
        scroll.Children.Add(new Div
        {
            Class = (AwAUI.UI.ClassValue)"side-section",
            Children =
            [
                new Text(message) { Class = (AwAUI.UI.ClassValue)"detail-text" },
                Ui.Button(retryId, Loc.T("重试"), _ => store.RefreshDetailInspection(), "btn sm"),
            ],
        });
    }

    static void AddActivityTab(AwamStore store, Div scroll)
    {
        var state = store.DetailActivity.Value;
        if (state.Loading)
        {
            scroll.Children.Add(new Text(Loc.T("正在读取端口与文件占用…")) { Class = (AwAUI.UI.ClassValue)"detail-text" });
            return;
        }
        if (state.Error is { Length: > 0 } error)
        {
            AddRetryMessage(store, scroll, error, "detail-activity-retry");
            return;
        }
        if (state.Result is not { } result)
        {
            AddRetryMessage(store, scroll, Loc.T("读取端口与文件占用失败。"), "detail-activity-retry");
            return;
        }

        scroll.Children.Add(new Div
        {
            Id = "detail-activity-summary",
            Class = (AwAUI.UI.ClassValue)"handle-toolbar",
            Children =
            [
                new Text(Loc.F("{0} 个端口 · {1} 个文件", result.Connections.Length, result.Files.Length)) { Class = (AwAUI.UI.ClassValue)"section-label" },
                Ui.IconButton("detail-activity-refresh", UiIcons.Refresh, Loc.T("刷新"), _ => store.RefreshDetailInspection(), "btn sm ghost icon-btn", size: "12px"),
            ],
        });

        var portsSection = new Div { Id = "detail-activity-ports", Class = (AwAUI.UI.ClassValue)"side-section" };
        portsSection.Children.Add(new Text(Loc.F("占用端口（{0}）", result.Connections.Length)) { Class = (AwAUI.UI.ClassValue)"section-label" });
        if (result.PortsError is { Length: > 0 } portsError)
            portsSection.Children.Add(new Text(portsError) { Class = (AwAUI.UI.ClassValue)"detail-text" });
        else if (result.Connections.Length == 0)
            portsSection.Children.Add(new Text(Loc.T("未发现该进程占用的 TCP/UDP 端口")) { Class = (AwAUI.UI.ClassValue)"detail-text" });
        else
        {
            var portList = new Div { Class = (AwAUI.UI.ClassValue)"handle-list" };
            const int maxPorts = 80;
            int shownPorts = Math.Min(result.Connections.Length, maxPorts);
            for (int i = 0; i < shownPorts; i++)
            {
                var conn = result.Connections[i];
                string endpoint = string.IsNullOrEmpty(conn.RemoteAddress) || (conn.RemotePort == 0 && conn.IsUdp)
                    ? conn.LocalEndpoint
                    : conn.LocalEndpoint + " → " + conn.RemoteEndpoint;
                var portRow = new Div
                {
                    Class = (AwAUI.UI.ClassValue)"handle-row",
                    Children =
                    [
                        new Div
                        {
                            Class = (AwAUI.UI.ClassValue)"handle-top",
                            Children =
                            [
                                new Text(conn.IsUdp ? Loc.T("UDP · 监听") : $"TCP · {conn.State}") { Class = (AwAUI.UI.ClassValue)"handle-type" },
                                new Text($"{conn.FriendlyName} · PID {conn.Pid.ToString(CultureInfo.InvariantCulture)}") { Class = (AwAUI.UI.ClassValue)"handle-value" },
                            ],
                        },
                        new Text(endpoint) { Class = (AwAUI.UI.ClassValue)"handle-name mono" },
                    ],
                };
                portRow.Attributes["title"] = endpoint;
                portList.Children.Add(portRow);
            }
            portsSection.Children.Add(portList);
            if (result.Connections.Length > shownPorts)
                portsSection.Children.Add(new Text(Loc.F("仅显示前 {0} 个端口（共 {1} 个）", shownPorts, result.Connections.Length)) { Class = (AwAUI.UI.ClassValue)"detail-text" });
        }
        scroll.Children.Add(portsSection);

        var filesSection = new Div { Id = "detail-activity-files", Class = (AwAUI.UI.ClassValue)"side-section" };
        filesSection.Children.Add(new Text(Loc.F("打开 / 扫描的文件（{0}）", result.Files.Length)) { Class = (AwAUI.UI.ClassValue)"section-label" });
        if (result.FilesError is { Length: > 0 } filesError)
            filesSection.Children.Add(new Text(filesError) { Class = (AwAUI.UI.ClassValue)"detail-text" });
        else if (result.Files.Length == 0)
            filesSection.Children.Add(new Text(Loc.T("未发现文件句柄（目标进程可能以更高权限运行）")) { Class = (AwAUI.UI.ClassValue)"detail-text" });
        else
        {
            if (result.Truncated)
                filesSection.Children.Add(new Text(Loc.T("仅解析了前一部分句柄，文件列表可能不完整。")) { Class = (AwAUI.UI.ClassValue)"detail-text" });
            const int maxFiles = 120;
            int shownFiles = Math.Min(result.Files.Length, maxFiles);
            var fileList = new Div { Class = (AwAUI.UI.ClassValue)"handle-list" };
            for (int i = 0; i < shownFiles; i++)
            {
                var file = result.Files[i];
                string meta = Loc.F("{0} 个句柄 · {1} · PID {2}", file.HandleCount, file.ProcessName, file.Pid.ToString(CultureInfo.InvariantCulture));
                var fileRow = new Div
                {
                    Class = (AwAUI.UI.ClassValue)"handle-row",
                    Children =
                    [
                        new Text(file.Path) { Class = (AwAUI.UI.ClassValue)"handle-name mono" },
                        new Text(meta) { Class = (AwAUI.UI.ClassValue)"handle-value" },
                    ],
                };
                fileRow.Attributes["title"] = file.Path;
                fileList.Children.Add(fileRow);
            }
            filesSection.Children.Add(fileList);
            if (result.Files.Length > shownFiles)
                filesSection.Children.Add(new Text(Loc.F("仅显示前 {0} 个文件（共 {1} 个）", shownFiles, result.Files.Length)) { Class = (AwAUI.UI.ClassValue)"detail-text" });
        }
        scroll.Children.Add(filesSection);
        scroll.Children.Add(new Text(Loc.T("端口来自系统 TCP/UDP 端点表；文件来自进程打开的文件句柄（包含读取、扫描、映射与锁定）。部分系统进程可能需要管理员权限。")) { Class = (AwAUI.UI.ClassValue)"tip-line" });
    }

    static void AddHandlesTab(AwamStore store, Div scroll)
    {
        var state = store.DetailHandles.Value;
        if (state.Loading)
        {
            scroll.Children.Add(new Text(Loc.T("正在读取句柄…")) { Class = (AwAUI.UI.ClassValue)"detail-text" });
            return;
        }
        if (state.Error is { Length: > 0 } error)
        {
            AddRetryMessage(store, scroll, error, "detail-handles-retry");
            return;
        }
        if (state.Result is not { Success: true } result)
        {
            AddRetryMessage(store, scroll, Loc.T("读取句柄失败。"), "detail-handles-retry");
            return;
        }

        scroll.Children.Add(new Div
        {
            Class = (AwAUI.UI.ClassValue)"handle-toolbar",
            Children =
            [
                new Text(Loc.F("共 {0} 个句柄", result.TotalCount)) { Class = (AwAUI.UI.ClassValue)"section-label" },
                Ui.IconButton("detail-handles-refresh", UiIcons.Refresh, Loc.T("刷新"), _ => store.RefreshDetailInspection(), "btn sm ghost icon-btn", size: "12px"),
            ],
        });
        if (result.Truncated)
            scroll.Children.Add(new Text(Loc.F("仅解析前 {0} 个句柄。", result.Handles.Length)) { Class = (AwAUI.UI.ClassValue)"detail-text" });
        if (result.Handles.Length == 0)
        {
            scroll.Children.Add(new Text(Loc.T("未找到可解析的句柄。")) { Class = (AwAUI.UI.ClassValue)"detail-text" });
            return;
        }
        const int maxRendered = 160;
        int shown = Math.Min(result.Handles.Length, maxRendered);
        if (result.Handles.Length > shown)
            scroll.Children.Add(new Text(Loc.F("仅显示前 {0} 个（共 {1} 个）。", shown, result.TotalCount)) { Class = (AwAUI.UI.ClassValue)"detail-text" });

        var list = new Div { Id = "detail-handles-list", Class = (AwAUI.UI.ClassValue)"handle-list" };
        list.Attributes["data-handle-count"] = result.Handles.Length.ToString(CultureInfo.InvariantCulture);
        for (int i = 0; i < shown; i++)
        {
            var h = result.Handles[i];
            string name = string.IsNullOrEmpty(h.Name) ? "—" : h.Name;
            var row = new Div
            {
                Class = (AwAUI.UI.ClassValue)"handle-row",
                Children =
                [
                    new Div
                    {
                        Class = (AwAUI.UI.ClassValue)"handle-top",
                        Children =
                        [
                            new Text(h.TypeName) { Class = (AwAUI.UI.ClassValue)"handle-type" },
                            new Text("0x" + h.HandleValue.ToString("X", CultureInfo.InvariantCulture)) { Class = (AwAUI.UI.ClassValue)"handle-value mono" },
                        ],
                    },
                    new Text(name) { Class = (AwAUI.UI.ClassValue)"handle-name mono" },
                ],
            };
            row.Attributes["title"] = $"0x{h.HandleValue.ToString("X", CultureInfo.InvariantCulture)} · {h.TypeName}\n{name}\nAccess: 0x{h.GrantedAccess.ToString("X", CultureInfo.InvariantCulture)}";
            list.Children.Add(row);
        }
        scroll.Children.Add(list);
    }

    void AddFingerprintTab(AwamStore store, Div scroll)
    {
        var state = store.DetailFingerprint.Value;
        if (state.Loading)
        {
            scroll.Children.Add(new Text(Loc.T("正在计算文件指纹与数字签名…")) { Class = (AwAUI.UI.ClassValue)"detail-text" });
            return;
        }
        if (state.Error is { Length: > 0 } error)
        {
            AddRetryMessage(store, scroll, error, "detail-fingerprint-retry");
            return;
        }
        if (state.Result is not { } f)
        {
            AddRetryMessage(store, scroll, Loc.F("计算文件指纹失败：{0}", Loc.T("未知")), "detail-fingerprint-retry");
            return;
        }

        var fileSection = new Div { Class = (AwAUI.UI.ClassValue)"side-section" };
        fileSection.Children.Add(new Text(Loc.T("文件指纹")) { Class = (AwAUI.UI.ClassValue)"section-label" });
        var hash = new Text(f.Sha256) { Class = (AwAUI.UI.ClassValue)"fp-hash mono" };
        hash.Attributes["data-sha256"] = f.Sha256;
        fileSection.Children.Add(hash);
        fileSection.Children.Add(Ui.KV(Loc.T("文件大小"), Formatting.Bytes(f.SizeBytes)));
        fileSection.Children.Add(Ui.KV(Loc.T("修改时间"), f.LastWriteTimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));
        scroll.Children.Add(fileSection);

        var sigSection = new Div { Class = (AwAUI.UI.ClassValue)"side-section" };
        sigSection.Children.Add(new Text(Loc.T("数字签名")) { Class = (AwAUI.UI.ClassValue)"section-label" });
        sigSection.Children.Add(Ui.KV(Loc.T("签名状态"), SignatureStatusLabel(f.SignatureStatus), strong: true));
        if (!string.IsNullOrWhiteSpace(f.Signer)) sigSection.Children.Add(Ui.KV(Loc.T("签名者"), f.Signer));
        if (!string.IsNullOrWhiteSpace(f.Issuer)) sigSection.Children.Add(Ui.KV(Loc.T("颁发者"), f.Issuer));
        if (!string.IsNullOrWhiteSpace(f.CertificateSha256)) sigSection.Children.Add(Ui.KV(Loc.T("证书 SHA-256 指纹"), f.CertificateSha256));
        if (f.NotBefore is { } notBefore && f.NotAfter is { } notAfter)
            sigSection.Children.Add(Ui.KV(Loc.T("有效期"), $"{notBefore.ToLocalTime():yyyy-MM-dd} – {notAfter.ToLocalTime():yyyy-MM-dd}"));
        if (f.SignatureStatus != SignatureStatus.Verified && f.VerifyError is { } verifyError)
            sigSection.Children.Add(Ui.KV(Loc.T("校验代码"), "0x" + verifyError.ToString("X8", CultureInfo.InvariantCulture)));
        scroll.Children.Add(sigSection);

        scroll.Children.Add(new Div
        {
            Class = (AwAUI.UI.ClassValue)"handle-toolbar",
            Children =
            [
                Ui.IconTextButton("detail-copy-fingerprint", UiIcons.Copy, Loc.T("复制 SHA-256"), _ => CopyFingerprint(store, f.Sha256, "SHA-256"), "btn sm"),
                Ui.IconButton("detail-fingerprint-refresh", UiIcons.Refresh, Loc.T("刷新"), _ => store.RefreshDetailInspection(), "btn sm ghost icon-btn", size: "12px"),
            ],
        });
    }

    void CopyFingerprint(AwamStore store, string text, string label)
    {
        var clipboard = Root?.Input.Clipboard;
        _ = CopyFingerprintAsync(store, clipboard, text, label);
    }

    static async Task CopyFingerprintAsync(AwamStore store, Clipboard? clipboard, string text, string label)
    {
        bool ok = false;
        try
        {
            if (clipboard is not null) ok = await clipboard.SetTextAsync(text).ConfigureAwait(true);
        }
        catch
        {
            ok = false;
        }
        store.Notify(ok ? Loc.F("已复制{0}。", label) : Loc.T("复制失败：当前平台不支持剪贴板。"), ok ? NoticeKind.Success : NoticeKind.Error);
    }

    static string SignatureStatusLabel(SignatureStatus status) => status switch
    {
        SignatureStatus.Verified => Loc.T("有效（受信任）"),
        SignatureStatus.NotSigned => Loc.T("未嵌入签名"),
        SignatureStatus.Untrusted => Loc.T("签名有效但证书不受信任"),
        SignatureStatus.Invalid => Loc.T("签名无效或文件已被修改"),
        _ => Loc.T("当前平台不可用"),
    };

    static Div Tile(string kind, string label, string value) => new()
    {
        Class = (AwAUI.UI.ClassValue)"side-tile",
        Children =
        [
            new Div
            {
                Class = (AwAUI.UI.ClassValue)"side-tile-head",
                Children = [new Div { Class = (AwAUI.UI.ClassValue)("dot " + kind) }, new Text(label)],
            },
            new Text(value) { Class = (AwAUI.UI.ClassValue)"side-tile-value" },
        ],
    };

    static Div Section(string title, NodeList children)
    {
        var div = new Div { Class = (AwAUI.UI.ClassValue)"side-section" };
        div.Children.Add(new Text(title) { Class = (AwAUI.UI.ClassValue)"section-label" });
        foreach (var child in children)
            if (child is not null) div.Children.Add(child);
        return div;
    }
}
