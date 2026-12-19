using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using Awam.App;
using Awam.Core;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.UI;
using Xunit;

namespace Awam.Tests;

using RecoveryAction = Awam.Core.ServiceCatalog.RecoveryAction;

public class V0205FeatureTests
{
    [Fact]
    public void ScheduledTaskXml_ParsesTriggersPrincipalActionsAndEnabled()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>Vendor updater check</Description><Author>Vendor</Author></RegistrationInfo>
              <Principals><Principal id="Author"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Triggers>
                <LogonTrigger><Enabled>true</Enabled><UserId>DOMAIN\someone</UserId></LogonTrigger>
                <BootTrigger><Enabled>false</Enabled></BootTrigger>
              </Triggers>
              <Settings><Enabled>false</Enabled><DisallowStartIfOnBatteries>true</DisallowStartIfOnBatteries></Settings>
              <Actions Context="Author">
                <ComHandler/>
                <Exec><Command>"C:\Program Files\Vendor\updater.exe"</Command><Arguments>/c echo hi</Arguments><WorkingDirectory>C:\Temp</WorkingDirectory></Exec>
              </Actions>
            </Task>
            """;
        var parsed = StartupCatalog.ParseTaskXml(xml, @"\Vendor\Updater\LogonCheck");
        Assert.NotNull(parsed);
        Assert.Equal(@"\Vendor\Updater\LogonCheck", parsed!.TaskPath);
        Assert.Equal(@"\Vendor\Updater", parsed.FolderPath);
        Assert.Equal("LogonCheck", parsed.TaskName);
        Assert.True(parsed.HasLogonTrigger);
        Assert.False(parsed.HasBootTrigger);
        Assert.False(parsed.Enabled);
        Assert.Equal("DOMAIN\\someone", parsed.LogonUserId);
        Assert.Equal("S-1-5-18", parsed.PrincipalAccount);
        Assert.True(parsed.HighestRunLevel);
        Assert.Equal(@"C:\Program Files\Vendor\updater.exe", parsed.TargetPath);
        Assert.Contains("/c echo hi", parsed.Command);
        Assert.Equal("Vendor updater check", parsed.Description);
        Assert.Equal("Vendor", parsed.Author);
        Assert.False(parsed.IsOsComponent);

        const string bootXml = """
            <Task xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Triggers><BootTrigger/></Triggers>
              <Actions><Exec><Command>C:\Windows\System32\cmd.exe</Command></Exec></Actions>
            </Task>
            """;
        var boot = StartupCatalog.ParseTaskXml(bootXml, @"\Vendor\BootTask");
        Assert.NotNull(boot);
        Assert.True(boot!.HasBootTrigger);
        Assert.True(boot.Enabled);
        Assert.True(boot.IsOsComponent);

        Assert.Null(StartupCatalog.ParseTaskXml("<Task><Triggers><LogonTrigger><Enabled>false</Enabled></LogonTrigger></Triggers><Actions><Exec><Command>notepad.exe</Command></Exec></Actions></Task>", @"\A\B"));
        Assert.Null(StartupCatalog.ParseTaskXml("<Task><Triggers><LogonTrigger/></Triggers><Actions></Actions></Task>", @"\A\B"));
        Assert.Null(StartupCatalog.ParseTaskXml("<NotATask/>", @"\A\B"));
        Assert.Null(StartupCatalog.ParseTaskXml("<Task><Triggers><LogonTrigger/></Triggers><Actions><Exec><Command>notepad.exe</Command></Exec></Actions></Task>", @"\Microsoft\Windows\Defrag\X"));
    }

    [Fact]
    public void ScheduledTask_ResolvePathAndScopeClassification()
    {
        Assert.True(StartupCatalog.IsValidScheduledTaskPath(@"\MyTask", out string folder, out string name));
        Assert.Equal("\\", folder);
        Assert.Equal("MyTask", name);
        Assert.True(StartupCatalog.IsValidScheduledTaskPath(@"\Vendor\Updater\LogonCheck", out folder, out name));
        Assert.Equal(@"\Vendor\Updater", folder);
        Assert.Equal("LogonCheck", name);
        foreach (string bad in new[] { "", "\\", "MyTask", @"\Trailing\", @"\A\..\B", @"\A//B", "\\\\A", @"\Microsoft\Windows\Defrag\X" })
            Assert.False(StartupCatalog.IsValidScheduledTaskPath(bad, out _, out _), bad);

        Assert.Equal("S-1-5-18", WindowsTokenService.ResolveAccountSid("SYSTEM"));
        Assert.Equal("S-1-5-18", WindowsTokenService.ResolveAccountSid("NT AUTHORITY\\SYSTEM"));
        Assert.Equal("S-1-5-19", WindowsTokenService.ResolveAccountSid("Local Service"));
        Assert.Equal("S-1-5-11", WindowsTokenService.ResolveAccountSid("Authenticated Users"));
        Assert.Equal("S-1-5-21-1000-2000-3000-500", WindowsTokenService.ResolveAccountSid("s-1-5-21-1000-2000-3000-500"));
        Assert.Null(WindowsTokenService.ResolveAccountSid("  "));

        if (OperatingSystem.IsWindows())
        {
            string cmd = StartupCatalog.ResolveTaskProgram("cmd.exe", "");
            Assert.True(File.Exists(cmd), cmd);
            string quoted = StartupCatalog.ResolveTaskProgram("  \"%SystemRoot%\\System32\\cmd.exe\"  ", "");
            Assert.True(File.Exists(quoted), quoted);
            Assert.True(Path.IsPathRooted(quoted));
        }

        var invalid = new StartupItem("bad", "cmd", "location", "scope", true, Microsoft.Win32.RegistryHive.LocalMachine,
            Microsoft.Win32.RegistryView.Registry64, "", "", StartupItemKind.ScheduledTask, EntryName: "not-a-task-path");
        Assert.Equal("无效的计划任务路径。", StartupCatalog.SetEnabled(invalid, false));
        Assert.Equal("无效的计划任务路径。", StartupCatalog.Delete(invalid));
    }

    [Fact]
    public void ScheduledTask_CatalogLoadsNonSystemTasksOnly()
    {
        if (!OperatingSystem.IsWindows()) return;
        var items = StartupCatalog.Load(out _);
        foreach (var item in items.Where(i => i.IsScheduledTask))
        {
            Assert.StartsWith("\\", item.EntryName);
            Assert.DoesNotContain(@"\Microsoft\Windows", item.EntryName, StringComparison.OrdinalIgnoreCase);
            Assert.True(item.UserConfigurable);
            Assert.False(string.IsNullOrWhiteSpace(item.Command));
            Assert.Contains("计划任务", item.Location);
        }
    }

    [Fact]
    public void ServiceRecoveryConfig_PresetsRoundTripAndValidate()
    {
        var fast = ServiceRecoveryConfig.FromPreset(ServiceRecoveryPreset.RestartFast);
        Assert.Equal(86400u, fast.ResetPeriodSeconds);
        Assert.Equal(3, fast.Actions.Length);
        Assert.Equal(new RecoveryAction(1, 1000), fast.Actions[0]);
        Assert.Equal(new RecoveryAction(1, 15000), fast.Actions[2]);

        var svc = new ServiceInfo("DemoSvc", "Demo Service", "C:\\demo.exe", ServiceState.Running, 2, 0, "d", false, ServiceRecoveryPreset.RestartFast);
        var draft = ServiceRecoveryDraft.FromConfig(svc, fast);
        Assert.Equal(new[] { 1, 1, 1 }, draft.ActionTypes);
        Assert.Equal(new[] { "1", "5", "15" }, draft.Delays);
        Assert.Equal("1440", draft.ResetMinutes);
        var rebuilt = draft.TryBuildConfig(out string? error);
        Assert.Null(error);
        Assert.NotNull(rebuilt);
        Assert.Equal(fast.ResetPeriodSeconds, rebuilt!.ResetPeriodSeconds);
        Assert.Equal(fast.Actions, rebuilt.Actions);
        Assert.False(rebuilt.NonCrashFailures);

        var custom = new ServiceRecoveryConfig(120, [new(2, 2500), new(3, 0), new(0, 0)], "C:\\tools\\recover.exe", "Service restarted", true);
        var customDraft = ServiceRecoveryDraft.FromConfig(svc, custom);
        var customRebuilt = customDraft.TryBuildConfig(out error);
        Assert.Null(error);
        Assert.NotNull(customRebuilt);
        Assert.Equal(custom.ResetPeriodSeconds, customRebuilt!.ResetPeriodSeconds);
        Assert.Equal(custom.Actions, customRebuilt.Actions);
        Assert.Equal(custom.FailureCommand, customRebuilt.FailureCommand);
        Assert.Equal(custom.RebootMessage, customRebuilt.RebootMessage);
        Assert.Equal(custom.NonCrashFailures, customRebuilt.NonCrashFailures);
        Assert.Equal(new[] { "2.5", "0", "0" }, customDraft.Delays);
        Assert.Equal("2", customDraft.ResetMinutes);
        Assert.True(customDraft.NonCrash);

        Assert.Null((customDraft with { Delays = new[] { "-1", "0", "0" } }).TryBuildConfig(out error));
        Assert.Contains("延迟秒数", error);
        Assert.Null((customDraft with { Delays = new[] { "abc", "0", "0" } }).TryBuildConfig(out error));
        Assert.Contains("延迟秒数", error);
        Assert.Null((customDraft with { ResetMinutes = "-5" }).TryBuildConfig(out error));
        Assert.Contains("重置周期", error);
        Assert.Null((customDraft with { Command = new string('a', 1025) }).TryBuildConfig(out error));
        Assert.Contains("过长", error);
        Assert.Null((customDraft with { ActionTypes = new[] { 9, 0, 0 } }).TryBuildConfig(out error));
        Assert.Contains("恢复操作类型", error);

        Assert.Equal(ServiceRecoveryPreset.None, ServiceCatalog.ClassifyRecovery([]));
        Assert.Equal(ServiceRecoveryPreset.Custom, ServiceCatalog.ClassifyRecovery([new RecoveryAction(1, 1000)]));
        Assert.Equal("不支持的恢复策略。", ServiceCatalog.SetRecovery("nonexistent", ServiceRecoveryPreset.Custom));
        Assert.Equal("恢复操作最多支持 16 项。", ServiceCatalog.SetRecoveryConfig("nonexistent", new ServiceRecoveryConfig(0, new RecoveryAction[17], "", "", false)));
    }

    [Fact]
    public void RunTaskIdentities_LabelsAndValidation()
    {
        var identities = Enum.GetValues<RunTaskIdentity>();
        Assert.Equal(5, identities.Length);
        var labels = identities.Select(RunTaskIdentityInfo.Label).ToArray();
        Assert.Equal(labels.Length, labels.Distinct().Count());
        Assert.True(RunTaskIdentityInfo.RequiresAdmin(RunTaskIdentity.System));
        Assert.True(RunTaskIdentityInfo.RequiresAdmin(RunTaskIdentity.TrustedInstaller));
        Assert.False(RunTaskIdentityInfo.RequiresAdmin(RunTaskIdentity.Standard));
        Assert.Equal("SYSTEM", RunTaskIdentityInfo.Label(RunTaskIdentity.System));
        Assert.Equal("TrustedInstaller", RunTaskIdentityInfo.Label(RunTaskIdentity.TrustedInstaller));

        foreach (var identity in identities)
        {
            Assert.NotNull(ProcessActions.RunNewTask("   ", identity));
            Assert.NotNull(ProcessActions.RunNewTask("\"unterminated", identity));
            Assert.NotNull(ProcessActions.RunNewTask("\"\" --flag", identity));
        }
        if (!OperatingSystem.IsWindows())
        {
            Assert.NotNull(ProcessActions.RunNewTask("notepad.exe", RunTaskIdentity.System));
            Assert.NotNull(ProcessActions.RunNewTask("notepad.exe", RunTaskIdentity.OtherUser));
        }
    }

    [Fact]
    public void Ui_RunTaskDialog_ExposesIdentityChoicesAndKeepsAdminSwitchInSync()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);
            session.Click(session.FindById("nav-run-task")!);
            session.Settle(2);
            foreach (string id in new[]
            {
                "run-task-identity-standard", "run-task-identity-admin", "run-task-identity-system",
                "run-task-identity-trustedinstaller", "run-task-identity-other",
            })
                Assert.NotNull(session.FindById(id));

            session.Click(session.FindById("run-task-identity-system")!);
            Assert.Equal(RunTaskIdentity.System, store.SelectedRunTaskIdentity.Peek());
            Assert.False(store.RunTaskAsAdmin.Peek());
            Assert.Equal("System", store.SelectedRunTaskIdentity.Peek().ToString());

            session.Click(session.FindById("run-task-identity-admin")!);
            Assert.Equal(RunTaskIdentity.Administrator, store.SelectedRunTaskIdentity.Peek());
            Assert.True(store.RunTaskAsAdmin.Peek());

            session.Click(session.FindById("run-task-admin")!);
            Assert.Equal(RunTaskIdentity.Standard, store.SelectedRunTaskIdentity.Peek());
            Assert.False(store.RunTaskAsAdmin.Peek());

            session.Click(session.FindById("run-task-admin")!);
            Assert.Equal(RunTaskIdentity.Administrator, store.SelectedRunTaskIdentity.Peek());
            Assert.True(store.RunTaskAsAdmin.Peek());

            session.Click(session.FindById("run-task-identity-trustedinstaller")!);
            Assert.Equal(RunTaskIdentity.TrustedInstaller, store.SelectedRunTaskIdentity.Peek());

            session.Click(session.FindById("run-task-cancel")!);
            Assert.False(store.RunTaskOpen.Peek());
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }

    [Fact]
    public void Ui_ServiceRecoveryDialog_OpensEditsValidatesAndUsesDemoGuard()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);
            var svc = new ServiceInfo("AwamDemoSvc", "Awam Demo Service", "C:\\demo.exe", ServiceState.Running, 2, 0, "demo", false, ServiceRecoveryPreset.RestartFast);
            store.OpenServiceRecoveryDialog(svc);
            session.Settle(3);
            Assert.NotNull(session.FindById("svc-recovery-modal"));
            Assert.NotNull(session.FindById("svc-rec-reset"));
            Assert.NotNull(session.FindById("svc-rec-command"));
            Assert.NotNull(session.FindById("svc-rec-message"));
            Assert.NotNull(session.FindById("svc-rec-noncrash"));
            Assert.Equal(new[] { 1, 1, 1 }, store.ServiceRecoveryDraftState.Peek()!.ActionTypes);

            session.Click(session.FindById("svc-rec-preset-none")!);
            session.Settle(2);
            Assert.Equal(new[] { 0, 0, 0 }, store.ServiceRecoveryDraftState.Peek()!.ActionTypes);
            session.Click(session.FindById("svc-rec-type-0-2")!);
            session.Settle(2);
            Assert.Equal(2, store.ServiceRecoveryDraftState.Peek()!.ActionTypes[0]);

            store.SetServiceRecoveryDelay(0, "oops");
            store.RequestSaveServiceRecovery();
            Assert.Contains("延迟秒数", store.NoticeText.Peek() ?? "");
            Assert.True(store.ServiceRecoveryDialogOpen.Peek());

            store.SetServiceRecoveryDelay(0, "2.5");
            store.SetServiceRecoveryCommand("C:\\recover.exe");
            store.SetServiceRecoveryRebootMessage("restarting");
            store.SetServiceRecoveryNonCrash(true);
            var config = store.ServiceRecoveryDraftState.Peek()!.TryBuildConfig(out string? error);
            Assert.Null(error);
            Assert.NotNull(config);
            Assert.Equal(new RecoveryAction(2, 2500), config!.Actions[0]);
            Assert.Equal("C:\\recover.exe", config.FailureCommand);
            Assert.Equal("restarting", config.RebootMessage);
            Assert.True(config.NonCrashFailures);

            store.RequestSaveServiceRecovery();
            Assert.Contains("演示数据模式", store.NoticeText.Peek() ?? "");
            Assert.True(store.ServiceRecoveryDialogOpen.Peek());
            session.Click(session.FindById("svc-rec-cancel")!);
            Assert.False(store.ServiceRecoveryDialogOpen.Peek());
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }

    [Fact]
    public void Ui_ServiceContextMenu_ExposesAdvancedRecoveryDialog()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
            var svc = new ServiceInfo("AwamDemoSvc", "Awam Demo Service", "C:\\demo.exe", ServiceState.Running, 2, 0, "demo", false, ServiceRecoveryPreset.None);
            store.OpenServiceContextMenu(svc, 120, 120);
            session.Settle(2);
            session.Click(session.FindById("svc-menu-recovery")!);
            session.Settle(2);
            var advanced = session.FindById("svc-menu-recovery-advanced");
            Assert.NotNull(advanced);
            if (OperatingSystem.IsWindows())
            {
                session.Click(advanced!);
                session.Settle(3);
                Assert.True(store.ServiceRecoveryDialogOpen.Peek());
                Assert.NotNull(session.FindById("svc-recovery-modal"));
                Assert.Null(session.FindById("service-context-menu"));
                session.Click(session.FindById("svc-rec-cancel")!);
            }
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }
}
