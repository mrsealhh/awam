using System;
using System.Runtime.InteropServices;
using System.Threading;
using Awam.Core;
using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;

namespace Awam.App;

public interface IPluginPetHost
{
    void ApplyVisibility();
    void ResetPosition();
    void CloseWindow();
}

/// <summary>Pure placement/clamping for the optional desktop pet (logical screen coordinates, default bottom-right).</summary>
public static class PluginPetPlacement
{
    public const double DefaultMargin = 24;

    public static Point Resolve(DesktopRect workArea, double scale, double savedX, double savedY,
        double width, double height, double margin = DefaultMargin)
    {
        if (!(scale > 0) || double.IsInfinity(scale)) scale = 1.0;
        double left = workArea.Left / scale + margin;
        double top = workArea.Top / scale + margin;
        double right = workArea.Right / scale - margin;
        double bottom = workArea.Bottom / scale - margin;
        double maxX = Math.Max(left, right - width);
        double maxY = Math.Max(top, bottom - height);
        if (double.IsFinite(savedX) && double.IsFinite(savedY))
            return new Point((float)Math.Clamp(savedX, left, maxX), (float)Math.Clamp(savedY, top, maxY));
        return new Point((float)Math.Max(left, right - width), (float)Math.Max(top, bottom - height));
    }
}

public static class PluginPetStyles
{
    public const string Css = """
        .plugin-pet-view, .plugin-pet-preview-stage {
            --pet-bg: #131a24;
            --pet-card: #1b2432;
            --pet-card-2: #222e3f;
            --pet-border: rgba(160, 190, 225, 0.20);
            --pet-text: #eef4fb;
            --pet-text-2: #b7c4d6;
            --pet-muted: #8192a8;
            --pet-accent: #7db8f2;
            --pet-gold: #ffd166;
            --pet-green: #6fd3a8;
            --pet-shadow: 0 14px 34px rgba(0, 0, 0, 0.40);
            width: 100%;
            height: 100%;
            font-family: "Segoe UI Variable", "Segoe UI", "Microsoft YaHei UI", "Noto Sans SC", "Apple SD Gothic Neo", "Noto Sans KR", sans-serif;
        }
        .plugin-pet-view.theme-light, .plugin-pet-preview-stage.theme-light {
            --pet-bg: #f7fafd;
            --pet-card: #ffffff;
            --pet-card-2: #eef3f9;
            --pet-border: rgba(60, 85, 115, 0.16);
            --pet-text: #1e2a38;
            --pet-text-2: #526174;
            --pet-muted: #7d8a9b;
            --pet-accent: #257de0;
            --pet-gold: #d99612;
            --pet-green: #1d9a70;
            --pet-shadow: 0 12px 30px rgba(40, 65, 95, 0.16);
        }
        .plugin-pet-view { background-color: var(--pet-bg); }
        .plugin-pet-preview-stage {
            background-color: #e9eef5;
        }
        .plugin-pet-preview-stage.theme-light { background-color: #edf2f8; }
        .plugin-pet-stage {
            width: 100%; height: 100%; box-sizing: border-box; padding: 12px 12px 10px 12px;
            display: flex; flex-direction: column; align-items: center; gap: 8px;
            border: 1px solid var(--pet-border); border-radius: 20px; background-color: var(--pet-bg);
            box-shadow: var(--pet-shadow);
        }
        .plugin-pet-bubble {
            width: 100%; height: 86px; flex-shrink: 0; box-sizing: border-box; padding: 9px 11px 8px 11px;
            display: flex; flex-direction: column; justify-content: space-between; gap: 4px;
            border: 1px solid var(--pet-border); border-radius: 14px; background-color: var(--pet-card);
            cursor: pointer; overflow: hidden;
        }
        .plugin-pet-bubble:hover { border-color: var(--pet-accent); }
        .plugin-pet-bubble.has-unread { border-color: var(--pet-gold); background-color: var(--pet-card-2); }
        .plugin-pet-speech {
            color: var(--pet-text); font-size: 11.5px; line-height: 16px; white-space: normal;
            overflow: hidden; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical;
        }
        .plugin-pet-bubble-foot { display: flex; align-items: center; justify-content: space-between; gap: 6px; }
        .plugin-pet-bubble-hint { color: var(--pet-muted); font-size: 9.5px; line-height: 13px; white-space: nowrap; }
        .plugin-pet-bubble.has-unread .plugin-pet-bubble-hint { color: var(--pet-gold); font-weight: 600; }
        .plugin-pet-avatar-wrap {
            position: relative; flex: 1; min-height: 0; width: 100%;
            display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 4px;
        }
        .plugin-pet-ring {
            position: absolute; width: 148px; height: 148px; border-radius: 999px;
            border: 1px dashed var(--pet-border); opacity: 0.8;
        }
        .plugin-pet-avatar { width: 138px; height: 138px; display: flex; align-items: center; justify-content: center; }
        .plugin-pet-status {
            height: 22px; padding: 0 9px; display: inline-flex; align-items: center; gap: 5px;
            border: 1px solid var(--pet-border); border-radius: 999px; background-color: var(--pet-card);
            color: var(--pet-text-2); font-size: 10px; font-weight: 600; white-space: nowrap;
        }
        .plugin-pet-status-dot { width: 6px; height: 6px; border-radius: 999px; background-color: var(--pet-green); }
        .plugin-pet-status.busy .plugin-pet-status-dot { background-color: var(--pet-accent); }
        .plugin-pet-status.unread .plugin-pet-status-dot { background-color: var(--pet-gold); }
        .plugin-pet-status.unread { color: var(--pet-gold); }
        .plugin-pet-foot-hint { color: var(--pet-muted); font-size: 9.5px; line-height: 13px; white-space: nowrap; }
        """;
}

