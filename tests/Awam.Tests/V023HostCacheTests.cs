using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI;
using AwAUI.Graphics;
using AwAUI.Render;
using AwAUI.UI;

namespace Awam.Tests;

public class V023HostCacheTests
{
    [Fact]
    public void ChartPaintCache_ClearReleasesRasterBuffer_AndRedrawsCleanly()
    {
        using var cache = new ChartPaintCache(8 << 20);
        var plot = new Rect(3, 5, 900, 50);
        var stroke = new Stroke(2, StrokeCap.Round, StrokeJoin.Round);
        long[] times = [0, 997, 2006, 3001];
        float[] values = [14, 55, 32, 27];
        DisplayList Draw(float shift)
        {
            var scroll = new ChartScroll(times[^1], 60_000, 1000, true) { SampleTimes = times };
            var geometry = cache.Series(0);
            Assert.True(geometry.Ensure(values, plot, 100, true, true, true, scroll));
            using var dc = new DrawingContext();
            Assert.True(cache.Raster!.TryDraw(dc, geometry, plot, ChartPalette.Dark.Cpu, stroke, shift, 1, scroll, 0.3f, 0));
            return Assert.Single(dc.Finish().Resources.OfType<DisplayList>());
        }

        var first = Draw(-12.3f);
        Assert.True(cache.HasBuffer);
        Assert.True(cache.Raster!.HasBuffer);
        Assert.True(cache.BufferBytes > 0L);
        Assert.Equal(cache.BufferBytes, cache.Raster!.BufferBytes);
        Assert.True(cache.HasCachedState);

        cache.Clear();
        Assert.False(cache.HasBuffer);
        Assert.False(cache.Raster!.HasBuffer);
        Assert.Equal(0L, cache.BufferBytes);
        Assert.Equal(0L, cache.Raster!.BufferBytes);
        Assert.False(cache.HasCachedState);

        var rebuilt = Draw(-3.7f);
        Assert.NotSame(first, rebuilt);
        Assert.True(cache.HasBuffer);
        Assert.True(cache.Raster!.BufferBytes > 0L);

        cache.Dispose();
        Assert.False(cache.HasBuffer);
        Assert.False(cache.Raster!.HasBuffer);
        Assert.Equal(0L, cache.BufferBytes);
    }

    [Fact]
    public void ChartPaintCache_ClearResetsGridAndSeriesGeometry()
    {
        using var cache = new ChartPaintCache();
        var geometry = cache.Series(0);
        var plot = new Rect(0, 0, 100, 50);
        var grid = cache.Grid(plot, ChartPalette.Dark);
        Assert.True(cache.HasCachedState);

        cache.Clear();
        Assert.False(cache.HasCachedState);
        Assert.NotSame(geometry, cache.Series(0));
        Assert.NotSame(grid, cache.Grid(plot, ChartPalette.Dark));
    }

    [Fact]
    public void TrayCardHost_ShowHideShowClose_RecreatesWindowAndKeepsPermanentClose()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var windows = new List<FakeTrayCardWindow>();
        var host = new TrayCardHost(store, () =>
        {
            var window = new FakeTrayCardWindow();
            windows.Add(window);
            return window;
        });
        var anchor = new TrayAnchor(2400, 8, 2424, 32);

        host.ShowAt(anchor);
        var first = Assert.Single(windows);
        Assert.True(first.IsVisible);
        Assert.True(host.IsVisible);
        Assert.True(host.HasWindow);
        Assert.NotNull(first.Content);
        if (!OperatingSystem.IsMacOS()) Assert.IsType<TrayCardWindowRoot>(first.Content);
        Assert.Equal(1, host.WindowGeneration);

        host.ShowAt(anchor);
        Assert.Single(windows);
        Assert.Same(first, windows[0]);

        host.Hide();
        Assert.True(first.IsClosed);
        Assert.False(first.IsVisible);
        Assert.Equal(1, first.HideCount);
        Assert.False(host.IsVisible);
        Assert.False(host.HasWindow);
        Assert.False(host.IsClosed);

        host.ShowAt(anchor);
        Assert.Equal(2, windows.Count);
        var second = windows[1];
        Assert.NotSame(first, second);
        Assert.True(second.IsVisible);
        Assert.True(host.IsVisible);
        Assert.Equal(2, host.WindowGeneration);
        Assert.NotNull(second.Content);
        if (!OperatingSystem.IsMacOS()) Assert.IsType<TrayCardWindowRoot>(second.Content);

        // An external close is observed as state loss and the next show recreates the window.
        second.Close();
        Assert.False(host.HasWindow);
        Assert.False(host.IsVisible);
        host.ShowAt(anchor);
        Assert.Equal(3, windows.Count);
        var third = windows[2];
        Assert.True(third.IsVisible);
        Assert.Equal(3, host.WindowGeneration);

        host.CloseWindow();
        Assert.True(host.IsClosed);
        Assert.True(third.IsClosed);
        Assert.False(host.IsVisible);
        Assert.False(host.HasWindow);

