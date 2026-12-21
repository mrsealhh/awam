using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI;
using AwAUI.Platform;
using AwAUI.Text;
using AwAUI.Threading;
using AwAUI.UI;
using ClassValue = AwAUI.UI.ClassValue;

namespace Awam.App;

/// <summary>Hosts the separate non-activating hover-card window near the tray icon (implemented in the desktop app).</summary>
public interface ITrayCardHost
{
    void ShowAt(TrayAnchor anchor);
    void Hide();
    void CloseWindow();
}

public static class TrayCardStyles
{
    public const string Css = """
        .tray-card-host, .tray-card-stage {
            --tc-bg: #111318;
            --tc-card: #181b22;
            --tc-border: rgba(255, 255, 255, 0.09);
            --tc-hairline: rgba(255, 255, 255, 0.055);
            --tc-text: #f4f6f9;
            --tc-text2: #a7afbc;
            --tc-muted: #6f7785;
            --tc-accent: #5ab0ff;
            --tc-purple: #a78bfa;
            --tc-pink: #f472b6;
            --tc-green: #34d399;
            --tc-amber: #f5b544;
            width: 100%;
            height: 100%;
            font-family: "Segoe UI Variable", "Segoe UI", "Microsoft YaHei UI", "Noto Sans SC", "Apple SD Gothic Neo", "Noto Sans KR", sans-serif;
        }
        .tray-card-host.theme-light, .tray-card-stage.theme-light {
            --tc-bg: #fdfdfe;
            --tc-card: #f5f6f8;
            --tc-border: rgba(15, 23, 42, 0.085);
            --tc-hairline: rgba(15, 23, 42, 0.05);
            --tc-text: #111827;
            --tc-text2: #4b5565;
            --tc-muted: #7c8798;
            --tc-accent: #0a84ff;
            --tc-purple: #7357f6;
            --tc-pink: #db2777;
            --tc-green: #0e9f76;
            --tc-amber: #c2740a;
        }
        .tray-card-host { background-color: var(--tc-bg); }
        .tray-card-stage {
            display: flex; align-items: center; justify-content: center;
            background-color: #0f1115;
        }
        .tray-card-stage.theme-light { background-color: #edf0f4; }
        .tray-card-preview-frame { width: 348px; height: 390px; }
        .tray-card {
            width: 100%; height: 100%; box-sizing: border-box; padding: 12px 13px 10px 13px; gap: 9px;
            display: flex; flex-direction: column; background-color: var(--tc-bg); color: var(--tc-text);
            border: 1px solid var(--tc-border); border-radius: 18px;
        }
        .tray-card-head { height: 24px; flex-shrink: 0; display: flex; align-items: center; gap: 8px; }
        .tray-card-logo { width: 22px; height: 22px; border-radius: 7px; overflow: hidden; flex-shrink: 0; }
        .tray-card-title { font-size: 13.5px; font-weight: 700; letter-spacing: -0.1px; color: var(--tc-text); line-height: 18px; white-space: nowrap; }
        .tray-card-sub { font-size: 9.5px; color: var(--tc-muted); line-height: 14px; white-space: nowrap; }
        .tray-card-status { display: flex; align-items: center; gap: 5px; color: var(--tc-text2); font-size: 9.5px; font-weight: 600; line-height: 14px; white-space: nowrap; }
        .tray-card-status-dot { width: 6px; height: 6px; border-radius: 999px; flex-shrink: 0; background-color: var(--tc-green); }
        .tray-card-status.demo .tray-card-status-dot { background-color: var(--tc-accent); }
        .tray-card-status.warn .tray-card-status-dot { background-color: var(--tc-amber); }
        .tray-card-tiles { flex: 1; min-height: 0; display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
        .tray-tile {
            min-width: 0; min-height: 0; padding: 9px 11px 8px 11px; border-radius: 12px;
            background-color: var(--tc-card); border: 1px solid var(--tc-hairline);
            display: flex; flex-direction: column; gap: 2px; overflow: hidden;
        }
        .tray-tile-top { height: 13px; flex-shrink: 0; display: flex; align-items: center; justify-content: space-between; gap: 6px; }
        .tray-tile-label { font-size: 10px; line-height: 13px; color: var(--tc-text2); font-weight: 600; letter-spacing: 0.25px; }
        .tray-tile-dot { width: 5px; height: 5px; border-radius: 999px; flex-shrink: 0; }
        .tray-tile-dot.cpu { background-color: var(--tc-accent); }
        .tray-tile-dot.mem { background-color: var(--tc-purple); }
        .tray-tile-dot.gpu { background-color: var(--tc-pink); }
        .tray-tile-dot.net { background-color: var(--tc-green); }
        .tray-tile-value-row { height: 28px; flex-shrink: 0; display: flex; align-items: baseline; gap: 3px; }
        .tray-tile-value { font-size: 26px; font-weight: 600; letter-spacing: -0.6px; color: var(--tc-text); line-height: 28px; white-space: nowrap; }
        .tray-tile-unit { font-size: 10.5px; font-weight: 500; color: var(--tc-text2); line-height: 14px; white-space: nowrap; }
        .tray-tile-sub { height: 13px; flex-shrink: 0; font-size: 9.5px; line-height: 13px; color: var(--tc-muted); white-space: nowrap; }
        .tray-tile-spark { width: 100%; height: 36px; flex-shrink: 0; margin-top: 1px; }
        .tray-card-mem { flex-shrink: 0; display: flex; flex-direction: column; gap: 5px; }
        .tray-card-mem-title { height: 13px; font-size: 9.5px; line-height: 13px; font-weight: 600; letter-spacing: 0.2px; color: var(--tc-muted); }
        .tray-mem-list { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 6px; }
        .tray-mem-item {
            min-width: 0; height: 36px; box-sizing: border-box; padding: 4px 7px; border-radius: 8px;
            display: flex; flex-direction: column; justify-content: center; gap: 1px; overflow: hidden;
            background-color: var(--tc-card); border: 1px solid var(--tc-hairline);
        }
        .tray-mem-name { font-size: 9.5px; line-height: 12px; color: var(--tc-text2); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .tray-mem-size { font-size: 11px; line-height: 14px; font-weight: 600; color: var(--tc-text); white-space: nowrap; }
        .tray-mem-empty { grid-column: 1 / -1; height: 36px; display: flex; align-items: center; color: var(--tc-muted); font-size: 9.5px; }
        .tray-card-foot {
            height: 20px; flex-shrink: 0; display: flex; align-items: center; justify-content: space-between; gap: 10px;
            font-size: 9.5px; line-height: 14px; color: var(--tc-text2);
        }
        .tray-card-foot-text { white-space: nowrap; }
        .tray-card-foot-hint { color: var(--tc-muted); white-space: nowrap; }
        .tray-card-foot-actions { display: flex; align-items: center; gap: 4px; flex-shrink: 0; }
        .tray-card-action {
            height: 18px; padding: 0 6px; border-radius: 6px; border: 1px solid var(--tc-border);
            background-color: var(--tc-card); color: var(--tc-text2); cursor: pointer;
            display: flex; align-items: center; justify-content: center;
            font-size: 9.5px; line-height: 16px; white-space: nowrap;
        }
        .tray-card-action:hover { color: var(--tc-text); border-color: var(--tc-accent); }
        .tray-card-action.primary { color: var(--tc-accent); }
        """;
}

