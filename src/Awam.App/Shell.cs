using System;
using System.Collections.Generic;
using Awam.Core;
using AwAUI.UI;
using AwAUI.Platform;
using ButtonNode = AwAUI.UI.Button;

namespace Awam.App;

/// <summary>Root component. Reads only structural state (page, theme, overlays) so 1 Hz monitoring never rebuilds the whole shell.</summary>
public sealed partial class AwamApp : Component
{
    readonly AwamStore _store;
    readonly bool _autoStart;
    readonly Ref<Element> _rootRef = new();

    public AwamApp() : this(AwamStore.CreateDefault(false), autoStart: true)
    {
    }

    public AwamApp(AwamStore store, bool autoStart = true)
    {
        _store = store;
        _autoStart = autoStart;
    }

    public AwamStore Store => _store;

    protected override string? GlobalStyleSheet => AppStyles.Css;

    protected override void OnMount()
    {
        if (_autoStart) _store.Start();
        // Focus the root container once so keyboard shortcuts work immediately (events still bubble from child controls).
        _rootRef.Current?.Focus();
    }

    protected override void OnUnmount()
    {
        _store.Dispose();
    }

    void OnRootKeyDown(KeyEvent e)
    {
        if (_store.HandleShortcut(e)) e.PreventDefault();
    }

    protected override Node Build()
    {
        var page = _store.Page.Value;
        // Instant page swaps: a full-window opacity animation on every tab switch reads as a flash on
        // high-DPI/software renderers and re-rasterizes the whole page while charts tick.
        string themeClass = ThemeRuntime.ThemeClass(_store);
        bool animate = !_store.ReduceMotion.Value && AwA.Arc.ArcThemeManager.MotionLevel == AwA.Arc.ArcMotionLevel.Full;
        bool hasModal = _store.Pending.Value is not null;
        bool hasNotice = _store.NoticeText.Value is not null;
        bool hasContextMenu = _store.ContextMenu.Value is not null;
        bool hasUpdateDialog = _store.UpdateDialogOpen.Value;
        bool hasHeaderMenu = _store.OpenMenu.Value is not null;

        Node body = page switch
        {
            AwamPage.Processes => new Div
            {
                Class = (AwAUI.UI.ClassValue)"content-page",
                Children = [new OverviewStrip(), new ProcessPage()],
            },
            AwamPage.Performance => new PerformancePage(),
            AwamPage.Services => new ServicesPage(),
            AwamPage.Startup => new StartupPage(),
            AwamPage.Connections => new ConnectionsPage(),
            AwamPage.History => new HistoryPage(),
            AwamPage.Files => new FilesPage(),
            AwamPage.Favorites => new Div
            {
                Class = (AwAUI.UI.ClassValue)"content-page",
                Children = [new ProcessPage()],
            },
            AwamPage.Settings => new SettingsPage(),
            _ => new AboutPage(),
        };

        var rootChildren = new NodeList
        {
            new AppBackgroundView(),
            new Div
            {
                Class = (ClassValue)"app-content",
                Children =
                [
                    new TitleBarView(),
                    new NavView(),
                    new Div { Key = page.ToString(), Class = (ClassValue)"main", Children = [body] },
                    new FooterView(),
                    ResizeEdge(_store, "re-n", WindowResizeEdge.North),
                    ResizeEdge(_store, "re-s", WindowResizeEdge.South),
                    ResizeEdge(_store, "re-w", WindowResizeEdge.West),
                    ResizeEdge(_store, "re-e", WindowResizeEdge.East),
                    ResizeEdge(_store, "re-nw", WindowResizeEdge.NorthWest),
                    ResizeEdge(_store, "re-ne", WindowResizeEdge.NorthEast),
                    ResizeEdge(_store, "re-sw", WindowResizeEdge.SouthWest),
                    ResizeEdge(_store, "re-se", WindowResizeEdge.SouthEast),
                ],
            },
        };
        if (hasContextMenu)
            rootChildren.Add(new Portal { Children = [new ContextMenuOverlay()] });
        if (hasHeaderMenu)
            rootChildren.Add(new Portal { Children = [new HeaderMenuOverlay()] });
        if (hasUpdateDialog)
            rootChildren.Add(new Portal { Children = [new UpdateDialogView()] });
        if (hasModal)
            rootChildren.Add(new Portal { Children = [new ModalView()] });
        if (hasNotice)
            rootChildren.Add(new Portal { Children = [new ToastView()] });

        string appClass = "app" + (string.IsNullOrEmpty(themeClass) ? "" : " " + themeClass) + (animate ? " motion" : "");
        return Provide(_store, new Div
        {
            Id = "app-root",
            Ref = _rootRef,
            TabIndex = 0,
            OnKeyDown = OnRootKeyDown,
            OnPointerMove = e =>
            {
                _store.UpdateHeaderDrag(e.Position.X);
                _store.UpdateColumnResize(e.Position.X);
                _store.UpdateDataTableDrag(e.Position.X);
            },
            OnPointerUp = _ =>
            {
                _store.EndHeaderDrag();
                _store.EndColumnResize();
                _store.EndDataTableInteractions();
            },
            Class = (ClassValue)appClass,
            Style = ThemeRuntime.RootStyle(_store),
            Children = rootChildren,
        });
    }