/// <summary>Borderless top-most desktop pet window; drag the mascot to move, click the speech bubble to interact.</summary>
public sealed class PluginPetHost : IPluginPetHost
{
    public const double PetWidth = 300;
    public const double PetHeight = 340;
    const uint SpiGetWorkArea = 0x0030;
    const int SmCxScreen = 0;
    const int SmCyScreen = 1;

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    static extern uint GetDpiForSystem();
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, out NativeRect pvParam, uint fWinIni);
    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int nIndex);

    readonly AwamStore _store;
    readonly object _positionGate = new();
    Window? _window;
    bool _shown;
    bool _closed;
    double _pendingX, _pendingY;
    Timer? _saveTimer;

    public PluginPetHost(AwamStore store) => _store = store;

    public bool IsVisible => _window is { IsVisible: true } && _shown;

    public void ApplyVisibility()
    {
        RunOnUi(() =>
        {
            if (_closed) return;
            if (_store.IsPluginPetActive) ShowCore();
            else HideCore();
        });
    }

    public void ResetPosition()
    {
        RunOnUi(() =>
        {
            if (_closed || _window is not { } window || !_shown) return;
            _saveTimer?.Change(Timeout.Infinite, Timeout.Infinite);
            window.Position = ResolvePosition();
        });
    }

    public void CloseWindow()
    {
        RunOnUi(() =>
        {
            if (_closed) return;
            _closed = true;
            FlushPosition();
            _saveTimer?.Dispose();
            _saveTimer = null;
            if (_window is { IsClosed: false } window) window.Close();
            _window = null;
            _shown = false;
        });
    }

    void ShowCore()
    {
        if (_window is null) CreateWindow();
        if (_window is not { } window || window.IsClosed) return;
        var point = ResolvePosition();
        if (!_shown)
        {
            window.Position = point;
            window.Show();
            _shown = true;
            window.Position = point;
        }
        else if (!window.IsVisible)
        {
            window.Position = point;
            window.Show();
        }
        window.Topmost = true;
    }

    void HideCore()
    {
        if (_window is { IsClosed: false, IsVisible: true } window) window.Hide();
        _shown = false;
    }

    void CreateWindow()
    {
        var window = new Window(new WindowOptions
        {
            Title = "Awam · 看板娘桌宠",
            Size = new Size((float)PetWidth, (float)PetHeight),
            Resizable = false,
            Decorations = WindowDecorations.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            Icon = AppIcon.WindowBitmap,
            StartupLocation = WindowStartupLocation.Manual,
            TextAntialiasing = TextAntialiasingMode.Auto,
        });
        window.Content = new PluginPetView(_store, () => { try { window.BeginDragMove(); } catch { } });
        window.PositionChanged += OnWindowMoved;
        window.Closed += OnWindowClosed;
        _window = window;
    }

    Point ResolvePosition() => PluginPetPlacement.Resolve(
        GetWorkArea(), GetDpiScale(), _store.PluginPetX, _store.PluginPetY, PetWidth, PetHeight);

    void OnWindowMoved(Window window)
    {
        if (_closed || !_shown) return;
        var position = window.Position;
        lock (_positionGate)
        {
            _pendingX = position.X;
            _pendingY = position.Y;
        }
        _saveTimer ??= new Timer(_ => FlushPosition(), null, Timeout.Infinite, Timeout.Infinite);
        _saveTimer.Change(350, Timeout.Infinite);
    }

    void FlushPosition()
    {
        double x, y;
        lock (_positionGate) { x = _pendingX; y = _pendingY; }
        if (!double.IsFinite(x) || !double.IsFinite(y)) return;
        var dispatcher = _store.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess()) dispatcher.Post(() => _store.SavePluginPetPosition(x, y));
        else _store.SavePluginPetPosition(x, y);
    }

    void OnWindowClosed(Window window)
    {
        if (!ReferenceEquals(_window, window)) return;
        _window = null;
        _shown = false;
    }

    void RunOnUi(Action action)
    {
        var dispatcher = _store.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.Post(action);
            return;
        }
        action();
    }

    static double GetDpiScale()
    {
        if (!OperatingSystem.IsWindows()) return 1.0;
        try
        {
            uint dpi = GetDpiForSystem();
            return dpi >= 72 ? dpi / 96.0 : 1.0;
        }
        catch { return 1.0; }
    }

    static DesktopRect GetWorkArea()
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                if (SystemParametersInfoW(SpiGetWorkArea, 0, out NativeRect rect, 0) &&
                    rect.Right > rect.Left && rect.Bottom > rect.Top)
                    return new DesktopRect(rect.Left, rect.Top, rect.Right, rect.Bottom);
                int width = Math.Max(1024, GetSystemMetrics(SmCxScreen));
                int height = Math.Max(768, GetSystemMetrics(SmCyScreen));
                return new DesktopRect(0, 0, width, height);
            }
            catch { }
        }
        return new DesktopRect(0, 0, 1920, 1080);
    }
}