public sealed partial class TrayCardView : Component
{
    static readonly AwAUI.Color s_cpuLight = AwAUI.Color.Parse("#0a84ff");
    static readonly AwAUI.Color s_cpuDark = AwAUI.Color.Parse("#5ab0ff");
    static readonly AwAUI.Color s_memLight = AwAUI.Color.Parse("#7357f6");
    static readonly AwAUI.Color s_memDark = AwAUI.Color.Parse("#a78bfa");
    static readonly AwAUI.Color s_gpuLight = AwAUI.Color.Parse("#db2777");
    static readonly AwAUI.Color s_gpuDark = AwAUI.Color.Parse("#f472b6");
    static readonly AwAUI.Color s_netLight = AwAUI.Color.Parse("#0e9f76");
    static readonly AwAUI.Color s_netDark = AwAUI.Color.Parse("#34d399");
    // One 256 KiB slot per tray metric. Data, size and theme changes invalidate the pixels.
    const int TileBytes = 256 << 10;
    readonly ChartPaintCache _cpu = new(TileBytes), _memory = new(TileBytes), _gpu = new(TileBytes), _network = new(TileBytes);
    readonly bool _alwaysVisible;
    readonly bool _preview;
    ChartMotionTicker? _ticker;

    public TrayCardView(bool alwaysVisible = false) : this(alwaysVisible, preview: false) { }

