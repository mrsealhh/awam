using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Awam.App;
using Awam.Core;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.UI;
using Xunit;

namespace Awam.Tests;

public class V019FeatureTests
{
    [Fact]
    public void GpuAdapterTemperature_RejectsSentinelsAndConvertsDeciCelsius()
    {
        Assert.Null(GpuTelemetryCollector.AdapterTemperature(0));
        Assert.Null(GpuTelemetryCollector.AdapterTemperature(0xFFFF));
        Assert.Null(GpuTelemetryCollector.AdapterTemperature(2001));
        Assert.Equal(55.0, GpuTelemetryCollector.AdapterTemperature(550));
        Assert.Equal(105.0, GpuTelemetryCollector.AdapterTemperature(1050));
    }

    [Fact]
    public void ServiceCommandLine_ExtractsQuotedAndUnquotedExecutable()
    {
        Assert.Equal(@"C:\Program Files\App\svc.exe", ProcessActions.ServiceExecutablePath("\"C:\\Program Files\\App\\svc.exe\" -k netsvcs"));
        Assert.Equal(@"C:\Windows\System32\svchost.exe", ProcessActions.ServiceExecutablePath("C:\\Windows\\System32\\svchost.exe -k netsvcs"));
        Assert.Equal(@"C:\svc.exe", ProcessActions.ServiceExecutablePath("  \"C:\\svc.exe\"  "));
        Assert.Null(ProcessActions.ServiceExecutablePath("   "));
        Assert.Null(ProcessActions.ServiceExecutablePath(null));
    }

    [Fact]
    public void ServicesContextMenu_HasArgusActions()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Services, light: true, frames: 30);
        var row = session.Descendants().FirstOrDefault(e => e.Id is { } id && id.StartsWith("service-row-", StringComparison.Ordinal));
        Assert.NotNull(row);
        session.RightClick(row!);
        session.Settle(2);
        Assert.NotNull(session.FindById("service-context-menu"));
        Assert.NotNull(session.FindById("svc-menu-detail"));
        Assert.NotNull(session.FindById("svc-menu-start"));
        Assert.NotNull(session.FindById("svc-menu-stop"));
        Assert.NotNull(session.FindById("svc-menu-restart"));
        Assert.NotNull(session.FindById("svc-menu-start-auto"));
        Assert.NotNull(session.FindById("svc-menu-start-auto-delayed"));
        Assert.NotNull(session.FindById("svc-menu-start-manual"));
        Assert.NotNull(session.FindById("svc-menu-start-disabled"));
        Assert.NotNull(session.FindById("svc-menu-goto"));
        Assert.NotNull(session.FindById("svc-menu-open-location"));
        Assert.NotNull(session.FindById("svc-menu-copy-name"));
        Assert.NotNull(session.FindById("svc-menu-delete"));
        session.PressKey(PhysicalKey.Escape);
        session.Settle(2);
        Assert.Null(session.FindById("service-context-menu"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void StartupContextMenu_OpensFromRowRightClickAndMatchesArgusActions()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Startup, light: true, frames: 20);
        var row = session.Descendants().FirstOrDefault(e => e.Id is { } id && id.StartsWith("startup-row-", StringComparison.Ordinal));
        if (row is null) return; // a pristine CI image may have no logon startup entries
        session.RightClick(row);
        session.Settle(2);
        Assert.NotNull(session.FindById("startup-context-menu"));
        Assert.NotNull(session.FindById("startup-menu-toggle"));
        Assert.NotNull(session.FindById("startup-menu-open-location"));
        Assert.NotNull(session.FindById("startup-menu-copy-command"));
        Assert.NotNull(session.FindById("startup-menu-delete"));
        session.PressKey(PhysicalKey.Escape);
        session.Settle(2);
        Assert.Null(session.FindById("startup-context-menu"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ConnectionsContextMenu_HasArgusActions()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Connections, light: true, frames: 10);
        Element? row = null;
        for (int i = 0; i < 60 && row is null; i++)
        {
            session.Settle(2);
            row = session.FindById("connection-row-0");
            if (row is null) Thread.Sleep(50);
        }
        if (row is null) return; // no visible TCP/UDP endpoints on this machine
        session.RightClick(row);
        session.Settle(2);
        Assert.NotNull(session.FindById("connection-context-menu"));
        Assert.NotNull(session.FindById("conn-menu-goto"));
        Assert.NotNull(session.FindById("conn-menu-end"));
        Assert.NotNull(session.FindById("conn-menu-disconnect"));
        Assert.NotNull(session.FindById("conn-menu-copy-local"));
        Assert.NotNull(session.FindById("conn-menu-copy-remote"));
        session.PressKey(PhysicalKey.Escape);
        session.Settle(2);
        Assert.Null(session.FindById("connection-context-menu"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void HistoryPage_SupportsDurationRankingAndUpdatesWhenSamplesArrive()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.History, light: true, frames: 6);
        Assert.NotNull(session.FindById("history-rank-cpu"));
        Assert.NotNull(session.FindById("history-rank-duration"));
        session.Click(session.FindById("history-rank-duration")!);
        session.Settle(3);
        var side = session.Descendants().First(e => e.ClassName.Contains("history-side", StringComparison.Ordinal));
        Assert.Contains("耗时排行", side.TextContent);
        Assert.Contains("按进程已运行时长排行", side.TextContent);

        // Append a new sample + snapshot and verify the page reacted automatically (no click needed).
        long newTimestampMs = DateTimeOffset.Now.AddSeconds(10).ToUnixTimeMilliseconds();
        long sampleCreateTime = (newTimestampMs - 3_600_000L) * TimeSpan.TicksPerMillisecond + 116444736000000000L;
        store.History.Append(new HistorySample(newTimestampMs, 33f, 44f, 5f, 1f, 12f));
        store.History.AppendTop(new TopProcessSet(newTimestampMs,
        [
            new TopProcessEntry(1234, 12f, 3f, "sample", sampleCreateTime),
        ]));
        var sampleProcess = new ProcessInfo(1234, 0, 1, "sample.exe", ProcessCatalog.Get("sample.exe"),
            ProcessCategory.Background, 12, 200L << 20, 200L << 20, 0, 0, 1, 10, 0x20,
            sampleCreateTime, 0, 100L << 20);
        store.Snapshot.Value = store.Snapshot.Peek() with
        {
            Timestamp = DateTimeOffset.FromUnixTimeMilliseconds(newTimestampMs),
            Sequence = store.Snapshot.Peek().Sequence + 1,
            MemoryTotalBytes = 4L << 30,
            MemoryUsedBytes = 1L << 30,
            Processes = [sampleProcess],
        };
        session.Settle(4);
        side = session.Descendants().First(e => e.ClassName.Contains("history-side", StringComparison.Ordinal));
        Assert.Contains("耗时排行", side.TextContent);
        Assert.Contains("sample", side.TextContent);
        Assert.Contains("1 小时", side.TextContent);
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void GlobalKeyboardShortcut_InstallsWindowsHook()
    {
        if (!OperatingSystem.IsWindows()) return;
        int triggers = 0;
        using var shortcut = new GlobalKeyboardShortcut(() => Interlocked.Increment(ref triggers));
        Assert.True(shortcut.IsInstalled, "WH_KEYBOARD_LL hook should install successfully");
    }
}
