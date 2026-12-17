using System;
using System.Runtime.InteropServices;
using System.Threading;
using Awam.Core;
using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;

namespace Awam.App;

public interface IDesktopWidgetHost
{
    void ApplyVisibility();
    void ResetPosition();
    void CloseWindow();
}

public readonly record struct DesktopRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

/// <summary>Pure placement/clamping for the optional desktop widget (logical screen coordinates).</summary>
public static class DesktopWidgetPlacement
{
    public const double Margin = 16;

    public static Point Resolve(DesktopRect workArea, double scale, double savedX, double savedY,
        double width, double height, double margin = Margin)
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
        // Default: top-right corner of the primary work area.
        return new Point((float)Math.Max(left, right - width), (float)top);
    }
}

/// <summary>
/// Borderless always-on-top desktop card hosting the same compact trend card as the tray hover panel.
/// Drag anywhere on the card to move it; the position is clamped to the work area and persisted with a
/// short debounce, defaulting to the top-right corner of the screen.
/// </summary>
public sealed class DesktopWidgetHost : IDesktopWidgetHost
{
    public const double CardWidth = TrayCardHost.CardWidth;
    public const double CardHeight = TrayCardHost.CardHeight;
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

    public DesktopWidgetHost(AwamStore store) => _store = store;

    public bool IsVisible => _window is { IsVisible: true } && _shown;

    public void ApplyVisibility()
    {
        RunOnUi(() =>
        {
            if (_closed) return;
            if (_store.ShowDesktopWidget.Peek()) ShowCore();
            else HideCore();
        });
    }

    public void ResetPosition()
    {
        RunOnUi(() =>
        {
            if (_closed || _window is not { } window || !_shown) return;
            _saveTimer?.Change(Timeout.Infinite, Timeout.Infinite);
            var point = ResolvePosition();
            window.Position = point;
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
    }

    void CreateWindow()
    {
        var window = new Window(new WindowOptions
        {
            Title = "Awam · Desktop Card",
            Size = new Size((float)CardWidth, (float)CardHeight),
            Resizable = false,
            Decorations = WindowDecorations.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            Icon = AppIcon.WindowBitmap,
            StartupLocation = WindowStartupLocation.Manual,
            TextAntialiasing = TextAntialiasingMode.Auto,
        });
        window.Content = new DesktopWidgetRoot(_store, window);
        window.PositionChanged += OnWindowMoved;
        window.Closed += OnWindowClosed;
        _window = window;
    }

    Point ResolvePosition() => DesktopWidgetPlacement.Resolve(
        GetWorkArea(), GetDpiScale(), _store.DesktopWidgetX, _store.DesktopWidgetY, CardWidth, CardHeight);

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
        if (dispatcher is not null && !dispatcher.CheckAccess()) dispatcher.Post(() => _store.SaveDesktopWidgetPosition(x, y));
        else _store.SaveDesktopWidgetPosition(x, y);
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

/// <summary>Root component for the optional desktop widget window.</summary>
public sealed partial class DesktopWidgetRoot : Component
{
    readonly AwamStore _store;
    readonly Window _window;

    public DesktopWidgetRoot(AwamStore store, Window window)
    {
        _store = store;
        _window = window;
    }

    protected override string? GlobalStyleSheet => TrayCardStyles.Css + "\n.desktop-widget-root { cursor: move; }\n";

    protected override Node Build()
    {
        bool light = _store.IsLight.Value;
        return Provide(_store, new Div
        {
            Id = "desktop-widget-root",
            Class = (ClassValue)(light ? "tray-card-host theme-light desktop-widget-root" : "tray-card-host desktop-widget-root"),
            OnPointerDown = e =>
            {
                if (e.Button != PointerButtons.Left) return;
                try { _window.BeginDragMove(); } catch { }
            },
            Children = [new TrayCardView(alwaysVisible: true)],
        });
    }
}
