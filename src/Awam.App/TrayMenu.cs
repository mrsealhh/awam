using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Awam.Core;
using AwAUI;
using AwAUI.Platform;
using AwAUI.Svg;
using AwAUI.UI;
using ClassValue = AwAUI.UI.ClassValue;

namespace Awam.App;

/// <summary>Hosts the modern card-style tray right-click menu in a small popup window.</summary>
public interface ITrayMenuHost
{
    void ShowAt(int screenX, int screenY);
    void Hide();
    void CloseWindow();
}

public sealed record TrayMenuEntry(int Index, TrayMenuItemModel Item);

public sealed record TrayMenuSection(bool IsMetrics, string Title, IReadOnlyList<TrayMenuEntry> Entries);

/// <summary>Pure layout model shared by the popup host (window size / placement) and the headless-tested view.</summary>
public static class TrayMenuLayout
{
    public const double Width = 360;
    const double OuterPadding = 10;
    const double BlockGap = 8;
    const double HeaderHeight = 48;
    const double SectionPadding = 8;
    const double SectionTitleHeight = 14;
    const double SectionTitleGap = 6;
    const double MetricHeight = 40;
    const double CompactMetricHeight = 26;
    const double ActionHeight = 40;
    const double TileGap = 6;

    public static IReadOnlyList<TrayMenuSection> Build(IReadOnlyList<TrayMenuItemModel> items)
    {
        var sections = new List<TrayMenuSection>();
        var metrics = new List<TrayMenuEntry>();
        var actions = new List<TrayMenuEntry>();
        string? metricTitle = null;

        void FlushMetrics()
        {
            if (metrics.Count > 0)
            {
                sections.Add(new TrayMenuSection(true, metricTitle ?? Loc.T("实时状态"), metrics.ToArray()));
                metrics.Clear();
            }
            metricTitle = null;
        }

        void FlushActions()
        {
            if (actions.Count > 0)
            {
                bool onlyDanger = actions.Count == 1 && actions[0].Item.IsDanger;
                sections.Add(new TrayMenuSection(false, onlyDanger ? Loc.T("会话") : Loc.T("快捷操作"), actions.ToArray()));
                actions.Clear();
            }
        }

        void Flush()
        {
            FlushMetrics();
            FlushActions();
        }

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.IsSeparator)
            {
                Flush();
                continue;
            }
            bool info = !item.IsEnabled && item.Action is null;
            if (info)
            {
                string title = string.IsNullOrWhiteSpace(item.Section) ? Loc.T("实时状态") : item.Section!;
                if (metrics.Count > 0 && metricTitle != title) FlushMetrics();
                metricTitle ??= title;
                metrics.Add(new TrayMenuEntry(i, item));
            }
            else
            {
                if (metrics.Count > 0) FlushMetrics();
                actions.Add(new TrayMenuEntry(i, item));
            }
        }
        Flush();
        return sections;
    }

    public static double Height(IReadOnlyList<TrayMenuSection> sections)
    {
        if (sections.Count == 0) return 120;
        double height = OuterPadding * 2 + HeaderHeight + (sections.Count) * BlockGap;
        foreach (var section in sections)
        {
            height += SectionPadding * 2 + 2 + SectionTitleHeight + SectionTitleGap;
            if (section.IsMetrics)
            {
                int rows = section.Entries.Count;
                double rowsHeight = 0;
                for (int i = 0; i < rows; i++)
                    rowsHeight += section.Entries[i].Item.Compact ? CompactMetricHeight : MetricHeight;
                height += rowsHeight + Math.Max(0, rows - 1) * TileGap;
            }
            else
            {
                int rows = 0, col = 0;
                for (int i = 0; i < section.Entries.Count; i++)
                {
                    bool wide = section.Entries[i].Item.IsDanger;
                    if (wide)
                    {
                        if (col != 0) { rows++; col = 0; }
                        rows++;
                        col = 0;
                    }
                    else if (col == 0) { rows++; col = 1; }
                    else col = 0;
                }
                height += Math.Max(1, rows) * ActionHeight + Math.Max(0, rows - 1) * TileGap;
            }
        }
        return Math.Ceiling(height);
    }

    public static Size Measure(IReadOnlyList<TrayMenuItemModel> items)
    {
        var sections = Build(items);
        return new Size((float)Width, (float)Height(sections));
    }

    /// <summary>Places the menu near the cursor (physical pixels), flipping upward and clamping inside the work area.</summary>
    public static TrayCardPosition Place(int screenX, int screenY, double scale, double width, double height,
        TrayCardHost.Rect workArea)
    {
        var anchor = new TrayAnchor(screenX - 2, screenY - 2, screenX + 2, screenY + 2);
        return TrayCardHost.ComputePlacement(anchor, workArea, scale, width, height);
    }
}

