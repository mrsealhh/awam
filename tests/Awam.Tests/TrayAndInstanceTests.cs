using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Awam.App;
using Awam.Core;
using AwAUI.Headless;
using AwAUI.Platform;

using SingleInstanceGuard = Awam.App.SingleInstanceGuard;

namespace Awam.Tests;

public class TrayAndInstanceTests
{
    [Fact]
    public void BackgroundSampling_RestoresUserIntervalAndHonorsOptOut()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.SetInterval(500);
        store.SetMainWindowBackground(true);
        Assert.Equal(5000d, store.Engine.Interval.TotalMilliseconds);
        Assert.Equal(500, store.IntervalMs.Peek());
        store.ShowTrayCard(default);
        Assert.Equal(500d, store.Engine.Interval.TotalMilliseconds);
        store.HideTrayCard();
        Assert.Equal(5000d, store.Engine.Interval.TotalMilliseconds);
        store.SetBackgroundLowPower(false);
        Assert.Equal(500d, store.Engine.Interval.TotalMilliseconds);
        store.SetBackgroundLowPower(true);
        store.SetInterval(2000);
        Assert.Equal(5000d, store.Engine.Interval.TotalMilliseconds);
        store.SetMainWindowBackground(false);
        Assert.Equal(2000d, store.Engine.Interval.TotalMilliseconds);
    }

    [Fact]
    public void SingleInstanceGuard_SecondInstanceSignalsOwner_AndReleaseAllowsNextOwner()
    {
        string id = "Awam.Tests.Instance." + Guid.NewGuid().ToString("N");
        var first = new SingleInstanceGuard(id);
        try
        {
            Assert.True(first.IsOwner);
            int activations = 0;
            first.StartListening(() => Interlocked.Increment(ref activations));

            bool secondOwned = true;
            var secondThread = new Thread(() =>
            {
                using var second = new SingleInstanceGuard(id);
                secondOwned = second.IsOwner;
            });
            secondThread.Start();
            Assert.True(secondThread.Join(4000));
            Assert.False(secondOwned);
            Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref activations) >= 1, 2500),
                "second instance did not signal the first instance listener");

            // A third launch also activates the owner, still without becoming owner itself.
            var thirdThread = new Thread(() =>
            {
                using var third = new SingleInstanceGuard(id);
                secondOwned = third.IsOwner;
            });
            thirdThread.Start();
            Assert.True(thirdThread.Join(4000));
            Assert.False(secondOwned);
            Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref activations) >= 2, 2500));

            first.Dispose();
            using var next = new SingleInstanceGuard(id);
            Assert.True(next.IsOwner);
        }
        finally
        {
            first.Dispose();
        }
    }

    [Fact]
    public void TrayStatus_ShowsBasicReadings_AndRightClickMenuActions()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            var platform = new HeadlessPlatform();
            store.AttachPlatform(platform);
            Assert.Single(platform.TrayIcons.Icons);
            var tray = platform.TrayIcons.Icons[0];
            var status = store.Tray;
            Assert.NotNull(status);
            Assert.NotNull(tray.Icon);
            Assert.NotNull(tray.Menu);
            Assert.Contains("CPU", tray.ToolTip);
            Assert.Contains("内存", tray.ToolTip);
            Assert.Contains("GPU", tray.ToolTip);
            Assert.Contains("磁盘", tray.ToolTip);
            Assert.Contains("网络", tray.ToolTip);

            var menuTexts = tray.Menu!.Items.Select(i => i.Text).ToList();
            Assert.Contains(menuTexts, t => t.StartsWith("CPU ", StringComparison.Ordinal));
            Assert.Contains(menuTexts, t => t.StartsWith("内存 ", StringComparison.Ordinal));
            Assert.Contains(menuTexts, t => t.StartsWith("磁盘", StringComparison.Ordinal));
            Assert.Contains(menuTexts, t => t.StartsWith("网络", StringComparison.Ordinal));
            Assert.Contains("显示主窗口", menuTexts);
            Assert.Contains("暂停采样", menuTexts);
            Assert.Contains("设置...", menuTexts);
            Assert.Contains("退出 Awam", menuTexts);

            // New snapshots update tooltip, menu info and the rendered icon.
            var beforeIcon = tray.Icon;
            status!.Update(new MonitorSnapshot
            {
                IsEmpty = false,
                Sequence = 99,
                CpuPercent = 87,
                MemoryPercent = 55,
                MemoryUsedBytes = 16L << 30,
                MemoryTotalBytes = 32L << 30,
                GpuAvailable = true,
                GpuPercent = 12,
                DiskReadBytesPerSec = 1024 * 1024,
                DiskWriteBytesPerSec = 512 * 1024,
                NetRecvBytesPerSec = 2048,
                NetSendBytesPerSec = 1024,
            });
            Assert.Contains("CPU 87%", tray.ToolTip);
            Assert.Contains("内存 55%", tray.ToolTip);
            Assert.Contains("GPU 12%", tray.ToolTip);
            Assert.Contains("磁盘 ↓1.0 MB/s ↑512.0 KB/s", tray.ToolTip);
            Assert.Contains("网络 ↓2.0 KB/s ↑1.0 KB/s", tray.ToolTip);
            Assert.NotSame(beforeIcon, tray.Icon);

            // Right-click menu: pause/resume, settings and show window; left click restores the window.
            status!.FindMenuItem("暂停采样")!.Action!.Invoke();
            Assert.True(store.Paused.Peek());
            Assert.Equal("继续采样", status.FindMenuItem("继续采样")!.Text);
            Assert.Contains("已暂停", tray.ToolTip);
            status.FindMenuItem("继续采样")!.Action!.Invoke();
            Assert.False(store.Paused.Peek());
            Assert.NotNull(status.FindMenuItem("暂停采样"));

            int beforeShow = store.ShowWindowRequests;
            status.FindMenuItem("显示主窗口")!.Action!.Invoke();
            Assert.True(store.ShowWindowRequests > beforeShow);
            tray.RaiseClick();
            Assert.True(store.ShowWindowRequests > beforeShow + 1);

            status.FindMenuItem("设置...")!.Action!.Invoke();
            Assert.Equal(AwamPage.Settings, store.Page.Peek());

            // Language switch refreshes tooltip and menu immediately.
            store.SetLanguage(AppLanguage.English);
            platform.RunFrame();
            Assert.Contains("Memory", tray.ToolTip);
            Assert.Contains(tray.Menu.Items, i => i.Text == "Show main window");
            Assert.Contains(tray.Menu.Items, i => i.Text == "Settings...");
            Assert.Contains(tray.Menu.Items, i => i.Text == "Exit Awam");

            store.Dispose();
            Assert.True(tray.IsDisposed);
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }

    [Fact]
    public void TrayHover_ShowsCardState_AndPlacementStaysInsideWorkArea()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var surface = new FakeTraySurface();
        store.AttachTraySurface(surface);
        var status = store.Tray;
        Assert.NotNull(status);
        Assert.NotNull(surface.LastIcon);
        Assert.Contains("CPU", surface.LastToolTip);
        Assert.NotNull(surface.LastMenu);

        Assert.False(store.TrayCardVisible.Peek());
        surface.RaiseHoverOpen(new TrayAnchor(2400, 8, 2424, 32));
        Assert.True(store.TrayCardVisible.Peek());
        surface.RaiseHoverClose();
        Assert.False(store.TrayCardVisible.Peek());

        int beforeShow = store.ShowWindowRequests;
        surface.RaiseClick();
        Assert.True(store.ShowWindowRequests > beforeShow);

        status!.FindMenuItem("暂停采样")!.Action!.Invoke();
        Assert.True(store.Paused.Peek());
        Assert.Contains("已暂停", surface.LastToolTip);
        status.FindMenuItem("继续采样")!.Action!.Invoke();
        Assert.False(store.Paused.Peek());

        surface.LastMenu!.First(i => i.Text == "设置...").Action!.Invoke();
        Assert.Equal(AwamPage.Settings, store.Page.Peek());

        store.Dispose();
        Assert.True(surface.Disposed);

        // 125% scaling, top taskbar: card is clamped inside the logical work area (not clipped off-screen).
        var work = new TrayCardHost.Rect { Left = 0, Top = 50, Right = 2560, Bottom = 1440 };
        var posTop = TrayCardHost.ComputePlacement(new TrayAnchor(2460, 8, 2484, 32), work, 1.25, TrayCardHost.CardWidth, TrayCardHost.CardHeight);
        Assert.True(posTop.X >= 6.4 && posTop.X + TrayCardHost.CardWidth <= 2048 - 6.4);
        Assert.True(posTop.Y >= 50 / 1.25 + 6.4);
        Assert.True(posTop.Y + TrayCardHost.CardHeight <= 1440 / 1.25 - 6.4);
    }

    [Fact]
    public void TrayStatus_ShowsTopThreeMemoryApps_InTooltipAndRightClickMenu()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            var surface = new FakeTraySurface();
            store.AttachTraySurface(surface);
            var status = store.Tray;
            Assert.NotNull(status);
            var top = ProcessViewLogic.TopApplicationsByMemory(store.Snapshot.Peek(), 3);
            Assert.Equal(3, top.Count);
            Assert.Contains("内存前三：", surface.LastToolTip);
            Assert.Contains(top[0].Name, surface.LastToolTip);
            Assert.Contains(Formatting.Bytes(top[0].MemoryBytes), surface.LastToolTip);

            var menu = surface.LastMenu!;
            var sections = TrayMenuLayout.Build(menu);
            var topSection = sections.Single(s => s.IsMetrics && s.Title == Loc.T("内存占用前 3"));
            Assert.Equal(3, topSection.Entries.Count);
            Assert.All(topSection.Entries, e => Assert.True(e.Item.Compact));
            for (int i = 0; i < 3; i++)
            {
                var text = topSection.Entries[i].Item.Text;
                Assert.Contains(top[i].Name, text);
                Assert.Contains(Formatting.Bytes(top[i].MemoryBytes), text);
            }
            // Compact rows keep the popup height bounded.
            var size = TrayMenuLayout.Measure(menu);
            Assert.True(size.Height < 760, $"menu too tall: {size.Height}");
            store.Dispose();
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }

    [Fact]
    public void TrayIconRenderer_DrawsOpaqueRoundedTileAtRequestedSize()
    {
        using var bitmap = TrayIconRenderer.Render(32, [0.1, 0.3, 0.5, 0.8, 0.95], paused: false);
        Assert.Equal(32, bitmap.Width);
        Assert.Equal(32, bitmap.Height);
        var corner = bitmap.GetPixel(0, 0);
        Assert.True(corner.A < 0.05f, "tray icon corners should be transparent");
        var center = bitmap.GetPixel(16, 16);
        Assert.True(center.A > 0.95f, "tray icon body should be opaque");
        using var small = TrayIconRenderer.Render(16, [0.2, 0.2, 0.2, 0.2], paused: false);
        Assert.Equal(16, small.Width);
        Assert.True(TrayIconRenderer.SystemSmallIconSize() >= 16);
    }

    [Fact]
    public void ProcessIcons_ResolveRealIconForNonApplicationCategory_OnWorkerThread()
    {
        var info = new ProcessInfo(
            Environment.ProcessId, 0, 1, "dotnet", ProcessCatalog.Get("dotnet.exe"),
            ProcessCategory.Background, 0, 0, 0, 0, 0, 1, 0, 0, DateTime.UtcNow.ToFileTimeUtc());
        Assert.True(SpinWait.SpinUntil(() =>
        {
            if (ProcessIcons.TryGetLiveImage(info, out _)) return true;
            Thread.Sleep(40);
            return false;
        }, 6000), "background process real icon was not resolved by the icon worker");
        Assert.True(ProcessIcons.TryGetLiveImage(info, out var source));
        Assert.NotNull(source);
        var node = ProcessIcons.Node(info, demo: false, 23, 12);
        Assert.NotNull(node);
    }

    sealed class FakeTraySurface : ITraySurface
    {
        public AwAUI.Graphics.Bitmap? LastIcon { get; private set; }
        public string? LastToolTip { get; private set; }
        public IReadOnlyList<TrayMenuItemModel>? LastMenu { get; private set; }
        public bool Disposed { get; private set; }

        public event Action? Clicked;
        public event Action? DoubleClicked;
        public event Action<TrayAnchor>? HoverOpen;
        public event Action? HoverClose;

        public void SetIcon(AwAUI.Graphics.Bitmap? icon) => LastIcon = icon;
        public void SetToolTip(string? toolTip) => LastToolTip = toolTip;
        public void SetMenu(IReadOnlyList<TrayMenuItemModel> items) => LastMenu = items;
        public void RaiseClick() => Clicked?.Invoke();
        public void RaiseDoubleClick() => DoubleClicked?.Invoke();
        public void RaiseHoverOpen(TrayAnchor anchor) => HoverOpen?.Invoke(anchor);
        public void RaiseHoverClose() => HoverClose?.Invoke();
        public void Dispose() => Disposed = true;
    }
}
