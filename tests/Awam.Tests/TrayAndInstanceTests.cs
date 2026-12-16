using System;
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
            status.PauseItem.RaiseClick();
            Assert.True(store.Paused.Peek());
            Assert.Equal("继续采样", status.PauseItem.Text);
            Assert.Contains("已暂停", tray.ToolTip);
            status.PauseItem.RaiseClick();
            Assert.False(store.Paused.Peek());
            Assert.Equal("暂停采样", status.PauseItem.Text);

            int beforeShow = store.ShowWindowRequests;
            status.ShowItem.RaiseClick();
            Assert.True(store.ShowWindowRequests > beforeShow);
            tray.RaiseClick();
            Assert.True(store.ShowWindowRequests > beforeShow + 1);

            status.SettingsItem.RaiseClick();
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
}