public static class TrayMenuStyles
{
    public const string Css = """
        .tray-menu-host, .tray-menu-stage, .tray-menu-window {
            --tm-bg: #10131a;
            --tm-card: rgba(255, 255, 255, 0.065);
            --tm-card-hover: rgba(255, 255, 255, 0.125);
            --tm-inner: rgba(255, 255, 255, 0.045);
            --tm-border: rgba(255, 255, 255, 0.11);
            --tm-hairline: rgba(255, 255, 255, 0.07);
            --tm-text: #f4f7fc;
            --tm-text2: #b6c0d2;
            --tm-muted: #7e8a9f;
            --tm-accent: #5ab0ff;
            --tm-danger: #ff7373;
            --tm-green: #34d399;
            --tm-amber: #f5b544;
            width: 100%; height: 100%;
            font-family: "Segoe UI Variable", "Segoe UI", "Microsoft YaHei UI", "Noto Sans SC", "Apple SD Gothic Neo", "Noto Sans KR", sans-serif;
        }
        .tray-menu-host.theme-light, .tray-menu-stage.theme-light, .tray-menu-window.theme-light {
            --tm-bg: #eef2f8;
            --tm-card: rgba(255, 255, 255, 0.72);
            --tm-card-hover: rgba(255, 255, 255, 0.96);
            --tm-inner: rgba(255, 255, 255, 0.62);
            --tm-border: rgba(15, 23, 42, 0.10);
            --tm-hairline: rgba(15, 23, 42, 0.06);
            --tm-text: #121821;
            --tm-text2: #3c4758;
            --tm-muted: #6c788c;
            --tm-accent: #0a7cff;
            --tm-danger: #d92d3a;
            --tm-green: #0e9f76;
            --tm-amber: #c2740a;
        }
        .tray-menu-host { background-color: var(--tm-bg); }
        .tray-menu-window { background-color: var(--tm-bg); }
        .tray-menu-stage { display: flex; align-items: center; justify-content: center; background-color: #0b0e14; }
        .tray-menu-stage.theme-light { background-color: #dfe6f1; }
        .tray-menu-preview-frame { flex-shrink: 0; }
        .tray-menu {
            width: 100%; height: 100%; box-sizing: border-box; padding: 10px; display: flex; flex-direction: column; gap: 8px;
            color: var(--tm-text);
            background-image:
                radial-gradient(circle at 0% 0%, rgba(90, 176, 255, 0.18), transparent 48%),
                radial-gradient(circle at 100% 100%, rgba(167, 139, 250, 0.16), transparent 50%),
                linear-gradient(160deg, var(--tm-bg), var(--tm-bg));
        }
        .tray-menu-head {
            height: 48px; box-sizing: border-box; flex-shrink: 0; display: flex; align-items: center; gap: 9px; padding: 8px 11px;
            border: 1px solid var(--tm-border); border-radius: 13px; background-color: var(--tm-card);
        }
        .tray-menu-logo { width: 24px; height: 24px; border-radius: 7px; overflow: hidden; flex-shrink: 0; }
        .tray-menu-head-text { display: flex; flex-direction: column; gap: 1px; min-width: 0; flex: 1; }
        .tray-menu-title { font-size: 13px; font-weight: 700; letter-spacing: -0.1px; color: var(--tm-text); line-height: 17px; white-space: nowrap; }
        .tray-menu-sub { font-size: 9.5px; line-height: 13px; color: var(--tm-muted); white-space: nowrap; }
        .tray-menu-status { display: flex; align-items: center; gap: 5px; font-size: 9.5px; font-weight: 600; color: var(--tm-text2); white-space: nowrap; flex-shrink: 0; }
        .tray-menu-dot { width: 6px; height: 6px; border-radius: 999px; background-color: var(--tm-green); flex-shrink: 0; }
        .tray-menu-status.demo .tray-menu-dot { background-color: var(--tm-accent); }
        .tray-menu-status.warn .tray-menu-dot { background-color: var(--tm-amber); }
        .tray-menu-section {
            display: flex; flex-direction: column; gap: 6px; padding: 8px; flex-shrink: 0;
            border: 1px solid var(--tm-border); border-radius: 13px; background-color: var(--tm-card);
        }
        .tray-menu-section-title { height: 14px; font-size: 9.5px; font-weight: 700; letter-spacing: 0.45px; color: var(--tm-muted); line-height: 14px; padding: 0 2px; }
        .tray-menu-metrics { display: grid; grid-template-columns: minmax(0, 1fr); gap: 6px; }
        .tray-menu-metric {
            height: 40px; box-sizing: border-box; min-width: 0; padding: 5px 9px; display: flex; align-items: center; gap: 8px;
            border: 1px solid var(--tm-hairline); border-radius: 9px; background-color: var(--tm-inner);
        }
        .tray-menu-metric.compact { height: 26px; padding: 2px 8px; gap: 6px; border-radius: 7px; }
        .tray-menu-metric.compact .tray-menu-metric-text { font-size: 10px; line-height: 13px; }
        .tray-menu-metric-icon { width: 15px; height: 15px; flex-shrink: 0; display: flex; align-items: center; justify-content: center; color: var(--tm-accent); }
        .tray-menu-metric-text { flex: 1; min-width: 0; color: var(--tm-text2); font-size: 10.5px; line-height: 14px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .tray-menu-actions { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 6px; }
        .tray-menu-item {
            height: 40px; box-sizing: border-box; min-width: 0; padding: 0 11px; display: flex; align-items: center; gap: 8px;
            border: 1px solid var(--tm-border); border-radius: 10px; background-color: var(--tm-card);
            color: var(--tm-text); font-size: 11.5px; font-weight: 600; cursor: pointer;
        }
        .tray-menu-item:hover { background-color: var(--tm-card-hover); border-color: var(--tm-accent); }
        .tray-menu-item.wide { grid-column: 1 / -1; height: 38px; }
        .tray-menu-item.single { grid-column: 1 / -1; }
        .tray-menu-item.danger { color: var(--tm-danger); border-color: rgba(255, 107, 107, 0.26); background-color: rgba(255, 107, 107, 0.09); }
        .tray-menu-item.danger:hover { background-color: rgba(255, 107, 107, 0.18); border-color: var(--tm-danger); }
        .tray-menu-item.disabled { opacity: 0.45; cursor: default; }
        .tray-menu-item-icon { width: 15px; height: 15px; flex-shrink: 0; display: flex; align-items: center; justify-content: center; color: inherit; }
        .tray-menu-item-label { flex: 1; min-width: 0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        """;
}

