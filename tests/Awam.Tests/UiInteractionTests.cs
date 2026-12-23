using System;
using System.Linq;
using System.Threading;
using Awam.App;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.UI;

namespace Awam.Tests;

/// <summary>
/// Real pointer and keyboard event tests driven through AwAUI's HeadlessWindow. Unlike the render smoke tests these
/// click actual element bounds, type into the focused input, open/cancel/confirm the Portal modal and send shortcuts
/// through the raw key pipeline.
/// </summary>
public class UiInteractionTests
{    // ---- Real headless pointer/keyboard interaction tests (beyond render smoke) ----
    [Fact]
    public void PointerClick_SortHeader_TogglesSort_AndGroupRow_CollapsesAndExpands()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: false, frames: 5);

        var sortCpu = session.FindById("sort-cpu");
        Assert.NotNull(sortCpu);
        session.Click(sortCpu!);
        Assert.Equal(ProcessSortColumn.Cpu, store.SortColumn.Peek());
        Assert.True(store.SortDescending.Peek());
        session.Click(session.FindById("sort-cpu")!);
        Assert.Equal(ProcessSortColumn.Cpu, store.SortColumn.Peek());
        Assert.False(store.SortDescending.Peek());

        var appGroup = session.FindByAttribute("data-group", "group:app");
        Assert.NotNull(appGroup);
        session.Click(appGroup!);
        Assert.True(store.IsCollapsed("group:app"));
        Assert.Equal("true", session.FindByAttribute("data-group", "group:app")!.GetAttribute("data-collapsed"));
        session.Click(session.FindByAttribute("data-group", "group:app")!);
        Assert.False(store.IsCollapsed("group:app"));

        session.Click(session.FindById("view-list")!);
        Assert.Equal(ProcessViewMode.List, store.ViewMode.Peek());
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void PointerClick_SearchInput_AcceptsTypedText_FiltersRows_AndClearButtonRestoresRows()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: false, frames: 5);
        int rowsBefore = session.Descendants().Count(e => e.GetAttribute("data-process-id") is not null);

        var search = session.FindById("global-search");
        Assert.NotNull(search);
        session.Click(search!);
        session.SendText("edge");
        Assert.Equal("edge", store.Query.Peek());
        var rows = session.Descendants().Where(e => e.GetAttribute("data-process-id") is not null).ToList();
        Assert.NotEmpty(rows);
        Assert.True(rows.Count < rowsBefore, $"expected filtered rows ({rows.Count}) < unfiltered rows ({rowsBefore})");
        Assert.Contains(rows, r => (r.GetAttribute("data-process-name") ?? "").Contains("msedge", StringComparison.OrdinalIgnoreCase));

        var clear = session.FindById("clear-search");
        Assert.NotNull(clear);
        session.Click(clear!);
        Assert.Equal(string.Empty, store.Query.Peek());
        Assert.Equal(rowsBefore, session.Descendants().Count(e => e.GetAttribute("data-process-id") is not null));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void PointerClick_ProcessRow_ShowsDetailPanel_ThenKillButtonOpensCancelableModal()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: false, frames: 5);

        var firstRow = session.Descendants().First(e => e.GetAttribute("data-process-id") is not null);
        int pid = int.Parse(firstRow.GetAttribute("data-process-id")!, System.Globalization.CultureInfo.InvariantCulture);
        session.Click(firstRow);
        Assert.Equal(pid, store.SelectedPid.Peek());
        var kill = session.FindById("detail-kill");
        Assert.NotNull(kill);
        Assert.Null(store.Pending.Peek());

        session.Click(kill!);
        Assert.NotNull(store.Pending.Peek());
        var cancel = session.FindById("modal-cancel");
        Assert.NotNull(cancel);
        session.Click(cancel!);
        Assert.Null(store.Pending.Peek());
        Assert.Null(session.FindById("modal-confirm"));

        bool executed = false;
        store.RequestConfirm("测试确认", "验证 Portal 模态框的真实指针确认流程。", "确认", false, () => { executed = true; return System.Threading.Tasks.Task.CompletedTask; });
        session.Settle(2);
        var confirm = session.FindById("modal-confirm");
        Assert.NotNull(confirm);
        session.Click(confirm!);
        Assert.True(executed);
        Assert.Null(store.Pending.Peek());
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void KeyboardShortcuts_FromFocusedRoot_NavigatePages_FocusSearch_AndToggleTheme()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: false, frames: 5);

        session.PressKey(PhysicalKey.Digit2, KeyModifiers.Control);
        Assert.Equal(AwamPage.Performance, store.Page.Peek());
        session.PressKey(PhysicalKey.Tab, KeyModifiers.Control);
        Assert.Equal(AwamPage.Services, store.Page.Peek());
        session.PressKey(PhysicalKey.Tab, KeyModifiers.Control | KeyModifiers.Shift);
        Assert.Equal(AwamPage.Performance, store.Page.Peek());

        session.PressKey(PhysicalKey.KeyF, KeyModifiers.Control);
        session.SendText("edge");
        Assert.Equal("edge", store.Query.Peek());

        session.PressKey(PhysicalKey.KeyL, KeyModifiers.Control);
        Assert.True(store.IsLight.Peek()); // session started dark; Ctrl+L toggles to the now-default light theme
        session.PressKey(PhysicalKey.KeyL, KeyModifiers.Control);
        Assert.False(store.IsLight.Peek());
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void PointerClick_Navigation_And_HistoryRangeChips_ChangeState()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: false, frames: 5);
        session.Click(session.FindById("nav-history")!);
        Assert.Equal(AwamPage.History, store.Page.Peek());
        Assert.NotNull(session.FindById("history-export"));

        var oneMinute = session.FindById("history-window-60");
        Assert.NotNull(oneMinute);
        session.Click(oneMinute!);
        session.Click(session.FindById("history-metric-memory")!);
        Assert.NotNull(session.FindById("history-window-60"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void DefaultTheme_IsLight_AndCustomTitleBar_ExposesCaptionButtons()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        Assert.True(store.IsLight.Peek());
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        Assert.NotNull(session.FindById("titlebar"));
        Assert.NotNull(session.FindById("title-drag"));
        var pin = session.FindById("title-pin");
        Assert.NotNull(pin);
        Assert.NotNull(session.FindById("title-minimize"));
        Assert.NotNull(session.FindById("title-maximize"));
        Assert.NotNull(session.FindById("title-close"));
        // Secondary actions live in the ⋯ menu (redesign A keeps the header to search + tabs).
        Assert.Null(session.FindById("refresh-now"));
        session.Click(session.FindById("more-menu")!);
        Assert.NotNull(session.FindById("header-menu"));
        Assert.NotNull(session.FindById("refresh-now"));
        Assert.NotNull(session.FindById("toggle-theme"));
        store.CloseMenu();
        session.Settle(2);
        Assert.Null(session.FindById("header-menu"));
        Assert.Null(session.FindById("title-minimize")!.GetAttribute("data-noop"));
        Assert.False(store.IsTopmost.Peek());
        session.Click(pin!);
        Assert.True(store.IsTopmost.Peek());
        Assert.Contains("active", session.FindById("title-pin")!.GetAttribute("class") ?? "");
        session.Click(session.FindById("title-pin")!);
        Assert.False(store.IsTopmost.Peek());
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ApplicationsView_ParentRow_CarriesAggregatedMemory_AndRightClickMenuWorks()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.SetColumnVisible(ProcessSortColumn.Memory, true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);

        var edgeParent = session.Descendants().First(e =>
            e.GetAttribute("data-app-parent") == "true" && e.GetAttribute("data-process-id") == "11020");
        Assert.Equal("4", edgeParent.GetAttribute("data-member-count"));
        long shownMemory = long.Parse(edgeParent.GetAttribute("data-memory-bytes")!, System.Globalization.CultureInfo.InvariantCulture);
        var snap = store.Snapshot.Peek();
        long expected = snap.Processes.Where(p => p.Pid is 11020 or 12040 or 13480 or 15120)
            .Sum(p => p.EffectivePrivateWorkingSetBytes);
        Assert.Equal(expected, shownMemory);
        var memoryCell = session.Descendants().First(e => e.GetAttribute("data-memory") == expected.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains("提交内存", memoryCell.GetAttribute("title"));

        // Demo data exposes an explicit simulated leak badge on Teams.
        Assert.Contains(session.Descendants(), e => e.GetAttribute("data-leak") == "memory" && e.GetAttribute("data-process-id") == "15420");

        session.RightClick(edgeParent);
        Assert.NotNull(store.ContextMenu.Peek());
        Assert.NotNull(session.FindById("context-menu"));
        Assert.NotNull(session.FindById("ctx-kill-all"));
        Assert.NotNull(session.FindById("ctx-eco"));
        Assert.NotNull(session.FindById("ctx-copy-name"));

        // The Windows priority selector must not issue requests on macOS.
        session.Click(session.FindById("ctx-priority")!);
        if (OperatingSystem.IsMacOS())
        {
            Assert.False(store.ContextPriorityOpen.Peek());
            Assert.Null(session.FindById("ctx-priority-normal"));
            Assert.Null(store.Pending.Peek());
            Assert.Equal(0, session.ErrorCount);
            return;
        }
        Assert.True(store.ContextPriorityOpen.Peek());
        Assert.NotNull(session.FindById("ctx-priority-normal"));
        session.Click(session.FindById("ctx-priority-normal")!);
        Assert.Null(store.ContextMenu.Peek());
        Assert.NotNull(store.Pending.Peek());
        store.DismissPending();
        session.Settle(2);
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ContextMenu_CollapseAppParent_AndOutsideClickCloses()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        var parent = session.Descendants().First(e =>
            e.GetAttribute("data-app-parent") == "true" && e.GetAttribute("data-process-id") == "11020");
        // Multi-instance applications start collapsed by default.
        Assert.Equal("true", parent.GetAttribute("data-collapsed"));
        Assert.DoesNotContain(session.Descendants(), e => e.GetAttribute("data-process-id") == "12040");

        session.RightClick(parent);
        Assert.NotNull(session.FindById("ctx-expand"));
        session.Click(session.FindById("ctx-expand")!);
        Assert.Null(store.ContextMenu.Peek());
        Assert.False(store.IsCollapsed("app:11020"));
        Assert.Contains(session.Descendants(), e => e.GetAttribute("data-process-id") == "12040");

        parent = session.Descendants().First(e => e.GetAttribute("data-process-id") == "11020" && e.GetAttribute("data-app-parent") == "true");
        session.RightClick(parent);
        Assert.NotNull(session.FindById("ctx-collapse"));
        session.Click(session.FindById("ctx-collapse")!);
        Assert.Null(store.ContextMenu.Peek());
        Assert.True(store.IsCollapsed("app:11020"));
        // Collapsed parent stays visible with aggregate memory; child rows disappear.
        var collapsed = session.Descendants().First(e => e.GetAttribute("data-process-id") == "11020" && e.GetAttribute("data-app-parent") == "true");
        Assert.Equal("true", collapsed.GetAttribute("data-collapsed"));
        Assert.DoesNotContain(session.Descendants(), e => e.GetAttribute("data-process-id") == "12040");

        // Right click again opens menu; clicking outside closes it without triggering a row action.
        session.RightClick(collapsed);
        Assert.NotNull(session.FindById("context-menu"));
        session.ClickAt(6, 6);
        Assert.Null(store.ContextMenu.Peek());
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ContextMenu_OnCategoryGroup_OffersCollapseButNoKill()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);
        var bgGroup = session.FindByAttribute("data-group", "group:bg");
        Assert.NotNull(bgGroup);
        session.RightClick(bgGroup!);
        Assert.NotNull(session.FindById("context-menu"));
        Assert.NotNull(session.FindById("ctx-collapse"));
        Assert.Null(session.FindById("ctx-kill-all"));
        Assert.Null(session.FindById("ctx-kill"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void LanguageSwitch_FromSettings_UpdatesUiImmediately_AndPersistsUntilChanged()
    {
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 6);
            Assert.Equal(AppLanguage.ZhHans, store.Language);
            Assert.Equal("设置", Loc.T("设置"));

            session.Click(session.FindById("settings-language-en")!);
            Assert.Equal(AppLanguage.English, store.Language);
            Assert.Equal("Settings", Loc.T("设置"));
            Assert.Equal("Language & Region", Loc.T("语言与区域"));
            Assert.Equal("English", Localizer.LanguageName(AppLanguage.English));

            session.Click(session.FindById("settings-language-ko")!);
            Assert.Equal(AppLanguage.Korean, store.Language);
            Assert.Equal("설정", Loc.T("设置"));
            Assert.Equal("언어 및 지역", Loc.T("语言与区域"));
            Assert.Equal("한국어", Localizer.LanguageName(AppLanguage.Korean));

            // Reset UI defaults returns the UI language to Simplified Chinese.
            store.ResetUiDefaults();
            session.Settle(3);
            Assert.Equal(AppLanguage.ZhHans, store.Language);
            Assert.Equal("设置", Loc.T("设置"));
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(AppLanguage.ZhHans);
        }
    }

    [Fact]
    public void HeaderLanguageButton_CyclesLanguages_AndSettingsCloseBehaviorToggleWorks()
    {
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
            session.Click(session.FindById("more-menu")!); // language cycling stays open inside the ⋯ menu
            var langButton = session.FindById("lang-switch");
            Assert.NotNull(langButton);
            Assert.Equal(AppLanguage.ZhHans, store.Language);
            session.Click(session.FindById("lang-switch")!);
            Assert.Equal(AppLanguage.English, store.Language);
            Assert.Equal("Settings", Loc.T("设置"));
            session.Click(session.FindById("lang-switch")!);
            Assert.Equal(AppLanguage.Korean, store.Language);
            session.Click(session.FindById("lang-switch")!);
            Assert.Equal(AppLanguage.ZhHans, store.Language);

            store.Navigate(AwamPage.Settings);
            session.Settle(3);
            Assert.True(store.CloseToTray.Peek());
            session.Click(session.FindById("settings-close-exit")!);
            Assert.False(store.CloseToTray.Peek());
            session.Click(session.FindById("settings-close-tray")!);
            Assert.True(store.CloseToTray.Peek());
            session.Click(session.FindById("settings-close-exit")!);
            Assert.False(store.CloseToTray.Peek());
            store.ResetUiDefaults();
            session.Settle(2);
            Assert.True(store.CloseToTray.Peek());
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(AppLanguage.ZhHans);
        }
    }

    [Fact]
    public void PointerDrag_Header_ReordersColumns_AndResizeHandleChangesWidth()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        // Default view shows name + PID, CPU, I/O and network; the column picker reveals the other eight.
        Assert.Equal(5, store.TableLayout.Peek().Order.Count);
        Assert.Null(session.FindById("sort-commit"));
        Assert.NotNull(session.FindById("sort-io"));
        Assert.NotNull(session.FindById("sort-net"));
        Assert.Null(session.FindById("sort-handles"));
        Assert.Null(session.FindById("sort-memory"));
        session.Click(session.FindById("open-columns")!);
        foreach (var id in new[] { "col-toggle-memory", "col-toggle-commit", "col-toggle-read", "col-toggle-write", "col-toggle-gpu", "col-toggle-threads", "col-toggle-handles", "col-toggle-priority" })
            session.Click(session.FindById(id)!);
        Assert.Equal(13, store.TableLayout.Peek().Order.Count);
        store.CloseMenu();
        session.Settle(2);
        var layout0 = store.TableLayout.Peek();
        Assert.Equal(ProcessSortColumn.Name, layout0.Order[0]);
        Assert.True(layout0.Width(ProcessSortColumn.Memory) > 60);

        var cpuHeader = session.FindById("sort-cpu")!;
        var memoryHeader = session.FindById("sort-memory")!;
        session.Drag(cpuHeader, memoryHeader);
        var afterDrag = store.TableLayout.Peek();
        int cpuIndex = afterDrag.Order.ToList().IndexOf(ProcessSortColumn.Cpu);
        int memIndex = afterDrag.Order.ToList().IndexOf(ProcessSortColumn.Memory);
        Assert.True(cpuIndex > memIndex, $"expected CPU after Memory, got cpu={cpuIndex} mem={memIndex} order={string.Join(',', afterDrag.Order)}");

        // A normal header click still sorts after dragging/resizing (no stuck click suppression).
        session.Click(session.FindById("sort-cpu")!);
        Assert.Equal(ProcessSortColumn.Cpu, store.SortColumn.Peek());
        Assert.True(store.SortDescending.Peek());

        double before = store.TableLayout.Peek().Width(ProcessSortColumn.Memory);
        var handle = session.FindById("th-resize-memory");
        Assert.NotNull(handle);
        session.DragBy(handle!, 48, 0);
        double after = store.TableLayout.Peek().Width(ProcessSortColumn.Memory);
        Assert.True(after >= before + 35, $"expected width {before} to grow by ~48, got {after}");

        // The flexible name column also becomes explicitly resizable after its resize handle is dragged.
        double nameBefore = store.TableLayout.Peek().Width(ProcessSortColumn.Name);
        var nameHandle = session.FindById("th-resize-name");
        Assert.NotNull(nameHandle);
        session.DragBy(nameHandle!, -42, 0);
        double nameAfter = store.TableLayout.Peek().Width(ProcessSortColumn.Name);
        Assert.True(nameAfter <= nameBefore - 30, $"expected name width {nameBefore} to shrink by ~42, got {nameAfter}");
        Assert.False(store.TableLayout.Peek().NameFlexible);
        Assert.NotNull(session.FindById("sort-priority"));
        // Every process row remains a 13-cell grid cell set after reorder/resize (including handles, I/O and network).
        var row = session.Descendants().First(e => e.GetAttribute("data-process-id") is not null);
        Assert.Equal(13, row.Children.Count);
        Assert.Equal(0, session.ErrorCount);
        session.Click(session.FindById("open-columns")!);
        Assert.NotNull(session.FindById("col-toggle-io"));
        Assert.NotNull(session.FindById("col-toggle-net"));
        Assert.NotNull(session.FindById("col-toggle-handles"));
        store.CloseMenu();
        session.Settle(2);
        session.Click(session.FindById("sort-handles")!);
        Assert.Equal(ProcessSortColumn.Handles, store.SortColumn.Peek());
        session.Click(session.FindById("sort-io")!);
        Assert.Equal(ProcessSortColumn.Io, store.SortColumn.Peek());
        session.Click(session.FindById("sort-net")!);
        Assert.Equal(ProcessSortColumn.Net, store.SortColumn.Peek());
        Assert.True(store.SortDescending.Peek());
        Assert.Equal(0, session.ErrorCount);
        Assert.Contains(session.Descendants(), e => (e.GetAttribute("class") ?? "").Contains("table-viewport"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ProcessTable_CommitColumnSorts_AndOverflowProvidesHorizontalScrollContainer()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        // Show every optional column (the default view has five) so widened columns overflow the viewport.
        foreach (var optional in new[] { ProcessSortColumn.Memory, ProcessSortColumn.Commit, ProcessSortColumn.DiskRead, ProcessSortColumn.DiskWrite, ProcessSortColumn.Gpu, ProcessSortColumn.Threads, ProcessSortColumn.Handles, ProcessSortColumn.Priority })
            store.SetColumnVisible(optional, true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        var commitHeader = session.FindById("sort-commit");
        Assert.NotNull(commitHeader);
        session.Click(commitHeader!);
        Assert.Equal(ProcessSortColumn.Commit, store.SortColumn.Peek());
        Assert.True(store.SortDescending.Peek());
        var firstRow = session.Descendants().First(e => e.GetAttribute("data-process-id") is not null);
        // Expanded process rows expose the commit value in their cells (in addition to memory).
        Assert.Contains(session.Descendants(), e => (e.GetAttribute("title") ?? "").Contains("提交内存"));

        // Force several columns wider than the viewport; the inner scroll canvas must exceed the viewport and the
        // viewport uses horizontal auto-scroll while each column keeps its exact width.
        store.BeginColumnResize(ProcessSortColumn.Cpu, 0, 260);
        store.UpdateColumnResize(340);
        store.EndColumnResize();
        store.BeginColumnResize(ProcessSortColumn.Memory, 0);
        store.UpdateColumnResize(300);
        store.EndColumnResize();
        foreach (var extra in new[] { ProcessSortColumn.DiskRead, ProcessSortColumn.DiskWrite })
        {
            store.BeginColumnResize(extra, 0);
            store.UpdateColumnResize(200);
            store.EndColumnResize();
        }
        session.Settle(3);
        var viewport = session.Descendants().First(e => (e.GetAttribute("class") ?? "").Contains("table-viewport"));
        var inner = session.Descendants().First(e => (e.GetAttribute("class") ?? "").Contains("table-scroll"));
        Assert.True(inner.BoundingRect.Width > viewport.BoundingRect.Width + 100,
            $"expected inner table width {inner.BoundingRect.Width} to exceed viewport {viewport.BoundingRect.Width}");
        Assert.True(store.TableLayout.Peek().MinTableWidth > viewport.BoundingRect.Width);
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ProcessRows_UseIconGlyphs_NotFilenameInitials_AndHeaderHasRepoAndUpdateEntries()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        session.Click(session.FindById("more-menu")!);
        Assert.NotNull(session.FindById("open-repo"));
        Assert.NotNull(session.FindById("open-updates"));
        store.CloseMenu();
        session.Settle(2);
        var row = session.Descendants().First(e => e.GetAttribute("data-process-id") is not null);
        Assert.Contains(session.Descendants(), e => (e.GetAttribute("class") ?? "").Contains("app-icon"));
        Assert.DoesNotContain(session.Descendants(), e => (e.GetAttribute("class") ?? "").Contains("pbadge"));
        Assert.NotNull(session.FindById("titlebar"));
        Assert.NotNull(AppIcon.WindowBitmap);
        Assert.Equal(128, AppIcon.WindowBitmap.Width);
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void UpdateDialog_ShowsChangelogAndToggles_AndCloses()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.AvailableUpdate.Value = new UpdateRelease(
            "v9.9.9", "Awam v9.9.9", "- Added feature X\n- Fixed bug Y",
            "https://example.test/releases/v9.9.9", "2026-12-16T00:00:00Z",
            "https://example.test/Awam.exe", "Awam.exe", 123456);
        store.OpenUpdateDialog();
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        Assert.True(store.UpdateDialogOpen.Peek());
        Assert.NotNull(session.FindById("update-close"));
        if (!OperatingSystem.IsWindows())
        {
            Assert.NotNull(session.FindById("update-open-release"));
            Assert.Null(session.FindById("update-download"));
            Assert.Null(session.FindById("update-auto-toggle"));
            session.Click(session.FindById("update-close")!);
            Assert.False(store.UpdateDialogOpen.Peek());
            Assert.Equal(0, session.ErrorCount);
            return;
        }
        Assert.NotNull(session.FindById("update-check"));
        Assert.NotNull(session.FindById("update-download"));
        Assert.Equal("v9.9.9", session.FindByAttribute("data-release", "v9.9.9")?.GetAttribute("data-release"));
        Assert.Contains("Added feature X", session.Descendants().First(e => e.GetAttribute("data-notes") is not null).GetAttribute("data-notes")!);
        Assert.Contains(session.Descendants(), e => (e.GetAttribute("data-notes") ?? "").Contains("Added feature X"));

        Assert.True(store.UpdateAutoUpdate.Peek());
        session.Click(session.FindById("update-auto-toggle")!);
        Assert.False(store.UpdateAutoUpdate.Peek());
        Assert.True(store.UpdateAllowPrerelease.Peek());
        session.Click(session.FindById("update-allow-toggle")!);
        Assert.False(store.UpdateAllowPrerelease.Peek());
        session.Click(session.FindById("update-close")!);
        Assert.False(store.UpdateDialogOpen.Peek());
        Assert.Equal(0, session.ErrorCount);
    }
}
