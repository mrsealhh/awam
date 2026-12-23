using System;
using System.Collections.Generic;
using System.Globalization;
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
    readonly bool _disposeStoreOnUnmount;
    readonly Ref<Element> _rootRef = new();

    public AwamApp() : this(AwamStore.CreateDefault(false), autoStart: true)
    {
    }

    public AwamApp(AwamStore store, bool autoStart = true)
        : this(store, autoStart, disposeStoreOnUnmount: true)
    {
    }

    public AwamApp(AwamStore store, bool autoStart, bool disposeStoreOnUnmount)
    {
        _store = store;
        _autoStart = autoStart;
        _disposeStoreOnUnmount = disposeStoreOnUnmount;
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
        if (_disposeStoreOnUnmount) _store.Dispose();
    }

    void OnRootKeyDown(KeyEvent e)
    {
        if (_store.HandleShortcut(e)) e.PreventDefault();
    }

    static string[] ExtractDroppedPaths(DataTransfer data)
    {
        var paths = new List<string>(Math.Max(1, data.Files.Count + data.Uris.Count));
        for (int i = 0; i < data.Files.Count; i++)
        {
            string path = data.Files[i].Path;
            if (!string.IsNullOrWhiteSpace(path)) paths.Add(path);
        }
        if (paths.Count == 0)
        {
            for (int i = 0; i < data.Uris.Count; i++)
            {
                var uri = data.Uris[i];
                if (uri.IsAbsoluteUri && uri.IsFile && !string.IsNullOrWhiteSpace(uri.LocalPath)) paths.Add(uri.LocalPath);
            }
        }
        return paths.Count > 0 ? paths.ToArray() : [];
    }

    void OnAppDrag(DragEvent e)
    {
        if (ExtractDroppedPaths(e.Data).Length == 0) return;
        e.Effect = DragDropEffects.Copy;
        e.PreventDefault();
    }

    void OnAppDrop(DragEvent e)
    {
        string[] paths = ExtractDroppedPaths(e.Data);
        if (paths.Length == 0) return;
        e.Effect = DragDropEffects.Copy;
        e.PreventDefault();
        _store.AcceptDroppedPaths(paths);
    }

    protected override Node Build()
    {
        var page = _store.Page.Value;
        // Instant page swaps: a full-window opacity animation on every tab switch reads as a flash on
        // high-DPI/software renderers and re-rasterizes the whole page while charts tick.
        string themeClass = ThemeRuntime.ThemeClass(_store);
        bool animate = !_store.ReduceMotion.Value;
        bool hasModal = _store.Pending.Value is not null;
        bool hasNotice = _store.NoticeText.Value is not null;
        bool hasContextMenu = _store.ContextMenu.Value is not null;
        bool hasServiceMenu = _store.ServiceContextMenu.Value is not null;
        bool hasStartupMenu = _store.StartupContextMenu.Value is not null;
        bool hasConnectionMenu = _store.ConnectionContextMenu.Value is not null;
        bool hasUpdateDialog = _store.UpdateDialogOpen.Value;
        bool hasRunTask = _store.RunTaskOpen.Value;
        bool hasServiceRecoveryDialog = _store.ServiceRecoveryDialogOpen.Value;
        bool hasPluginAnalysis = _store.PluginAnalysisOpen.Value;
        bool hasHeaderMenu = _store.OpenMenu.Value is AwamStore.MoreMenuId or AwamStore.ColumnsMenuId;
        bool hasOnboarding = _store.OnboardingOpen.Value;
        bool hasShortcutHelp = _store.ShortcutHelpOpen.Value;

        var processChildren = new NodeList();
        if (_store.ShowProcessOverview.Value) processChildren.Add(new OverviewStrip());
        processChildren.Add(new ProcessPage());
        Node body = page switch
        {
            AwamPage.Processes => new Div
            {
                Class = (AwAUI.UI.ClassValue)"content-page",
                Children = processChildren,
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
            AwamPage.Plugins => new PluginsPage(),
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
                    new HealthStatusView(),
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
        if (hasOnboarding)
            rootChildren.Add(new Portal { Children = [new OnboardingOverlay()] });
        if (hasContextMenu)
            rootChildren.Add(new Portal { Children = [new ContextMenuOverlay()] });
        if (hasServiceMenu)
            rootChildren.Add(new Portal { Children = [new ServiceContextMenuOverlay()] });
        if (hasStartupMenu)
            rootChildren.Add(new Portal { Children = [new StartupContextMenuOverlay()] });
        if (hasConnectionMenu)
            rootChildren.Add(new Portal { Children = [new ConnectionContextMenuOverlay()] });
        if (hasHeaderMenu)
            rootChildren.Add(new Portal { Children = [new HeaderMenuOverlay()] });
        if (hasUpdateDialog)
            rootChildren.Add(new Portal { Children = [new UpdateDialogView()] });
        if (hasRunTask)
            rootChildren.Add(new Portal { Children = [new RunTaskDialogView()] });
        if (hasServiceRecoveryDialog)
            rootChildren.Add(new Portal { Children = [new ServiceRecoveryDialogView()] });
        if (hasPluginAnalysis)
            rootChildren.Add(new Portal { Children = [new PluginAnalysisOverlay()] });
        if (hasModal)
            rootChildren.Add(new Portal { Children = [new ModalView()] });
        if (hasNotice)
            rootChildren.Add(new Portal { Children = [new ToastView()] });
        if (hasShortcutHelp)
            rootChildren.Add(new Portal { Children = [new ShortcutHelpOverlay()] });

        bool pluginBgOn = _store.PluginModeEnabled.Value && _store.PluginThemeTransparencyEnabled.Value;
        string appClass = "app" + (string.IsNullOrEmpty(themeClass) ? "" : " " + themeClass)
            + (pluginBgOn ? " plugin-bg-on" : "") + (_store.UseMicaBackdrop.Value ? " mica-mode" : "")
            + (page == AwamPage.Performance && _store.PerformanceClassic.Value ? " perf-classic-app" : "")
            + (animate ? " motion" : "");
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
            OnDragEnter = OnAppDrag,
            OnDragOver = OnAppDrag,
            OnDrop = OnAppDrop,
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

        var tabs = new NodeList(s_tabs.Length);
        foreach (var tab in s_tabs)
        {
            var page = tab.Page;
            tabs.Add(Ui.Button(TabId(page), Loc.T(tab.Label), _ => store.Navigate(page),
                current == page ? "nav-item is-active" : "nav-item"));
        }

        var children = new NodeList();
        children.Add(new Div { Class = (AwAUI.UI.ClassValue)"nav-tabs", Children = tabs });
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
            children.Add(Ui.IconButton("nav-run-task", UiIcons.Terminal, Loc.T("运行新任务"), _ => store.OpenRunTaskDialog(), "nav-icon", size: "15px"));
        }
        else if (current == AwamPage.Performance)
        {
            bool classic = store.PerformanceClassic.Value;
            children.Add(new Div
            {
                Class = (AwAUI.UI.ClassValue)("perf-style-switch" + (classic ? " is-classic" : "")),
                Children =
                [
                    Ui.Button("perf-style-modern", Loc.T("现代风格"), _ => store.SetPerformanceClassic(false), classic ? "perf-style-btn" : "perf-style-btn is-active"),
                    Ui.Button("perf-style-windows", Loc.T("原版风格"), _ => store.SetPerformanceClassic(true), classic ? "perf-style-btn is-active" : "perf-style-btn"),
                ],
            });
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
        bool onPlugins = current == AwamPage.Plugins;
        bool pluginModeOn = store.PluginModeEnabled.Value;
        children.Add(Ui.IconButton("nav-plugins", UiIcons.Plugin, pluginModeOn ? Loc.T("配件与扩展 · 已启用") : Loc.T("配件与扩展"),
            _ => store.Navigate(AwamPage.Plugins),
            (onPlugins ? "nav-icon is-active" : "nav-icon") + (pluginModeOn ? " has-plugin" : ""), size: "15px"));
        children.Add(Ui.IconButton("more-menu", UiIcons.Ellipsis, hasUpdate ? Loc.T("更多 · 有可用更新") : Loc.T("更多"), _ => store.ToggleMenu(AwamStore.MoreMenuId),
            (openMenu == AwamStore.MoreMenuId ? "nav-icon is-active" : "nav-icon") + (hasUpdate ? " has-badge" : ""), size: "16px"));

        return new Div { Class = (AwAUI.UI.ClassValue)"nav", Children = children };
    }

    // ---- Instant tab indicator -------------------------------------------------------------------------------
    // The active tab draws its own static underline in CSS. No shared sliding indicator, after-layout callback
    // or 60 Hz spring timer: tab switches stay single-frame and never compete with the new page's first heavy
    // build/layout/raster (especially switching to the multi-chart performance page on software rendering).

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
        if (menu != AwamStore.MoreMenuId && menu != AwamStore.ColumnsMenuId) return new Div();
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
            string language = Localizer.LanguageName(Loc.Current);
            items.Add(Item("open-settings", Loc.T("设置"), UiIcons.Settings, () => store.Navigate(AwamPage.Settings)));
            items.Add(Item("open-plugins", Loc.T("配件与扩展"), UiIcons.Plugin, () => store.Navigate(AwamPage.Plugins),
                hint: store.PluginModeEnabled.Value ? Loc.T("已启用") : null));
            items.Add(Item("lang-switch", Loc.T("语言"), UiIcons.Globe, () => store.CycleLanguage(), hint: language));
            items.Add(Item("toggle-theme", Loc.T("外观"), store.IsLight.Value ? UiIcons.Sun : UiIcons.Moon, () => store.ToggleTheme(),
                hint: store.IsLight.Value ? Loc.T("浅色") : Loc.T("深色")));
            items.Add(Item("refresh-now", Loc.T("立即刷新"), UiIcons.Refresh, () => { store.RefreshNow(); store.CloseMenu(); }, hint: "F5"));
            items.Add(Item("open-run-task", Loc.T("运行新任务"), UiIcons.Terminal, () => store.OpenRunTaskDialog()));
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
        _ = store.HardwareVersion.Value;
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

        string cpuSub;
        if (empty) cpuSub = Loc.T("等待第一个采样…");
        else
        {
            string freq = snap.CpuFrequencyMHz > 0 ? Loc.F("{0:0.00} GHz", snap.CpuFrequencyMHz / 1000.0) : "";
            string temp = snap.CpuTemperatureC is { } cpuTemp ? $"{cpuTemp:0}°C" : "";
            if (freq.Length > 0 && temp.Length > 0) cpuSub = freq + " · " + temp;
            else if (freq.Length > 0) cpuSub = freq;
            else if (temp.Length > 0) cpuSub = temp;
            else cpuSub = hardware.CpuName;
        }
        Node cpu = Card("cpu", "CPU", 1, store,
            empty ? "—" : Formatting.StatPercent(snap.CpuPercent), empty ? "" : "%",
            cpuSub,
            frame.Cpu, 100f, "100%", palette.Cpu, palette, empty, ticker, scroll,
            tooltip: hardware.CpuName);

        var memUsed = Formatting.StatBytes(snap.MemoryUsedBytes);
        var memTotal = Formatting.StatBytes(snap.MemoryTotalBytes);
        bool sameUnit = string.Equals(memUsed.Unit, memTotal.Unit, StringComparison.Ordinal);
        string memValue = empty ? "—" : sameUnit ? $"{memUsed.Value} / {memTotal.Value}" : $"{Formatting.Bytes(snap.MemoryUsedBytes)} / {Formatting.Bytes(snap.MemoryTotalBytes)}";
        string memUnit = empty ? "" : sameUnit ? memTotal.Unit : "";
        Node memory = Card("memory", Loc.T("内存"), 2, store,
            memValue, memUnit,
            empty ? "—" : Formatting.PercentWhole(snap.MemoryPercent),
            frame.Memory, 100f, empty ? "" : Formatting.Bytes(snap.MemoryTotalBytes), palette.Memory, palette, empty, ticker, scroll);

        float diskMax = ChartRenderer.NiceMax(frame.Max(HistoryMetric.Disk), 1f);
        Node disk = Card("disk", Loc.T("磁盘"), 3, store,
            empty ? "—" : Formatting.StatRate(snap.DiskTotalBytesPerSec).Value, empty ? "" : Formatting.StatRate(snap.DiskTotalBytesPerSec).Unit,
            empty ? "—" : Loc.F("活动 {0}", Formatting.PercentWhole(snap.DiskActivePercent)),
            frame.Disk, diskMax, $"{diskMax:0.#} MB/s", palette.Disk, palette, empty, ticker, scroll);

        float netMax = ChartRenderer.NiceMax(frame.Max(HistoryMetric.Net), 1f);
        Node network = Card("net", Loc.T("网络"), 4, store,
            empty ? "—" : Formatting.StatRate(snap.NetTotalBytesPerSec).Value, empty ? "" : Formatting.StatRate(snap.NetTotalBytesPerSec).Unit,
            empty ? "—" : Formatting.RatePair(Loc.T("收"), snap.NetRecvBytesPerSec, Loc.T("发"), snap.NetSendBytesPerSec),
            frame.Net, netMax, $"{netMax:0.#} MB/s", palette.Net, palette, empty, ticker, scroll);

        string gpuSub = empty ? "—" : !snap.GpuAvailable ? Loc.T("未检测到 GPU 性能计数器") : HardwareFormat.GpuSnapshotDetail(snap);
        string gpuName = snap.GpuDevices.Length > 0 && !string.IsNullOrWhiteSpace(snap.GpuDevices[0].Detail)
            ? snap.GpuDevices[0].Detail
            : hardware.GpuName;
        Node gpu = Card("gpu", "GPU", 5, store,
            empty || !snap.GpuAvailable ? "—" : Formatting.StatPercent(snap.GpuPercent), empty || !snap.GpuAvailable ? "" : "%",
            gpuSub,
            snap.GpuAvailable ? frame.Gpu : [], 100f, "100%", palette.Gpu, palette, empty || !snap.GpuAvailable, ticker, scroll,
            tooltip: gpuName);

        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"overview",
            Children = [cpu, memory, disk, network, gpu],
        };
    }

    Node Card(string kind, string label, int device, AwamStore store, string value, string unit, string sub, float[] series, float yMax, string scale, AwAUI.Color color, ChartPalette palette, bool empty, ChartMotionTicker ticker, ChartScroll scroll, string? tooltip = null)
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
        if (!string.IsNullOrWhiteSpace(tooltip)) card.Attributes["title"] = tooltip;
        return card;
    }
}

