using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI.Graphics;
using AwAUI.Platform;
using AwAUI.UI;

namespace Awam.Tests;

public class V014FeatureTests
{
    [Fact]
    public void ContextMenu_BottomRight_StaysInsideViewport_AndUsesCardMatrix()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        var rows = ProcessViewLogic.BuildRows(store.Snapshot.Peek(), store.ViewMode.Peek(), store.Query.Peek(),
            store.SortColumn.Peek(), store.SortDescending.Peek(), store.IsCollapsed, store.GetLeak);
        var target = rows.First(r => !r.IsGroup && r.Process.Pid == 11020);
        store.OpenRowContextMenu(target, 1560, 985);
        session.Settle(4);

        var menu = session.FindById("context-menu");
        Assert.NotNull(menu);
        var rect = menu!.BoundingRect;
        Assert.True(rect.Left >= 7.5, $"menu left {rect.Left} clipped");
        Assert.True(rect.Top >= 7.5, $"menu top {rect.Top} clipped");
        Assert.True(rect.Right <= 1600 - 7.5, $"menu right {rect.Right} clipped");
        Assert.True(rect.Bottom <= 1000 - 7.5, $"menu bottom {rect.Bottom} clipped (height {rect.Height})");

        Assert.True(session.Descendants().Count(e => (e.GetAttribute("class") ?? "").Split(' ').Contains("ctx-card")) >= 3);
        Assert.True(session.Descendants().Count(e => (e.GetAttribute("class") ?? "").Split(' ').Contains("ctx-grid")) >= 3);

        var killAll = session.FindById("ctx-kill-all");
        var eco = session.FindById("ctx-eco");
        var copyName = session.FindById("ctx-copy-name");
        var openLocation = session.FindById("ctx-open-location");
        Assert.NotNull(killAll);
        Assert.NotNull(eco);
        Assert.NotNull(copyName);
        Assert.NotNull(openLocation);
        Assert.True(Math.Abs(killAll!.BoundingRect.Top - eco!.BoundingRect.Top) < 1.5, "grid tiles should share a row");
        Assert.True(killAll.BoundingRect.Right <= eco.BoundingRect.Left + 0.5, "grid tiles should sit side by side");
        Assert.True(copyName!.BoundingRect.Bottom <= rect.Bottom + 0.5);
        Assert.True(openLocation!.BoundingRect.Bottom <= rect.Bottom + 0.5, "last action must stay inside the menu card");