    internal TrayCardView(bool alwaysVisible, bool preview)
    {
        _alwaysVisible = alwaysVisible;
        _preview = preview;
    }

    public bool HasChartCaches => _cpu.HasCachedState || _memory.HasCachedState || _gpu.HasCachedState || _network.HasCachedState;

    /// <summary>Releases the four sparkline paint/raster buffers while keeping the component reusable.</summary>
    public void ClearChartCaches()
    {
        _cpu.Clear();
        _memory.Clear();
        _gpu.Clear();
        _network.Clear();
    }

    /// <summary>Stops any scheduled chart refresh for this view.</summary>
    public void StopMotion()
    {
        if (_ticker is not null) _ticker.Active = false;
    }

    protected override void OnUnmount()
    {
        ClearChartCaches();
        _cpu.Dispose();
        _memory.Dispose();
        _gpu.Dispose();
        _network.Dispose();
        _ticker?.Dispose();
        _ticker = null;
        base.OnUnmount();
    }

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _ = store.HardwareVersion.Value;
        var s = store.Snapshot.Value;
        bool light = store.IsLight.Value;
        bool paused = store.Paused.Value;
        bool demo = store.IsDemo.Value;
        bool empty = s.IsEmpty;
        var frame = store.History.LiveMinute();
        bool gpuAvailable = !empty && s.GpuAvailable;
        List<AppMemorySummary> topApps = empty ? [] : ProcessViewLogic.TopApplicationsByMemory(s, 3);
        var ticker = _ticker ??= new ChartMotionTicker(() => _alwaysVisible ? store.ShowDesktopWidget.Peek() : store.TrayCardVisible.Peek());
        bool visible = _preview || _alwaysVisible || store.TrayCardVisible.Peek();
        ticker.Active = visible && !paused && !empty && !store.ReduceMotion.Value;
        var scroll = new ChartScroll(frame.EndMs, 60_000, store.IntervalMs.Value, ticker.Active) { SampleTimes = frame.SampleTimes };
        ticker.Begin(Root, scroll);

        string cpuValue = empty ? "—" : Formatting.PercentWhole(s.CpuPercent).TrimEnd('%');
        string cpuUnit = empty ? "" : "%";
        string memValue = empty ? "—" : Formatting.PercentWhole(s.MemoryPercent).TrimEnd('%');
        string memUnit = empty ? "" : "%";
        string gpuValue = gpuAvailable ? Formatting.PercentWhole(s.GpuPercent).TrimEnd('%') : "—";
        string gpuUnit = gpuAvailable ? "%" : "";
        var netRate = empty ? ("0", "KB/s") : Formatting.StatRate(s.NetTotalBytesPerSec);
        string netValue = empty ? "—" : netRate.Item1;
        string netUnit = empty ? "" : netRate.Item2;
        string netRecv = empty ? "—" : Formatting.Rate(s.NetRecvBytesPerSec);
        string netSend = empty ? "—" : Formatting.Rate(s.NetSendBytesPerSec);
        float netMax = ChartRenderer.NiceMax(frame.Max(HistoryMetric.Net), 0.5f);

