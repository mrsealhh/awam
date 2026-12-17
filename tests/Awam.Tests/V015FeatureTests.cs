using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI.Headless;
using AwAUI.UI;

namespace Awam.Tests;

public class V015FeatureTests
{
    static string NewTempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-favorites-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void UserPreferences_Favorites_NormalizeDedupeAndPersist()
    {
        string dir = NewTempDir();
        string path = Path.Combine(dir, "preferences.txt");
        try
        {
            var prefs = UserPreferences.Load(path);
            prefs.Favorites.Add(@"C:\Program Files\Google\Chrome\Chrome.EXE");
            prefs.Favorites.Add("chrome");
            prefs.Favorites.Add("node");
            prefs.Save();

            var loaded = UserPreferences.Load(path);
            Assert.Equal(["chrome.exe", "node.exe"], loaded.Favorites);
            string text = File.ReadAllText(path);
            Assert.Contains("favorite=chrome.exe", text);
            Assert.Contains("favorite=node.exe", text);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void Store_FavoriteToggle_PersistsByExecutable_AndCoversAllInstances()
    {
        string dir = NewTempDir();
        string path = Path.Combine(dir, "preferences.txt");
        try
        {
            var prefs = UserPreferences.Load(path);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            store.AttachPreferences(prefs);
            var snapshot = store.Snapshot.Peek();
            var chrome = snapshot.Processes.First(p => p.Name == "chrome");
            string chromeKey = ProcessRule.ImageKey(chrome);
            Assert.NotEmpty(chromeKey);
            int version = store.FavoritesVersion.Peek();

            Assert.True(store.ToggleFavorite(chrome));
            Assert.True(store.IsFavorite(chrome));
            Assert.True(store.IsFavoriteImage("Chrome.EXE"));
            Assert.Equal(version + 1, store.FavoritesVersion.Peek());
            Assert.Contains(chromeKey, store.Favorites);

            var otherChrome = snapshot.Processes.First(p => p.Name == "chrome" && p.Pid != chrome.Pid);
            Assert.True(store.IsFavorite(otherChrome), "favorites match by executable image, not PID");
            Assert.Equal([chromeKey], UserPreferences.Load(path).Favorites);

            // Toggling through another instance removes the whole executable entry.
            Assert.False(store.ToggleFavorite(otherChrome));
            Assert.False(store.IsFavorite(chrome));
            Assert.Empty(store.Favorites);
            Assert.Empty(UserPreferences.Load(path).Favorites);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void BuildFavoriteRows_GroupsInstances_AggregatesResources_AndReportsMissing()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var snapshot = store.Snapshot.Peek();
        var msedge = snapshot.Processes.Where(p => p.Name == "msedge").ToArray();
        var chrome = snapshot.Processes.Where(p => p.Name == "chrome").ToArray();
        Assert.True(msedge.Length >= 4);
        Assert.True(chrome.Length >= 2);

        var collapsed = ProcessViewLogic.BuildFavoriteRows(snapshot, ["msedge", "chrome.exe", "notepad.exe"],
            ProcessSortColumn.Cpu, descending: true, _ => true, store.GetLeak);
        Assert.Equal(2, collapsed.Count);
        var edgeRow = collapsed.Single(r => r.Key == "fav:msedge.exe");
        Assert.True(edgeRow.IsApplicationRoot);
        Assert.True(edgeRow.HasChildren);
        Assert.True(edgeRow.Collapsed);
        Assert.Equal(msedge.Length, edgeRow.MemberCount);
        Assert.Equal(msedge.Length, edgeRow.Members.Length);
        var edgeAggregate = ProcessViewLogic.Aggregate(msedge);
        Assert.Equal(edgeAggregate.CpuPercent, edgeRow.CpuPercent, 3);
        Assert.Equal(edgeAggregate.PrivateWorkingSetBytes, edgeRow.MemoryBytes);
        Assert.Equal(edgeAggregate.CommitBytes, edgeRow.CommitBytes);
        Assert.True(collapsed[0].Title == "Microsoft Edge" || collapsed[0].Key == "fav:msedge.exe");
        Assert.True(edgeRow.CpuPercent >= collapsed.Single(r => r.Key == "fav:chrome.exe").CpuPercent,
            "descending CPU sort compares aggregate application values");

        var expanded = ProcessViewLogic.BuildFavoriteRows(snapshot, ["msedge.exe"], ProcessSortColumn.Cpu,
            descending: true, _ => false, store.GetLeak);
        Assert.Equal(msedge.Length, expanded.Count); // aggregate parent + all remaining instances
        Assert.All(expanded.Skip(1), row =>
        {
            Assert.Equal(ProcessRowKind.Process, row.Kind);
            Assert.Equal(1, row.Depth);
            Assert.True(row.IsApplicationRoot == false);
        });

        var noFavorites = ProcessViewLogic.BuildFavoriteRows(snapshot, [], ProcessSortColumn.Name, false, _ => true, store.GetLeak);
        Assert.Empty(noFavorites);

        var missing = ProcessViewLogic.MissingFavoriteKeys(snapshot, ["notepad.exe", "msedge.exe", "chrome"]);
        Assert.Equal(["notepad.exe"], missing);
    }

    [Fact]
    public void FavoritesPage_NavIcon_ShowsOnlyFavorites_AggregatesAndExpands()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);

        var nav = session.FindById("nav-favorites");
        Assert.NotNull(nav);
        Assert.Equal("0", nav!.GetAttribute("data-favorite-count"));

        // Row star toggles the executable without selecting the row.
        var star = session.FindById("fav-toggle-12120");
        Assert.NotNull(star);
        Assert.DoesNotContain("is-fav", star!.GetAttribute("class") ?? "");
        session.Click(star);
        session.Settle(3);
        Assert.True(store.IsFavoriteImage("chrome.exe"));
        Assert.Equal(0, store.SelectedPid.Peek());
        Assert.Equal("1", session.FindById("nav-favorites")!.GetAttribute("data-favorite-count"));
        Assert.Contains("is-fav", session.FindById("fav-toggle-12120")!.GetAttribute("class") ?? "");
        var badge = session.Descendants().FirstOrDefault(e => (e.GetAttribute("class") ?? "").Split(' ').Contains("nav-count"));
        Assert.NotNull(badge);
        Assert.Equal("1", badge!.TextContent);

        // Right-click context menu adds the executable for the whole application cluster.
        var edgeRow = session.Descendants().First(e => e.GetAttribute("data-process-id") == "11020");
        session.RightClick(edgeRow);
        session.Settle(2);
        var ctxFavorite = session.FindById("ctx-favorite");
        Assert.NotNull(ctxFavorite);
        Assert.Contains("我的关注", ctxFavorite!.TextContent);
        session.Click(ctxFavorite);
        session.Settle(3);
        Assert.True(store.IsFavoriteImage("msedge.exe"));
        Assert.Equal("2", session.FindById("nav-favorites")!.GetAttribute("data-favorite-count"));
        Assert.Null(session.FindById("context-menu"));

        // Clicking the nav star opens My Favorites with only the favorited executables.
        session.Click(session.FindById("nav-favorites")!);
        session.Settle(4);
        Assert.Equal(AwamPage.Favorites, store.Page.Peek());
        Assert.Contains("is-active", session.FindById("nav-favorites")!.GetAttribute("class") ?? "");
        var parentRows = session.Descendants().Where(e => e.GetAttribute("data-app-parent") == "true").ToArray();
        Assert.Equal(2, parentRows.Length);
        Assert.All(parentRows, row => Assert.Contains(row.GetAttribute("data-process-name"), new[] { "msedge", "chrome" }));
        Assert.Contains(parentRows, row => row.GetAttribute("data-member-count") == msedgeCount(store).ToString(System.Globalization.CultureInfo.InvariantCulture) && row.GetAttribute("data-collapsed") == "true");
        Assert.Contains(parentRows, row => row.GetAttribute("data-member-count") == "2" && row.GetAttribute("data-collapsed") == "true");
        Assert.All(session.Descendants().Select(e => e.GetAttribute("data-process-name")).Where(n => n is not null),
            name => Assert.Contains(name, new[] { "msedge", "chrome" }));

        // Expanding a favorite group reveals its instance rows; collapsing hides them again.
        var chevron = session.Descendants().First(e => e.GetAttribute("data-app-toggle") == "11020");
        session.Click(chevron);
        session.Settle(3);
        var expandedRows = session.Descendants().Where(e => e.GetAttribute("data-process-id") is not null).ToArray();
        Assert.Equal(msedgeCount(store) + 1, expandedRows.Length);
        Assert.Contains(expandedRows, e => e.GetAttribute("data-process-id") == "12040");
        Assert.Contains(expandedRows, e => e.GetAttribute("data-process-id") == "13480");
        Assert.Contains(expandedRows, e => e.GetAttribute("data-process-id") == "15120");

        // Removing a favorite from its aggregate row updates the page immediately.
        session.Click(session.FindById("fav-toggle-11020")!);
        session.Settle(3);
        Assert.False(store.IsFavoriteImage("msedge.exe"));
        Assert.Equal("1", session.FindById("nav-favorites")!.GetAttribute("data-favorite-count"));
        var remaining = session.Descendants().Where(e => e.GetAttribute("data-app-parent") == "true").ToArray();
        Assert.Single(remaining);
        Assert.Equal("chrome", remaining[0].GetAttribute("data-process-name"));
        Assert.Equal(0, session.ErrorCount);
    }

    static int msedgeCount(AwamStore store) =>
        store.Snapshot.Peek().Processes.Count(p => p.Name == "msedge");

    [Fact]
    public void FavoritesPage_EmptyState_MissingStrip_AndDetailAction_Work()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Favorites, light: true, frames: 6);
        Assert.NotNull(session.FindById("favorites-empty"));
        Assert.NotNull(session.FindById("favorites-empty-go"));
        Assert.Contains("is-active", session.FindById("nav-favorites")!.GetAttribute("class") ?? "");

