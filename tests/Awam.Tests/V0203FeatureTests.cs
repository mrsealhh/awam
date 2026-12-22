using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Awam.App;
using Awam.Core;
using AwAUI;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.UI;
using Xunit;

namespace Awam.Tests;

public class V0203FeatureTests
{
    [Fact]
    public void FileLockService_ScansFoldersRecursivelyAndReportsHolders()
    {
        if (!OperatingSystem.IsWindows()) return;
        string root = Path.Combine(Path.GetTempPath(), "awam-folder-scan-" + Guid.NewGuid().ToString("N"));
        string nested = Path.Combine(root, "z-nested", "b");
        Directory.CreateDirectory(nested);
        string file = Path.Combine(nested, "locked.txt");
        File.WriteAllText(file, "lock");
        try
        {
            // 65 extra files force the held file into a second Restart Manager batch (batch size 64).
            for (int i = 0; i < 65; i++)
                File.WriteAllText(Path.Combine(root, $"f{i:000}.txt"), "x");
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
            {
                var result = FileLockService.FindHolderProcesses(root);
                Assert.True(result.Success, result.Error);
                Assert.True(result.Recursive);
                Assert.Equal(66, result.ScannedFiles);
                Assert.False(result.Truncated);
                Assert.Contains(result.Holders, h => h.Pid == Environment.ProcessId);
            }

            var empty = Path.Combine(root, "empty");
            Directory.CreateDirectory(empty);
            var emptyResult = FileLockService.FindHolderProcesses(empty);
            Assert.False(emptyResult.Success);
            Assert.Contains("没有可分析的文件", emptyResult.Error ?? "");
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void RunNewTask_CommandLineParsing_HandlesQuotesAndArguments()
    {
        Assert.True(ProcessActions.TryParseCommandLine("notepad.exe", out string file, out string args));
        Assert.Equal("notepad.exe", file);
        Assert.Equal("", args);

        Assert.True(ProcessActions.TryParseCommandLine("  \"C:\\Program Files\\App\\app.exe\" --flag \"x y\"  ", out file, out args));
        Assert.Equal("C:\\Program Files\\App\\app.exe", file);
        Assert.Equal("--flag \"x y\"", args);

        Assert.True(ProcessActions.TryParseCommandLine("%SystemRoot%\\System32\\notepad.exe", out file, out args));
        Assert.Equal(Environment.ExpandEnvironmentVariables("%SystemRoot%\\System32\\notepad.exe"), file);
        Assert.Equal("", args);

        Assert.False(ProcessActions.TryParseCommandLine("   ", out _, out _));
        Assert.False(ProcessActions.TryParseCommandLine("\"\" --flag", out _, out _));
        Assert.False(ProcessActions.TryParseCommandLine("\"unterminated", out _, out _));

        string? emptyError = ProcessActions.RunNewTask("   ", false);
        Assert.NotNull(emptyError);
    }

    [Fact]
    public void RunNewTask_LaunchesStandardProcessThroughShell()
    {
        if (!OperatingSystem.IsWindows()) return;
        string marker = Path.Combine(Path.GetTempPath(), "awam-run-task-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            string? error = ProcessActions.RunNewTask($"cmd.exe /c echo ok>\"{marker}\"", false);
            Assert.Null(error);
            for (int i = 0; i < 100 && !File.Exists(marker); i++) Thread.Sleep(50);
            Assert.True(File.Exists(marker), "the launched command did not create its marker file");
            string text = "";
            for (int i = 0; i < 40; i++)
            {
                try
                {
                    text = File.ReadAllText(marker).Trim();
                    if (text.Length > 0) break;
                }
                catch (IOException) { }
                Thread.Sleep(25);
            }
            Assert.Equal("ok", text);
        }
        finally
        {
            try { if (File.Exists(marker)) File.Delete(marker); } catch { }
        }
    }

    [Fact]
    public void ServiceRecovery_ClassifiesBuiltInPresetsAndCustomActions()
    {
        Assert.Equal(ServiceRecoveryPreset.None, ServiceCatalog.ClassifyRecovery([]));
        Assert.Equal(ServiceRecoveryPreset.None, ServiceCatalog.ClassifyRecovery(
            [new ServiceCatalog.RecoveryAction(0, 0), new ServiceCatalog.RecoveryAction(0, 0)]));
        Assert.Equal(ServiceRecoveryPreset.RestartFast, ServiceCatalog.ClassifyRecovery(
            [new ServiceCatalog.RecoveryAction(1, 1000), new ServiceCatalog.RecoveryAction(1, 5000), new ServiceCatalog.RecoveryAction(1, 15000)]));
        Assert.Equal(ServiceRecoveryPreset.RestartSlow, ServiceCatalog.ClassifyRecovery(
            [new ServiceCatalog.RecoveryAction(1, 60000), new ServiceCatalog.RecoveryAction(1, 300000), new ServiceCatalog.RecoveryAction(1, 900000)]));
        Assert.Equal(ServiceRecoveryPreset.Custom, ServiceCatalog.ClassifyRecovery(
            [new ServiceCatalog.RecoveryAction(1, 1000), new ServiceCatalog.RecoveryAction(1, 5000)]));
        Assert.Equal(ServiceRecoveryPreset.Custom, ServiceCatalog.ClassifyRecovery(
            [new ServiceCatalog.RecoveryAction(1, 1000), new ServiceCatalog.RecoveryAction(2, 5000), new ServiceCatalog.RecoveryAction(1, 15000)]));

        Assert.Equal("不支持的恢复策略。", ServiceCatalog.SetRecovery("nonexistent", ServiceRecoveryPreset.Custom));
        Assert.NotNull(ServiceCatalog.SetRecovery("nonexistent", ServiceRecoveryPreset.RestartFast));
    }

    [Fact]
    public void Ui_RunTaskDialog_OpensEditsTogglesAndCloses()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);
            var open = session.FindById("nav-run-task");
            Assert.NotNull(open);
            session.Click(open!);
            Assert.True(store.RunTaskOpen.Peek());
            var input = session.FindById("run-task-input");
            Assert.NotNull(input);
            Assert.NotNull(session.FindById("run-task-admin"));
            Assert.NotNull(session.FindById("run-task-cancel"));
            Assert.NotNull(session.FindById("run-task-go"));

