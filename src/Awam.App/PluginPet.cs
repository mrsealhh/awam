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

public enum PluginPetMood
{
    Idle,
    Swim,
    Playful,
}

/// <summary>
/// Deterministic, pure roaming brain for the desktop pet: gentle swimming with wall bounces, occasional idle pauses,
/// playful zig-zag dashes ("打闹") and drag-throw momentum/bounce. The free-roam + throw/bounce behavior concepts
/// are adapted from open-source desktop pets (Adrianotiger/desktopPet MIT and PC2005-cloud/dsh-pet MIT code);
/// this is an original C# implementation without copying third-party art or source files.
/// </summary>
public sealed class DesktopPetRoamer
{
    readonly Random _random;
    double _moodTime;
    bool _facingLeft = true;
    bool _thrown;
    double _minX, _maxX, _minY, _maxY;

    public double X { get; private set; }
    public double Y { get; private set; }
    public double Vx { get; private set; }
    public double Vy { get; private set; }
    public PluginPetMood Mood { get; private set; } = PluginPetMood.Swim;
    public bool FacingLeft => _facingLeft;
    public PluginPetViewKind View
    {
        get
        {
            if (Mood == PluginPetMood.Idle) return PluginPetViewKind.Front;
            if (Math.Abs(Vx) >= Math.Abs(Vy)) return _facingLeft ? PluginPetViewKind.Left : PluginPetViewKind.Right;
            return Vy < 0 ? PluginPetViewKind.Back : PluginPetViewKind.Front;
        }
    }
    public bool JustEnteredPlayful { get; private set; }
    public double MinX => _minX;
    public double MaxX => _maxX;
    public double MinY => _minY;
    public double MaxY => _maxY;

    public DesktopPetRoamer(DesktopRect workArea, double scale, double width, double height, double x, double y, int? seed = null)
    {
        _random = seed.HasValue ? new Random(seed.Value) : new Random();
        SetBounds(workArea, scale, width, height);
        PlaceAt(x, y);
        BeginSwim();
    }

    public void SetBounds(DesktopRect workArea, double scale, double width, double height, double margin = PluginPetPlacement.DefaultMargin)
    {
        if (!(scale > 0) || double.IsInfinity(scale)) scale = 1.0;
        _minX = workArea.Left / scale + margin;
        _minY = workArea.Top / scale + margin;
        _maxX = Math.Max(_minX, workArea.Right / scale - margin - width);
        _maxY = Math.Max(_minY, workArea.Bottom / scale - margin - height);
        X = Math.Clamp(X, _minX, _maxX);
        Y = Math.Clamp(Y, _minY, _maxY);
    }

    public void PlaceAt(double x, double y)
    {
        X = Math.Clamp(x, _minX, _maxX);
        Y = Math.Clamp(y, _minY, _maxY);
    }

    public void Wake()
    {
        if (Mood == PluginPetMood.Idle || Math.Abs(Vx) < 1)
            BeginSwim();
        else if (Mood == PluginPetMood.Swim)
            _moodTime = Math.Max(_moodTime, 1.5);
    }

    /// <summary>Guesture/poke reaction: a short playful wiggle without losing the current direction.</summary>
    public void Startle()
    {
        Mood = PluginPetMood.Playful;
        _moodTime = 0.9;
        _thrown = false;
        JustEnteredPlayful = false;
        double dir = _facingLeft ? -1 : 1;
        Vx = dir * 135;
        Vy = -55;
    }

    /// <summary>Drag release impulse (eSheep/dsh-pet style throw): glides with friction, bounces off work-area walls.</summary>
    public void Throw(double vx, double vy)
    {
        Vx = Math.Clamp(vx, -1100, 1100);
        Vy = Math.Clamp(vy, -900, 900);
        if (Math.Abs(Vx) + Math.Abs(Vy) < 40)
        {
            Wake();
            return;
        }
        Mood = PluginPetMood.Playful;
        _moodTime = 1.5;
        _thrown = true;
        JustEnteredPlayful = false;
        if (Math.Abs(Vx) > 0.5) _facingLeft = Vx < 0;
    }