        // A favorite that is not running shows in the missing strip and can be removed directly.
        store.SetFavoriteImage("notepad.exe", true);
        store.NoticeText.Value = null;
        session.Settle(3);
        Assert.NotNull(session.FindById("favorites-missing"));
        Assert.NotNull(session.FindById("favorites-empty"));
        var remove = session.FindById("favorites-missing-remove-0");
        Assert.NotNull(remove);
        session.Click(remove!);
        session.Settle(3);
        Assert.Empty(store.Favorites);
        Assert.Null(session.FindById("favorites-missing"));
        store.NoticeText.Value = null; // dismiss the toast so it does not cover the detail actions below

        // Detail panel button toggles favorite state for the selected process.
        store.Navigate(AwamPage.Processes);
        session.Settle(3);
        store.SelectProcessExplicit(11020);
        session.Settle(3);
        var detailFavorite = session.FindById("detail-favorite");
        Assert.NotNull(detailFavorite);
        Assert.DoesNotContain("is-active", detailFavorite!.GetAttribute("class") ?? "");
        session.Click(detailFavorite);
        session.Settle(3);
        Assert.True(store.IsFavoriteImage("msedge.exe"));
        Assert.Contains(Loc.T("已关注"), session.FindById("detail-favorite")!.TextContent);
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void FavoritesPage_RendersInEnglishAndKorean_WithTranslations()
    {
        try
        {
            foreach (var language in new[] { AppLanguage.English, AppLanguage.Korean })
            {
                Loc.Set(language);
                Localizer.ClearMissingKeys();
                using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
                store.SetFavoriteImage("msedge.exe", true);
                store.SetFavoriteImage("notepad.exe", true);
                store.NoticeText.Value = null;
                using var session = HeadlessSession.Start(store, AwamPage.Favorites, light: true, frames: 5);
                Assert.Equal(0, session.ErrorCount);
                Assert.Empty(Localizer.MissingKeys);
            }
        }
        finally
        {
            Loc.Set(AppLanguage.ZhHans);
        }
    }
}