    static Div ResizeEdge(AwamStore store, string cls, WindowResizeEdge edge) => new()
    {
        Class = (AwAUI.UI.ClassValue)("resize-edge " + cls),
        OnPointerDown = e =>
        {
            if (e.Button == PointerButtons.Left) store.HostWindow?.BeginDragResize(edge);
        },
    };
}

/// <summary>Frameless title bar: brand, global search centred between two drag regions, and caption buttons.</summary>
public sealed partial class TitleBarView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var window = store.HostWindow;
        bool maximized = store.IsMaximized.Value;
        bool topmost = store.IsTopmost.Value;
        string query = store.Query.Value;

        void Drag(PointerEvent e)
        {
            if (e.Button == PointerButtons.Left) window?.BeginDragMove();
        }

        var brand = new Div
        {
            Id = "title-drag",
            Class = (AwAUI.UI.ClassValue)"title-drag",
            OnPointerDown = Drag,
            Children =
            [
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"title-logo",
                    Children = [new Image { Source = AppIcon.Source, Width = 24, Height = 24, Alt = "Awam" }],
                },
                new Text("Awam") { Class = (AwAUI.UI.ClassValue)"title-name" },
            ],
        };

        var search = new Div
        {
            Class = (AwAUI.UI.ClassValue)"search-wrap",
            Children =
            [
                new Icon(UiIcons.Search) { Size = "15px", Class = (AwAUI.UI.ClassValue)"search-icon" },
                new Input
                {
                    Id = "global-search",
                    Ref = store.SearchInputRef,
                    Class = (AwAUI.UI.ClassValue)"search-input",
                    Value = query,
                    Placeholder = Loc.T("搜索名称、PID 或路径…"),
                    OnInput = e =>
                    {
                        store.SetQuery(e.Value);
                        if (store.Page.Peek() != AwamPage.Processes) store.Navigate(AwamPage.Processes);
                    },
                },
                string.IsNullOrEmpty(query)
                    ? new Div { Class = (AwAUI.UI.ClassValue)"search-kbd", Children = [new Text(OperatingSystem.IsMacOS() ? "⌘ F" : "Ctrl F")] }
                    : Ui.IconButton("clear-search", UiIcons.Close, Loc.T("清除搜索"), _ => store.SetQuery(string.Empty), "btn sm ghost icon-btn", size: "12px"),
            ],
        };

        var controls = new Div
        {
            Class = (AwAUI.UI.ClassValue)"title-controls",
            Children =
            [
                Ui.IconButton("title-pin", UiIcons.Pin, topmost ? Loc.T("取消窗口置顶") : Loc.T("窗口置顶"), _ => store.ToggleTopmost(),
                    topmost ? "title-btn active" : "title-btn", size: "13px"),
                Ui.IconButton("title-minimize", UiIcons.Minus, Loc.T("最小化"), _ => window?.Minimize(), "title-btn", size: "14px"),
                Ui.IconButton("title-maximize", maximized ? UiIcons.Restore : UiIcons.Maximize, maximized ? Loc.T("还原") : Loc.T("最大化"),
                    _ => window?.ToggleMaximize(), "title-btn", size: "13px"),
                Ui.IconButton("title-close", UiIcons.Close, Loc.T("关闭"), _ => { if (!store.TryBackgroundOnClose()) window?.Close(); }, "title-btn close", size: "15px"),
            ],
        };
        var rightDrag = new Div { Class = (AwAUI.UI.ClassValue)"title-drag title-drag-right", OnPointerDown = Drag };
        return new Div { Id = "titlebar", Class = (AwAUI.UI.ClassValue)"titlebar", Children = [brand, search, rightDrag, controls] };
    }
}