    public void Step(double dt)
    {
        if (dt <= 0 || double.IsNaN(dt)) return;
        if (dt > 0.12) dt = 0.12;
        JustEnteredPlayful = false;
        _moodTime -= dt;
        if (Mood == PluginPetMood.Idle)
        {
            if (_moodTime <= 0) BeginSwim();
            return;
        }
        if (Mood == PluginPetMood.Playful)
        {
            if (_thrown)
            {
                double damp = Math.Max(0.0, 1.0 - 1.1 * dt);
                Vx *= damp;
                Vy *= damp;
            }
            Move(dt);
            if (_moodTime <= 0) BeginSwim();
            return;
        }
        Move(dt);
        if (_moodTime > 0) return;
        double roll = _random.NextDouble();
        if (roll < 0.18)
        {
            Mood = PluginPetMood.Idle;
            _moodTime = 1.1 + _random.NextDouble() * 1.8;
            Vx = 0;
            Vy = 0;
        }
        else if (roll < 0.40)
        {
            Mood = PluginPetMood.Playful;
            _moodTime = 1.5 + _random.NextDouble() * 1.2;
            JustEnteredPlayful = true;
            double dir = Vx >= 0 ? 1 : -1;
            Vx = dir * (145 + _random.NextDouble() * 45);
            Vy = (_random.NextDouble() < 0.5 ? -1 : 1) * (58 + _random.NextDouble() * 28);
        }
        else
        {
            _moodTime = 2.4 + _random.NextDouble() * 3.2;
            if (_random.NextDouble() < 0.42) Vx = -Vx;
            if (_random.NextDouble() < 0.35)
                Vy = (_random.NextDouble() < 0.5 ? -1 : 1) * (16 + _random.NextDouble() * 28);
        }
    }

    void BeginSwim()
    {
        Mood = PluginPetMood.Swim;
        _thrown = false;
        _moodTime = 2.5 + _random.NextDouble() * 3.0;
        double dir = _random.NextDouble() < 0.5 ? -1 : 1;
        Vx = dir * (52 + _random.NextDouble() * 56);
        Vy = (_random.NextDouble() < 0.35 ? -1 : 1) * (12 + _random.NextDouble() * 22);
        _facingLeft = dir < 0;
    }

    void Move(double dt)
    {
        X += Vx * dt;
        Y += Vy * dt;
        if (X < _minX) { X = _minX; Vx = Math.Abs(Vx); }
        else if (X > _maxX) { X = _maxX; Vx = -Math.Abs(Vx); }
        if (Y < _minY) { Y = _minY; Vy = Math.Abs(Vy); }
        else if (Y > _maxY) { Y = _maxY; Vy = -Math.Abs(Vy); }
        if (Math.Abs(Vx) > 0.5) _facingLeft = Vx < 0;
    }
}

