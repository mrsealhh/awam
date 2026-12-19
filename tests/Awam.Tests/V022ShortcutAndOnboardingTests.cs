using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Awam.App;
using Awam.Core;
using AwAUI.Platform;
using Xunit;

namespace Awam.Tests;

public class V022ShortcutAndOnboardingTests
{
    static string NewTempDir(string tag)
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-v022-" + tag + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    static void Cleanup(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
    }

    static int[] VisiblePids(AwamStore store, bool favorites)
    {
        var snap = store.Snapshot.Peek();
        var rows = favorites
            ? ProcessViewLogic.BuildFavoriteRows(snap, store.Favorites, store.SortColumn.Peek(), store.SortDescending.Peek(),
                key => !store.IsFavoriteGroupExpanded(key), store.GetLeak)
            : ProcessViewLogic.BuildRows(snap, store.ViewMode.Peek(), store.Query.Peek(), store.SortColumn.Peek(),
                store.SortDescending.Peek(), store.IsCollapsed, store.GetLeak);
        return rows.Where(r => !r.IsGroup).Select(r => r.Process.Pid).Distinct().OrderBy(pid => pid).ToArray();
    }

    static int[] SelectedPids(AwamStore store) =>
        store.GetSelectedProcesses().Select(p => p.Pid).OrderBy(pid => pid).ToArray();

    [Fact]
    public void ShortcutHelp_F1TogglesAndEscCloses_ListsShortcutsAndGlobalHotkeys()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);

        Assert.Null(session.FindById("shortcut-help-overlay"));
        session.PressKey(PhysicalKey.F1);
        Assert.True(store.ShortcutHelpOpen.Peek());
        var overlay = session.FindById("shortcut-help-overlay");
        Assert.NotNull(overlay);
        Assert.NotNull(session.FindById("shortcut-help-close"));
        string content = overlay!.TextContent ?? string.Empty;
        foreach (string token in new[]
        {
            "Ctrl+1–9", "Ctrl+Tab", "Shift+Tab", "Ctrl+F", "Ctrl+P", "Ctrl+L", "F5",
            "Ctrl+A", "Alt+E", "F1", "Esc", "Delete", "Ctrl+Alt+Esc", "Shift+Space",
        })
            Assert.Contains(token, content);

        session.Click(session.FindById("shortcut-help-close")!);
        Assert.False(store.ShortcutHelpOpen.Peek());
        Assert.Null(session.FindById("shortcut-help-overlay"));
        session.FindById("app-root")!.Focus();
        session.Settle(1);

        session.PressKey(PhysicalKey.F1);
        Assert.True(store.ShortcutHelpOpen.Peek());
        session.PressKey(PhysicalKey.F1);
        Assert.False(store.ShortcutHelpOpen.Peek());
        Assert.Null(session.FindById("shortcut-help-overlay"));

        session.PressKey(PhysicalKey.F1);
        Assert.NotNull(session.FindById("shortcut-help-overlay"));
        session.PressKey(PhysicalKey.Escape);
        Assert.False(store.ShortcutHelpOpen.Peek());
        Assert.Null(session.FindById("shortcut-help-overlay"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void CtrlA_SelectsVisibleProcesses_RespectsViewQueryInputAndModal()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);

        int version = store.SelectionVersion.Peek();
        session.PressKey(PhysicalKey.KeyA, KeyModifiers.Control);
        var expected = VisiblePids(store, favorites: false);
        Assert.True(expected.Length > 0);
        Assert.Equal(expected.Length, store.SelectedCount);
        Assert.Equal(expected, SelectedPids(store));
        Assert.Contains(store.SelectedPid.Peek(), expected);
        Assert.True(store.SelectionVersion.Peek() > version);

        // Switching to the flat list changes the visible set; Ctrl+A replaces the selection.
        store.SetViewMode(ProcessViewMode.List);
        session.Settle(2);
        session.PressKey(PhysicalKey.KeyA, KeyModifiers.Control);
        var listExpected = VisiblePids(store, favorites: false);
        Assert.True(listExpected.Length > expected.Length);
        Assert.Equal(listExpected, SelectedPids(store));

        // Search filters the visible rows; Ctrl+A only selects matching rows.
        store.SetQuery("edge");
        session.Settle(2);
        session.PressKey(PhysicalKey.KeyA, KeyModifiers.Control);
        var queryExpected = VisiblePids(store, favorites: false);
        Assert.True(queryExpected.Length > 0);
        Assert.True(queryExpected.Length < listExpected.Length);
        Assert.Equal(queryExpected, SelectedPids(store));

        // A modal confirmation blocks Ctrl+A.
        store.RequestConfirm("测试", "模态框阻止全选。", "确定", false, () => Task.CompletedTask);
        session.Settle(2);
        store.ClearSelection();
        session.Settle(2);
        session.PressKey(PhysicalKey.KeyA, KeyModifiers.Control);
        Assert.Equal(0, store.SelectedCount);
        Assert.Equal(0, store.SelectedPid.Peek());
        store.DismissPending();
        session.Settle(2);

        // Focused search input is editing: Ctrl+A must not replace the process selection.
        store.SetQuery(string.Empty);
        session.Settle(2);
        session.PressKey(PhysicalKey.KeyA, KeyModifiers.Control);
        var beforeInput = SelectedPids(store);
        Assert.NotEmpty(beforeInput);
        var search = session.FindById("global-search");
        Assert.NotNull(search);
        session.Click(search!);
        session.PressKey(PhysicalKey.KeyA, KeyModifiers.Control);
        Assert.Equal(beforeInput, SelectedPids(store));
        session.FindById("app-root")!.Focus();
        session.Settle(1);

        // Favorites page uses the favorite row model (collapsed favorites show only their root row).
        store.SetFavoriteImage("msedge.exe", true);
        store.SetFavoriteImage("chrome.exe", true);
        store.Navigate(AwamPage.Favorites);
        session.Settle(3);
        session.PressKey(PhysicalKey.KeyA, KeyModifiers.Control);
        var favExpected = VisiblePids(store, favorites: true);
        Assert.True(favExpected.Length > 0);
        Assert.Equal(favExpected, SelectedPids(store));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void AltE_RequestsKillConfirmation_LikeDelete_AndSkipsWhileEditing()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);

        store.SelectProcessExplicit(11020);
        session.Settle(2);
        session.PressKey(PhysicalKey.KeyE, KeyModifiers.Alt);
        var single = store.Pending.Peek();
        Assert.NotNull(single);
        Assert.Contains("结束任务", single!.Title);
        Assert.Contains("11020", single.Message);
        store.DismissPending();
        session.Settle(2);
        Assert.Null(store.Pending.Peek());
        Assert.Equal(11020, store.SelectedPid.Peek());

        store.ToggleMultiSelection(12120);
        session.Settle(2);
        Assert.Equal(2, store.SelectedCount);
        session.PressKey(PhysicalKey.KeyE, KeyModifiers.Alt);
        var multi = store.Pending.Peek();
        Assert.NotNull(multi);
        Assert.Contains("结束所选进程", multi!.Title);
        Assert.Contains("2", multi.Message);
        store.DismissPending();
        session.Settle(2);
        Assert.Null(store.Pending.Peek());

        // Delete uses the same confirmation path when not editing.
        session.PressKey(PhysicalKey.Delete);
        var deletePending = store.Pending.Peek();
        Assert.NotNull(deletePending);
        Assert.Contains("结束所选进程", deletePending!.Title);
        store.DismissPending();
        session.Settle(2);

        // Typing in the search box must not trigger Alt+E either.
        session.Click(session.FindById("global-search")!);
        session.PressKey(PhysicalKey.KeyE, KeyModifiers.Alt);
        Assert.Null(store.Pending.Peek());
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ContextMenu_OffersSuspendResumeAndWindowActions_AndLocateButtonIsSafe()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);

        var row = session.Descendants().First(e => e.GetAttribute("data-process-id") == "11020");
        session.RightClick(row);
        Assert.NotNull(session.FindById("context-menu"));
        var suspend = session.FindById("ctx-suspend");
        var resume = session.FindById("ctx-resume");
        Assert.NotNull(suspend);
        Assert.NotNull(resume);
        foreach (string id in new[]
        {
            "ctx-window-front", "ctx-window-restore", "ctx-window-minimize", "ctx-window-maximize", "ctx-window-close",
        })
            Assert.NotNull(session.FindById(id));

        if (!ProcessActions.IsSuspensionSupported)
        {
            Assert.Contains("disabled", suspend!.GetAttribute("class") ?? string.Empty);
            Assert.Contains("disabled", resume!.GetAttribute("class") ?? string.Empty);
        }
        else if (OperatingSystem.IsWindows())
        {
            // Demo data must never touch real processes; clicking reports that safely and closes the menu.
            Assert.DoesNotContain("disabled", suspend!.GetAttribute("class") ?? string.Empty);
            session.Click(suspend!);
            Assert.Null(store.ContextMenu.Peek());
            Assert.Contains("演示数据", store.NoticeText.Peek() ?? string.Empty);
            Assert.Null(store.Pending.Peek());

            session.RightClick(session.Descendants().First(e => e.GetAttribute("data-process-id") == "11020"));
            Assert.NotNull(session.FindById("ctx-window-front"));
            session.Click(session.FindById("ctx-window-front")!);
            Assert.Null(store.ContextMenu.Peek());
            Assert.Contains("演示数据", store.NoticeText.Peek() ?? string.Empty);
        }

        // Protected targets are rejected before any async OS call.
        store.RequestSuspend(Environment.ProcessId, true, "Awam");
        Assert.Contains("受保护", store.NoticeText.Peek() ?? string.Empty);
        store.RequestWindowAction(Environment.ProcessId, ProcessWindowAction.Close, 0, "Awam");
        Assert.Contains("受保护", store.NoticeText.Peek() ?? string.Empty);
        Assert.Null(store.Pending.Peek());

        var locate = session.FindById("locate-foreground-window");
        Assert.NotNull(locate);
        if (OperatingSystem.IsWindows())
        {
            session.Click(locate!);
            session.Settle(2);
            Assert.NotNull(store.NoticeText.Peek());
            Assert.Equal(AwamPage.Processes, store.Page.Peek());
        }
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void Onboarding_FirstRunAppearsOnce_ClickStartPersists_LegacyPrefsStayQuiet_EscSkips()
    {
        string dir = NewTempDir("onboarding");
        try
        {
            string freshPath = Path.Combine(dir, "fresh.txt");
            var fresh = UserPreferences.Load(freshPath);
            Assert.True(fresh.IsFirstRun);
            Assert.False(fresh.OnboardingSeen);

            using (var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
            {
                store.AttachPreferences(fresh);
                Assert.True(store.OnboardingOpen.Peek());
                using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
                var card = session.FindById("onboarding-card");
                Assert.NotNull(card);
                Assert.NotNull(session.FindById("onboarding-start"));
                Assert.NotNull(session.FindById("onboarding-skip"));
                string content = card!.TextContent ?? string.Empty;
                Assert.Contains("欢迎使用 Awam", content);
                Assert.Contains("F1", content);

                // Non-blocking: F1 help still works; Escape closes help first and then skips onboarding.
                session.PressKey(PhysicalKey.F1);
                Assert.True(store.ShortcutHelpOpen.Peek());
                Assert.True(store.OnboardingOpen.Peek());
                session.PressKey(PhysicalKey.Escape);
                Assert.False(store.ShortcutHelpOpen.Peek());
                Assert.True(store.OnboardingOpen.Peek());
                session.PressKey(PhysicalKey.Escape);
                Assert.False(store.OnboardingOpen.Peek());
                Assert.Null(session.FindById("onboarding-card"));
                Assert.True(fresh.OnboardingSeen);
                Assert.Equal(0, session.ErrorCount);
            }

            Assert.True(File.Exists(freshPath));
            Assert.Contains("onboardingSeen=true", File.ReadAllText(freshPath));
            var reloaded = UserPreferences.Load(freshPath);
            Assert.False(reloaded.IsFirstRun);
            Assert.True(reloaded.OnboardingSeen);
            using (var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
            {
                store.AttachPreferences(reloaded);
                Assert.False(store.OnboardingOpen.Peek());
                using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
                Assert.Null(session.FindById("onboarding-card"));
                Assert.Equal(0, session.ErrorCount);
            }

            // A legacy preferences file without the key belongs to an upgraded user: no onboarding card.
            string legacyPath = Path.Combine(dir, "legacy.txt");
            File.WriteAllText(legacyPath, "language=zh-CN\nlight=true\ntheme=classic-light\n");
            var legacy = UserPreferences.Load(legacyPath);
            Assert.False(legacy.IsFirstRun);
            Assert.True(legacy.OnboardingSeen);
            using (var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
            {
                store.AttachPreferences(legacy);
                Assert.False(store.OnboardingOpen.Peek());
                using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
                Assert.Null(session.FindById("onboarding-card"));
                Assert.Equal(0, session.ErrorCount);
            }

            // Explicit onboardingSeen=false is respected and the "Skip" button persists the choice.
            string explicitPath = Path.Combine(dir, "explicit.txt");
            File.WriteAllText(explicitPath, "language=zh-CN\nlight=true\nonboardingSeen=false\n");
            var explicitFalse = UserPreferences.Load(explicitPath);
            Assert.False(explicitFalse.IsFirstRun);
            Assert.False(explicitFalse.OnboardingSeen);
            using (var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
            {
                store.AttachPreferences(explicitFalse);
                Assert.True(store.OnboardingOpen.Peek());
                using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
                var skip = session.FindById("onboarding-skip");
                Assert.NotNull(skip);
                session.Click(skip!);
                Assert.False(store.OnboardingOpen.Peek());
                Assert.Null(session.FindById("onboarding-card"));
                Assert.True(explicitFalse.OnboardingSeen);
                Assert.Equal(0, session.ErrorCount);
            }
            Assert.True(UserPreferences.Load(explicitPath).OnboardingSeen);

            // "Get started" also closes and persists on a fresh file.
            string startPath = Path.Combine(dir, "start.txt");
            var startPrefs = UserPreferences.Load(startPath);
            using (var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
            {
                store.AttachPreferences(startPrefs);
                using var session = HeadlessSession.Start(store, AwamPage.Favorites, light: true, frames: 5);
                var start = session.FindById("onboarding-start");
                Assert.NotNull(start);
                session.Click(start!);
                Assert.False(store.OnboardingOpen.Peek());
                Assert.Null(session.FindById("onboarding-card"));
                Assert.True(startPrefs.OnboardingSeen);
                Assert.Equal(0, session.ErrorCount);
            }
            var startReloaded = UserPreferences.Load(startPath);
            Assert.True(startReloaded.OnboardingSeen);
            Assert.False(startReloaded.IsFirstRun);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public void V022ShortcutAndOnboardingStrings_TranslateInAllSevenLanguages()
    {
        string[] keys =
        [
            "{0} (PID {1}) 是受保护的系统或当前进程，不能暂停。",
            "{0} (PID {1}) 是受保护的系统或当前进程，不能恢复。",
            "已暂停 {0} (PID {1})。",
            "已恢复 {0} (PID {1})。",
            "{0} (PID {1}) 暂停失败：{2}",
            "{0} (PID {1}) 恢复失败：{2}",
            "已对 {0} (PID {1}) 执行窗口操作：{2}。",
            "置于前台",
            "还原窗口",
            "最小化窗口",
            "最大化窗口",
            "关闭窗口",
            "{0} (PID {1}) 窗口操作失败：{2}",
            "当前系统不支持定位前台窗口。",
            "定位前台窗口",
            "未找到可定位的前台窗口。",
            "已定位前台窗口：{0} (PID {1})。",
            "已定位前台窗口「{0}」(PID {1})。",
            "已定位前台窗口进程 (PID {0})。",
            "暂停进程",
            "暂停进程（当前系统不支持）",
            "恢复进程",
            "恢复进程（当前系统不支持）",
            "窗口操作",
            "快捷键帮助",
            "关闭快捷键帮助",
            "窗口内快捷键",
            "切换页面（1–9 对应导航栏顺序）",
            "切换到下一个页面",
            "切换到上一个页面",
            "聚焦顶部搜索框",
            "暂停或继续采样",
            "切换浅色 / 深色主题",
            "立即刷新采样",
            "全选当前进程页或我的关注页中可见的进程",
            "结束选中的进程（弹出确认）",
            "结束选中的进程（与 Delete 相同确认流程）",
            "打开或关闭快捷键帮助",
            "关闭帮助 / 菜单 / 确认框，或清除多选",
            "Windows 全局热键（可在设置中自定义）",
            "（未启用）",
            "显示或隐藏主窗口",
            "连续按两次快速呼出主窗口",
            "全局热键由系统注册，可在设置中启用、停用或修改；格式无效或已被占用时会自动回滚并提示。",
            "按 F1 或 Esc 关闭；点击空白处也可关闭。",
            "欢迎使用 Awam",
            "轻量、原生、注重隐私的 Windows 任务管理器。",
            "轻量原生",
            "原生采样与渲染，启动快、占用低；默认浅色主题。",
            "隐私优先",
            "无遥测、无账号、无云端依赖，数据只留在本机。",
            "合并 Restart Manager 与句柄扫描，快速找出锁定文件的进程。",
            "本机 MCP",
            "使用 --mcp 可选开启只读 stdio 服务，方便 AI 工具排查。",
            "快捷键",
            "按 F1 随时查看全部快捷键与可自定义的全局热键。",
            "按 Esc 可跳过",
            "跳过",
            "开始使用",
        ];
        foreach (string key in keys)
        {
            foreach (AppLanguage language in Enum.GetValues<AppLanguage>())
            {
                string translated = Localizer.Translate(language, key);
                Assert.False(string.IsNullOrWhiteSpace(translated), $"{key} -> {language}");
                if (language != AppLanguage.ZhHans)
                    Assert.NotEqual(key, translated);
            }
        }
    }
}