        var head = new Div
        {
            Class = (ClassValue)"tray-card-head",
            Children =
            [
                new Div { Class = (ClassValue)"tray-card-logo", Children = [new Image { Source = AppIcon.Source, Width = 22, Height = 22, Alt = "Awam" }] },
                new Text("Awam") { Class = (ClassValue)"tray-card-title" },
                new Text(Loc.F("当前 v{0}", AwamStore.AppVersion)) { Class = (ClassValue)"tray-card-sub" },
                new Div { Class = (ClassValue)"spacer" },
                new Div
                {
                    Class = (ClassValue)("tray-card-status " + (paused ? "warn" : demo ? "demo" : "live")),
                    Children =
                    [
                        new Div { Class = (ClassValue)"tray-card-status-dot" },
                        new Text(paused ? Loc.T("采样已暂停") : demo ? Loc.T("演示数据") : Loc.T("实时数据")),
                    ],
                },
            ],
        };

        var tiles = new Div
        {
            Class = (ClassValue)"tray-card-tiles",
            Children =
            [
                Tile(Loc.T("CPU"), cpuValue, cpuUnit,
                    empty ? "—" : s.CpuFrequencyMHz > 0
                        ? (s.CpuTemperatureC is { } trayCpuTemp
                            ? $"{s.CpuFrequencyMHz / 1000.0:0.00} GHz · {trayCpuTemp:0}°C"
                            : $"{s.CpuFrequencyMHz / 1000.0:0.00} GHz")
                        : Loc.F("{0} 个逻辑处理器", store.Hardware.LogicalCores),
                    _cpu, "cpu", light ? s_cpuLight : s_cpuDark, frame.Cpu, 100f, empty, ticker, scroll),
                Tile(Loc.T("内存"), memValue, memUnit,
                    empty ? "—" : Loc.F("{0} / {1}", Formatting.Bytes(s.MemoryUsedBytes), Formatting.Bytes(s.MemoryTotalBytes)),
                    _memory, "mem", light ? s_memLight : s_memDark, frame.Memory, 100f, empty, ticker, scroll),
                Tile("GPU", gpuValue, gpuUnit,
                    empty ? "—" : s.GpuAvailable ? HardwareFormat.GpuSnapshotDetail(s) : Loc.T("不可用"),
                    _gpu, "gpu", light ? s_gpuLight : s_gpuDark, s.GpuAvailable ? frame.Gpu : [], 100f, empty || !s.GpuAvailable, ticker, scroll),
                Tile(Loc.T("网络"), netValue, netUnit,
                    empty ? "—" : Loc.F("↓ {0} · ↑ {1}", netRecv, netSend),
                    _network, "net", light ? s_netLight : s_netDark, frame.Net, netMax, empty, ticker, scroll),
            ],
        };

        var topMemChildren = new NodeList();
        if (topApps.Count == 0)
        {
            topMemChildren.Add(new Text(Loc.T("正在等待采样数据…")) { Class = (ClassValue)"tray-mem-empty" });
        }
        else
        {
            for (int i = 0; i < topApps.Count; i++)
            {
                var app = topApps[i];
                topMemChildren.Add(new Div
                {
                    Id = "tray-card-mem-" + (i + 1).ToString(CultureInfo.InvariantCulture),
                    Class = (ClassValue)"tray-mem-item",
                    Children =
                    [
                        new Text(app.Name) { Class = (ClassValue)"tray-mem-name" },
                        new Text(Formatting.Bytes(app.MemoryBytes)) { Class = (ClassValue)"tray-mem-size" },
                    ],
                });
            }
        }
        var topMem = new Div
        {
            Id = "tray-card-mem",
            Class = (ClassValue)"tray-card-mem",
            Children =
            [
                new Text(Loc.T("内存占用前 3")) { Class = (ClassValue)"tray-card-mem-title" },
                new Div { Class = (ClassValue)"tray-mem-list", Children = topMemChildren },
            ],
        };

        Node footRight = _alwaysVisible
            ? new Div
            {
                Class = (ClassValue)"tray-card-foot-actions",
                Children =
                [
                    new Div
                    {
                        Id = "desktop-card-reset-position",
                        Class = (ClassValue)"tray-card-action",
                        OnPointerDown = e => e.StopPropagation(),
                        OnClick = _ => store.ResetDesktopWidgetPosition(),
                        Children = [new Text(Loc.T("回到屏幕右上角"))],
                    },
                    new Div
                    {
                        Id = "desktop-card-open-main",
                        Class = (ClassValue)"tray-card-action primary",
                        OnPointerDown = e => e.StopPropagation(),
                        OnClick = _ => store.ShowMainWindow(),
                        Children = [new Text(Loc.T("打开主页面"))],
                    },
                ],
            }
            : new Text(OperatingSystem.IsMacOS() ? Loc.T("点击收起") : Loc.T("右键查看更多")) { Class = (ClassValue)"tray-card-foot-hint" };