        host.ShowAt(anchor);
        Assert.Equal(3, windows.Count);
        Assert.False(host.IsVisible);
        host.CloseWindow();
        host.Hide();
        Assert.False(host.IsVisible);
    }

    [Fact]
    public void DesktopWidgetHost_HideClosesWindow_HideAndShowRecreate_CloseIsPermanent()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var windows = new List<FakeDesktopWidgetWindow>();
        var host = new DesktopWidgetHost(store, () =>
        {
            var window = new FakeDesktopWidgetWindow();
            windows.Add(window);
            return window;
        });

        store.ShowDesktopWidget.Value = true;
        host.ApplyVisibility();
        var first = Assert.Single(windows);
        Assert.True(first.IsVisible);
        Assert.True(host.IsVisible);
        Assert.True(host.HasWindow);
        Assert.IsType<DesktopWidgetRoot>(first.Content);
        Assert.Equal(1, host.WindowGeneration);

        host.ApplyVisibility();
        Assert.Single(windows);

        store.ShowDesktopWidget.Value = false;
        host.ApplyVisibility();
        Assert.True(first.IsClosed);
        Assert.False(first.IsVisible);
        Assert.Equal(1, first.HideCount);
        Assert.False(host.IsVisible);
        Assert.False(host.HasWindow);
        Assert.False(host.IsClosed);

        store.ShowDesktopWidget.Value = true;
        host.ApplyVisibility();
        Assert.Equal(2, windows.Count);
        var second = windows[1];
        Assert.NotSame(first, second);
        Assert.True(second.IsVisible);
        Assert.True(host.IsVisible);
        Assert.Equal(2, host.WindowGeneration);
        Assert.IsType<DesktopWidgetRoot>(second.Content);

        host.CloseWindow();
        Assert.True(host.IsClosed);
        Assert.True(second.IsClosed);
        Assert.False(host.IsVisible);
        Assert.False(host.HasWindow);

        host.ApplyVisibility();
        Assert.Equal(2, windows.Count);
        Assert.False(host.IsVisible);
        host.CloseWindow();
    }

    [Fact]
    public void PluginPetHost_HideAndClose_ReleaseBuiltInAndCustomArtworkCaches()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-pet-cache-" + Guid.NewGuid().ToString("N"));
        string src = Path.Combine(dir, "src");
        string root = Path.Combine(dir, "root");
        Directory.CreateDirectory(src);
        try
        {
            File.WriteAllBytes(Path.Combine(src, "custom.webp"), PluginPetAnims.EncodedBytes(PluginPetClip.Idle));
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            var host = new PluginPetHost(store);
            Assert.True(PluginPetCustomPets.TryImport(Path.Combine(src, "custom.webp"), out string imported, out string error, root), error);

            Assert.NotNull(PluginPetAnims.Source(PluginPetClip.Idle));
            Assert.NotNull(PluginPetCustomPets.Source(PluginPetClip.Idle, imported));
            Assert.True(PluginPetAnims.CachedClipCount > 0);
            Assert.True(PluginPetCustomPets.CachedCount > 0);

            // Pet is inactive in the store: ApplyVisibility takes HideCore and releases artwork caches.
            host.ApplyVisibility();
            Assert.Equal(0, PluginPetAnims.CachedClipCount);
            Assert.Equal(0, PluginPetCustomPets.CachedCount);

            Assert.NotNull(PluginPetAnims.Source(PluginPetClip.Walk));
            Assert.NotNull(PluginPetCustomPets.Source(PluginPetClip.Walk, imported));
            Assert.True(PluginPetAnims.CachedClipCount > 0);
            Assert.True(PluginPetCustomPets.CachedCount > 0);

            host.CloseWindow();
            Assert.Equal(0, PluginPetAnims.CachedClipCount);
            Assert.Equal(0, PluginPetCustomPets.CachedCount);
            Assert.False(host.IsVisible);

            // CloseWindow permanently disables this host; reactivation stays hidden and does not keep caches alive.
            host.ApplyVisibility();
            Assert.False(host.IsVisible);
            Assert.Equal(0, PluginPetCustomPets.CachedCount);
            host.CloseWindow();
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void TrayCardPreview_StillRendersWithActivePreviewPath()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 4, trayCard: true);
        Assert.Equal(0, session.ErrorCount);
        Assert.NotNull(session.Window.Framebuffer);
    }

    sealed class FakeTrayCardWindow : ITrayCardWindow
    {
        public Node? Content { get; set; }
        public Point Position { get; set; }
        public bool Topmost { get; set; }
        public bool IsVisible { get; private set; }
        public bool IsClosed { get; private set; }
        public int HideCount { get; private set; }
        public event Action<ITrayCardWindow>? Closed;

        public void Show()
        {
            if (IsClosed) throw new InvalidOperationException("closed");
            IsVisible = true;
        }

        public void Hide()
        {
            HideCount++;
            IsVisible = false;
        }

        public void Close()
        {
            if (IsClosed) return;
            IsClosed = true;
            IsVisible = false;
            Closed?.Invoke(this);
        }

        public void ApplyCorners() { }
    }

    sealed class FakeDesktopWidgetWindow : IDesktopWidgetWindow
    {
        Point _position;
        public Node? Content { get; set; }
        public Point Position
        {
            get => _position;
            set
            {
                if (_position.X == value.X && _position.Y == value.Y) return;
                _position = value;
                PositionChanged?.Invoke(this);
            }
        }
        public bool Topmost { get; set; }
        public bool IsVisible { get; private set; }
        public bool IsClosed { get; private set; }
        public int HideCount { get; private set; }
        public Window? PhysicalWindow => null;
        public event Action<IDesktopWidgetWindow>? PositionChanged;
        public event Action<IDesktopWidgetWindow>? Closed;

        public void Show()
        {
            if (IsClosed) throw new InvalidOperationException("closed");
            IsVisible = true;
        }

        public void Hide()
        {
            HideCount++;
            IsVisible = false;
        }

        public void Close()
        {
            if (IsClosed) return;
            IsClosed = true;
            IsVisible = false;
            Closed?.Invoke(this);
        }
    }
}
