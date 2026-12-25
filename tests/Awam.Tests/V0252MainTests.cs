using System;
using System.IO;
using System.Linq;
using Awam.App;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V0252MainTests
{
    [Fact]
    public void RenderWatchdog_ForcesRepaintWhenVisibleWindowNeverPaints()
    {
        long now = 1000;
        bool visible = true;
        int repaints = 0;
        var messages = new System.Collections.Generic.List<string>();
        var watchdog = new RenderStallWatchdog(
            () => now,
            () => 0,
            () => 0,
            () => visible,
            () => repaints++,
            messages.Add);

        Assert.False(watchdog.Check()); // first visible check starts the grace clock
        now += 2500;
        Assert.False(watchdog.Check());
        now += 600;
        Assert.True(watchdog.Check());
        Assert.Equal(1, repaints);
        Assert.Single(messages);
        Assert.Contains("has not rendered a frame", messages[0]);

        // Retry throttling: no repaint attempt again until RetryMs has elapsed.
        now += 1000;
        Assert.False(watchdog.Check());
        Assert.Equal(1, repaints);
        now += 2500;
        Assert.True(watchdog.Check());
        Assert.Equal(2, repaints);

        visible = false;
        now += 10000;
        Assert.False(watchdog.Check());
        Assert.Equal(2, repaints);
    }

    [Fact]
    public void RenderWatchdog_RecoversStaleFrameOnlyWhileSnapshotsAreFresh()
    {
        long now = 10_000;
        long snapshot = 10_000;
        long frame = 9_000;
        bool visible = true;
        int repaints = 0;
        var watchdog = new RenderStallWatchdog(
            () => now,
            () => snapshot,
            () => frame,
            () => visible,
            () => repaints++);

        Assert.False(watchdog.Check());
        now = 11_500; // frame is 2.5s old, snapshot is fresh
        Assert.True(watchdog.Check());
        Assert.Equal(1, repaints);

        now = 13_500; // within retry window
        Assert.False(watchdog.Check());
        frame = 13_000; // a fresh frame clears the stall
        snapshot = 13_200;
        now = 16_500;
        frame = 15_800;
        snapshot = 16_200;
        Assert.False(watchdog.Check());
        Assert.Equal(1, repaints);

        // If sampling itself stopped, there is no reason to force-paint stale data.
        now = 22_000;
        Assert.False(watchdog.Check());
        Assert.Equal(1, repaints);
    }

    [Fact]
    public void DiagnosticsReport_ExportsLogPathsAndCapturedErrorsForIssueUpload()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-log-capture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string? previous = null;
        try
        {
            ErrorLog.SetStorageDirectoryForTests(dir);
            ErrorLog.Record("render", "test-render-stall-marker");
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            string report = DiagnosticsReport.Build(store);
            Assert.Contains("log_directory=" + dir, report);
            Assert.Contains("[logs]", report);
            Assert.Contains("[error_log_contents]", report);
            Assert.Contains("test-render-stall-marker", report);
            Assert.Contains("awaui-win32.log", report);

            string bundle = Path.Combine(dir, "awam-diagnostics.txt");
            Assert.Equal(0, DiagnosticsReport.WriteBundle(bundle));
            Assert.True(File.Exists(bundle));
            string text = File.ReadAllText(bundle);
            Assert.Contains("version=" + AwamStore.AppVersion, text);
            Assert.Contains("test-render-stall-marker", text);

            using var session = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 5);
            Assert.NotNull(session.FindById("settings-export-diagnostics"));
            Assert.NotNull(session.FindById("settings-copy-log-path"));
            Assert.NotNull(session.FindById("settings-open-log-dir"));
            var pathNode = session.FindById("settings-log-path");
            Assert.NotNull(pathNode);
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            ErrorLog.SetStorageDirectoryForTests(previous);
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }
}