        // Expanding a priority matrix near the bottom edge must still re-clamp inside the viewport.
        session.Click(session.FindById("ctx-priority")!);
        session.Settle(3);
        Assert.NotNull(session.FindById("ctx-priority-normal"));
        var expanded = session.FindById("context-menu")!.BoundingRect;
        Assert.True(expanded.Top >= 7.5, $"expanded menu top {expanded.Top} clipped");
        Assert.True(expanded.Bottom <= 1000 - 7.5, $"expanded menu bottom {expanded.Bottom} clipped");
        Assert.True(expanded.Right <= 1600 - 7.5, $"expanded menu right {expanded.Right} clipped");
        Assert.True(session.FindById("ctx-priority-normal")!.BoundingRect.Bottom <= expanded.Bottom + 0.5);
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void TrayMenu_ComputesCardMatrixLayout_ClampsNearTray_AndInvokesActions()
    {
        int clicks = 0;
        var items = new List<TrayMenuItemModel>
        {
            new("Show main window", true, false, () => clicks++, Icon: "window"),
            new("", false, true),
            new("CPU 10%  ·  GPU —", false, Icon: "cpu"),
            new("Memory 20% (1 GB / 8 GB)", false, Icon: "memory"),
            new("Disk read 1 KB/s · write 2 KB/s", false, Icon: "disk"),
            new("Network ↓ 3 KB/s · ↑ 4 KB/s", false, Icon: "network"),
            new("", false, true),
            new("Pause sampling", true, false, () => clicks += 10, Icon: "pause"),
            new("Settings...", true, false, () => clicks += 100, Icon: "settings"),
            new("", false, true),
            new("Exit Awam", true, false, () => clicks += 1000, IsDanger: true, Icon: "power"),
        };

        var sections = TrayMenuLayout.Build(items);
        Assert.Equal(4, sections.Count);
        Assert.False(sections[0].IsMetrics);
        Assert.True(sections[1].IsMetrics);
        Assert.Equal(4, sections[1].Entries.Count);
        Assert.True(sections[3].Entries[0].Item.IsDanger);
        var size = TrayMenuLayout.Measure(items);
        Assert.Equal(TrayMenuLayout.Width, size.Width);
        Assert.True(size.Height > 400, $"expected a compact card height, got {size.Height}");

        var work = new TrayCardHost.Rect { Left = 0, Top = 0, Right = 2560, Bottom = 1440 };
        var placed = TrayMenuLayout.Place(2480, 1380, 1.25, size.Width, size.Height, work);
        Assert.True(placed.X >= 0.8 * 8);
        Assert.True(placed.X + size.Width <= 2560 / 1.25 - 0.8 * 8);
        Assert.True(placed.Y >= 0.8 * 8);
        Assert.True(placed.Y + size.Height <= 1440 / 1.25 - 0.8 * 8);

        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.TrayMenuItems.Value = items;
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: false, frames: 5, trayMenu: true);
        Assert.NotNull(session.FindById("tray-menu-info-2"));
        Assert.Equal(4, session.Descendants().Count(e => (e.GetAttribute("class") ?? "").Split(' ').Contains("tray-menu-metric")));
        var showMain = session.FindById("tray-menu-item-0");
        Assert.NotNull(showMain);
        Assert.Equal("menuitem", showMain!.GetAttribute("role"));
        session.Click(showMain);
        Assert.Equal(1, clicks);
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void TrayStatus_PublishesCardMenuModel_AndHostOpenCloseFlow()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var surface = new FakeTraySurface();
        store.AttachTraySurface(surface);
        var host = new FakeTrayMenuHost();
        store.AttachTrayMenuHost(host);
        var status = store.Tray;
        Assert.NotNull(status);
        Assert.NotNull(surface.LastMenu);
        var menu = store.TrayMenuItems.Peek();
        Assert.True(menu.Count >= 8);
        Assert.Contains(menu, i => i.Text.StartsWith("CPU ", StringComparison.Ordinal) && i.Icon == "cpu");
        var exit = menu.First(i => i.Text.StartsWith("退出 Awam", StringComparison.Ordinal));
        Assert.True(exit.IsDanger);
        Assert.Equal("power", exit.Icon);

        store.ShowTrayMenuAt(1280, 940);
        Assert.True(store.TrayMenuOpen.Peek());
        Assert.Equal(1, host.Shows);
        Assert.Equal(1280, host.LastX);
        Assert.Equal(940, host.LastY);

        int pauseIndex = -1;
        for (int i = 0; i < menu.Count; i++)
            if (menu[i].Text.StartsWith("暂停采样", StringComparison.Ordinal)) { pauseIndex = i; break; }
        Assert.True(pauseIndex >= 0);
        store.ActivateTrayMenuItem(pauseIndex);
        Assert.True(store.Paused.Peek());
        Assert.False(store.TrayMenuOpen.Peek());
        Assert.Equal(1, host.Hides);
        Assert.NotNull(store.TrayMenuItems.Peek().FirstOrDefault(i => i.Text.StartsWith("继续采样", StringComparison.Ordinal)));