readonly struct FooterMetric(bool empty, int value) : ISpanFormattable
{
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        if (empty)
        {
            if (destination.Length < 1) { charsWritten = 0; return false; }
            destination[0] = '—';
            charsWritten = 1;
            return true;
        }
        return value.TryFormat(destination, out charsWritten, "N0", provider ?? CultureInfo.InvariantCulture);
    }

    public string ToString(string? format, IFormatProvider? provider) =>
        empty ? "—" : value.ToString("N0", CultureInfo.InvariantCulture);

    public override string ToString() => ToString(null, null);
}

public sealed partial class FooterView : Component
{
    AwamStore? _store;
    InputManager? _footerInput;
    int _buildCount;

    /// <summary>Counts structural footer rebuilds; live counters update through direct text bindings.</summary>
    internal int BuildCount => _buildCount;

    protected override void OnMount()
    {
        _footerInput = Root?.Input;
        if (_footerInput is not null) _footerInput.PreviewKeyDown += OnFooterPreviewKey;
    }

    protected override void OnUnmount()
    {
        if (_footerInput is not null) _footerInput.PreviewKeyDown -= OnFooterPreviewKey;
        _footerInput = null;
        base.OnUnmount();
    }

    void OnFooterPreviewKey(KeyEvent e)
    {
        if (!e.Key.Equals("Escape", StringComparison.OrdinalIgnoreCase)) return;
        if (_store is not { } store || store.OpenMenu.Peek() != AwamStore.FooterIntervalMenuId) return;
        store.CloseMenu();
        e.PreventDefault();
        e.StopPropagation();
    }