/// <summary>Text-only page tabs. Page-specific view tools and the overflow (⋯) menu sit on the right.</summary>
public sealed partial class NavView : Component
{
    static readonly (AwamPage Page, string Label)[] s_tabs =
    [
        (AwamPage.Processes, "进程"),
        (AwamPage.Performance, "性能"),
        (AwamPage.Services, "服务"),
        (AwamPage.Startup, "启动"),
        (AwamPage.Connections, "连接"),
        (AwamPage.History, "历史"),
        (AwamPage.Files, "文件"),
    ];

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _ = store.FavoritesVersion.Value;
        var current = store.Page.Value;
        var openMenu = store.OpenMenu.Value;
        bool hasUpdate = store.AvailableUpdate.Value is not null;
        int favoriteCount = store.Favorites.Count;
        bool onFavorites = current == AwamPage.Favorites;

        var tabs = new NodeList(s_tabs.Length + 1);
        foreach (var tab in s_tabs)
        {
            var page = tab.Page;
            tabs.Add(Ui.Button(TabId(page), Loc.T(tab.Label), _ => store.Navigate(page),
                current == page ? "nav-item is-active" : "nav-item"));
        }
        // One shared underline that slides between tabs (instead of a per-tab border that jumps).
        tabs.Add(new Div { Key = "nav-indicator", Id = "nav-indicator", Class = (AwAUI.UI.ClassValue)"nav-indicator", Ref = _indicatorRef });
        _activeTabId = TabId(current);
        _store = store;
        Root?.RequestAfterLayout(_placeIndicator ??= PlaceIndicator);

        var children = new NodeList();
        children.Add(new Div { Class = (AwAUI.UI.ClassValue)"nav-tabs", Ref = _tabsRef, Children = tabs });
        children.Add(new Div { Class = (AwAUI.UI.ClassValue)"nav-spacer" });

        if (current == AwamPage.Processes)
        {
            var mode = store.ViewMode.Value;
            children.Add(new Div
            {
                Class = (AwAUI.UI.ClassValue)"seg nav-seg",
                Children =
                [
                    ViewModeButton(store, ProcessViewMode.Applications, Loc.T("按应用分组"), UiIcons.Layout, mode),
                    ViewModeButton(store, ProcessViewMode.Tree, Loc.T("进程树"), UiIcons.Tree, mode),
                    ViewModeButton(store, ProcessViewMode.List, Loc.T("平铺列表"), UiIcons.List, mode),
                ],
            });
            children.Add(Ui.IconButton("open-columns", UiIcons.Window, Loc.T("选择显示的列"), _ => store.ToggleMenu(AwamStore.ColumnsMenuId),
                openMenu == AwamStore.ColumnsMenuId ? "nav-icon is-active" : "nav-icon", size: "15px"));
            children.Add(Ui.IconButton("nav-hardware", UiIcons.Monitor, Loc.T("本机硬件信息"), _ => store.ToggleHardwarePanel(),
                store.ShowHardwarePanel.Value ? "nav-icon is-active" : "nav-icon", size: "15px"));
        }
        string favLabel = favoriteCount > 0 ? Loc.F("我的关注（{0}）", favoriteCount) : Loc.T("我的关注");
        var favChildren = new NodeList { new Icon(favoriteCount > 0 ? UiIcons.StarFilled : UiIcons.Star) { Size = "15px" } };
        if (favoriteCount > 0)
        {
            favChildren.Add(new Div
            {
                Class = (AwAUI.UI.ClassValue)"nav-count",
                Children = [new Text(favoriteCount > 99 ? "99+" : favoriteCount.ToString(System.Globalization.CultureInfo.InvariantCulture))],
            });
        }
        var favButton = new AwAUI.UI.Button
        {
            Id = "nav-favorites",
            Class = (AwAUI.UI.ClassValue)("nav-icon nav-favorites" + (onFavorites ? " is-active" : "") + (favoriteCount > 0 ? " has-favs" : "")),
            OnClick = _ => store.Navigate(AwamPage.Favorites),
            Children = favChildren,
        };
        favButton.Attributes["aria-label"] = favLabel;
        favButton.Attributes["title"] = favLabel;
        favButton.Attributes["data-favorite-count"] = favoriteCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (onFavorites) favButton.Attributes["aria-current"] = "page";
        children.Add(favButton);
        children.Add(Ui.IconButton("more-menu", UiIcons.Ellipsis, hasUpdate ? Loc.T("更多 · 有可用更新") : Loc.T("更多"), _ => store.ToggleMenu(AwamStore.MoreMenuId),
            (openMenu == AwamStore.MoreMenuId ? "nav-icon is-active" : "nav-icon") + (hasUpdate ? " has-badge" : ""), size: "16px"));

