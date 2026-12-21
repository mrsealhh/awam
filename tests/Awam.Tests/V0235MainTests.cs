using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Awam.App;
using Awam.Core;
using Xunit;
using SingleInstanceGuard = Awam.App.SingleInstanceGuard;

namespace Awam.Tests;

public class V0235MainTests
{
    [Fact]
    public void FooterIntervalMenu_HidesHeaderMenu_AndSelectionAppliesInterval()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.SetInterval(1000);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        Assert.Equal(0, session.ErrorCount);

        session.Click(session.FindById("more-menu")!);
        Assert.NotNull(session.FindById("header-menu"));
        Assert.NotNull(store.OpenMenu.Peek());

        // Opening the footer popup must not make HeaderMenuOverlay treat FooterIntervalMenuId as the "more" menu.
        store.ToggleMenu(AwamStore.FooterIntervalMenuId);
        session.Settle(3);
        Assert.Null(session.FindById("header-menu"));
        Assert.NotNull(session.FindById("footer-interval-menu"));
        session.Click(session.FindById("footer-interval-option-500")!);
        Assert.Equal(500, store.IntervalMs.Peek());
        Assert.Null(store.OpenMenu.Peek());
        Assert.Null(session.FindById("footer-interval-menu"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void TopApplicationsByMemory_ReturnsAggregatedApplicationClusters()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var snap = store.Snapshot.Peek();
        var top = ProcessViewLogic.TopApplicationsByMemory(snap, 3);
        Assert.Equal(3, top.Count);
        Assert.True(top[0].MemoryBytes > top[1].MemoryBytes);
        Assert.True(top[1].MemoryBytes > top[2].MemoryBytes);
        Assert.Equal(3, top.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains("3.2 GB", Formatting.Bytes(top[0].MemoryBytes));
        Assert.Contains("2.1 GB", Formatting.Bytes(top[1].MemoryBytes));
        Assert.Contains("1.1 GB", Formatting.Bytes(top[2].MemoryBytes));
    }

    [Fact]
    public void TrayCard_ShowsTopThreeMemoryApplications()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var top = ProcessViewLogic.TopApplicationsByMemory(store.Snapshot.Peek(), 3);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5, trayCard: true);
        Assert.Equal(0, session.ErrorCount);
        var block = session.FindById("tray-card-mem");
        Assert.NotNull(block);
        Assert.Contains(Loc.T("内存占用前 3"), block!.TextContent ?? "");
        for (int i = 0; i < 3; i++)
        {
            var item = session.FindById("tray-card-mem-" + (i + 1));
            Assert.NotNull(item);
            Assert.Contains(top[i].Name, item!.TextContent ?? "");
            Assert.Contains(Formatting.Bytes(top[i].MemoryBytes), item.TextContent ?? "");
        }
    }

    [Fact]
    public void ApplyUpdate_IsBlockedWhileDownloadIsStillRunning()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        string file = Path.Combine(Path.GetTempPath(), "awam-update-partial-" + Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllBytes(file, [1, 2, 3]);
            store.UpdateDownloadPath.Value = file;
            store.UpdateDownloading.Value = true;
            store.ApplyUpdate();
            Assert.Contains("下载", store.UpdateError.Peek() ?? "");
            Assert.True(File.Exists(file));
        }
        finally
        {
            try { if (File.Exists(file)) File.Delete(file); } catch { }
        }
    }

    [Fact]
    public void UpdateApplyScript_ForceClosesStuckOwner_RelanchesOnFailure_AndChecksNewProcess()
    {
        string script = UpdateInstaller.BuildApplyScript(
            @"C:\download\Awam.exe", @"C:\apps\Awam.exe", 1234, "zh", null, 0,
            @"C:\logs\update-error.log", @"C:\updates\update-status.txt");
        Assert.Contains("$proc.Kill()", script);
        Assert.Contains("新版本启动后立即退出", script);
        Assert.Contains("-PassThru", script);
        Assert.Contains("已恢复旧版本", script);
        Assert.Contains("已重新启动现有版本", script);
        Assert.Contains("Start-Process -FilePath $target -ArgumentList ('--lang ' + $lang)", script);
    }

    [Fact]
    public void SingleInstanceGuard_AcquireAcknowledgesHealthyOwner()
    {
        string id = "Awam.Tests.Ack." + Guid.NewGuid().ToString("N");
        using var owner = new SingleInstanceGuard(id);
        Assert.True(owner.IsOwner);
        int activations = 0;
        owner.StartListening(() => Interlocked.Increment(ref activations));
        SingleInstanceGuard? second = null;
        var launch = new Thread(() => second = SingleInstanceGuard.Acquire(id, activationTimeoutMs: 2000));
        launch.Start();
        Assert.True(launch.Join(4000));
        try
        {
            Assert.NotNull(second);
            Assert.False(second!.IsOwner);
            Assert.True(second.ActivationAcknowledged);
            Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref activations) >= 1, 1500));
        }
        finally
        {
            second?.Dispose();
        }
    }

    [Fact]
    public void SingleInstanceGuard_AcquireFallsBackToVisibleRecoveryOwner_WhenOwnerCannotBeReplaced()
    {
        if (!OperatingSystem.IsWindows()) return;
        string id = "Awam.Tests.Recovery." + Guid.NewGuid().ToString("N");
        using var owner = new SingleInstanceGuard(id);
        Assert.True(owner.IsOwner);
        SingleInstanceGuard? result = null;
        var launch = new Thread(() => result = SingleInstanceGuard.Acquire(id, activationTimeoutMs: 250));
        launch.Start();
        Assert.True(launch.Join(4000));
        try
        {
            Assert.NotNull(result);
            Assert.True(result!.IsOwner);
            Assert.True(result.IsRecoveryInstance);
        }
        finally
        {
            result?.Dispose();
        }
    }

    [Fact]
    public void UpdateApplyScript_ParsesAsValidPowerShell()
    {
        if (!OperatingSystem.IsWindows()) return;
        string script = UpdateInstaller.BuildApplyScript(
            @"C:\download\Awam.exe", @"C:\apps\Awam.exe", 1234, "en", null, 0,
            @"C:\logs\update-error.log", @"C:\updates\update-status.txt");
        string dir = Path.Combine(Path.GetTempPath(), "awam-ps-parse-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "apply.ps1");
        try
        {
            File.WriteAllText(path, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            string command = "$t=$null;$e=$null;[void][System.Management.Automation.Language.Parser]::ParseFile('" +
                path.Replace("'", "''") + "',[ref]$t,[ref]$e); if ($e.Count -gt 0) { $e | ForEach-Object { Write-Error $_.Message }; exit 1 }; exit 0";
            using var process = Process.Start(new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -Command \"" + command + "\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            string stderr = process.StandardError.ReadToEnd();
            Assert.True(process.WaitForExit(15000), "powershell parser timed out");
            Assert.True(process.ExitCode == 0, "generated update script has PowerShell syntax errors: " + stderr);
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ShowMainWindow_InvokesAckCallbackOnUiThread()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        int calls = 0;
        store.ShowMainWindow(() => calls++);
        Assert.Equal(1, calls);
    }
}