        var foot = new Div
        {
            Class = (ClassValue)"tray-card-foot",
            Children =
            [
                new Text(empty ? Loc.T("正在等待采样数据…") : Loc.F("磁盘 ↓ {0} · ↑ {1}", Formatting.Rate(s.DiskReadBytesPerSec), Formatting.Rate(s.DiskWriteBytesPerSec))) { Class = (ClassValue)"tray-card-foot-text" },
                footRight,
            ],
        };

        return new Div
        {
            Class = (ClassValue)(light ? "tray-card theme-light" : "tray-card"),
            Children = [head, tiles, topMem, foot],
        };
    }

    static Div Tile(string label, string value, string unit, string sub, ChartPaintCache cache, string colorClass, AwAUI.Color color, float[] series, float yMax, bool empty, ChartMotionTicker ticker, ChartScroll scroll)
    {
        if (empty || !ticker.Active) cache.Raster?.ReleaseBuffer();
        var spark = new DrawingSurface
        {
            Class = (ClassValue)"tray-tile-spark",
            Ref = empty ? null : ticker.TrackSparkline(series, yMax),
            Draw = ctx => ChartRenderer.DrawWidgetSparkline(ctx.DrawingContext, ctx.ContentBox, empty ? [] : series, color, yMax, scroll.Fraction(), cache, scroll, ctx.Scale),
        };
        NodeList valueChildren = [new Text(value) { Class = (ClassValue)"tray-tile-value" }];
        if (!string.IsNullOrEmpty(unit)) valueChildren.Add(new Text(unit) { Class = (ClassValue)"tray-tile-unit" });
        return new Div
        {
            Class = (ClassValue)"tray-tile",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"tray-tile-top",
                    Children =
                    [
                        new Text(label) { Class = (ClassValue)"tray-tile-label" },
                        new Div { Class = (ClassValue)("tray-tile-dot " + colorClass) },
                    ],
                },
                new Div { Class = (ClassValue)"tray-tile-value-row", Children = valueChildren },
                new Text(sub) { Class = (ClassValue)"tray-tile-sub" },
                spark,
            ],
        };
    }
}

/// <summary>Root component for the real hover-card window; supplies the store and card CSS.</summary>
public sealed partial class TrayCardWindowRoot : Component
{
    readonly AwamStore _store;

    public TrayCardWindowRoot(AwamStore store) => _store = store;

    protected override string? GlobalStyleSheet => TrayCardStyles.Css;

    protected override Node Build()
    {
        if (!_store.TrayCardVisible.Value) return new Div();
        bool light = _store.IsLight.Value;
        return Provide(_store, new Div
        {
            Class = (ClassValue)(light ? "tray-card-host theme-light" : "tray-card-host"),
            Children = [new TrayCardView()],
        });
    }
}

/// <summary>Root used by Awam.Preview --tray-card to render the hover card deterministically on a neutral stage.</summary>
public sealed partial class TrayCardPreviewRoot : Component
{
    readonly AwamStore _store;

    public TrayCardPreviewRoot(AwamStore store) => _store = store;

    protected override string? GlobalStyleSheet => TrayCardStyles.Css;

    protected override Node Build()
    {
        bool light = _store.IsLight.Value;
        return Provide(_store, new Div
        {
            Class = (ClassValue)(light ? "tray-card-stage theme-light" : "tray-card-stage"),
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"tray-card-preview-frame",
                    Children = [new TrayCardView(alwaysVisible: false, preview: true)],
                },
            ],
        });
    }
}