        return new Div { Class = (AwAUI.UI.ClassValue)"nav", Children = children };
    }

    // ---- Sliding tab indicator -----------------------------------------------------------------------------------
    // AwAUI perf guide §1/§4: the 60 Hz motion never writes State<T> (zero NavView rebuilds while it moves). A
    // critically damped spring drives translate/width through SetStyleOverrides with a preallocated buffer and a
    // cached tick delegate; the timer stops once settled and on unmount. Reduced motion jumps straight to the target.

    static readonly TimeSpan s_frame = TimeSpan.FromMilliseconds(16);
    const double Omega = 24.0; // ~0.25 s settle

    readonly Ref<Element> _tabsRef = new();
    readonly Ref<Element> _indicatorRef = new();
    readonly KeyValuePair<string, string>[] _indicatorStyle = new KeyValuePair<string, string>[2];
    string _activeTabId = "";
    AwamStore? _store;
    Action? _placeIndicator;
    Action? _tick;
    IDisposable? _timer;
    TimeSpan _lastTick;
    bool _placed;
    double _x, _w, _vx, _vw, _targetX, _targetW;

    /// <summary>True while the indicator spring is running (headless tests assert it settles and stops).</summary>
    public bool IsAnimating => _timer is not null;

    static string TabId(AwamPage page) => page switch
    {
        AwamPage.Processes => "nav-processes",
        AwamPage.Performance => "nav-performance",
        AwamPage.Services => "nav-services",
        AwamPage.Startup => "nav-startup",
        AwamPage.Connections => "nav-connections",
        AwamPage.History => "nav-history",
        AwamPage.Files => "nav-files",
        _ => "nav-" + page.ToString().ToLowerInvariant(),
    };

    void PlaceIndicator()
    {
        if (_tabsRef.Current is not { } tabs || _indicatorRef.Current is not { IsAttached: true }) return;
        Element? active = null;
        for (int i = 0; i < tabs.Children.Count; i++)
        {
            if (tabs.Children[i].Id == _activeTabId) { active = tabs.Children[i]; break; }
        }
        if (active is null)
        {
            // Settings/About are not tabs: hide the underline.
            _placed = false;
            StopSpring();
            ApplyIndicator(0, 0);
            return;
        }
        _targetX = active.BoundingRect.Left - tabs.BoundingRect.Left;
        _targetW = active.BoundingRect.Width;
        bool reduce = _store?.ReduceMotion.Peek() == true || AwA.Arc.ArcThemeManager.MotionLevel != AwA.Arc.ArcMotionLevel.Full;
        if (!_placed || reduce || Root?.Clock is null)
        {
            _placed = true;
            StopSpring();
            _x = _targetX;
            _w = _targetW;
            _vx = _vw = 0;
            ApplyIndicator(_x, _w);
            return;
        }
        if (_timer is null && Math.Abs(_targetX - _x) < 0.5 && Math.Abs(_targetW - _w) < 0.5)
        {
            ApplyIndicator(_x, _w); // resting: re-assert after a rebuild
            return;
        }
        if (_timer is null)
        {
            _lastTick = Root!.Clock.Now;
            _timer = Root.Clock.Schedule(s_frame, _tick ??= OnTick);
        }
    }

    void OnTick()
    {
        _timer = null;
        if (!IsMounted || Root?.Clock is not { } clock || _indicatorRef.Current is not { IsAttached: true }) return;
        var now = clock.Now;
        double dt = Math.Clamp((now - _lastTick).TotalSeconds, 0.001, 0.05);
        _lastTick = now;
        Step(ref _x, ref _vx, _targetX, dt);
        Step(ref _w, ref _vw, _targetW, dt);
        // Adaptive stop thresholds scale with the travel distance (guide §4), so long hops do not idle on sub-pixels.
        double span = Math.Max(Math.Abs(_targetX - _x), 1);
        double posEps = Math.Max(0.05, span * 0.0005);
        if (Math.Abs(_targetX - _x) < posEps && Math.Abs(_vx) < 1.0 && Math.Abs(_targetW - _w) < 0.25 && Math.Abs(_vw) < 1.0)
        {
            _x = _targetX;
            _w = _targetW;
            _vx = _vw = 0;
            ApplyIndicator(_x, _w);
            return; // settled: no timer left running
        }
        ApplyIndicator(_x, _w);
        _timer = clock.Schedule(s_frame, _tick!);
    }

    static void Step(ref double value, ref double velocity, double target, double dt)
    {
        // Critically damped spring: a = ω²(target - x) - 2ω·v
        double accel = Omega * Omega * (target - value) - 2 * Omega * velocity;
        velocity += accel * dt;
        value += velocity * dt;
    }

    void ApplyIndicator(double x, double w)
    {
        if (_indicatorRef.Current is not { } el) return;
        _indicatorStyle[0] = new("transform", FormattableString.Invariant($"translate3d({x:0.##}px, 0, 0)"));
        _indicatorStyle[1] = new("width", FormattableString.Invariant($"{Math.Max(0, w):0.##}px"));
        el.SetStyleOverrides(_indicatorStyle);
    }

    void StopSpring()
    {
        _timer?.Dispose();
        _timer = null;
    }

    protected override void OnUnmount()
    {
        StopSpring();
        _tick = null;
        base.OnUnmount();
    }

    static Node ViewModeButton(AwamStore store, ProcessViewMode value, string label, AwAUI.Svg.SvgDocument icon, ProcessViewMode current) =>
        Ui.IconButton("view-" + value.ToString().ToLowerInvariant(), icon, label, _ => store.SetViewMode(value),
            current == value ? "seg-btn is-active" : "seg-btn", size: "14px");
}