public static class PluginPetStyles
{
    public const string Css = """
        .plugin-pet-view, .plugin-pet-preview-stage {
            --pet-bg: #121b28;
            --pet-card: #1a2638;
            --pet-card-2: #213250;
            --pet-border: rgba(140, 195, 250, 0.24);
            --pet-text: #eef6ff;
            --pet-text-2: #b7cbe2;
            --pet-muted: #8299b5;
            --pet-accent: #6fc0ff;
            --pet-gold: #ffe083;
            --pet-green: #6fd3a8;
            --pet-pink: #ff9fc0;
            --pet-shadow: 0 14px 34px rgba(0, 0, 0, 0.42);
            width: 100%;
            height: 100%;
            font-family: "Segoe UI Variable", "Segoe UI", "Microsoft YaHei UI", "Noto Sans SC", "Apple SD Gothic Neo", "Noto Sans KR", sans-serif;
        }
        .plugin-pet-view.theme-light, .plugin-pet-preview-stage.theme-light {
            --pet-bg: #f4f9ff;
            --pet-card: #ffffff;
            --pet-card-2: #e9f4ff;
            --pet-border: rgba(45, 105, 170, 0.18);
            --pet-text: #16283c;
            --pet-text-2: #4c6280;
            --pet-muted: #758aa4;
            --pet-accent: #257de0;
            --pet-gold: #d99612;
            --pet-green: #1d9a70;
            --pet-pink: #d25f8a;
            --pet-shadow: 0 12px 30px rgba(40, 75, 120, 0.18);
        }
        :root { background-color: transparent; }
        .plugin-pet-preview-stage { background-image: linear-gradient(135deg, #0b1220 0%, #16304d 55%, #2b1a3d 100%); }
        .plugin-pet-preview-stage.theme-light { background-image: linear-gradient(135deg, #dbeafe 0%, #eef2ff 50%, #fce7f3 100%); }
        .plugin-pet-view { background-color: transparent; }
        .plugin-pet-stage {
            position: relative;
            width: 100%; height: 100%; box-sizing: border-box; padding: 8px 10px 6px 10px;
            display: flex; flex-direction: column; align-items: center; gap: 4px;
            border: none; background-color: transparent; box-shadow: none;
        }
        .plugin-pet-bubble-wrap {
            position: relative; width: 100%; flex-shrink: 0; display: flex; flex-direction: column; align-items: center;
            animation: pet-bubble-in 0.24s ease-out;
        }
        .plugin-pet-bubble {
            width: 100%; height: 80px; flex-shrink: 0; box-sizing: border-box; padding: 8px 12px 7px 12px;
            display: flex; flex-direction: column; justify-content: space-between; gap: 4px;
            border: 1px solid var(--pet-border); border-radius: 16px; background-color: var(--pet-card);
            box-shadow: 0 6px 18px rgba(0, 0, 0, 0.20);
            cursor: pointer; overflow: hidden;
        }
        .plugin-pet-bubble-tail {
            position: absolute; left: 50%; bottom: -6px; width: 12px; height: 12px; margin-left: -6px;
            transform: rotate(45deg); pointer-events: none;
            background-color: var(--pet-card); border-right: 1px solid var(--pet-border); border-bottom: 1px solid var(--pet-border);
            border-radius: 0 0 3px 0;
        }
        .plugin-pet-bubble:hover { border-color: var(--pet-accent); }
        .plugin-pet-bubble.has-unread { border-color: var(--pet-gold); background-color: var(--pet-card-2); }
        .plugin-pet-bubble-wrap.has-unread .plugin-pet-bubble-tail { border-color: var(--pet-gold); background-color: var(--pet-card-2); }
        .plugin-pet-view.is-poked .plugin-pet-bubble { border-color: var(--pet-gold); }
        .plugin-pet-speech {
            color: var(--pet-text); font-size: 11.5px; line-height: 16px; white-space: normal;
            overflow: hidden; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical;
        }
        .plugin-pet-bubble-foot { display: flex; align-items: center; justify-content: space-between; gap: 6px; }
        .plugin-pet-bubble-hint { color: var(--pet-muted); font-size: 9.5px; line-height: 13px; white-space: nowrap; }
        .plugin-pet-bubble.has-unread .plugin-pet-bubble-hint { color: var(--pet-gold); font-weight: 600; }
        .plugin-pet-avatar-wrap {
            position: relative; flex: 1; min-height: 0; width: 100%;
            display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 2px;
        }
        .plugin-pet-avatar {
            position: relative; width: 220px; height: 208px; display: flex; align-items: center; justify-content: center;
            transition: transform 0.18s ease-out;
        }
        .plugin-pet-view.lean-left .plugin-pet-avatar { transform: translateX(-6px) rotate(-2.5deg); }
        .plugin-pet-view.lean-right .plugin-pet-avatar { transform: translateX(6px) rotate(2.5deg); }
        .plugin-pet-art { width: 100%; height: 100%; display: flex; align-items: center; justify-content: center; }
        .plugin-pet-art.is-mirrored { transform: scaleX(-1); }
        .plugin-pet-sprite { display: block; }
        .plugin-pet-badge {
            position: absolute; right: -4px; top: 4px; height: 28px; padding: 0 10px; gap: 5px;
            display: inline-flex; align-items: center;
            border: 1px solid var(--pet-gold); border-radius: 999px;
            background-color: var(--pet-card-2); color: var(--pet-gold);
            font-size: 10.5px; font-weight: 600; white-space: nowrap; cursor: pointer;
            box-shadow: 0 4px 12px rgba(0, 0, 0, 0.16);
            animation: pet-badge-pulse 1.8s ease-in-out infinite;
        }
        .plugin-pet-status {
            height: 22px; padding: 0 9px; display: inline-flex; align-items: center; gap: 5px;
            border: 1px solid var(--pet-border); border-radius: 999px; background-color: var(--pet-card);
            color: var(--pet-text-2); font-size: 10px; font-weight: 600; white-space: nowrap;
            box-shadow: 0 3px 10px rgba(0, 0, 0, 0.14);
        }
        .plugin-pet-status-dot { width: 6px; height: 6px; border-radius: 999px; background-color: var(--pet-green); }
        .plugin-pet-status.busy .plugin-pet-status-dot { background-color: var(--pet-accent); }
        .plugin-pet-status.unread .plugin-pet-status-dot { background-color: var(--pet-gold); }
        .plugin-pet-status.unread { color: var(--pet-gold); }
        .plugin-pet-status.playful .plugin-pet-status-dot { background-color: var(--pet-pink); }
        .plugin-pet-status.playful { color: var(--pet-accent); }
        .plugin-pet-effect { position: absolute; left: 0; top: 0; right: 0; bottom: 0; pointer-events: none; }
        .plugin-pet-particle {
            position: absolute; border-radius: 999px; border: 1.5px solid var(--pet-accent); background-color: rgba(111, 192, 255, 0.18);
        }
        .plugin-pet-particle.p1 { width: 16px; height: 16px; left: 34px; top: 34px; }
        .plugin-pet-particle.p2 { width: 10px; height: 10px; right: 32px; top: 22px; border-color: var(--pet-gold); background-color: rgba(255, 224, 131, 0.22); }
        .plugin-pet-particle.p3 { width: 8px; height: 8px; left: 22px; bottom: 54px; border-color: var(--pet-pink); background-color: rgba(255, 159, 192, 0.20); }
        .plugin-pet-particle.p4 { width: 12px; height: 12px; right: 24px; bottom: 40px; }
        .plugin-pet-effect-icon { position: absolute; right: 34px; top: 42px; color: var(--pet-gold); }
        .plugin-pet-play-particle {
            position: absolute; border-radius: 999px; border: 1px solid var(--pet-accent); background-color: rgba(111, 192, 255, 0.14);
        }
        .plugin-pet-play-particle.q1 { width: 12px; height: 12px; left: 44px; top: 68px; }
        .plugin-pet-play-particle.q2 { width: 8px; height: 8px; right: 40px; bottom: 70px; border-color: var(--pet-gold); }
        .plugin-pet-play-particle.q3 { width: 6px; height: 6px; right: 56px; top: 34px; border-color: var(--pet-pink); }
        .plugin-pet-menu {
            position: absolute; right: 12px; top: 96px; width: 158px; padding: 6px; z-index: 5;
            display: flex; flex-direction: column; gap: 3px;
            border: 1px solid var(--pet-border); border-radius: 12px; background-color: var(--pet-card);
            box-shadow: 0 10px 26px rgba(0, 0, 0, 0.30);
        }
        .plugin-pet-menu-item {
            height: 30px; padding: 0 9px; gap: 8px; display: flex; align-items: center;
            border: 1px solid transparent; border-radius: 8px; color: var(--pet-text);
            font-size: 11.5px; cursor: pointer;
        }
        .plugin-pet-menu-item:hover { background-color: var(--pet-card-2); border-color: var(--pet-border); }
        .plugin-pet-menu-item.danger { color: var(--pet-pink); }
        .plugin-pet-menu-sep { height: 1px; margin: 3px 5px; background-color: var(--pet-border); }
        @keyframes pet-bubble-in {
            0% { opacity: 0; transform: translateY(8px) scale(0.94); }
            100% { opacity: 1; transform: translateY(0px) scale(1); }
        }
        @keyframes pet-badge-pulse {
            0%, 100% { transform: translateY(0px) scale(1); }
            50% { transform: translateY(-3px) scale(1.05); }
        }
        """;
}

