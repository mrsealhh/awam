using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Awam.Core;
using AwAUI;
using AwAUI.Graphics;
using AwAUI.Threading;
using AwAUI.Platform;

namespace Awam.App;

/// <summary>
/// Live taskbar notification-area status: a compact CPU-load bar icon (green/amber/red), a tooltip with basic
/// CPU / memory / GPU / disk / network readings, a hover card of those readings, and a right-click menu showing
/// the same readings plus show window, pause/resume, settings and exit.
/// </summary>
public sealed class TrayStatus : IDisposable
{
    readonly AwamStore _store;
    readonly IDispatcher? _dispatcher;
    readonly ITraySurface _surface;
    readonly double[] _recent = new double[5];
    IReadOnlyList<TrayMenuItemModel> _menuItems = Array.Empty<TrayMenuItemModel>();
    MonitorSnapshot _snapshot = MonitorSnapshot.Empty;
    bool _paused;
    bool _disposed;
    int _lastIconKey = int.MinValue;
    int _lastMenuKey = int.MinValue;
    string? _lastToolTip;
    bool _toolTipSet;

    public TrayStatus(AwamStore store, ITraySurface surface, IDispatcher? dispatcher)
    {
        _store = store;
        _surface = surface ?? throw new ArgumentNullException(nameof(surface));
        _dispatcher = dispatcher;
        _surface.Clicked += OnTrayClicked;
        _surface.DoubleClicked += OnTrayClicked;
        _surface.HoverOpen += OnHoverOpen;
        _surface.HoverClose += OnHoverClose;
        if (_surface is IGlobalHotkeySurface hotkey) hotkey.HotkeyPressed += OnHotkeyPressed;
        _snapshot = store.Snapshot.Peek();
        _paused = store.Paused.Peek();
        if (!_snapshot.IsEmpty)
        {
            double load = Math.Clamp(_snapshot.CpuPercent / 100.0, 0, 1);
            Array.Fill(_recent, load);
        }
        ApplyVisual();
    }

    public ITraySurface Surface => _surface;
    public IReadOnlyList<TrayMenuItemModel> MenuItems => _menuItems;
    public MonitorSnapshot CurrentSnapshot => _snapshot;
    public string? CurrentToolTip => _lastToolTip;
    public bool IsDisposed => _disposed;

    public TrayMenuItemModel? FindMenuItem(string textPrefix)
    {
        for (int i = 0; i < _menuItems.Count; i++)
        {
            var item = _menuItems[i];
            if (!item.IsSeparator && item.Text.StartsWith(textPrefix, StringComparison.Ordinal)) return item;
        }
        return null;
    }

    void OnTrayClicked() => _store.ShowMainWindow();