/// <summary>Dropdowns anchored under the tab row: the overflow menu (settings, language, theme, updates…) and the column picker.</summary>
public sealed partial class HeaderMenuOverlay : Component
{
    static readonly (ProcessSortColumn Column, string Id, string Label)[] s_columns =
    [
        (ProcessSortColumn.Pid, "pid", "PID"),
        (ProcessSortColumn.Cpu, "cpu", "CPU"),
        (ProcessSortColumn.Memory, "memory", "内存"),
        (ProcessSortColumn.Commit, "commit", "提交内存"),
        (ProcessSortColumn.DiskRead, "read", "磁盘读取"),
        (ProcessSortColumn.DiskWrite, "write", "磁盘写入"),
        (ProcessSortColumn.Io, "io", "I/O"),
        (ProcessSortColumn.Net, "net", "网络"),
        (ProcessSortColumn.Gpu, "gpu", "GPU"),
        (ProcessSortColumn.Threads, "threads", "线程"),
        (ProcessSortColumn.Handles, "handles", "句柄"),
        (ProcessSortColumn.Priority, "priority", "优先级"),
    ];

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        string? menu = store.OpenMenu.Value;
        if (menu is null) return new Div();
        var items = new NodeList();
        string style;

        if (menu == AwamStore.ColumnsMenuId)
        {
            var layout = store.TableLayout.Value;
            items.Add(new Text(Loc.T("显示的列")) { Class = (ClassValue)"ctx-section" });
            foreach (var col in s_columns)
            {
                var column = col.Column;
                bool visible = layout.IsVisible(column);
                items.Add(Item("col-toggle-" + col.Id, Loc.T(col.Label), visible ? UiIcons.Check : null,
                    () => store.SetColumnVisible(column, !store.TableLayout.Peek().IsVisible(column))));
            }
            items.Add(new Div { Class = (ClassValue)"ctx-sep" });
            items.Add(Item("col-reset", Loc.T("恢复默认列"), UiIcons.Refresh, () => { store.ResetTableLayout(); store.CloseMenu(); }));
            style = "right:52px;top:94px;width:200px;";
        }
        else
        {
            var update = store.AvailableUpdate.Value;
            string language = Loc.Current switch
            {
                AppLanguage.English => "English",
                AppLanguage.Korean => "한국어",
                _ => "简体中文",
            };
            items.Add(Item("open-settings", Loc.T("设置"), UiIcons.Settings, () => store.Navigate(AwamPage.Settings)));
            items.Add(Item("lang-switch", Loc.T("语言"), UiIcons.Globe, () => store.CycleLanguage(), hint: language));
            items.Add(Item("toggle-theme", Loc.T("外观"), store.IsLight.Value ? UiIcons.Sun : UiIcons.Moon, () => store.ToggleTheme(),
                hint: store.IsLight.Value ? Loc.T("浅色") : Loc.T("深色")));
            items.Add(Item("refresh-now", Loc.T("立即刷新"), UiIcons.Refresh, () => { store.RefreshNow(); store.CloseMenu(); }, hint: "F5"));
            items.Add(new Div { Class = (ClassValue)"ctx-sep" });
            items.Add(Item("open-updates", Loc.T("检查更新"), UiIcons.Download, () => { store.CloseMenu(); store.OpenUpdateDialog(); },
                hint: update is null ? "v" + AwamStore.AppVersion : Loc.F("{0} 可用", update.Tag), hintClass: update is null ? null : "ctx-hint new"));
            items.Add(Item("open-repo", Loc.T("GitHub 仓库"), UiIcons.Github, () => { _ = OpenRepositoryAsync(); store.CloseMenu(); }));
            items.Add(Item("nav-about", Loc.T("关于 Awam"), UiIcons.Info, () => store.Navigate(AwamPage.About)));
            items.Add(new Div { Class = (ClassValue)"ctx-sep" });
            items.Add(Item("exit-awam", Loc.T("退出 Awam"), UiIcons.Close, () => { store.CloseMenu(); store.ExitFromTray(); }));
            style = "right:12px;top:94px;width:232px;";
        }

