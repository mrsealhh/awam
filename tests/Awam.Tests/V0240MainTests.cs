using System;
using System.IO;
using System.Linq;
using Awam.App;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V0240MainTests
{
    static string TempDir(string tag)
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-" + tag + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void DefaultProcessColumns_AreNamePidCpuIoNet()
    {
        Assert.Equal(
            [ProcessSortColumn.Name, ProcessSortColumn.Pid, ProcessSortColumn.Cpu, ProcessSortColumn.Io, ProcessSortColumn.Net],
            ProcessTableLayout.Default.Order.ToArray());
        Assert.True(ProcessTableLayout.Default.NameFlexible);
    }

    [Fact]
    public void LegacyDefaultProcessLayout_MigratesToCompactDefault()
    {
        string dir = TempDir("layout-migrate");
        try
        {
            var legacy = ProcessTableLayout.Default
                .WithVisible(ProcessSortColumn.Memory, true)
                .WithVisible(ProcessSortColumn.DiskRead, true)
                .WithVisible(ProcessSortColumn.DiskWrite, true);
            Assert.Equal(
                [ProcessSortColumn.Name, ProcessSortColumn.Pid, ProcessSortColumn.Cpu, ProcessSortColumn.Memory,
                 ProcessSortColumn.DiskRead, ProcessSortColumn.DiskWrite, ProcessSortColumn.Io, ProcessSortColumn.Net],
                legacy.Order.ToArray());
            Assert.True(ProcessTableLayout.IsLegacyDefault(legacy));

            string path = Path.Combine(dir, "preferences.txt");
            var prefs = UserPreferences.Load(path);
            prefs.ColumnLayouts["process"] = legacy.Serialize();
            prefs.Save();

            var reloaded = UserPreferences.Load(path);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            store.AttachPreferences(reloaded);
            Assert.Equal(ProcessTableLayout.Default.Order.ToArray(), store.TableLayout.Peek().Order.ToArray());
            Assert.Equal(5, store.TableLayout.Peek().Order.Count);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void CpuSingleCoreView_HasBackButtonReturningToCoreGrid()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.PerformanceDevice.Value = 1;
        store.PerformanceShowCores.Value = true;
        using var session = HeadlessSession.Start(store, AwamPage.Performance, light: true, frames: 6);
        Assert.NotNull(session.FindById("perf-core-0"));
        Assert.Null(session.FindById("perf-core-back"));

        session.Click(session.FindById("perf-core-0")!);
        Assert.NotNull(session.FindById("perf-core-back"));
        Assert.Null(session.FindById("perf-core-1"));

        session.Click(session.FindById("perf-core-back")!);
        Assert.Null(session.FindById("perf-core-back"));
        Assert.NotNull(session.FindById("perf-core-1"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ProcessOverview_DefaultShown_ToggleHidesAndPersists()
    {
        string dir = TempDir("overview");
        try
        {
            var previous = Loc.Current;
            string path = Path.Combine(dir, "preferences.txt");
            var prefs = UserPreferences.Load(path);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            store.AttachPreferences(prefs);
            Assert.True(store.ShowProcessOverview.Peek());
            using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);
            Assert.Contains(session.Descendants(), e => (e.GetAttribute("class") ?? "").Split(' ').Contains("overview"));

            store.SetShowProcessOverview(false);
            session.Settle(3);
            Assert.DoesNotContain(session.Descendants(), e => (e.GetAttribute("class") ?? "").Split(' ').Contains("overview"));
            Assert.False(UserPreferences.Load(path).ShowProcessOverview);

            store.Navigate(AwamPage.Settings);
            session.Settle(3);
            var toggle = session.FindById("settings-process-overview");
            Assert.NotNull(toggle);
            session.Click(toggle!);
            Assert.True(store.ShowProcessOverview.Peek());
            Assert.True(UserPreferences.Load(path).ShowProcessOverview);
            Assert.Equal(0, session.ErrorCount);
            Loc.Set(previous);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void ApplicationsView_DefaultsCollapsed_AndSearchRevealsMatchingChildren()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);
        var edge = session.Descendants().First(e => e.GetAttribute("data-process-id") == "11020" && e.GetAttribute("data-app-parent") == "true");
        Assert.Equal("true", edge.GetAttribute("data-collapsed"));
        Assert.True(store.IsCollapsed("app:11020"));
        Assert.DoesNotContain(session.Descendants(), e => e.GetAttribute("data-process-id") == "12040");

        session.Click(session.FindByAttribute("data-app-toggle", "11020")!);
        session.Settle(2);
        Assert.Equal("false", session.Descendants().First(e => e.GetAttribute("data-process-id") == "11020").GetAttribute("data-collapsed"));
        Assert.Contains(session.Descendants(), e => e.GetAttribute("data-process-id") == "12040");

        store.SetQuery("msedge");
        session.Settle(3);
        Assert.Contains(session.Descendants(), e => e.GetAttribute("data-process-id") == "12040");
        Assert.Equal(0, session.ErrorCount);
    }
}