/// <summary>Borderless top-most desktop pet window; wanders around the work area and supports drag + poke interaction.</summary>
public sealed class PluginPetHost : IPluginPetHost
{
    public const double PetWidth = 300;
    public const double PetHeight = 340;
    const uint SpiGetWorkArea = 0x0030;
    const int SmCxScreen = 0;
    const int SmCyScreen = 1;
    const int RoamPeriodMs = 16;

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativePoint
    {
        public int X, Y;
    }

    [DllImport("user32.dll")]
    static extern uint GetDpiForSystem();
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, out NativeRect pvParam, uint fWinIni);
    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll")]
    static extern bool GetCursorPos(out NativePoint point);

    readonly AwamStore _store;
    Window? _window;
    DesktopPetRoamer? _roamer;
    Timer? _roamTimer;
    int _roamPending;
    long _lastTickMs;
    long _resumeAtMs;
    int _boundsTicks;
    bool _userDragging;
    bool _shown;
    bool _closed;
    bool _lastPlaying;
    double _renderX;
    double _renderY;
    int _lastLean;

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
            var point = ResolvePosition();
            window.Position = point;
            _roamer = new DesktopPetRoamer(GetWorkArea(), GetDpiScale(), PetWidth, PetHeight, point.X, point.Y);
            _renderX = point.X;
            _renderY = point.Y;
            _lastLean = 0;
            _store.SetPluginPetLean(0);
            _lastTickMs = Environment.TickCount64;
            _resumeAtMs = _lastTickMs + 350;
            _boundsTicks = 0;
            _store.SetPluginPetDragging(false);
            _store.SetPluginPetMotion(PluginPetViewKind.Front, false);
        });
    }

    public void CloseWindow()
    {
        RunOnUi(() =>
        {
            if (_closed) return;
            _closed = true;
            StopRoaming();
            if (_window is { IsClosed: false } window) window.Close();
            _window = null;
            _roamer = null;
            _shown = false;
        });
    }

    void ShowCore()
    {
        if (_window is null) CreateWindow();
        if (_window is not { } window || window.IsClosed) return;
        if (!_shown)
        {
            var point = ResolvePosition();
            _roamer = new DesktopPetRoamer(GetWorkArea(), GetDpiScale(), PetWidth, PetHeight, point.X, point.Y);
            _renderX = point.X;
            _renderY = point.Y;
            _lastLean = 0;
            window.Position = point;
            window.Show();
            _shown = true;
            window.Position = point;
            _lastTickMs = Environment.TickCount64;
            _resumeAtMs = _lastTickMs + 800;
            _boundsTicks = 0;
            _lastPlaying = false;
            StartRoaming();
        }
        else if (!window.IsVisible)
        {
            window.Show();
        }
        window.Topmost = true;
    }

    void HideCore()
    {
        StopRoaming();
        _userDragging = false;
        if (_window is { IsClosed: false, IsVisible: true } window) window.Hide();
        _shown = false;
        _lastLean = 0;
        _store.SetPluginPetLean(0);
        _store.SetPluginPetDragging(false);
        _store.SetPluginPetMotion(PluginPetViewKind.Front, false);
    }

    void CreateWindow()
    {
        var window = new Window(new WindowOptions
        {
            Title = "Awam · 大肥鱼看板娘",
            Size = new Size((float)PetWidth, (float)PetHeight),
            Resizable = false,
            Decorations = WindowDecorations.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            TransparentBackground = true,
            Topmost = true,
            Icon = AppIcon.WindowBitmap,
            StartupLocation = WindowStartupLocation.Manual,
            TextAntialiasing = TextAntialiasingMode.Auto,
        });
        window.Content = new PluginPetView(_store, this, window);
        window.Closed += OnWindowClosed;
        _window = window;
    }

    void OnWindowClosed(Window window)
    {
        if (!ReferenceEquals(_window, window)) return;
        StopRoaming();
        _window = null;
        _roamer = null;
        _shown = false;
        _lastLean = 0;
        _store.SetPluginPetLean(0);
        _store.SetPluginPetDragging(false);
        _store.SetPluginPetMotion(PluginPetViewKind.Front, false);
    }

    Point ResolvePosition() => PluginPetPlacement.Resolve(
        GetWorkArea(), GetDpiScale(), _store.PluginPetX, _store.PluginPetY, PetWidth, PetHeight);

    void StartRoaming()
    {
        StopRoaming();
        _roamTimer = new Timer(_ => OnRoamTimer(), null, RoamPeriodMs, RoamPeriodMs);
    }

    void StopRoaming()
    {
        var timer = _roamTimer;
        _roamTimer = null;
        timer?.Dispose();
    }

    void OnRoamTimer()
    {
        if (_closed || !_shown || _window is null) return;
        if (Interlocked.Exchange(ref _roamPending, 1) == 1) return;
        var dispatcher = _store.Dispatcher;
        if (dispatcher is not null)
        {
            if (dispatcher.CheckAccess()) TickRoam();
            else dispatcher.Post(TickRoam);
        }
        else
        {
            Interlocked.Exchange(ref _roamPending, 0);
        }
    }

    void TickRoam()
    {
        Interlocked.Exchange(ref _roamPending, 0);
        if (_closed || !_shown || _userDragging || _roamer is not { } roamer || _window is not { IsClosed: false } window)
            return;
        long now = Environment.TickCount64;
        double dt = (now - _lastTickMs) / 1000.0;
        _lastTickMs = now;
        if (now < _resumeAtMs) return;
        if (_store.PluginAnalysisBusy.Peek())
        {
            // Stand still and play the "thinking" animation while background analysis is running.
            _lastPlaying = false;
            _store.SetPluginPetMotion(PluginPetViewKind.Front, false, PluginPetMood.Idle);
            UpdateCursorLean(roamer);
            return;
        }
        if (dt <= 0 || dt > 0.5) dt = RoamPeriodMs / 1000.0;
        if ((++_boundsTicks % 60) == 0)
            roamer.SetBounds(GetWorkArea(), GetDpiScale(), PetWidth, PetHeight);
        roamer.Step(dt);
        // Ease the rendered window toward the logical roamer position so bounces and mood changes
        // stay fluid instead of snapping frame-to-frame at the 16 ms timer cadence.
        double follow = 1.0 - Math.Exp(-dt * 22.0);
        if (Math.Abs(roamer.X - _renderX) + Math.Abs(roamer.Y - _renderY) > 400)
        {
            _renderX = roamer.X;
            _renderY = roamer.Y;
        }
        else
        {
            _renderX += (roamer.X - _renderX) * follow;
            _renderY += (roamer.Y - _renderY) * follow;
        }
        try { window.Position = new Point((float)_renderX, (float)_renderY); } catch { }
        UpdateCursorLean(roamer);
        bool playing = roamer.Mood == PluginPetMood.Playful;
        _store.SetPluginPetMotion(roamer.View, playing, roamer.Mood);
        if (playing && !_lastPlaying) _store.OnPluginPetAntic();
        _lastPlaying = playing;
    }

    void UpdateCursorLean(DesktopPetRoamer roamer)
    {
        int lean = 0;
        try
        {
            if (GetCursorPos(out var cursor))
            {
                double scale = GetDpiScale();
                if (!(scale > 0)) scale = 1.0;
                double cx = roamer.X + PetWidth * 0.5;
                double cy = roamer.Y + PetHeight * 0.55;
                double dx = cursor.X / scale - cx;
                double dy = cursor.Y / scale - cy;
                double distance = Math.Sqrt(dx * dx + dy * dy);
                if (distance > 48 && distance < 480)
                {
                    if (dx < -36) lean = -1;
                    else if (dx > 36) lean = 1;
                }
            }
        }
        catch { lean = 0; }
        if (lean == _lastLean) return;
        _lastLean = lean;
        _store.SetPluginPetLean(lean);
    }

    internal void BeginUserPointer()
    {
        _userDragging = true;
        _resumeAtMs = Environment.TickCount64 + 60_000;
    }

    internal void EndUserPointer(bool moved, Point position, double releaseVx = 0, double releaseVy = 0)
    {
        _userDragging = false;
        long now = Environment.TickCount64;
        _lastTickMs = now;
        if (moved)
        {
            _renderX = position.X;
            _renderY = position.Y;
            _lastLean = 0;
            _store.SetPluginPetLean(0);
            if (_roamer is { } roamer)
            {
                roamer.PlaceAt(position.X, position.Y);
                roamer.Throw(releaseVx, releaseVy);
            }
            _store.SavePluginPetPosition(position.X, position.Y);
            _resumeAtMs = now + 250;
            _lastPlaying = false;
        }
        else
        {
            _roamer?.Startle();
            _lastPlaying = true;
            _resumeAtMs = now + 1400;
        }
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

/// <summary>Big-fat-fish mascot + speech bubble UI shared by the real pet window and preview screenshots.</summary>
public sealed partial class PluginPetView : Component
{
    readonly AwamStore _store;
    readonly PluginPetHost? _host;
    readonly Window? _window;
    bool _pointerDown;
    bool _dragMoved;
    Point _dragStartPointer;
    Point _dragStartWindow;
    double _dragVx;
    double _dragVy;
    float _dragLastScreenX;
    float _dragLastScreenY;
    long _dragLastMoveMs;

    /// <summary>
    /// Computes the next window origin from the current origin, the pointer's window-local position,
    /// and the local grab offset captured at pointer-down. Because local coordinates are always
    /// relative to the already-moved window, applying the grab delta to the current origin is stable;
    /// applying it to the original origin would make a stationary pointer oscillate every frame.
    /// </summary>
    internal static Point ComputeDragWindowPosition(Point currentWindowPosition, Point localPointer, Point grabOffset) =>
        new(currentWindowPosition.X + localPointer.X - grabOffset.X,
            currentWindowPosition.Y + localPointer.Y - grabOffset.Y);

    public PluginPetView(AwamStore store, PluginPetHost? host = null, Window? window = null)
    {
        _store = store;
        _host = host;
        _window = window;
    }

    protected override string? GlobalStyleSheet => PluginPetStyles.Css;

    protected override Node Build()
    {
        bool light = _store.IsLight.Value;
        _ = _store.PluginVersion.Value;
        bool busy = _store.PluginAnalysisBusy.Value;
        bool unread = _store.PluginPetUnread.Value;
        bool playing = _store.PluginPetPlaying.Value;
        var pose = _store.PluginPetPose.Value;
        var mood = _store.PluginPetMoodState.Value;
        int lean = _store.PluginPetLean.Value;
        bool dragging = _store.PluginPetDragging.Value;
        bool menuOpen = _store.PluginPetMenuOpen.Value;
        bool showBubble = _store.PluginPetBubbleVisible.Value;
        string? reaction = _store.PluginPetReaction.Value;
        bool poked = reaction is not null;
        string speech = _store.PluginPetSpeech.Value ?? Loc.T("主人好～我会在桌面自由游动，点我就能打开主页面，点气泡查看分析报告哦～");
        string busyText = Loc.T("后台分析中…");
        string bubbleHint = busy ? Loc.T("后台静默分析中") : unread ? Loc.T("NEW · 点击查看分析") : Loc.T("点击气泡打开配件页");
        var clip = PluginPetAnims.ResolveClip(dragging, poked, busy, playing, mood, pose);
        string customPath = _store.PluginPetCustomPath.Value;
        var customSource = PluginPetCustomPets.Source(clip, customPath);
        bool usingCustom = customSource is not null;
        var artSource = customSource ?? PluginPetAnims.Source(clip);
        bool mirrored = !usingCustom && PluginPetAnims.IsMirrored(clip, pose);
        bool walking = !poked && !playing && !busy && mood == PluginPetMood.Swim;
        string motionClass = poked ? " is-poked" : playing ? " is-playing" : walking ? " is-walking" : " is-idle";
        bool showUnreadBadge = unread && !showBubble;
        bool showBusyPill = busy && !showBubble && !unread;

        var bubble = new Div
        {
            Id = "plugin-pet-bubble",
            Class = (ClassValue)("plugin-pet-bubble" + (unread ? " has-unread" : "") + (busy ? " is-busy" : "")),
            OnPointerDown = e =>
            {
                e.StopPropagation();
                if (e.Button == PointerButtons.Right) _store.OpenPluginPetMenu();
            },
            OnPointerUp = e => e.StopPropagation(),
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
                        new Text(Loc.T("大肥鱼看板娘")) { Class = (ClassValue)"plugin-pet-bubble-hint" },
                        new Text(bubbleHint) { Class = (ClassValue)"plugin-pet-bubble-hint" },
                    ],
                },
            ],
        };

        var bubbleWrap = new Div
        {
            Id = "plugin-pet-bubble-wrap",
            Class = (ClassValue)("plugin-pet-bubble-wrap" + (unread ? " has-unread" : "") + (busy ? " is-busy" : "")),
            Children =
            [
                bubble,
                new Div { Id = "plugin-pet-bubble-tail", Class = (ClassValue)"plugin-pet-bubble-tail" },
            ],
        };

        var avatarContent = new NodeList
        {
            new Div
            {
                Class = (ClassValue)("plugin-pet-art" + (mirrored ? " is-mirrored" : "")),
                Children =
                [
                    new Image
                    {
                        Class = (ClassValue)"plugin-pet-sprite",
                        Source = artSource,
                        Width = PluginPetAnims.CellWidth,
                        Height = PluginPetAnims.CellHeight,
                        Alt = Loc.T("Awam 大肥鱼看板娘"),
                    },
                ],
            },
        };
        if (showUnreadBadge)
        {
            avatarContent.Add(new Div
            {
                Id = "plugin-pet-unread-badge",
                Class = (ClassValue)"plugin-pet-badge",
                OnPointerDown = e => e.StopPropagation(),
                OnClick = e =>
                {
                    e.StopPropagation();
                    _store.OpenPluginAnalysis();
                },
                Children =
                [
                    new Icon(UiIcons.Sparkles) { Size = "13px" },
                    new Text(Loc.T("有新的分析报告")) { Class = (ClassValue)"plugin-pet-badge-text" },
                ],
            });
        }
        var avatarChildren = new NodeList
        {
            new Div
            {
                Id = "plugin-pet-avatar",
                Class = (ClassValue)"plugin-pet-avatar",
                Children = avatarContent,
            },
        };
        if (playing && !poked)
        {
            avatarChildren.Add(new Div
            {
                Id = "plugin-pet-play",
                Class = (ClassValue)"plugin-pet-play-effects",
                Children =
                [
                    new Div { Class = (ClassValue)"plugin-pet-play-particle q1" },
                    new Div { Class = (ClassValue)"plugin-pet-play-particle q2" },
                    new Div { Class = (ClassValue)"plugin-pet-play-particle q3" },
                ],
            });
        }
        if (poked)
        {
            avatarChildren.Add(new Div
            {
                Id = "plugin-pet-effect",
                Class = (ClassValue)"plugin-pet-effect",
                Children =
                [
                    new Div { Class = (ClassValue)"plugin-pet-particle p1" },
                    new Div { Class = (ClassValue)"plugin-pet-particle p2" },
                    new Div { Class = (ClassValue)"plugin-pet-particle p3" },
                    new Div { Class = (ClassValue)"plugin-pet-particle p4" },
                    new Icon(UiIcons.Sparkles) { Size = "18px", Class = (ClassValue)"plugin-pet-effect-icon" },
                ],
            });
        }
        if (showBusyPill)
        {
            avatarChildren.Add(new Div
            {
                Id = "plugin-pet-status",
                Class = (ClassValue)"plugin-pet-status busy",
                Children =
                [
                    new Div { Class = (ClassValue)"plugin-pet-status-dot" },
                    new Text(busyText) { Class = (ClassValue)"plugin-pet-status-text" },
                ],
            });
        }

        var stageChildren = new NodeList();
        if (showBubble) stageChildren.Add(bubbleWrap);
        stageChildren.Add(new Div
        {
            Id = "plugin-pet-avatar-wrap",
            Class = (ClassValue)"plugin-pet-avatar-wrap",
            Children = avatarChildren,
        });
        if (menuOpen)
        {
            stageChildren.Add(new Div
            {
                Id = "plugin-pet-menu",
                Class = (ClassValue)"plugin-pet-menu",
                OnPointerDown = e => e.StopPropagation(),
                OnClick = e => e.StopPropagation(),
                Children =
                [
                    MenuItem("plugin-pet-menu-main", Loc.T("打开主页面"), UiIcons.AppWindow, () => _store.OpenMainFromPetMenu()),
                    MenuItem("plugin-pet-menu-dismiss", Loc.T("本次退出"), UiIcons.Close, () => _store.DismissPluginPetForSession()),
                    MenuItem("plugin-pet-menu-close", Loc.T("关闭桌宠"), UiIcons.Power, () => _store.ClosePluginPetFromMenu(), " danger"),
                    new Div { Class = (ClassValue)"plugin-pet-menu-sep" },
                    MenuItem("plugin-pet-menu-plugins", Loc.T("配件设置"), UiIcons.Settings, () => _store.OpenPluginSettingsFromPetMenu()),
                ],
            });
        }

        return Provide(_store, new Div
        {
            Id = "plugin-pet-view",
            Class = (ClassValue)("plugin-pet-view" + (light ? " theme-light" : "") + motionClass
                + (lean < 0 ? " lean-left" : lean > 0 ? " lean-right" : "")),
            OnPointerEnter = _ => _store.SetPluginPetHovered(true),
            OnPointerLeave = _ => _store.SetPluginPetHovered(false),
            OnPointerDown = e =>
            {
                if (e.Button == PointerButtons.Right)
                {
                    e.StopPropagation();
                    _store.OpenPluginPetMenu();
                    return;
                }
                if (e.Button != PointerButtons.Left) return;
                if (_store.PluginPetMenuOpen.Peek())
                {
                    _store.ClosePluginPetMenu();
                    return;
                }
                _pointerDown = true;
                _dragMoved = false;
                _dragStartPointer = e.Position;
                _dragVx = 0;
                _dragVy = 0;
                _dragLastMoveMs = Environment.TickCount64;
                if (_window is not null)
                {
                    _dragStartWindow = _window.Position;
                    // Track the pointer in screen space (window origin + local point) so moving the window
                    // never feeds back into the next local PointerMove coordinate and causes jitter.
                    _dragLastScreenX = _dragStartWindow.X + _dragStartPointer.X;
                    _dragLastScreenY = _dragStartWindow.Y + _dragStartPointer.Y;
                    _host?.BeginUserPointer();
                }
            },
            OnPointerMove = e =>
            {
                if (!_pointerDown || _window is null) return;
                Point currentWindow = _window.Position;
                float screenX = currentWindow.X + e.Position.X;
                float screenY = currentWindow.Y + e.Position.Y;
                long now = Environment.TickCount64;
                long elapsed = now - _dragLastMoveMs;
                float moveX = screenX - _dragLastScreenX;
                float moveY = screenY - _dragLastScreenY;
                if (elapsed > 0 && elapsed < 200 && (Math.Abs(moveX) > 0.01 || Math.Abs(moveY) > 0.01))
                {
                    _dragVx = _dragVx * 0.45 + (moveX / (elapsed / 1000.0)) * 0.55;
                    _dragVy = _dragVy * 0.45 + (moveY / (elapsed / 1000.0)) * 0.55;
                    _dragLastMoveMs = now;
                }
                _dragLastScreenX = screenX;
                _dragLastScreenY = screenY;
                // Grab-offset target: current window origin + (local pointer - local grab point).
                // Because local coordinates are relative to the already-moved window, applying the delta
                // to the current origin is stable; using the original origin here would oscillate.
                float dx = e.Position.X - _dragStartPointer.X;
                float dy = e.Position.Y - _dragStartPointer.Y;
                if (!_dragMoved && (Math.Abs(dx) > 4 || Math.Abs(dy) > 4))
                {
                    _dragMoved = true;
                    _store.SetPluginPetDragging(true);
                }
                if (_dragMoved)
                {
                    try { _window.Position = ComputeDragWindowPosition(currentWindow, e.Position, _dragStartPointer); } catch { }
                }
            },
            OnPointerUp = e =>
            {
                if (!_pointerDown) return;
                _pointerDown = false;
                _store.SetPluginPetDragging(false);
                if (_window is not null && _dragMoved)
                {
                    // Only throw when motion was recent; stopping before release should simply drop in place.
                    bool recent = Environment.TickCount64 - _dragLastMoveMs < 140;
                    _host?.EndUserPointer(true, _window.Position, recent ? _dragVx : 0, recent ? _dragVy : 0);
                    return;
                }
                _host?.EndUserPointer(false, default);
                _store.PokePluginPet();
            },
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"plugin-pet-stage",
                    Children = stageChildren,
                },
            ],
        });
    }

    static Div MenuItem(string id, string label, AwAUI.Svg.SvgDocument icon, Action action, string extraClass = "")
    {
        var item = new Div
        {
            Id = id,
            Class = (ClassValue)("plugin-pet-menu-item" + extraClass),
            OnPointerDown = e => e.StopPropagation(),
            OnClick = e =>
            {
                e.StopPropagation();
                action();
            },
            Children =
            [
                new Icon(icon) { Size = "14px" },
                new Text(label) { Class = (ClassValue)"plugin-pet-menu-label" },
            ],
        };
        item.Attributes["role"] = "menuitem";
        return item;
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