        // Disabled/informational entries and separators are ignored.
        int before = host.Shows;
        int infoIndex = menu.ToList().FindIndex(i => !i.IsEnabled && i.Action is null && !i.IsSeparator);
        store.ActivateTrayMenuItem(infoIndex);
        Assert.Equal(before, host.Shows);
    }

    [Fact]
    public void HardwarePanel_IsRestored_AndToggledByNavIcon()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        var toggle = session.FindById("nav-hardware");
        Assert.NotNull(toggle);
        Assert.Contains("is-active", toggle!.GetAttribute("class") ?? "");
        var panel = session.FindById("hardware-panel");
        Assert.NotNull(panel);
        Assert.True(session.Descendants().Count(e => (e.GetAttribute("class") ?? "").Split(' ').Contains("hw-row")) >= 4);
        Assert.Contains(session.Descendants(), e => e.Id == "hardware-panel" && (e.GetAttribute("class") ?? "").Contains("side-card"));

        session.Click(toggle);
        Assert.Null(session.FindById("hardware-panel"));
        Assert.DoesNotContain("is-active", session.FindById("nav-hardware")!.GetAttribute("class") ?? "");
        session.Click(session.FindById("nav-hardware")!);
        Assert.NotNull(session.FindById("hardware-panel"));

        // Selecting a process swaps in the detail pane; clearing selection restores the hardware summary.
        store.SelectProcess(12120);
        session.Settle(3);
        Assert.NotNull(session.FindById("process-detail-panel"));
        Assert.Null(session.FindById("hardware-panel"));
        store.SelectProcess(12120);
        session.Settle(3);
        Assert.Null(session.FindById("process-detail-panel"));
        Assert.NotNull(session.FindById("hardware-panel"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ThemesAndBackground_ApplyGlassScopes_AndPersist()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "awam-theme-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string imagePath = Path.Combine(tempDir, "bg.png");
        string prefsPath = Path.Combine(tempDir, "preferences.txt");
        try
        {
            File.WriteAllBytes(imagePath, Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));

            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            var prefs = UserPreferences.Load(prefsPath);
            store.AttachPreferences(prefs);
            using var session = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 5);

            foreach (var theme in ThemeCatalog.AllThemes)
            {
                store.SetTheme(theme);
                session.Settle(2);
                var root = session.FindById("app-root");
                Assert.NotNull(root);
                var classes = (root!.GetAttribute("class") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
                foreach (var token in theme.CssClass().Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    Assert.Contains(token, classes);
                if (theme.IsGlass())
                {
                    Assert.NotNull(session.FindById("app-bg-layer"));
                    Assert.NotNull(session.FindById("app-bg-fill"));
                    Assert.Contains("bg-style-", session.FindById("app-bg-layer")!.GetAttribute("class") ?? "");
                }
            }

            // Theme tile selection in Settings changes the live root class.
            session.Click(session.FindById("settings-theme-glass-aurora")!);
            session.Settle(3);
            Assert.Equal(AppTheme.GlassAurora, store.ActiveTheme);
            Assert.Contains("glass-aurora", session.FindById("app-root")!.GetAttribute("class") ?? "");

            // Frosted cards must not use per-frame backdrop-filter (software flicker) and tab switches
            // swap instantly without a full-window page-enter opacity animation.
            var frostedCard = session.Descendants().First(e => (e.GetAttribute("class") ?? "").Split(' ').Contains("card"));
            Assert.True(frostedCard.ComputedStyle?.BackdropFilter.IsNone ?? true, "glass cards must stay on static translucent surfaces");
            store.Navigate(AwamPage.Processes);
            session.Settle(3);
            var mainNode = session.Descendants().First(e => (e.GetAttribute("class") ?? "").Split(' ').Contains("main"));
            Assert.DoesNotContain("page-enter", mainNode.GetAttribute("class") ?? "");
            store.Navigate(AwamPage.Performance);
            session.Settle(3);
            mainNode = session.Descendants().First(e => (e.GetAttribute("class") ?? "").Split(' ').Contains("main"));
            Assert.DoesNotContain("page-enter", mainNode.GetAttribute("class") ?? "");
            store.Navigate(AwamPage.Settings);
            session.Settle(3);

            store.SetBackgroundStyle(AppBackgroundStyle.Grid);
            session.Settle(2);
            Assert.NotNull(session.FindById("app-bg-grid"));
            Assert.Contains("bg-style-grid", session.FindById("app-bg-layer")!.GetAttribute("class") ?? "");

            store.SetBackgroundStyle(AppBackgroundStyle.Solid);
            store.SetBackgroundColor("#12AbCd");
            session.Settle(2);
            Assert.Equal("#12abcd", store.BackgroundColor.Peek());
            var fillStyle = session.FindById("app-bg-fill")?.InlineStyle ?? "";
            Assert.Contains("#12abcd", fillStyle);
            Assert.Null(session.FindById("app-bg-grid"));

            store.SetBackgroundImagePath(imagePath);
            session.Settle(3);
            Assert.Equal(AppBackgroundStyle.Image, store.BackgroundStyle.Peek());
            Assert.NotNull(session.FindById("app-bg-image"));
            Assert.NotNull(session.FindById("app-bg-dim"));

            store.SetGlassOpacity(0.42);
            store.SetGlassBlur(30);
            store.SetBackgroundDim(0.33);
            Assert.Equal(0.42, store.GlassOpacity.Peek());
            Assert.Equal(30, store.GlassBlur.Peek());
            Assert.Equal(0.33, store.BackgroundDim.Peek());

            // Settings controls for background exist and the reset button restores defaults.
            Assert.NotNull(session.FindById("settings-bg-grid"));
            Assert.NotNull(session.FindById("settings-glass-opacity"));
            Assert.NotNull(session.FindById("settings-bg-dim"));
            store.ResetGlassSettings();
            Assert.Equal(AppBackgroundStyle.Auto, store.BackgroundStyle.Peek());
            Assert.Equal(string.Empty, store.BackgroundColor.Peek());
            Assert.Equal(string.Empty, store.BackgroundImagePath.Peek());
            Assert.Equal(0.58, store.GlassOpacity.Peek());
            Assert.Equal(22, store.GlassBlur.Peek());
            Assert.Equal(0.12, store.BackgroundDim.Peek());

            // Persistence round-trip for theme and background fields.
            store.SetTheme(AppTheme.GlassOcean);
            store.SetBackgroundStyle(AppBackgroundStyle.Mesh);
            store.SetBackgroundColor("#224466");
            store.SetBackgroundImagePath(imagePath);
            store.SetGlassOpacity(0.66);
            store.SetGlassBlur(28);
            store.SetBackgroundDim(0.25);

            var loaded = UserPreferences.Load(prefsPath);
            Assert.Equal(AppTheme.GlassOcean, loaded.Theme);
            Assert.Equal(AppBackgroundStyle.Image, loaded.BackgroundStyle);
            Assert.Equal("#224466", loaded.BackgroundColor);
            Assert.Equal(imagePath, loaded.BackgroundImagePath);
            Assert.Equal(0.66, loaded.GlassOpacity);
            Assert.Equal(28, loaded.GlassBlur);
            Assert.Equal(0.25, loaded.BackgroundDim);
            Assert.False(loaded.IsLight);

            // Legacy files that only contain light= still map to classic themes.
            string legacy = Path.Combine(tempDir, "legacy.txt");
            File.WriteAllText(legacy, "light=false\nlanguage=en\n");
            var legacyLoaded = UserPreferences.Load(legacy);
            Assert.Equal(AppTheme.ClassicDark, legacyLoaded.Theme);
            Assert.False(legacyLoaded.IsLight);
            Assert.Equal(AppLanguage.English, legacyLoaded.Language);
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    sealed class FakeTraySurface : ITraySurface
    {
        public IReadOnlyList<TrayMenuItemModel>? LastMenu { get; private set; }
        public Bitmap? LastIcon { get; private set; }
        public string? LastToolTip { get; private set; }
        public void SetIcon(Bitmap? icon) => LastIcon = icon;
        public void SetToolTip(string? toolTip) => LastToolTip = toolTip;
        public void SetMenu(IReadOnlyList<TrayMenuItemModel> items) => LastMenu = items;
        public event Action? Clicked { add { } remove { } }
        public event Action? DoubleClicked { add { } remove { } }
        public event Action<TrayAnchor>? HoverOpen { add { } remove { } }
        public event Action? HoverClose { add { } remove { } }
        public void Dispose() { }
    }

    sealed class FakeTrayMenuHost : ITrayMenuHost
    {
        public int Shows { get; private set; }
        public int Hides { get; private set; }
        public int LastX { get; private set; }
        public int LastY { get; private set; }
        public void ShowAt(int screenX, int screenY) { Shows++; LastX = screenX; LastY = screenY; }
        public void Hide() => Hides++;
        public void CloseWindow() { }
    }
}