            session.Click(input!);
            session.SendText("notepad.exe");
            Assert.Equal("notepad.exe", store.RunTaskCommand.Peek());
            session.Click(session.FindById("run-task-admin")!);
            Assert.True(store.RunTaskAsAdmin.Peek());

            // Demo mode never launches a real process; the dialog stays open and shows an info notice.
            session.Click(session.FindById("run-task-go")!);
            Assert.True(store.RunTaskOpen.Peek());
            Assert.Contains("演示", store.NoticeText.Peek() ?? "");

            session.Click(session.FindById("run-task-cancel")!);
            Assert.False(store.RunTaskOpen.Peek());
            Assert.Null(session.FindById("run-task-input"));
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }

    [Fact]
    public void Ui_ServiceContextMenu_ExpandsRecoveryPresetsAndOpensConfirmation()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
            var svc = new ServiceInfo("AwamDemoSvc", "Awam Demo Service", "C:\\demo.exe", ServiceState.Running, 2, 0, "demo", false, ServiceRecoveryPreset.RestartFast);
            store.OpenServiceContextMenu(svc, 120, 120);
            session.Settle(3);
            Assert.NotNull(session.FindById("service-context-menu"));
            Assert.NotNull(session.FindById("svc-menu-recovery"));
            Assert.Null(session.FindById("svc-menu-recovery-fast"));
            session.Click(session.FindById("svc-menu-recovery")!);
            session.Settle(2);
            Assert.NotNull(session.FindById("svc-menu-recovery-none"));
            var fast = session.FindById("svc-menu-recovery-fast");
            Assert.NotNull(fast);
            Assert.Contains("disabled", fast!.GetAttribute("class") ?? "");
            Assert.NotNull(session.FindById("svc-menu-recovery-slow"));
            session.Click(session.FindById("svc-menu-recovery-none")!);
            session.Settle(2);
            var pending = store.Pending.Peek();
            Assert.NotNull(pending);
            Assert.Equal("修改恢复策略", pending!.Title);
            store.DismissPending();
            session.Settle(2);
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }

    [Fact]
    public void Ui_DropFolderOnWindow_NavigatesToFilesAndFindsHolder()
    {
        if (!OperatingSystem.IsWindows()) return;
        var previousLanguage = Loc.Current;
        string dir = Path.Combine(Path.GetTempPath(), "awam-drop-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "sub"));
        string file = Path.Combine(dir, "sub", "held.txt");
        File.WriteAllText(file, "drop");
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
            using var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            var data = new DataTransfer { Files = new StorageFile[] { new TestStorageFile(dir) } };
            var point = new Point(420, 300);
            var enter = session.Window.SendDragEnter(data, point, DragDropEffects.Copy);
            Assert.Equal(DragDropEffects.Copy, enter);
            var drop = session.Window.SendDrop(data, point, DragDropEffects.Copy);
            Assert.Equal(DragDropEffects.Copy, drop);
            Assert.Equal(AwamPage.Files, store.Page.Peek());

            Element? summary = null;
            for (int i = 0; i < 160 && summary is null; i++)
            {
                Thread.Sleep(50);
                session.Settle(2);
                summary = session.FindById("file-scan-summary");
            }
            Assert.NotNull(summary);
            Assert.NotNull(session.FindById("file-holder-" + Environment.ProcessId));
            Assert.Contains("已递归扫描 1 个文件", summary!.TextContent);
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(previousLanguage);
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    sealed class TestStorageFile(string path) : StorageFile
    {
        public override string Name => System.IO.Path.GetFileName(path);
        public override string Path => path;
        public override Task<Stream> OpenReadAsync() => Task.FromResult<Stream>(File.OpenRead(path));
        public override Task<Stream> OpenWriteAsync() => Task.FromResult<Stream>(File.Create(path));
    }
}
