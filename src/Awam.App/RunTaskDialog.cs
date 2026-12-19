using System;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.UI;
using ClassValue = AwAUI.UI.ClassValue;

namespace Awam.App;

/// <summary>Modal dialog for launching a program or command, optionally elevated through UAC.</summary>
public sealed partial class RunTaskDialogView : Component
{
    AwamStore? _store;
    Action? _focus;

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _store = store;
        if (!store.RunTaskOpen.Value) return new Div();
        bool busy = store.RunTaskBusy.Value;
        string command = store.RunTaskCommand.Value;
        bool admin = store.RunTaskAsAdmin.Value;
        var identity = store.SelectedRunTaskIdentity.Value;
        _ = store.RunTaskCommand.Value;
        _ = store.RunTaskAsAdmin.Value;
        _ = store.SelectedRunTaskIdentity.Value;
        _ = store.RunTaskBusy.Value;
        Node IdentityChip(RunTaskIdentity value)
        {
            bool active = identity == value;
            string id = value switch
            {
                RunTaskIdentity.Administrator => "run-task-identity-admin",
                RunTaskIdentity.System => "run-task-identity-system",
                RunTaskIdentity.TrustedInstaller => "run-task-identity-trustedinstaller",
                RunTaskIdentity.OtherUser => "run-task-identity-other",
                _ => "run-task-identity-standard",
            };
            return Ui.Button(id, RunTaskIdentityInfo.Label(value), _ => store.SetRunTaskIdentity(value),
                active ? "chip is-active" : "chip", disabled: busy);
        }
        Root?.RequestAfterLayout(_focus ??= () => _store?.RunTaskInputRef.Current?.Focus());

        var content = new NodeList
        {
            new Div
            {
                Class = (ClassValue)"update-head",
                Children =
                [
                    new Div
                    {
                        Class = (ClassValue)"spacer",
                        Style = "flex-direction: column; align-items: flex-start; gap: 2px;",
                        Children =
                        [
                            new Text(Loc.T("运行新任务")) { Class = (ClassValue)"modal-title" },
                            new Text(Loc.T("输入要运行的程序或命令；支持带引号的完整路径。")) { Class = (ClassValue)"card-sub", Style = "white-space: normal;" },
                        ],
                    },
                    Ui.IconButton("run-task-close", UiIcons.Close, Loc.T("关闭"), _ => store.CloseRunTaskDialog(), "btn ghost icon-btn", disabled: busy, size: "14px"),
                ],
            },
            new Div
            {
                Class = (ClassValue)"run-task-field",
                Children =
                [
                    new Text(Loc.T("程序或命令")) { Class = (ClassValue)"run-task-label" },
                    new Input
                    {
                        Id = "run-task-input",
                        Ref = store.RunTaskInputRef,
                        Class = (ClassValue)"input-box",
                        Style = "width: 100%;",
                        Value = command,
                        Placeholder = Loc.T("例如 notepad.exe 或 cmd.exe /k dir"),
                        OnInput = e => store.RunTaskCommand.Value = e.Value,
                        OnSubmit = _ => store.RequestRunTask(),
                    },
                ],
            },
            new Div
            {
                Class = (ClassValue)"run-task-field",
                Children =
                [
                    new Text(Loc.T("运行身份")) { Class = (ClassValue)"run-task-label" },
                    new Div
                    {
                        Class = (ClassValue)"run-task-identities",
                        Children =
                        [
                            IdentityChip(RunTaskIdentity.Standard),
                            IdentityChip(RunTaskIdentity.Administrator),
                            IdentityChip(RunTaskIdentity.System),
                            IdentityChip(RunTaskIdentity.TrustedInstaller),
                            IdentityChip(RunTaskIdentity.OtherUser),
                        ],
                    },
                    new Text(RunTaskIdentityInfo.Description(identity)) { Class = (ClassValue)"card-sub", Style = "white-space: normal; line-height: 15px;" },
                ],
            },
            new Div
            {
                Class = (ClassValue)"update-option",
                Children =
                [
                    new Div
                    {
                        Class = (ClassValue)"spacer",
                        Style = "flex-direction: column; align-items: flex-start; gap: 2px;",
                        Children =
                        [
                            new Text(Loc.T("以管理员身份运行（UAC）")) { Class = (ClassValue)"update-option-title" },
                            new Text(Loc.T("通过 UAC 提升权限启动；需要确认管理员授权。")) { Class = (ClassValue)"card-sub", Style = "white-space: normal; line-height: 15px;" },
                        ],
                    },
                    new AwA.Arc.Switch
                    {
                        Id = "run-task-admin",
                        Checked = identity == RunTaskIdentity.Administrator,
                        CheckedChanged = _ => store.ToggleRunTaskAdmin(),
                        Rest = new AttributeDictionary { ["aria-label"] = Loc.T("以管理员身份运行（UAC）") },
                    },
                ],
            },
            new Div
            {
                Class = (ClassValue)"modal-actions",
                Children =
                [
                    Ui.Button("run-task-cancel", Loc.T("取消"), _ => store.CloseRunTaskDialog(), "btn", disabled: busy),
                    Ui.Button("run-task-go", busy ? Loc.T("正在启动…") : Loc.T("运行"), _ => store.RequestRunTask(), "btn primary", disabled: busy || string.IsNullOrWhiteSpace(command), loading: busy),
                ],
            },
        };

        return new Div
        {
            Class = (ClassValue)ThemeRuntime.ScopeClass(store, "overlay-backdrop app-scope"),
            Style = ThemeRuntime.RootStyle(store),
            OnPointerDown = e =>
            {
                if (e.Button == PointerButtons.Left && !busy) store.CloseRunTaskDialog();
            },
            Children =
            [
                new Div
                {
                    Class = (ClassValue)ArcDesign.Enter("modal run-task-modal"),
                    OnPointerDown = e => e.StopPropagation(),
                    OnClick = e => e.StopPropagation(),
                    Children = content,
                },
            ],
        };
    }
}
