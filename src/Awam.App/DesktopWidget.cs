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

internal interface IDesktopWidgetWindow
{
    Node? Content { get; set; }
    Point Position { get; set; }
    bool Topmost { get; set; }
    bool IsVisible { get; }
    bool IsClosed { get; }
    Window? PhysicalWindow { get; }
    event Action<IDesktopWidgetWindow>? PositionChanged;
    event Action<IDesktopWidgetWindow>? Closed;
    void Show();
    void Hide();
    void Close();
}

sealed class AwAuiDesktopWidgetWindow : IDesktopWidgetWindow
{
    readonly Window _window;

    public AwAuiDesktopWidgetWindow()
    {
        _window = new Window(new WindowOptions
        {
            Title = "Awam · Desktop Card",
            Size = new Size((float)DesktopWidgetHost.CardWidth, (float)DesktopWidgetHost.CardHeight),
            Resizable = false,
            Decorations = WindowDecorations.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            Icon = AppIcon.WindowBitmap,
            StartupLocation = WindowStartupLocation.Manual,
            TextAntialiasing = TextAntialiasingMode.Auto,
        });
        _window.PositionChanged += _ => PositionChanged?.Invoke(this);
        _window.Closed += _ => Closed?.Invoke(this);
    }

    public Node? Content { get => _window.Content; set => _window.Content = value; }
    public Point Position { get => _window.Position; set => _window.Position = value; }
    public bool Topmost { get => _window.Topmost; set => _window.Topmost = value; }
    public bool IsVisible => _window.IsVisible;
    public bool IsClosed => _window.IsClosed;
    public Window? PhysicalWindow => _window;
    public event Action<IDesktopWidgetWindow>? PositionChanged;
    public event Action<IDesktopWidgetWindow>? Closed;
    public void Show() => _window.Show();
    public void Hide() => _window.Hide();
    public void Close() => _window.Close();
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
    readonly Func<IDesktopWidgetWindow>? _windowFactory;
    IDesktopWidgetWindow? _window;
    bool _shown;
    bool _closed;
    double _pendingX, _pendingY;
    Timer? _saveTimer;
    int _windowGeneration;

    public DesktopWidgetHost(AwamStore store) => _store = store;
    internal DesktopWidgetHost(AwamStore store, Func<IDesktopWidgetWindow> windowFactory)
    {
        _store = store;
        _windowFactory = windowFactory;
    }

    public bool IsVisible => _window is { IsVisible: true } && _shown;
    internal bool IsClosed => _closed;
    internal bool HasWindow => _window is { IsClosed: false };
    internal int WindowGeneration => _windowGeneration;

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
        if (_window is null || _window.IsClosed)
        {
            _window = null;
            _shown = false;
            CreateWindow();
        }
        if (_window is not { } window || window.IsClosed) return;
        var point = ResolvePosition();
        if (!_shown || !window.IsVisible)
        {
            window.Position = point;
            if (!window.IsVisible) window.Show();
            _shown = true;
            window.Position = point;
        }
        window.Topmost = true;
    }

    void HideCore()
    {
        // Keep the user's last dragged position before closing the hidden window.
        if (_saveTimer is not null)
        {
            _saveTimer.Change(Timeout.Infinite, Timeout.Infinite);
            FlushPosition();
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
        // Release render targets, fonts and the hosted card's chart caches; ShowCore recreates the window.
        try { window.Close(); } catch { }
    }

    void CreateWindow()
    {
        var window = _windowFactory?.Invoke() ?? new AwAuiDesktopWidgetWindow();
        window.Content = new DesktopWidgetRoot(_store, () =>
        {
            if (window.PhysicalWindow is { IsClosed: false } physical)
            {
                try { physical.BeginDragMove(); } catch { }
            }
        });
        window.PositionChanged += OnWindowMoved;
        window.Closed += OnWindowClosed;
        _window = window;
        _windowGeneration++;
    }

    Point ResolvePosition() => DesktopWidgetPlacement.Resolve(
        GetWorkArea(), GetDpiScale(), _store.DesktopWidgetX, _store.DesktopWidgetY, CardWidth, CardHeight);

    void OnWindowMoved(IDesktopWidgetWindow window)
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

    void OnWindowClosed(IDesktopWidgetWindow window)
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
    readonly Action _beginDragMove;

    public DesktopWidgetRoot(AwamStore store, Window window)
        : this(store, () =>
        {
            try { window.BeginDragMove(); } catch { }
        })
    {
    }

    internal DesktopWidgetRoot(AwamStore store, Action beginDragMove)
    {
        _store = store;
        _beginDragMove = beginDragMove;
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
                _beginDragMove();
            },
            Children = [new TrayCardView(alwaysVisible: true)],
        });
    }
}