internal interface ITrayCardWindow
{
    Node? Content { get; set; }
    Point Position { get; set; }
    bool Topmost { get; set; }
    bool IsVisible { get; }
    bool IsClosed { get; }
    event Action<ITrayCardWindow>? Closed;
    void Show();
    void Hide();
    void Close();
    void ApplyCorners();
}

sealed class AwAuiTrayCardWindow : ITrayCardWindow
{
    readonly Window _window;

    public AwAuiTrayCardWindow()
    {
        _window = new Window(new WindowOptions
        {
            Title = "Awam",
            Size = new Size((float)TrayCardHost.CardWidth, (float)TrayCardHost.CardHeight),
            Resizable = false,
            Decorations = WindowDecorations.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            CanActivate = false,
            Topmost = true,
            Icon = AppIcon.WindowBitmap,
            StartupLocation = WindowStartupLocation.Manual,
            TextAntialiasing = TextAntialiasingMode.Auto,
        });
        _window.Closed += _ => Closed?.Invoke(this);
    }

    public Node? Content { get => _window.Content; set => _window.Content = value; }
    public Point Position { get => _window.Position; set => _window.Position = value; }
    public bool Topmost { get => _window.Topmost; set => _window.Topmost = value; }
    public bool IsVisible => _window.IsVisible;
    public bool IsClosed => _window.IsClosed;
    public event Action<ITrayCardWindow>? Closed;
    public void Show() => _window.Show();
    public void Hide() => _window.Hide();
    public void Close() => _window.Close();
    // Matches .tray-card { border-radius: 18px } so the opaque host background doesn't show at the corners.
    public void ApplyCorners() => MacWindowCorners.Apply(_window, 18);
}

/// <summary>Creates/shows a small non-activating topmost AwAUI window beside the tray icon and hides it on leave.</summary>
public sealed class TrayCardHost : ITrayCardHost
{
    public const double CardWidth = 348;
    public const double CardHeight = 390;
    const uint SpiGetWorkArea = 0x0030;
    const int SmCxScreen = 0;
    const int SmCyScreen = 1;

    readonly AwamStore _store;
    readonly Func<ITrayCardWindow>? _windowFactory;
    ITrayCardWindow? _window;
    bool _shown;
    bool _closed;
    int _windowGeneration;

    internal bool HasWindow => _window is { IsClosed: false };
    internal bool IsClosed => _closed;
    internal int WindowGeneration => _windowGeneration;