        return new Div
        {
            Id = "header-menu-backdrop",
            Class = (ClassValue)ThemeRuntime.ScopeClass(store, "ctx-backdrop app-scope"),
            Style = ThemeRuntime.RootStyle(store),
            OnPointerDown = e =>
            {
                if (e.Button == PointerButtons.Left)
                {
                    e.PreventDefault();
                    store.CloseMenu();
                }
            },
            Children =
            [
                new Div
                {
                    Id = "header-menu",
                    Class = (ClassValue)ArcDesign.Enter("ctx-menu header-menu"),
                    Style = style,
                    OnPointerDown = e => e.StopPropagation(),
                    OnClick = e => e.StopPropagation(),
                    Children = items,
                },
            ],
        };
    }

    async System.Threading.Tasks.Task OpenRepositoryAsync()
    {
        try
        {
            var launcher = Root?.Launcher;
            if (launcher is not null) await launcher.LaunchUriAsync(new Uri(UpdateService.RepoUrl)).ConfigureAwait(true);
        }
        catch
        {
            // Optional external link.
        }
    }

    static Node Item(string id, string label, AwAUI.Svg.SvgDocument? icon, Action onClick, string? hint = null, string? hintClass = null)
    {
        var children = new NodeList
        {
            icon is null ? new Div { Class = (ClassValue)"ctx-icon" } : new Icon(icon) { Size = "14px", Class = (ClassValue)"ctx-icon" },
            new Text(label) { Class = (ClassValue)"ctx-label" },
        };
        if (hint is not null) children.Add(new Text(hint) { Class = (ClassValue)(hintClass ?? "ctx-hint") });
        var item = new Div { Id = id, Class = (ClassValue)"ctx-item", OnClick = _ => onClick(), Children = children };
        item.Attributes["role"] = "menuitem";
        return item;
    }
}

/// <summary>Five overview cards with hand-drawn sparklines. Rebuilds at the sampling cadence (1 Hz by default), never per frame.</summary>
public sealed partial class OverviewStrip : Component
{
    readonly ChartPreviewCache _previews = new();
    ChartMotionTicker? _ticker;

    protected override void OnUnmount()
    {
        _previews.Dispose();
        _ticker?.Dispose();
        _ticker = null;
        base.OnUnmount();
    }

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var snap = store.Snapshot.Value;
        bool light = store.IsLight.Value;
        var palette = light ? ChartPalette.Light : ChartPalette.Dark;
        var frame = store.History.LiveMinute();
        var hardware = store.Hardware;
        bool empty = snap.IsEmpty;
        var ticker = _ticker ??= new ChartMotionTicker(() => store.IsWindowVisibleForAnimation);
        ticker.Active = !empty && !store.Paused.Value && !store.ReduceMotion.Value;
        var scroll = new ChartScroll(frame.EndMs, 60_000, store.IntervalMs.Value, ticker.Active) { SampleTimes = frame.SampleTimes };
        ticker.Begin(Root, scroll);

        Node cpu = Card("cpu", "CPU", 1, store,
            empty ? "—" : Formatting.StatPercent(snap.CpuPercent), empty ? "" : "%",
            empty ? Loc.T("等待第一个采样…") : snap.CpuFrequencyMHz <= 0 ? hardware.CpuName : Loc.F("{0} 线程 · {1:0.00} GHz 基准", snap.CpuPerCore.Length, snap.CpuFrequencyMHz / 1000.0),
            frame.Cpu, 100f, "100%", palette.Cpu, palette, empty, ticker, scroll);

