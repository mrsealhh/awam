using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI.UI;
using Xunit;

namespace Awam.Tests;

public class V0209UiOptimizationTests
{
    static List<Element> RenderedProcessRows(HeadlessSession session) =>
        session.Descendants().Where(e => e.GetAttribute("data-process-id") is not null).ToList();

    static int RowCount(HeadlessSession session)
    {
        var body = session.Descendants().FirstOrDefault(e => e.GetAttribute("data-row-count") is not null);
        Assert.NotNull(body);
        return int.Parse(body!.GetAttribute("data-row-count")!, CultureInfo.InvariantCulture);
    }

    [Fact]
    public void SettingsPage_IsolatesSamplingStats_AndKeepsControlsAcrossSnapshotUpdates()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 6, height: 3000);
            Assert.Equal(0, session.ErrorCount);

            foreach (string id in new[]
                     {
                         "settings-language-zh", "settings-language-zh-tw", "settings-language-en",
                         "settings-language-ja", "settings-language-ko", "settings-language-de", "settings-language-es",
                         "settings-follow-accent", "settings-mcp-card", "settings-interval-1000",
                         "settings-interval-500", "settings-interval-2000", "settings-interval-5000",
                         "settings-pause-toggle", "settings-sample-now", "settings-export-diagnostics",
                         "settings-bg-color", "settings-hotkey-show", "settings-hotkey-quick",
                     })
            {
                Assert.NotNull(session.FindById(id));
            }

            var stats = session.Descendants().FirstOrDefault(e => (e.GetAttribute("class") ?? "").Split(' ').Contains("settings-stats"));
            Assert.NotNull(stats);
            Assert.Contains("上一帧采样耗时", stats!.TextContent);
            Assert.Contains("进程 / 线程 / 句柄", stats.TextContent);
            Assert.Contains("历史采样点", stats.TextContent);
            Assert.Contains("历史日志错误", stats.TextContent);

            // Replacing the immutable snapshot must refresh the isolated stats block without disturbing the page.
            store.Snapshot.Value = store.Snapshot.Peek() with
            {
                IsDemo = true,
                IsEmpty = false,
                SampleDurationMs = 7.77,
                TotalProcesses = 123,
                TotalThreads = 4567,
                TotalHandles = 8901,
            };
            session.Settle(3);
            Assert.Equal(0, session.ErrorCount);

            var refreshed = session.Descendants().FirstOrDefault(e => (e.GetAttribute("class") ?? "").Split(' ').Contains("settings-stats"));
            Assert.NotNull(refreshed);
            string text = refreshed!.TextContent;
            Assert.Contains("7.8 ms", text);
            Assert.Contains("演示采样器", text);
            Assert.Contains("123", text);
            Assert.Contains("4,567", text);
            Assert.NotNull(session.FindById("settings-follow-accent"));
            Assert.NotNull(session.FindById("settings-mcp-card"));
            Assert.NotNull(session.FindById("settings-interval-1000"));
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }

    [Fact]
    public void ProcessPage_RowsStayCorrectAcrossSearchViewModesSelectionAndCollapse()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);
            Assert.Equal(0, session.ErrorCount);
            var snapshot = store.Snapshot.Peek();
            Assert.Equal(41, snapshot.Processes.Length);

            // Default Applications view: multi-instance application clusters start collapsed.
            // app group + 11 application clusters + bg group + 6 bg rows + sys group = 20 rows.
            Assert.Equal(20, RowCount(session));
            Assert.NotNull(session.FindByAttribute("data-group", "group:app"));
            var sysGroup = session.FindByAttribute("data-group", "group:sys");
            Assert.NotNull(sysGroup);
            Assert.Equal("true", sysGroup!.GetAttribute("data-collapsed"));
            var msedgeRoot = session.Descendants().First(e => e.GetAttribute("data-process-id") == "11020");
            Assert.Equal("true", msedgeRoot.GetAttribute("data-app-parent"));
            Assert.Equal("4", msedgeRoot.GetAttribute("data-member-count"));
            Assert.Equal("true", msedgeRoot.GetAttribute("data-collapsed"));
            Assert.True(store.IsCollapsed("app:11020"));
            Assert.DoesNotContain(RenderedProcessRows(session), e => e.GetAttribute("data-process-id") == "12040");

            // Search filters rows and the empty-state clear button restores the full table.
            store.SetQuery("msedge");
            session.Settle(3);
            Assert.Equal(5, RowCount(session));
            var filtered = RenderedProcessRows(session);
            Assert.Equal(4, filtered.Count);
            Assert.All(filtered, r => Assert.Contains("msedge", r.GetAttribute("data-process-name") ?? "", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(session.Descendants(), e => e.GetAttribute("data-process-name") == "chrome");

            store.SetQuery("no-such-process-xyz");
            session.Settle(3);
            Assert.Null(session.Descendants().FirstOrDefault(e => e.GetAttribute("data-row-count") is not null));
            var clear = session.FindById("clear-search-empty");
            Assert.NotNull(clear);
            session.Click(clear!);
            Assert.Equal(string.Empty, store.Query.Peek());
            Assert.Equal(20, RowCount(session));

            // List and Tree views rebuild with different row models while keeping every process.
            store.SetViewMode(ProcessViewMode.List);
            session.Settle(3);
            Assert.Equal(41, RowCount(session));
            Assert.Equal(41, RenderedProcessRows(session).Count);
            Assert.Contains(RenderedProcessRows(session), e => e.GetAttribute("data-process-id") == "11020");
            Assert.DoesNotContain(session.Descendants(), e => e.GetAttribute("data-group") is not null);

            store.SetViewMode(ProcessViewMode.Tree);
            session.Settle(3);
            Assert.Equal(41, RowCount(session));
            Assert.Contains(RenderedProcessRows(session), e => e.GetAttribute("data-process-id") == "8712");

            store.SetViewMode(ProcessViewMode.Applications);
            session.Settle(3);
            Assert.Equal(20, RowCount(session));

            // Collapse toggles must invalidate the cached row model (both standalone groups and app roots).
            store.ToggleGroup("group:app");
            session.Settle(3);
            Assert.True(store.IsCollapsed("group:app"));
            Assert.Equal(9, RowCount(session));
            Assert.Equal("true", session.FindByAttribute("data-group", "group:app")!.GetAttribute("data-collapsed"));
            Assert.DoesNotContain(RenderedProcessRows(session), e => e.GetAttribute("data-process-id") == "11020");
            store.ToggleGroup("group:app");
            session.Settle(3);
            Assert.False(store.IsCollapsed("group:app"));
            Assert.Equal(20, RowCount(session));
            Assert.Contains(RenderedProcessRows(session), e => e.GetAttribute("data-process-id") == "11020");

            session.Click(session.FindByAttribute("data-app-toggle", "11020")!);
            session.Settle(3);
            Assert.Equal(23, RowCount(session));
            Assert.False(store.IsCollapsed("app:11020"));
            Assert.Equal("false", session.Descendants().First(e => e.GetAttribute("data-process-id") == "11020").GetAttribute("data-collapsed"));
            Assert.Contains(RenderedProcessRows(session), e => e.GetAttribute("data-process-id") == "12040");
            session.Click(session.FindByAttribute("data-app-toggle", "11020")!);
            session.Settle(3);
            Assert.Equal(20, RowCount(session));
            Assert.True(store.IsCollapsed("app:11020"));
            Assert.DoesNotContain(RenderedProcessRows(session), e => e.GetAttribute("data-process-id") == "12040");

            // Selection rebuilds row styling and opens the detail pane without changing rows.
            session.Click(session.Descendants().First(e => e.GetAttribute("data-process-id") == "11020"));
            Assert.Equal(11020, store.SelectedPid.Peek());
            Assert.NotNull(session.FindById("process-detail-panel"));
            Assert.Equal(20, RowCount(session));
            Assert.Equal("true", session.Descendants().First(e => e.GetAttribute("data-process-id") == "11020").GetAttribute("data-selected"));

            // A fresh snapshot invalidates the cache and displays the new process set.
            var replacement = new ProcessInfo(424242, 0, 1, "awam-probe", ProcessCatalog.Get("awam-probe"),
                ProcessCategory.Background, 1.5, 64L << 20, 64L << 20, 0, 0, 2, 20, 0x20, 0, 0, 48L << 20);
            store.Snapshot.Value = snapshot with
            {
                IsEmpty = false,
                Processes = [replacement],
                TotalProcesses = 1,
                MemoryTotalBytes = 32L << 30,
            };
            session.Settle(3);
            Assert.Equal(2, RowCount(session));
            Assert.Contains(RenderedProcessRows(session), e => e.GetAttribute("data-process-id") == "424242");
            Assert.DoesNotContain(RenderedProcessRows(session), e => e.GetAttribute("data-process-id") == "11020");
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }
}