/// <summary>Mascot + speech bubble UI shared by the real pet window and preview screenshots.</summary>
public sealed partial class PluginPetView : Component
{
    readonly AwamStore _store;
    readonly Action? _beginDrag;

    public PluginPetView(AwamStore store, Action? beginDrag = null)
    {
        _store = store;
        _beginDrag = beginDrag;
    }

    protected override string? GlobalStyleSheet => PluginPetStyles.Css;

    protected override Node Build()
    {
        bool light = _store.IsLight.Value;
        _ = _store.PluginVersion.Value;
        bool busy = _store.PluginAnalysisBusy.Value;
        bool unread = _store.PluginPetUnread.Value;
        string speech = _store.PluginPetSpeech.Value ?? Loc.T("主人好～我会安静地守着性能指标，超过阈值就悄悄帮你分析。");
        string status = busy ? Loc.T("后台分析中…") : unread ? Loc.T("有新的分析报告") : Loc.T("看板娘待命中");
        string bubbleHint = busy ? Loc.T("后台静默分析中") : unread ? Loc.T("NEW · 点击查看分析") : Loc.T("点击打开插件页");

        var bubble = new Div
        {
            Id = "plugin-pet-bubble",
            Class = (ClassValue)("plugin-pet-bubble" + (unread ? " has-unread" : "") + (busy ? " is-busy" : "")),
            OnPointerDown = e => e.StopPropagation(),
            OnClick = e =>
            {
                e.StopPropagation();
                _store.InteractWithPet();
            },
            Children =
            [
                new Text(busy ? Loc.T("看板娘正在悄悄分析…") : speech) { Class = (ClassValue)"plugin-pet-speech" },
                new Div
                {
                    Class = (ClassValue)"plugin-pet-bubble-foot",
                    Children =
                    [
                        new Text(Loc.T("看板娘")) { Class = (ClassValue)"plugin-pet-bubble-hint" },
                        new Text(bubbleHint) { Class = (ClassValue)"plugin-pet-bubble-hint" },
                    ],
                },
            ],
        };

        return Provide(_store, new Div
        {
            Id = "plugin-pet-view",
            Class = (ClassValue)(light ? "plugin-pet-view theme-light" : "plugin-pet-view"),
            OnPointerDown = e =>
            {
                if (e.Button == PointerButtons.Left) _beginDrag?.Invoke();
            },
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"plugin-pet-stage",
                    Children =
                    [
                        bubble,
                        new Div
                        {
                            Class = (ClassValue)"plugin-pet-avatar-wrap",
                            Children =
                            [
                                new Div { Class = (ClassValue)"plugin-pet-ring" },
                                new Div
                                {
                                    Class = (ClassValue)"plugin-pet-avatar",
                                    Children = [new Icon(PluginPetArt.Mascot) { Size = "138px", Label = Loc.T("Awam 看板娘") }],
                                },
                                new Div
                                {
                                    Id = "plugin-pet-status",
                                    Class = (ClassValue)("plugin-pet-status " + (busy ? "busy" : unread ? "unread" : "idle")),
                                    Children =
                                    [
                                        new Div { Class = (ClassValue)"plugin-pet-status-dot" },
                                        new Text(status) { Class = (ClassValue)"plugin-pet-status-text" },
                                    ],
                                },
                            ],
                        },
                        new Text(Loc.T("按住我拖动位置 · 点击气泡查看")) { Class = (ClassValue)"plugin-pet-foot-hint" },
                    ],
                },
            ],
        });
    }
}

/// <summary>Preview-only application root for rendering the desktop pet on a neutral stage.</summary>
public sealed class AwamPluginPetPreviewApplication : Application
{
    readonly AwamStore _store;

    public AwamPluginPetPreviewApplication(AwamStore store) => _store = store;

    public override void OnFrameworkInitializationCompleted()
    {
        if (Lifetime is SingleViewApplicationLifetime single)
            single.MainView = new PluginPetPreviewRoot(_store);
    }
}

/// <summary>Preview-only root for rendering the desktop pet on a neutral stage.</summary>
public sealed partial class PluginPetPreviewRoot : Component
{
    readonly AwamStore _store;

    public PluginPetPreviewRoot(AwamStore store) => _store = store;

    protected override string? GlobalStyleSheet => PluginPetStyles.Css;

    protected override Node Build()
    {
        bool light = _store.IsLight.Value;
        return Provide(_store, new Div
        {
            Class = (ClassValue)(light ? "plugin-pet-preview-stage theme-light" : "plugin-pet-preview-stage"),
            Children = [new PluginPetView(_store)],
        });
    }
}
