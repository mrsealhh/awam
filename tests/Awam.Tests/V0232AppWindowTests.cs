using System.Collections.Generic;
using System.Linq;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V0232AppWindowTests
{
    [Theory]
    [InlineData(false, "Qt51514QWindowIcon", "微信", 1587, 1002)]
    [InlineData(false, "Chrome_WidgetWin_1", "uTools", 258, 422)]
    [InlineData(false, "Chrome_WidgetWin_1", "收益决策辅助系统 - ego", 1760, 1030)]
    [InlineData(false, "EVERYTHING_TASKBAR_NOTIFICATION", "", 0, 0)]
    [InlineData(false, "HRNETFLOWTRAY", "", 87, 48)]
    [InlineData(true, "WindowsForms10.Window.8.app", "爱秒云动态IP服务器远程管理", 199, 34)]
    [InlineData(true, "AwAUIWindow", "Awam · Awa Task Manager", 1280, 640)]
    [InlineData(true, "FLUTTER_RUNNER_WIN32_WINDOW", "", 159, 27)]
    public void IsApplicationWindow_RecognizesHiddenTrayAndOwnedMainWindows(bool visible, string cls, string title, int width, int height)
    {
        Assert.True(WindowEnumerator.IsApplicationWindow(visible, cls, title, width, height));
    }

    [Theory]
    [InlineData(false, "Chrome_WidgetWin_0", "", 0, 0)]
    [InlineData(false, "Chrome_WidgetWin_0", "", 1536, 814)]
    [InlineData(false, "Base_PowerMessageWindow", "", 0, 0)]
    [InlineData(false, "Chrome_SystemMessageWindow", "", 136, 38)]
    [InlineData(false, "crashpad_SessionEndWatcher", "", 136, 39)]
    [InlineData(false, "PushNotificationsPowerManagement", "Windows Push Notifications Platform", 0, 0)]
    [InlineData(false, "COMTASKSWINDOWCLASS", "Task Host Window", 136, 38)]
    [InlineData(false, "Dwm", "DWM Notification Window", 159, 27)]
    [InlineData(false, "tooltips_class32", "tip", 100, 20)]
    [InlineData(false, "UURemoteClass", "HiddenWindow", 1229, 671)]
    [InlineData(false, "Qt51514QWindowIcon", "message-only", 0, 0)]
    [InlineData(true, "Tao Thread Event Target", "", 14, 14)]
    [InlineData(true, "UnknownCustomHelperWindow", "", 200, 40)]
    public void IsApplicationWindow_RejectsHelperMessageOnlyAndSystemWindows(bool visible, string cls, string title, int width, int height)
    {
        Assert.False(WindowEnumerator.IsApplicationWindow(visible, cls, title, width, height));
    }

    static ProcessInfo P(int pid, int parent, string name, ProcessCategory cat, long createTime = 0)
    {
        var meta = ProcessCatalog.Get(name);
        return new ProcessInfo(pid, parent, 1, name, meta, cat, 1, 100L * 1048576, 80L * 1048576, 0, 0, 4, 10, 0x20, createTime, 0, 60L * 1048576);
    }

    static MonitorSnapshot Snapshot(params ProcessInfo[] procs) => new()
    {
        IsEmpty = false,
        Processes = procs,
        MemoryTotalBytes = 32L * 1024 * 1024 * 1024,
        TotalProcesses = procs.Length,
    };

    [Fact]
    public void ApplicationsView_KeepsTrayAppsAsSiblingRoots_AndOnlyNestsRealChildHelpers()
    {
        // Live Windows shape: Explorer launches Weixin/Everything/uTools/remote helper; Weixin launches ego
        // and its WeChatAppEx helpers. Window detection now marks hidden/tray apps as Application, so none of
        // those apps may be swallowed into Explorer's cluster; actual parent-child helpers still nest.
        var snap = Snapshot(
            P(100, 0, "explorer.exe", ProcessCategory.Application, 1),
            P(8052, 100, "Everything.exe", ProcessCategory.Application, 2),
            P(17172, 100, "Weixin.exe", ProcessCategory.Application, 3),
            P(13888, 17172, "WeChatAppEx.exe", ProcessCategory.Background, 4),
            P(18876, 13888, "WeChatAppEx.exe", ProcessCategory.Background, 5),
            P(39472, 17172, "ego.exe", ProcessCategory.Application, 6),
            P(2816, 39472, "ego.exe", ProcessCategory.Background, 7),
            P(8040, 100, "uTools.exe", ProcessCategory.Application, 8),
            P(6952, 100, "远程助手.exe", ProcessCategory.Application, 9));

        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, null, ProcessSortColumn.Name, false, static _ => false);
        var roots = rows.Where(r => !r.IsGroup && r.IsApplicationRoot).Select(r => r.Process.Pid).ToHashSet();
        Assert.Equal(new HashSet<int> { 100, 8052, 17172, 39472, 8040, 6952 }, roots);

        var explorer = rows.Single(r => !r.IsGroup && r.Process.Pid == 100);
        Assert.Equal(1, explorer.MemberCount);

        var weixin = rows.Single(r => !r.IsGroup && r.Process.Pid == 17172);
        Assert.Equal(3, weixin.MemberCount);
        Assert.DoesNotContain(weixin.Members, m => m.Pid is 39472 or 2816);
        Assert.Contains(rows, r => !r.IsGroup && r.Process.Pid == 13888 && r.Depth == 1);
        Assert.Contains(rows, r => !r.IsGroup && r.Process.Pid == 18876 && r.Depth == 2);

        var ego = rows.Single(r => !r.IsGroup && r.Process.Pid == 39472);
        Assert.Equal(2, ego.MemberCount);
        Assert.Contains(rows, r => !r.IsGroup && r.Process.Pid == 2816 && r.Depth == 1);

        var everything = rows.Single(r => !r.IsGroup && r.Process.Pid == 8052);
        Assert.Equal(1, everything.MemberCount);
    }
}