        Node memory = Card("memory", Loc.T("内存"), 2, store,
            empty ? "—" : Formatting.StatBytes(snap.MemoryUsedBytes).Value, empty ? "" : Formatting.StatBytes(snap.MemoryUsedBytes).Unit,
            empty ? "—" : Loc.F("共 {0} · 已用 {1:0.0}%", Formatting.Bytes(snap.MemoryTotalBytes), snap.MemoryPercent),
            frame.Memory, 100f, "100%", palette.Memory, palette, empty, ticker, scroll);

        Node disk = Card("disk", Loc.T("磁盘"), 3, store,
            empty ? "—" : Formatting.StatRate(snap.DiskTotalBytesPerSec).Value, empty ? "" : Formatting.StatRate(snap.DiskTotalBytesPerSec).Unit,
            empty ? "—" : Formatting.RatePair(Loc.T("读"), snap.DiskReadBytesPerSec, Loc.T("写"), snap.DiskWriteBytesPerSec),
            frame.Disk, ChartRenderer.NiceMax(frame.Max(HistoryMetric.Disk), 1f), $"{ChartRenderer.NiceMax(frame.Max(HistoryMetric.Disk), 1f):0.#} MB/s", palette.Disk, palette, empty, ticker, scroll);

        Node network = Card("net", Loc.T("网络"), 4, store,
            empty ? "—" : Formatting.StatRate(snap.NetTotalBytesPerSec).Value, empty ? "" : Formatting.StatRate(snap.NetTotalBytesPerSec).Unit,
            empty ? "—" : Formatting.RatePair(Loc.T("收"), snap.NetRecvBytesPerSec, Loc.T("发"), snap.NetSendBytesPerSec),
            frame.Net, ChartRenderer.NiceMax(frame.Max(HistoryMetric.Net), 1f), $"{ChartRenderer.NiceMax(frame.Max(HistoryMetric.Net), 1f):0.#} MB/s", palette.Net, palette, empty, ticker, scroll);

        Node gpu = Card("gpu", "GPU", 5, store,
            empty || !snap.GpuAvailable ? "—" : Formatting.StatPercent(snap.GpuPercent), empty || !snap.GpuAvailable ? "" : "%",
            empty ? "—" : !snap.GpuAvailable ? Loc.T("未检测到 GPU 性能计数器") : Loc.F("专用显存 {0}", Formatting.Bytes(snap.GpuDedicatedBytes)),
            snap.GpuAvailable ? frame.Gpu : [], 100f, "100%", palette.Gpu, palette, empty || !snap.GpuAvailable, ticker, scroll);

        _ = hardware;
        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"overview",
            Children = [cpu, memory, disk, network, gpu],
        };
    }

    Node Card(string kind, string label, int device, AwamStore store, string value, string unit, string sub, float[] series, float yMax, string scale, AwAUI.Color color, ChartPalette palette, bool empty, ChartMotionTicker ticker, ChartScroll scroll)
    {
        var cache = _previews.ForDevice(device, !empty && ticker.Active && series.Length > 1);
        var chart = new DrawingSurface
        {
            Class = (AwAUI.UI.ClassValue)"sparkline",
            Ref = empty ? null : ticker.TrackSparkline(series, yMax),
            Draw = ctx => ChartRenderer.DrawSparkline(
                ctx.DrawingContext,
                ctx.ContentBox,
                empty ? [] : series,
                color,
                yMax,
                palette.Grid,
                palette.GridStrong,
                scroll.Fraction(), cache, scroll, ctx.Scale),
        };

        var card = new Div
        {
            Class = (AwAUI.UI.ClassValue)"stat-card clickable",
            OnClick = _ =>
            {
                store.PerformanceDevice.Value = device;
                store.Navigate(AwamPage.Performance);
            },
            Children =
            [
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"stat-left",
                    Children =
                    [
                        new Div
                        {
                            Class = (AwAUI.UI.ClassValue)"stat-head",
                            Children =
                            [
                                new Div { Class = (AwAUI.UI.ClassValue)("dot " + kind) },
                                new Text(label),
                            ],
                        },
                        new Div
                        {
                            Class = (AwAUI.UI.ClassValue)"stat-value-row",
                            Children =
                            [
                                new Text(value) { Class = (AwAUI.UI.ClassValue)"stat-value" },
                                string.IsNullOrEmpty(unit) ? null : new Text(unit) { Class = (AwAUI.UI.ClassValue)"stat-unit" },
                            ],
                        },
                        new Text(sub) { Class = (AwAUI.UI.ClassValue)"stat-sub" },
                    ],
                },
                new Div { Class = (AwAUI.UI.ClassValue)"stat-chart", Children = [chart] },
                new Text(scale) { Class = (AwAUI.UI.ClassValue)"stat-scale" },
            ],
        };
        card.Attributes["data-stat"] = kind;
        return card;
    }
}