    public struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    static extern uint GetDpiForSystem();
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, out Rect pvParam, uint fWinIni);
    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int nIndex);

    public TrayCardHost(AwamStore store) => _store = store;
    internal TrayCardHost(AwamStore store, Func<ITrayCardWindow> windowFactory)
    {
        _store = store;
        _windowFactory = windowFactory;
    }

    public bool IsVisible => _shown && _window is { IsVisible: true };

    void CreateWindow()
    {
        var window = _windowFactory?.Invoke() ?? new AwAuiTrayCardWindow();
        window.Content = OperatingSystem.IsMacOS()
            ? new Div
            {
                Style = "width:100%;height:100%;",
                OnClick = _ => _store.HideTrayCard(),
                Children = [new TrayCardWindowRoot(_store)],
            }
            : new TrayCardWindowRoot(_store);
        window.Closed += OnWindowClosed;
        _window = window;
        _windowGeneration++;
    }

    void OnWindowClosed(ITrayCardWindow window)
    {
        if (!ReferenceEquals(_window, window)) return;
        _window = null;
        _shown = false;
    }

    public void ShowAt(TrayAnchor anchor)
    {
        if (_closed) return;
        var dispatcher = _store.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            var copy = anchor;
            dispatcher.Post(() => ShowAt(copy));
            return;
        }
        if (_closed) return;
        if (_window is null || _window.IsClosed)
        {
            _window = null;
            _shown = false;
            CreateWindow();
        }
        var placement = OperatingSystem.IsMacOS()
            ? (anchor == default ? MacPlacement() : MacTrayHover.Position(anchor))
            : ComputePlacement(anchor, GetWorkArea(), GetDpiScale(), CardWidth, CardHeight);
        var point = new Point((float)placement.X, (float)placement.Y);
        var window = _window!;
        if (!_shown || !window.IsVisible)
        {
            window.Position = point;
            window.Show();
            _shown = true;
            window.Position = point;
            window.ApplyCorners();
        }
        else
        {
            window.Position = point;
        }
        window.Topmost = true;
    }

    public void Hide()
    {
        var dispatcher = _store.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.Post(Hide);
            return;
        }
        var window = _window;
        _window = null;
        _shown = false;
        if (window is not { IsClosed: false }) return;
        try
        {
            if (window.IsVisible) window.Hide();
        }
        catch { }
        // Release the auxiliary window's render targets, fonts and cached chart buffers immediately;
        // ShowAt recreates the window on the next hover.
        try { window.Close(); } catch { }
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
        var window = _window;
        _window = null;
        _shown = false;
        if (window is not { IsClosed: false }) return;
        try { window.Close(); } catch { }
    }

    const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    [DllImport(CoreGraphics)] static extern uint CGMainDisplayID();
    [DllImport(CoreGraphics)] static extern nuint CGDisplayPixelsWide(uint display);
    [DllImport(CoreGraphics)] static extern nuint CGDisplayPixelsHigh(uint display);

    static TrayCardPosition MacPlacement()
    {
        // Native menu actions don't supply a status-item frame. Anchor below the menu bar.
        var display = CGMainDisplayID();
        var bounds = new Rect { Right = (int)CGDisplayPixelsWide(display), Bottom = (int)CGDisplayPixelsHigh(display) };
        return ComputePlacement(new TrayAnchor(bounds.Right, 0, bounds.Right, 32), bounds, 1, CardWidth, CardHeight);
    }

    static double GetDpiScale()
    {
        try
        {
            uint dpi = GetDpiForSystem();
            return dpi >= 72 ? dpi / 96.0 : 1.0;
        }
        catch
        {
            return 1.0;
        }
    }

    static Rect GetWorkArea()
    {
        if (SystemParametersInfoW(SpiGetWorkArea, 0, out Rect rect, 0) && rect.Right > rect.Left && rect.Bottom > rect.Top)
            return rect;
        return new Rect { Left = 0, Top = 0, Right = GetSystemMetrics(SmCxScreen), Bottom = GetSystemMetrics(SmCyScreen) };
    }

    /// <summary>Places the card beside the icon in logical screen coordinates, clamped inside the work area.</summary>
    public static TrayCardPosition ComputePlacement(TrayAnchor anchor, Rect workArea, double scale, double cardWidth, double cardHeight)
    {
        if (scale <= 0) scale = 1.0;
        double workLeft = workArea.Left / scale, workTop = workArea.Top / scale;
        double workRight = workArea.Right / scale, workBottom = workArea.Bottom / scale;
        double anchorLeft = anchor.Left / scale, anchorRight = anchor.Right / scale;
        double anchorTop = anchor.Top / scale, anchorBottom = anchor.Bottom / scale;
        double anchorCenterX = (anchorLeft + anchorRight) * 0.5;
        double anchorCenterY = (anchorTop + anchorBottom) * 0.5;
        double x = Math.Clamp(anchorCenterX - cardWidth * 0.5, workLeft + 8, Math.Max(workLeft + 8, workRight - cardWidth - 8));
        double y;
        if (anchorCenterY < (workTop + workBottom) * 0.5)
            y = anchorBottom + 10;
        else
            y = anchorTop - cardHeight - 10;
        y = Math.Clamp(y, workTop + 8, Math.Max(workTop + 8, workBottom - cardHeight - 8));
        return new TrayCardPosition(x, y);
    }
}

public readonly record struct TrayCardPosition(double X, double Y);

/// <summary>Preview-only application root that renders only the tray hover card on a neutral stage.</summary>
public sealed class AwamTrayCardPreviewApplication : Application
{
    readonly AwamStore _store;

    public AwamTrayCardPreviewApplication(AwamStore store) => _store = store;

    public override void OnFrameworkInitializationCompleted()
    {
        if (Lifetime is SingleViewApplicationLifetime single)
            single.MainView = new TrayCardPreviewRoot(_store);
    }
}