public sealed partial class TrayMenuView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var items = store.TrayMenuItems.Value;
        var sections = TrayMenuLayout.Build(items);
        bool light = store.IsLight.Value;
        bool paused = store.Paused.Value;
        bool demo = store.IsDemo.Value;

        var head = new Div
        {
            Class = (ClassValue)"tray-menu-head",
            Children =
            [
                new Div { Class = (ClassValue)"tray-menu-logo", Children = [new Image { Source = AppIcon.Source, Width = 24, Height = 24, Alt = "Awam" }] },
                new Div
                {
                    Class = (ClassValue)"tray-menu-head-text",
                    Children =
                    [
                        new Text("Awam") { Class = (ClassValue)"tray-menu-title" },
                        new Text(Loc.F("系统托盘 · v{0}", AwamStore.AppVersion)) { Class = (ClassValue)"tray-menu-sub" },
                    ],
                },
                new Div
                {
                    Class = (ClassValue)("tray-menu-status " + (paused ? "warn" : demo ? "demo" : "live")),
                    Children =
                    [
                        new Div { Class = (ClassValue)"tray-menu-dot" },
                        new Text(paused ? Loc.T("采样已暂停") : demo ? Loc.T("演示数据") : Loc.T("实时数据")),
                    ],
                },
            ],
        };

        var body = new NodeList { head };
        foreach (var section in sections)
        {
            var content = new Div { Class = (ClassValue)(section.IsMetrics ? "tray-menu-metrics" : "tray-menu-actions") };
            foreach (var entry in section.Entries)
            {
                var item = entry.Item;
                if (section.IsMetrics)
                {
                    content.Children.Add(new Div
                    {
                        Id = "tray-menu-info-" + entry.Index,
                        Class = (ClassValue)("tray-menu-metric" + (item.Compact ? " compact" : "")),
                        Children =
                        [
                            new Div { Class = (ClassValue)"tray-menu-metric-icon", Children = [new Icon(ResolveIcon(item.Icon, "info")) { Size = item.Compact ? "12px" : "15px" }] },
                            new Text(item.Text) { Class = (ClassValue)"tray-menu-metric-text" },
                        ],
                    });
                }
                else
                {
                    int index = entry.Index;
                    string cls = "tray-menu-item" + (section.Entries.Count == 1 ? " single" : "") + (item.IsDanger ? " danger wide" : "") + (item.IsEnabled ? "" : " disabled");
                    var tile = new Div
                    {
                        Id = "tray-menu-item-" + index,
                        Class = (ClassValue)cls,
                        OnClick = item.IsEnabled ? _ => store.ActivateTrayMenuItem(index) : null,
                        Children =
                        [
                            new Div { Class = (ClassValue)"tray-menu-item-icon", Children = [new Icon(ResolveIcon(item.Icon, "action")) { Size = "15px" }] },
                            new Text(item.Text) { Class = (ClassValue)"tray-menu-item-label" },
                        ],
                    };
                    tile.Attributes["role"] = "menuitem";
                    if (!item.IsEnabled) tile.Attributes["aria-disabled"] = "true";
                    tile.Attributes["data-tray-menu-index"] = index.ToString(CultureInfo.InvariantCulture);
                    content.Children.Add(tile);
                }
            }
            body.Add(new Div
            {
                Class = (ClassValue)"tray-menu-section",
                Children =
                [
                    new Text(section.Title) { Class = (ClassValue)"tray-menu-section-title" },
                    content,
                ],
            });
        }

        _ = light;
        return new Div { Class = (ClassValue)"tray-menu", Children = body };
    }

    internal static SvgDocument ResolveIcon(string? key, string fallbackKind) => key switch
    {
        "chart" => UiIcons.Activity,
        "window" => UiIcons.AppWindow,
        "cpu" => UiIcons.Cpu,
        "memory" => UiIcons.Memory,
        "disk" => UiIcons.HardDrive,
        "network" => UiIcons.Wifi,
        "wait" => UiIcons.Clock,
        "pause" => UiIcons.Pause,
        "play" => UiIcons.Play,
        "settings" => UiIcons.Settings,
        "power" => UiIcons.Power,
        _ => fallbackKind == "info" ? UiIcons.Info : UiIcons.Sparkles,
    };
}