public sealed partial class FooterView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var snap = store.Snapshot.Value;
        bool paused = store.Paused.Value;
        bool demo = store.IsDemo.Value;
        string interval = AwamStore.FormatInterval(store.IntervalMs.Value);

        static Node Stat(string label, string value) => new Div
        {
            Class = (AwAUI.UI.ClassValue)"footer-stat",
            Children = [new Text(label), new Text(value) { Class = (AwAUI.UI.ClassValue)"footer-strong" }],
        };

        var children = new NodeList
        {
            new Div { Class = (AwAUI.UI.ClassValue)"pill footer-ver", Children = [new Text("v" + AwamStore.AppVersion)] },
            Stat(Loc.T("进程"), snap.IsEmpty ? "—" : Formatting.Count(snap.TotalProcesses)),
            Stat(Loc.T("线程"), snap.IsEmpty ? "—" : Formatting.Count(snap.TotalThreads)),
            Stat(Loc.T("已运行"), Formatting.Uptime(TimeSpan.FromMilliseconds(Environment.TickCount64))),
        };
        if (demo) children.Add(new Div { Class = (AwAUI.UI.ClassValue)"pill warn", Children = [new Text(Loc.T("演示数据"))] });
        children.Add(new Div { Class = (AwAUI.UI.ClassValue)"spacer" });
        var live = new ButtonNode
        {
            Id = "toggle-pause",
            Class = (AwAUI.UI.ClassValue)(paused ? "pill live paused" : "pill live"),
            OnClick = _ => store.SetPaused(!store.Paused.Peek()),
            Children =
            [
                new Div { Class = (AwAUI.UI.ClassValue)(paused ? "footer-dot paused" : "footer-dot") },
                new Text(paused ? Loc.T("已暂停刷新") : Loc.F("每 {0} 刷新", interval)),
                new Icon(paused ? UiIcons.Play : UiIcons.Pause) { Size = "11px" },
            ],
        };
        live.Attributes["title"] = paused ? Loc.T("继续采样 (Ctrl+P)") : Loc.T("暂停采样 (Ctrl+P)");
        children.Add(live);
        if (store.Hardware.IsAdministrator)
            children.Add(new Div { Class = (AwAUI.UI.ClassValue)"pill", Children = [new Text(Loc.T("管理员"))] });
        return new Div { Class = (AwAUI.UI.ClassValue)"footer", Children = children };
    }
}

public sealed partial class ModalView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var pending = store.Pending.Value;
        if (pending is null) return new Div();

        return new Div
        {
            Class = (AwAUI.UI.ClassValue)ThemeRuntime.ScopeClass(store, "overlay-backdrop app-scope"),
            Style = ThemeRuntime.RootStyle(store),
            Children =
            [
                new Div
                {
                    Class = (ClassValue)ArcDesign.Enter("modal"),
                    Children =
                    [
                        new Text(pending.Title) { Class = (AwAUI.UI.ClassValue)"modal-title" },
                        new Text(pending.Message) { Class = (AwAUI.UI.ClassValue)"modal-message" },
                        new Div
                        {
                            Class = (AwAUI.UI.ClassValue)"modal-actions",
                            Children =
                            [
                                Ui.Button("modal-cancel", Loc.T("取消"), _ => store.DismissPending(), "btn"),
                                Ui.Button("modal-confirm", pending.ConfirmLabel, _ => store.ConfirmPending(), pending.Destructive ? "btn danger-solid" : "btn primary"),
                            ],
                        },
                    ],
                },
            ],
        };
    }
}

public sealed partial class ToastView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        string text = store.NoticeText.Value ?? string.Empty;
        var kind = store.NoticeKindState.Value;
        string kindClass = kind switch
        {
            NoticeKind.Success => "toast success",
            NoticeKind.Error => "toast error",
            _ => "toast info",
        };
        return new Div
        {
            Class = (ClassValue)ArcDesign.Enter(ThemeRuntime.ScopeClass(store, kindClass + " app-scope")),
            Style = ThemeRuntime.RootStyle(store),
            Children =
            [
                new Div { Class = (AwAUI.UI.ClassValue)"toast-mark" },
                new Text(text) { Class = (AwAUI.UI.ClassValue)"toast-text" },
            ],
        };
    }
}
