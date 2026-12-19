using System;
using System.IO;
using Awam.App;
using Awam.Core;
using AwAUI.UI;
using Xunit;

namespace Awam.Tests;

public class V0233MainTests
{
    [Fact]
    public void MainWindowContentHost_MountsFullTreeLazily_AndUnloadsWithoutDisposingStore()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var host = new MainWindowContentHost(store, active: false, autoStart: false);
        using var session = HeadlessSession.StartRoot(store, host, frames: 3);
        Assert.Equal(0, session.ErrorCount);
        Assert.NotNull(session.FindById("main-content-placeholder"));
        Assert.Null(session.FindById("app-root"));

        host.SetActive(true);
        session.Settle(4);
        Assert.Equal(0, session.ErrorCount);
        Assert.NotNull(session.FindById("app-root"));
        Assert.Null(session.FindById("main-content-placeholder"));

        host.SetActive(false);
        session.Settle(4);
        Assert.Equal(0, session.ErrorCount);
        Assert.Null(session.FindById("app-root"));
        Assert.NotNull(session.FindById("main-content-placeholder"));
        Assert.NotNull(store.Snapshot.Peek());
    }

    [Fact]
    public void DesktopWidgetCard_ExposesOpenMainPageAndResetTopRightActions()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.SaveDesktopWidgetPosition(596.8, 33.6);
        var root = new DesktopWidgetRoot(store, static () => { });
        using var session = HeadlessSession.StartRoot(store, root, frames: 4);
        Assert.Equal(0, session.ErrorCount);

        var open = session.FindById("desktop-card-open-main");
        Assert.NotNull(open);
        int before = store.ShowWindowRequests;
        session.Click(open!);
        Assert.True(store.ShowWindowRequests > before);

        var reset = session.FindById("desktop-card-reset-position");
        Assert.NotNull(reset);
        session.Click(reset!);
        Assert.True(double.IsNaN(store.DesktopWidgetX));
        Assert.True(double.IsNaN(store.DesktopWidgetY));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void LegacyWidgetPosition_IsResetOnceToTopRight_ThenNewDragPositionPersists()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-widget-migrate-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "preferences.txt");
        try
        {
            File.WriteAllText(path, "language=zh\nshowDesktopWidget=true\nwidgetX=596.8\nwidgetY=33.6\n");
            var migrated = UserPreferences.Load(path);
            Assert.True(migrated.ShowDesktopWidget);
            Assert.True(double.IsNaN(migrated.DesktopWidgetX));
            Assert.True(double.IsNaN(migrated.DesktopWidgetY));
            var point = DesktopWidgetPlacement.Resolve(new DesktopRect(0, 0, 2048, 1112), 1.0,
                migrated.DesktopWidgetX, migrated.DesktopWidgetY, DesktopWidgetHost.CardWidth, DesktopWidgetHost.CardHeight);
            Assert.Equal(2048f - 16f - (float)DesktopWidgetHost.CardWidth, point.X, 3);
            Assert.Equal(16f, point.Y, 3);

            migrated.DesktopWidgetX = 640.5;
            migrated.DesktopWidgetY = 300.25;
            migrated.Save();
            var reloaded = UserPreferences.Load(path);
            Assert.Equal(640.5, reloaded.DesktopWidgetX, 3);
            Assert.Equal(300.25, reloaded.DesktopWidgetY, 3);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void GpuVendorTelemetry_IsOptIn()
    {
        using var sampler = new WindowsSystemSampler();
        Assert.False(sampler.VendorGpuTelemetryEnabled);
        sampler.SetVendorGpuTelemetry(true);
        Assert.True(sampler.VendorGpuTelemetryEnabled);
    }
}