/// <summary>Root for the real tray-menu popup window.</summary>
public sealed partial class TrayMenuWindowRoot : Component
{
    readonly AwamStore _store;
    readonly Action? _close;
    readonly Ref<Element> _rootRef = new();

    public TrayMenuWindowRoot(AwamStore store, Action? close = null)
    {
        _store = store;
        _close = close;
    }

    protected override string? GlobalStyleSheet => TrayMenuStyles.Css;

    protected override void OnMount() => _rootRef.Current?.Focus();

    protected override Node Build()
    {
        bool light = _store.IsLight.Value;
        return Provide(_store, new Div
        {
            Ref = _rootRef,
            TabIndex = 0,
            OnKeyDown = e =>
            {
                if (e.Key.Equals("Escape", StringComparison.OrdinalIgnoreCase))
                {
                    e.PreventDefault();
                    (_close ?? _store.CloseTrayMenu)();
                }
            },
            Class = (ClassValue)(light ? "tray-menu-window theme-light" : "tray-menu-window"),
            Children = [new TrayMenuView()],
        });
    }
}

/// <summary>Preview/test root that stages the card menu on a neutral backdrop.</summary>
public sealed partial class TrayMenuPreviewRoot : Component
{
    readonly AwamStore _store;

    public TrayMenuPreviewRoot(AwamStore store) => _store = store;

    protected override string? GlobalStyleSheet => TrayMenuStyles.Css;

