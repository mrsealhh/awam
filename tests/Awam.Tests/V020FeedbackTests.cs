using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using Awam.App;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V020FeedbackTests
{
    [Fact]
    public void TableLayouts_DefaultToProportionalFitTracksWithReadableMinima()
    {
        var columns = new DataTableColumn[]
        {
            new("a", "A", 400, 100, 800),
            new("b", "B", 500, 120, 800, Flexible: true),
        };
        var data = DataTableLayout.Create(columns);
        Assert.True(data.Flexible);
        Assert.Contains("minmax(100px, 400fr)", data.GridTemplate);
        Assert.Contains("minmax(120px, 500fr)", data.GridTemplate);
        Assert.Equal(Math.Ceiling((double)(100 + 120 + 3 + 22)), data.MinTableWidth, 3);

        var frozen = data.FreezeRendered(new System.Collections.Generic.Dictionary<string, double>
        {
            ["a"] = 420, ["b"] = 520,
        }, columns.ToDictionary(c => c.Id, c => c));
        Assert.False(frozen.Flexible);
        Assert.Contains("420px", frozen.GridTemplate);
        Assert.Contains("520px", frozen.GridTemplate);
        Assert.Equal(Math.Ceiling((double)(420 + 520 + 3 + 22)), frozen.MinTableWidth, 3);

        var process = ProcessTableLayout.Default;
        Assert.True(process.NameFlexible);
        Assert.Contains("minmax(120px, 240fr)", process.GridTemplate);
        Assert.Equal(Math.Ceiling((double)(120 + 4 * 42 + 4 * 3 + 22)), process.MinTableWidth, 3);
        foreach (var optional in new[] { ProcessSortColumn.Memory, ProcessSortColumn.Commit, ProcessSortColumn.DiskRead, ProcessSortColumn.DiskWrite, ProcessSortColumn.Gpu, ProcessSortColumn.Threads, ProcessSortColumn.Handles, ProcessSortColumn.Priority })
            process = process.WithVisible(optional, true);
        Assert.Equal(Math.Ceiling((double)(120 + 12 * 42 + 12 * 3 + 22)), process.MinTableWidth, 3);
        Assert.Equal(13, process.GridTemplate.Split("minmax(").Length - 1);
    }

    [Fact]
    public void ProcessAndSecondaryTables_FitViewportByDefault_WithoutHorizontalOverflow()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        foreach (var optional in new[] { ProcessSortColumn.Commit, ProcessSortColumn.Gpu, ProcessSortColumn.Threads, ProcessSortColumn.Handles, ProcessSortColumn.Priority })
            store.SetColumnVisible(optional, true);
        using (var processSession = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5, width: 1280, height: 840))
        {
            var viewport = processSession.Descendants().First(e => (e.GetAttribute("class") ?? "").Contains("table-viewport"));
            var inner = processSession.Descendants().First(e => (e.GetAttribute("class") ?? "").Contains("table-scroll"));
            Assert.True(inner.BoundingRect.Width <= viewport.BoundingRect.Width + 0.5,
                $"default process table overflowed: inner={inner.BoundingRect.Width}, viewport={viewport.BoundingRect.Width}, maxX={viewport.ScrollController.MaxOffset.X}, contentW={viewport.ScrollController.ContentSize.Width}");
            Assert.True(viewport.ScrollController.MaxOffset.X <= 0.5,
                $"default process table has horizontal overflow: maxX={viewport.ScrollController.MaxOffset.X}, content={viewport.ScrollController.ContentSize.Width}, viewport={viewport.ScrollController.ViewportSize.Width}");
            Assert.Equal(0, processSession.ErrorCount);
        }

        foreach (var page in new[] { AwamPage.Services, AwamPage.Startup, AwamPage.Connections, AwamPage.Files })
        {
            using var session = HeadlessSession.Start(store, page, light: true, frames: 20, width: 1100, height: 800);
            var vp = session.Descendants().FirstOrDefault(e => (e.GetAttribute("class") ?? "").Contains("table-viewport"));
            if (vp is null) continue;
            var table = session.Descendants().FirstOrDefault(e => (e.GetAttribute("class") ?? "").Contains("table-scroll"));
            if (table is not null)
            {
                Assert.True(table.BoundingRect.Width <= vp.BoundingRect.Width + 0.5,
                    $"{page} table overflowed: inner={table.BoundingRect.Width}, viewport={vp.BoundingRect.Width}");
                Assert.True(vp.ScrollController.MaxOffset.X <= 0.5,
                    $"{page} table has default horizontal overflow: maxX={vp.ScrollController.MaxOffset.X}, content={vp.ScrollController.ContentSize.Width}, viewport={vp.ScrollController.ViewportSize.Width}");
            }
            Assert.Equal(0, session.ErrorCount);
        }
    }

    [Fact]
    public void ProcessActivity_FindsOwnedPortAndOpenFile()
    {
        if (!OperatingSystem.IsWindows()) return;
        string tempFile = Path.Combine(Path.GetTempPath(), "awam-activity-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(tempFile, "activity test");
        using var stream = new FileStream(tempFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            // Full-suite runs keep far more assemblies mapped in the test host; scan enough handles to reach the
            // test file reliably without changing the UI's on-demand default budget.
            var snapshot = ProcessActivityService.Load(new[] { Environment.ProcessId }, null, maxHandlesPerProcess: 4096);
            Assert.True(snapshot.Success, snapshot.Error ?? "activity load failed");
            Assert.Contains(snapshot.Connections, c => c.Pid == Environment.ProcessId && c.Protocol == "TCP" && c.LocalPort == port);
            string fileName = Path.GetFileName(tempFile);
            Assert.Contains(snapshot.Files, f => f.Pid == Environment.ProcessId && f.Path.EndsWith(fileName, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            listener.Stop();
            stream.Dispose();
            try { File.Delete(tempFile); } catch { }
        }
    }

    [Fact]
    public void DetailTabs_RenderActivityPortsAndFiles_AndLocalizeDemoMessage()
    {
        try
        {
            foreach (var language in new[] { AppLanguage.English, AppLanguage.Korean, AppLanguage.ZhHans })
            {
                Loc.Set(language);
                Localizer.ClearMissingKeys();
                using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
                using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
                var row = session.Descendants().First(e => e.GetAttribute("data-process-id") is not null);
                session.Click(row);
                Assert.NotNull(session.FindById("detail-tab-activity"));
                session.Click(session.FindById("detail-tab-activity")!);
                session.Settle(3);
                Assert.Equal(AwamStore.DetailTabActivity, store.DetailTab.Peek());
                Assert.NotNull(session.FindById("detail-activity-retry"));
                Assert.Empty(Localizer.MissingKeys);
            }

            Loc.Set(AppLanguage.ZhHans);
            using var activityStore = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var activitySession = HeadlessSession.Start(activityStore, AwamPage.Processes, light: true, frames: 5);
            var activityRow = activitySession.Descendants().First(e => e.GetAttribute("data-process-id") is not null);
            activitySession.Click(activityRow);
            var connection = new ConnectionInfo
            {
                Protocol = "TCP", LocalAddress = "127.0.0.1", LocalPort = 54321, State = "Listen", StateCode = 2,
                Pid = 1234, FriendlyName = "QQ", ProcessName = "QQ.exe",
            };
            var activity = new ProcessActivitySnapshot(true, null, null, null,
                new[] { connection },
                new[] { new ProcessFileUsage(1234, "QQ", @"C:\Users\me\Documents\scan.db", 2) },
                2, false);
            activityStore.DetailActivity.Value = new ProcessActivityInspection(false, activity, null);
            activityStore.DetailTab.Value = AwamStore.DetailTabActivity;
            activitySession.Settle(3);
            var ports = activitySession.FindById("detail-activity-ports");
            var files = activitySession.FindById("detail-activity-files");
            Assert.NotNull(ports);
            Assert.NotNull(files);
            Assert.Contains("127.0.0.1:54321", ports!.TextContent);
            Assert.Contains("QQ", ports.TextContent);
            Assert.Contains("scan.db", files!.TextContent);
            Assert.Contains("2", files.TextContent);
            var sideScroll = activitySession.Descendants().First(e => (e.GetAttribute("class") ?? "").Contains("side-scroll"));
            var summary = activitySession.FindById("detail-activity-summary")!;
            Assert.True(summary.BoundingRect.Top >= sideScroll.BoundingRect.Top - 1,
                $"activity pane opened scrolled past the summary: offset={sideScroll.ScrollController?.OffsetY}, summaryTop={summary.BoundingRect.Top}, viewportTop={sideScroll.BoundingRect.Top}, viewport={sideScroll.BoundingRect}");
            Assert.Equal(0, sideScroll.ScrollController?.OffsetY ?? 0, 3);
            Assert.Equal(0, activitySession.ErrorCount);
        }
        finally
        {
            Loc.Set(AppLanguage.ZhHans);
        }
    }

    [Fact]
    public void PetPlacement_SupportsMultipleMonitorsAndClampsSavedPositions()
    {
        var right = new DesktopRect(0, 0, 1920, 1040);
        var left = new DesktopRect(-1920, 0, 0, 1040);
        var areas = new[] { right, left };

        var origin = PluginPetPlacement.Resolve(areas, 1.0, double.NaN, double.NaN, 300, 340);
        Assert.Equal(1920f - 24f - 300f, origin.X, 3);
        Assert.Equal(1040f - 24f - 340f, origin.Y, 3);

        var onSecondary = PluginPetPlacement.Resolve(areas, 1.0, -1000, 500, 300, 340);
        Assert.Equal(-1000f, onSecondary.X, 3);
        Assert.Equal(500f, onSecondary.Y, 3);

        var offscreen = PluginPetPlacement.Resolve(areas, 1.0, -9000, -9000, 300, 340);
        Assert.Equal(-1920f + 24f, offscreen.X, 3);
        Assert.Equal(24f, offscreen.Y, 3);

        var clamped = PluginPetPlacement.Resolve(areas, 1.0, 99_999, 88_888, 300, 340);
        Assert.Equal(1920f - 24f - 300f, clamped.X, 3);
        Assert.Equal(1040f - 24f - 340f, clamped.Y, 3);
    }

    [Fact]
    public void DesktopPetRoamer_CrossesAdjacentMonitorsAndNeverLeavesWorkAreas()
    {
        var a = new DesktopRect(0, 0, 1000, 700);
        var b = new DesktopRect(1000, 0, 2000, 700);
        var roamer = new DesktopPetRoamer(new[] { a, b }, 1.0, 300, 340, 650, 100, seed: 12345);
        Assert.Equal(0, roamer.AreaIndex);
        roamer.Throw(900, 0);
        roamer.Step(0.04);
        Assert.Equal(1, roamer.AreaIndex);
        Assert.InRange(roamer.X, 1024, 1676);
        Assert.InRange(roamer.Y, 24, 336);

        for (int i = 0; i < 150; i++)
        {
            roamer.Step(0.04);
            Assert.True((roamer.X >= 24 && roamer.X <= 676 && roamer.Y >= 24 && roamer.Y <= 336) ||
                        (roamer.X >= 1024 && roamer.X <= 1676 && roamer.Y >= 24 && roamer.Y <= 336),
                $"pet left work areas at ({roamer.X:0.#}, {roamer.Y:0.#})");
        }

        roamer.PlaceAt(1050, 100);
        roamer.Throw(-900, 0);
        roamer.Step(0.04);
        Assert.Equal(0, roamer.AreaIndex);
        Assert.InRange(roamer.X, 24, 676);
    }

    [Fact]
    public void TopNavigation_ActiveTabUsesSoftPillInsteadOfHardUnderline()
    {
        Assert.Contains(".nav-item.is-active { color: var(--accent); font-weight: 600; background-color: var(--accent-soft); }", AppStyles.Css);
        Assert.DoesNotContain(".nav-item.is-active { color: var(--text); font-weight: 600; border-bottom-color: var(--accent); }", AppStyles.Css);
    }
}