    protected override Node Build()
    {
        _buildCount++;
        var store = Use<AwamStore>();
        _store = store;
        _ = store.HardwareVersion.Value;
        bool paused = store.Paused.Value;
        bool demo = store.IsDemo.Value;
        bool intervalMenuOpen = store.OpenMenu.Value == AwamStore.FooterIntervalMenuId;
        string interval = AwamStore.FormatInterval(store.IntervalMs.Value);

        // Fine-grained text bindings keep the footer out of the 1 Hz snapshot rebuild cycle:
        // only the bound TextElement updates when Snapshot changes (0 component Build()).
        // Counts use BindFormatted<FooterMetric> (stack buffer -> TextElement, 0 string allocation).
        static Div Stat(string id, string label, Text strong) => new Div
        {
            Id = id,
            Class = (AwAUI.UI.ClassValue)"footer-stat",
            Children = [new Text(label), strong],
        };

        static Text FooterCount(AwamStore store, bool threads)
        {
            var text = Text.BindFormatted(() =>
            {
                var snap = store.Snapshot.Value;
                return new FooterMetric(snap.IsEmpty, threads ? snap.TotalThreads : snap.TotalProcesses);
            }, null, CultureInfo.InvariantCulture);
            text.Class = (AwAUI.UI.ClassValue)"footer-strong";
            return text;
        }

        var uptimeText = new Text
        {
            Class = (AwAUI.UI.ClassValue)"footer-strong",
            BindContent = () =>
            {
                _ = store.Snapshot.Value; // subscribe to the sampling cadence for the uptime clock
                return Formatting.Uptime(TimeSpan.FromMilliseconds(Environment.TickCount64));
            },
        };

        var children = new NodeList
        {
            new Div { Class = (AwAUI.UI.ClassValue)"pill footer-ver", Children = [new Text("v" + AwamStore.AppVersion)] },
            Stat("footer-stat-processes", Loc.T("进程"), FooterCount(store, threads: false)),
            Stat("footer-stat-threads", Loc.T("线程"), FooterCount(store, threads: true)),
            Stat("footer-stat-uptime", Loc.T("已运行"), uptimeText),
        };
        if (demo) children.Add(new Div { Class = (AwAUI.UI.ClassValue)"pill warn", Children = [new Text(Loc.T("演示数据"))] });
        children.Add(new Div { Class = (AwAUI.UI.ClassValue)"spacer" });

        var intervalButton = new ButtonNode
        {
            Id = "footer-interval",
            Key = "footer-interval",
            Class = (AwAUI.UI.ClassValue)"footer-live-interval",
            OnClick = _ => store.ToggleMenu(AwamStore.FooterIntervalMenuId),
            Children =
            [
                new Div { Class = (AwAUI.UI.ClassValue)(paused ? "footer-dot paused" : "footer-dot") },
                new Text(paused ? Loc.T("已暂停刷新") : Loc.F("每 {0} 刷新", interval)),
                new Icon(UiIcons.ChevronDown) { Size = "10px" },
            ],
        };
        intervalButton.Attributes["title"] = Loc.T("点击切换刷新频率");
        intervalButton.Attributes["aria-label"] = Loc.T("采样间隔");

        var pauseButton = new ButtonNode
        {
            Id = "toggle-pause",
            Key = "toggle-pause",
            Class = (AwAUI.UI.ClassValue)"footer-pause-btn",
            OnClick = _ => store.SetPaused(!store.Paused.Peek()),
            Children = [new Icon(paused ? UiIcons.Play : UiIcons.Pause) { Size = "11px" }],
        };
        pauseButton.Attributes["title"] = paused ? Loc.T("继续采样 (Ctrl+P)") : Loc.T("暂停采样 (Ctrl+P)");
        pauseButton.Attributes["aria-label"] = pauseButton.Attributes["title"];

        var live = new Div
        {
            Class = (AwAUI.UI.ClassValue)(paused ? "pill live footer-live paused" : "pill live footer-live"),
            Children = [intervalButton, pauseButton],
        };
        children.Add(live);
        if (store.Hardware.IsAdministrator)
            children.Add(new Div { Class = (AwAUI.UI.ClassValue)"pill", Children = [new Text(Loc.T("管理员"))] });

        var footer = new Div { Class = (AwAUI.UI.ClassValue)"footer", Children = children };
        if (!intervalMenuOpen) return footer;

        var options = new NodeList
        {
            new Text(Loc.T("采样间隔")) { Class = (AwAUI.UI.ClassValue)"ctx-section" },
        };
        foreach (int ms in AwamStore.IntervalOptions)
        {
            int option = ms;
            bool active = store.IntervalMs.Value == option;
            options.Add(new Div
            {
                Id = "footer-interval-option-" + option.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Class = (AwAUI.UI.ClassValue)(active ? "ctx-item is-active" : "ctx-item"),
                OnPointerDown = e => e.StopPropagation(),
                OnClick = _ =>
                {
                    store.CloseMenu();
                    store.SetInterval(option);
                },
                Children =
                [
                    active ? new Icon(UiIcons.Check) { Size = "12px", Class = (ClassValue)"ctx-icon" } : new Div { Class = (ClassValue)"ctx-icon" },
                    new Text(Loc.F("每 {0} 刷新", AwamStore.FormatInterval(option))) { Class = (AwAUI.UI.ClassValue)"ctx-label" },
                    active ? new Text(Loc.T("当前")) { Class = (AwAUI.UI.ClassValue)"ctx-hint" } : null,
                ],
            });
        }

        var menu = new Portal
        {
            Children =
            [
                new Div
                {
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
                            Id = "footer-interval-menu",
                            Class = (ClassValue)ArcDesign.Enter("ctx-menu footer-interval-menu"),
                            Style = "right:12px;bottom:42px;width:178px;",
                            OnPointerDown = e => e.StopPropagation(),
                            OnClick = e => e.StopPropagation(),
                            Children = options,
                        },
                    ],
                },
            ],
        };
        return new Fragment([footer, menu]);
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