    void OnHotkeyPressed()
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.Post(OnHotkeyPressed);
            return;
        }
        if (!_disposed) _store.ToggleMainWindowVisibility();
    }

    void OnHoverOpen(TrayAnchor anchor)
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            var copy = anchor;
            _dispatcher.Post(() => OnHoverOpen(copy));
            return;
        }
        if (!_disposed) _store.ShowTrayCard(anchor);
    }

    void OnHoverClose()
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.Post(OnHoverClose);
            return;
        }
        if (!_disposed) _store.HideTrayCard();
    }

    /// <summary>Feed a new monitor snapshot; safe to call from the sampling thread.</summary>
    public void Update(MonitorSnapshot snapshot)
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            var copy = snapshot;
            _dispatcher.Post(() => Update(copy));
            return;
        }
        if (_disposed) return;
        bool hadSample = !_snapshot.IsEmpty;
        _snapshot = snapshot;
        if (!snapshot.IsEmpty)
        {
            double load = Math.Clamp(snapshot.CpuPercent / 100.0, 0, 1);
            if (!hadSample) Array.Fill(_recent, load);
            else
            {
                Array.Copy(_recent, 1, _recent, 0, _recent.Length - 1);
                _recent[^1] = load;
            }
        }
        ApplyVisual();
    }

    /// <summary>Refresh menu labels and tooltips after language / pause / interval state changes (UI thread).</summary>
    public void RefreshState(bool paused)
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.Post(() => RefreshState(paused));
            return;
        }
        if (_disposed) return;
        _paused = paused;
        ApplyVisual();
    }

    void ApplyVisual()
    {
        if (_disposed) return;
        var s = _snapshot;
        bool empty = s.IsEmpty;
        double cpu = empty ? 0 : Math.Clamp(s.CpuPercent, 0, 100);
        double mem = empty ? 0 : Math.Clamp(s.MemoryPercent, 0, 100);
        string gpu = !empty && s.GpuAvailable ? Formatting.PercentWhole(s.GpuPercent) : "—";
        string pauseTag = _paused ? Loc.T("（已暂停）") : "";
        List<AppMemorySummary> topApps = empty ? [] : ProcessViewLogic.TopApplicationsByMemory(s, 3);

        string toolTip;
        var items = new List<TrayMenuItemModel>(11)
        {
            new(Loc.T("显示主窗口"), true, false, () => _store.ShowMainWindow(), Icon: "window"),
            new("", false, true),
        };
        if (OperatingSystem.IsMacOS())
            items.Insert(0, new(Loc.T("显示趋势图"), true, false, () => _store.ShowTrayCard(default), Icon: "chart"));
        if (empty)
        {
            toolTip = _paused ? Loc.T("Awam · 采样已暂停") : Loc.T("Awam · 正在等待采样数据…");
            items.Add(new(Loc.T("正在等待采样数据…"), false, Icon: "wait"));
            items.Add(new(Loc.T("内存 —"), false, Icon: "memory"));
            items.Add(new(Loc.T("磁盘 —"), false, Icon: "disk"));
            items.Add(new(Loc.T("网络 —"), false, Icon: "network"));
        }
        else
        {
            toolTip = Loc.F(
                "Awam{0} · CPU {1} · 内存 {2} · GPU {3} · 磁盘 ↓{4} ↑{5} · 网络 ↓{6} ↑{7}",
                pauseTag,
                Formatting.PercentWhole(cpu),
                Formatting.PercentWhole(mem),
                gpu,
                Formatting.Rate(s.DiskReadBytesPerSec),
                Formatting.Rate(s.DiskWriteBytesPerSec),
                Formatting.Rate(s.NetRecvBytesPerSec),
                Formatting.Rate(s.NetSendBytesPerSec));
            if (topApps.Count > 0)
                toolTip += "\n" + Loc.F("内存前三：{0}", string.Join(" · ", topApps.Select(FormatTopMemoryLabel)));
            items.Add(new(Loc.F("CPU {0}  ·  GPU {1}", Formatting.PercentWhole(cpu), gpu), false, Icon: "cpu"));
            items.Add(new(Loc.F("内存 {0} ({1} / {2})", Formatting.PercentWhole(mem), Formatting.Bytes(s.MemoryUsedBytes), Formatting.Bytes(s.MemoryTotalBytes)), false, Icon: "memory"));
            items.Add(new(Loc.F("磁盘  读取 {0} · 写入 {1}", Formatting.Rate(s.DiskReadBytesPerSec), Formatting.Rate(s.DiskWriteBytesPerSec)), false, Icon: "disk"));
            items.Add(new(Loc.F("网络  ↓ {0} · ↑ {1}", Formatting.Rate(s.NetRecvBytesPerSec), Formatting.Rate(s.NetSendBytesPerSec)), false, Icon: "network"));
            if (topApps.Count > 0)
            {
                string section = Loc.T("内存占用前 3");
                for (int i = 0; i < topApps.Count; i++)
                {
                    var app = topApps[i];
                    items.Add(new TrayMenuItemModel(
                        $"{i + 1}. {app.Name} · {Formatting.Bytes(app.MemoryBytes)}",
                        false,
                        Icon: "memory",
                        Section: section,
                        Compact: true));
                }
            }
        }
        items.Add(new("", false, true));
        items.Add(new(_paused ? Loc.T("继续采样") : Loc.T("暂停采样"), true, false, () => _store.SetPaused(!_store.Paused.Peek()), Icon: _paused ? "play" : "pause"));
        items.Add(new(Loc.T("设置..."), true, false, () => _store.ShowSettingsFromTray(), Icon: "settings"));
        items.Add(new("", false, true));
        items.Add(new(Loc.T("退出 Awam"), true, false, () => _store.ExitFromTray(), IsDanger: true, Icon: "power"));

        if (!_toolTipSet || !string.Equals(toolTip, _lastToolTip, StringComparison.Ordinal))
        {
            _lastToolTip = toolTip;
            _toolTipSet = true;
            _surface.SetToolTip(toolTip);
        }
        var menuKey = MenuSignature(items);
        if (menuKey != _lastMenuKey)
        {
            _lastMenuKey = menuKey;
            _menuItems = items;
            _store.TrayMenuItems.Value = items;
            _surface.SetMenu(items);
        }

        int key = _paused ? 1 : 0;
        for (int i = 0; i < _recent.Length; i++) key = key * 101 + (int)Math.Round(_recent[i] * 100.0);
        if (key != _lastIconKey)
        {
            _lastIconKey = key;
            _surface.SetIcon(TrayIconRenderer.Render(TrayIconRenderer.SystemSmallIconSize(), _recent, _paused));
        }
    }

    static string FormatTopMemoryLabel(AppMemorySummary app) => $"{app.Name} {Formatting.Bytes(app.MemoryBytes)}";

    static int MenuSignature(List<TrayMenuItemModel> items)
    {
        unchecked
        {
            int hash = 17;
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                hash = hash * 31 + (item.IsSeparator ? 1 : 0);
                hash = hash * 31 + (item.IsEnabled ? 2 : 0);
                hash = hash * 31 + StringComparer.Ordinal.GetHashCode(item.Text);
            }
            return hash;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _surface.Clicked -= OnTrayClicked;
        _surface.DoubleClicked -= OnTrayClicked;
        _surface.HoverOpen -= OnHoverOpen;
        _surface.HoverClose -= OnHoverClose;
        if (_surface is IGlobalHotkeySurface hotkey) hotkey.HotkeyPressed -= OnHotkeyPressed;
        _surface.Dispose();
    }
}