    protected override Node Build()
    {
        bool light = _store.IsLight.Value;
        var size = TrayMenuLayout.Measure(_store.TrayMenuItems.Value);
        return Provide(_store, new Div
        {
            Class = (ClassValue)(light ? "tray-menu-stage theme-light" : "tray-menu-stage"),
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"tray-menu-preview-frame",
                    Style = string.Create(CultureInfo.InvariantCulture, $"width:{size.Width:0}px;height:{size.Height:0}px;"),
                    Children = [new TrayMenuView()],
                },
            ],
        });
    }
}

public sealed class AwamTrayMenuPreviewApplication : Application
{
    readonly AwamStore _store;

    public AwamTrayMenuPreviewApplication(AwamStore store) => _store = store;

    public override void OnFrameworkInitializationCompleted()
    {
        if (Lifetime is SingleViewApplicationLifetime single)
            single.MainView = new TrayMenuPreviewRoot(_store);
    }
}

/// <summary>Small popup Window host for the modern tray card menu (desktop app).</summary>
public sealed class TrayMenuHost : ITrayMenuHost
{
    const uint SpiGetWorkArea = 0x0030;
    const int SmCxScreen = 0;
    const int SmCyScreen = 1;

    readonly AwamStore _store;
    Window? _window;
    bool _shown;
    bool _closed;
    double _scale = 1.0;

    public TrayMenuHost(AwamStore store) => _store = store;

    public bool IsVisible => _shown && _window is { IsVisible: true };

    [DllImport("user32.dll")]
    static extern uint GetDpiForSystem();
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, out TrayCardHost.Rect pvParam, uint fWinIni);
    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int nIndex);

    static double GetDpiScale()
    {
        try
        {
            uint dpi = GetDpiForSystem();
            return dpi >= 72 ? dpi / 96.0 : 1.0;
        }
        catch { return 1.0; }
    }

    static TrayCardHost.Rect GetWorkArea()
    {
        if (SystemParametersInfoW(SpiGetWorkArea, 0, out TrayCardHost.Rect rect, 0) && rect.Right > rect.Left && rect.Bottom > rect.Top)
            return rect;
        return new TrayCardHost.Rect { Left = 0, Top = 0, Right = GetSystemMetrics(SmCxScreen), Bottom = GetSystemMetrics(SmCyScreen) };
    }

    public void ShowAt(int screenX, int screenY)
    {
        if (_closed) return;
        var dispatcher = _store.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.Post(() => ShowAt(screenX, screenY));
            return;
        }
        if (_closed) return;
        var items = _store.TrayMenuItems.Peek();
        var size = TrayMenuLayout.Measure(items);
        _scale = GetDpiScale();
        var placement = TrayMenuLayout.Place(screenX, screenY, _scale, size.Width, size.Height, GetWorkArea());
        var point = new Point((float)placement.X, (float)placement.Y);
        if (_window is null)
        {
            var window = new Window(new WindowOptions
            {
                Title = "Awam",
                Size = new Size(size.Width, size.Height),
                Position = point,
                Resizable = false,
                Decorations = WindowDecorations.None,
                ShowInTaskbar = false,
                ShowActivated = true,
                CanActivate = true,
                Topmost = true,
                Icon = AppIcon.WindowBitmap,
                StartupLocation = WindowStartupLocation.Manual,
                TextAntialiasing = TextAntialiasingMode.Auto,
            });
            window.Content = new TrayMenuWindowRoot(_store);
            window.Deactivated += _ =>
            {
                if (_store.TrayMenuOpen.Peek() && !_closed) _store.CloseTrayMenu();
            };
            _window = window;
        }
        if (!_shown)
        {
            _window.Show();
            _shown = true;
            _window.Resize(size);
            _window.Position = point;
            MacWindowCorners.Apply(_window, 14);
        }
        else
        {
            _window.Resize(size);
            _window.Position = point;
            if (!_window.IsVisible) _window.Show();
            _window.Activate();
        }
        _window.Topmost = true;
    }

    public void Hide()
    {
        var dispatcher = _store.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.Post(Hide);
            return;
        }
        if (_shown && _window is not null && !_window.IsClosed && _window.IsVisible)
            _window.Hide();
    }

    public void CloseWindow()
    {
        var dispatcher = _store.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.Post(CloseWindow);
            return;
        }
        _closed = true;
        if (_shown && _window is not null && !_window.IsClosed)
            _window.Close();
        _shown = false;
    }
}