/// <summary>
/// Renders the live tray glyph at the shell's small-icon size. The mark is a dark rounded tile with five (four at tiny
/// sizes) vertical load bars matching the app's green pulse identity; high/critical CPU uses amber/red, pause dims it.
/// </summary>
public static class TrayIconRenderer
{
    const int SmCxSmIcon = 49;
    const int SmCySmIcon = 50;

    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int nIndex);

    public static int SystemSmallIconSize()
    {
        if (!OperatingSystem.IsWindows()) return 36; // 18 pt at Retina scale
        int size = Math.Max(GetSystemMetrics(SmCxSmIcon), GetSystemMetrics(SmCySmIcon));
        return Math.Clamp(size <= 0 ? 24 : size, 16, 64);
    }

    struct ColorF
    {
        public double R, G, B, A;
        public ColorF(double r, double g, double b, double a = 1) { R = r; G = g; B = b; A = a; }
    }

    static double RoundedCoverage(double x, double y, double left, double top, double right, double bottom, double radius)
    {
        double hw = (right - left) * 0.5, hh = (bottom - top) * 0.5;
        radius = Math.Min(radius, Math.Min(hw, hh));
        double qx = Math.Abs(x - (left + hw)) - (hw - radius);
        double qy = Math.Abs(y - (top + hh)) - (hh - radius);
        double outside = Math.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0));
        double distance = outside + Math.Min(Math.Max(qx, qy), 0) - radius;
        return Math.Clamp(0.5 - distance, 0, 1);
    }

    public static Bitmap Render(int size, ReadOnlySpan<double> loads, bool paused)
    {
        size = Math.Clamp(size, 12, 64);
        const int ss = 4;
        byte[] rgba = new byte[size * size * 4];
        double margin = size * 0.035;
        double radius = size * 0.22;
        double border = Math.Max(1.0, size * 0.055);
        int barCount = size < 22 ? 4 : 5;
        int barW = Math.Max(2, (int)Math.Round(size * 0.085));
        int gap = Math.Max(1, (int)Math.Round(size * 0.052));
        int totalW = barCount * barW + (barCount - 1) * gap;
        int left = (size - totalW) / 2;
        double baseline = size * 0.80;
        double maxH = size * 0.54;
        double minH = Math.Max(2, size * 0.14);

        for (int py = 0; py < size; py++)
        {
            for (int px = 0; px < size; px++)
            {
                double sr = 0, sg = 0, sb = 0, sa = 0;
                for (int sy = 0; sy < ss; sy++)
                {
                    for (int sx = 0; sx < ss; sx++)
                    {
                        double x = px + (sx + 0.5) / ss;
                        double y = py + (sy + 0.5) / ss;
                        double ar = 0, ag = 0, ab = 0, aa = 0;
                        void Blend(ColorF c, double alpha)
                        {
                            if (alpha <= 0) return;
                            double a = Math.Clamp(alpha, 0, 1);
                            ar = c.R * a + ar * (1 - a);
                            ag = c.G * a + ag * (1 - a);
                            ab = c.B * a + ab * (1 - a);
                            aa = a + aa * (1 - a);
                        }
                        double outer = RoundedCoverage(x, y, margin, margin, size - margin, size - margin, radius);
                        double inner = RoundedCoverage(x, y, margin + border, margin + border, size - margin - border, size - margin - border, Math.Max(1, radius - border));
                        Blend(new ColorF(0.18, 0.82, 0.68), outer - inner);
                        double t = Math.Clamp((x + y) / (2.0 * size), 0, 1);
                        Blend(new ColorF(0.075 + 0.035 * (1 - t), 0.36 + 0.16 * (1 - t), 0.32 + 0.10 * (1 - t)), inner);
                        for (int i = 0; i < barCount; i++)
                        {
                            int recentIndex = Math.Clamp(loads.Length - barCount + i, 0, Math.Max(0, loads.Length - 1));
                            double load = loads.Length > 0 ? Math.Clamp(loads[recentIndex], 0, 1) : 0;
                            double h = minH + load * (maxH - minH);
                            double bx = left + i * (barW + gap);
                            double by = baseline - h;
                            double cov = RoundedCoverage(x, y, bx, by, bx + barW, baseline, barW * 0.5);
                            if (cov <= 0) continue;
                            ColorF c;
                            if (paused) c = new ColorF(0.56, 0.65, 0.67);
                            else if (load >= 0.9) c = new ColorF(1.0, 0.38, 0.38);
                            else if (load >= 0.7) c = new ColorF(0.96, 0.70, 0.28);
                            else c = i == barCount - 1 ? new ColorF(0.72, 0.98, 0.88) : new ColorF(0.26, 0.88, 0.69);
                            Blend(c, cov);
                        }
                        sr += ar; sg += ag; sb += ab; sa += aa;
                    }
                }
                double inv = 1.0 / (ss * ss);
                sr *= inv; sg *= inv; sb *= inv; sa *= inv;
                int o = (py * size + px) * 4;
                if (sa > 0.0001)
                {
                    rgba[o] = (byte)Math.Clamp(Math.Round(sr / sa * 255), 0, 255);
                    rgba[o + 1] = (byte)Math.Clamp(Math.Round(sg / sa * 255), 0, 255);
                    rgba[o + 2] = (byte)Math.Clamp(Math.Round(sb / sa * 255), 0, 255);
                    rgba[o + 3] = (byte)Math.Clamp(Math.Round(sa * 255), 0, 255);
                }
            }
        }
        return Bitmap.FromRgbaUnpremultiplied(rgba, new PixelSize(size, size));
    }
}
