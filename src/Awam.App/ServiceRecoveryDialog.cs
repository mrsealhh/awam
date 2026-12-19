using System;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.UI;
using ClassValue = AwAUI.UI.ClassValue;

namespace Awam.App;

/// <summary>Modal editor for full Windows service recovery actions, command, reboot message and non-crash flag.</summary>
public sealed partial class ServiceRecoveryDialogView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        if (!store.ServiceRecoveryDialogOpen.Value) return new Div();
        var draft = store.ServiceRecoveryDraftState.Value;
        if (draft is null) return new Div();
        bool busy = store.ServiceRecoveryDialogBusy.Value;
        _ = store.ServiceRecoveryDraftState.Value;
        _ = store.ServiceRecoveryDialogBusy.Value;

        Node TypeChip(int index, int type, string label)
        {
            bool active = draft.ActionTypes[index] == type;
            return Ui.Button($"svc-rec-type-{index}-{type}", label, _ => store.SetServiceRecoveryActionType(index, type),
                active ? "chip is-active" : "chip", disabled: busy);
        }

        var body = new NodeList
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
                            new Text(Loc.T("高级恢复策略")) { Class = (ClassValue)"modal-title" },
                            new Text($"{draft.Service.DisplayName} · {draft.Service.Name}") { Class = (ClassValue)"card-sub", Style = "white-space: normal;" },
                        ],
                    },
                    Ui.IconButton("svc-rec-close", UiIcons.Close, Loc.T("关闭"), _ => store.CloseServiceRecoveryDialog(), "btn ghost icon-btn", disabled: busy, size: "14px"),
                ],
            },
            new Text(Loc.T("设置服务失败时的操作、重启消息、失败命令与重置周期。写入服务控制管理器需要管理员权限。")) { Class = (ClassValue)"card-sub", Style = "white-space: normal; line-height: 16px;" },
            new Div
            {
                Class = (ClassValue)"rec-section",
                Children =
                [
                    new Text(Loc.T("恢复预设")) { Class = (ClassValue)"run-task-label" },
                    new Div
                    {
                        Class = (ClassValue)"rec-chip-row",
                        Children =
                        [
                            Ui.Button("svc-rec-preset-none", Loc.T("不操作"), _ => store.ApplyServiceRecoveryPreset(ServiceRecoveryPreset.None), "chip", disabled: busy),
                            Ui.Button("svc-rec-preset-fast", Loc.T("快速重启（1 / 5 / 15 秒）"), _ => store.ApplyServiceRecoveryPreset(ServiceRecoveryPreset.RestartFast), "chip", disabled: busy),
                            Ui.Button("svc-rec-preset-slow", Loc.T("慢速重启（1 / 5 / 15 分钟）"), _ => store.ApplyServiceRecoveryPreset(ServiceRecoveryPreset.RestartSlow), "chip", disabled: busy),
                            Ui.Button("svc-rec-preset-clear", Loc.T("清空操作"), _ => store.ApplyServiceRecoveryPreset(ServiceRecoveryPreset.None), "chip", disabled: busy),
                        ],
                    },
                ],
            },
            new Div
            {
                Class = (ClassValue)"rec-section",
                Children =
                [
                    new Text(Loc.T("失败操作")) { Class = (ClassValue)"run-task-label" },
                ],
            },
        };

        for (int i = 0; i < 3; i++)
        {
            int index = i;
            body.Add(new Div
            {
                Class = (ClassValue)"rec-action-row",
                Children =
                [
                    new Text(Loc.F("第 {0} 次失败", i + 1)) { Class = (ClassValue)"rec-action-label" },
                    new Div
                    {
                        Class = (ClassValue)"rec-chip-row",
                        Children =
                        [
                            TypeChip(index, 0, Loc.T("不操作")),
                            TypeChip(index, 1, Loc.T("重启服务")),
                            TypeChip(index, 2, Loc.T("运行程序")),
                            TypeChip(index, 3, Loc.T("重启计算机")),
                        ],
                    },
                    new Input
                    {
                        Id = $"svc-rec-delay-{i}",
                        Class = (ClassValue)"input-box rec-delay-input",
                        Value = draft.Delays[i],
                        Placeholder = Loc.T("延迟（秒）"),
                        OnInput = e => store.SetServiceRecoveryDelay(index, e.Value),
                    },
                ],
            });
        }

        body.Add(new Div
        {
            Class = (ClassValue)"rec-field",
            Children =
            [
                new Text(Loc.T("重置失败计数（分钟）")) { Class = (ClassValue)"run-task-label" },
                new Input
                {
                    Id = "svc-rec-reset",
                    Class = (ClassValue)"input-box",
                    Value = draft.ResetMinutes,
                    OnInput = e => store.SetServiceRecoveryResetMinutes(e.Value),
                },
            ],
        });
        body.Add(new Div
        {
            Class = (ClassValue)"rec-field",
            Children =
            [
                new Text(Loc.T("失败命令")) { Class = (ClassValue)"run-task-label" },
                new Input
                {
                    Id = "svc-rec-command",
                    Class = (ClassValue)"input-box",
                    Value = draft.Command,
                    Placeholder = Loc.T("可选：失败时运行的程序或命令"),
                    OnInput = e => store.SetServiceRecoveryCommand(e.Value),
                },
            ],
        });
        body.Add(new Div
        {
            Class = (ClassValue)"rec-field",
            Children =
            [
                new Text(Loc.T("重启消息")) { Class = (ClassValue)"run-task-label" },
                new Input
                {
                    Id = "svc-rec-message",
                    Class = (ClassValue)"input-box",
                    Value = draft.RebootMessage,
                    Placeholder = Loc.T("可选：重启前向用户显示的消息"),
                    OnInput = e => store.SetServiceRecoveryRebootMessage(e.Value),
                },
            ],
        });
        body.Add(new Div
        {
            Class = (ClassValue)"rec-action-row",
            Children =
            [
                new Text(Loc.T("非崩溃失败也触发恢复操作")) { Class = (ClassValue)"run-task-label", Style = "flex: 1;" },
                new AwA.Arc.Switch
                {
                    Id = "svc-rec-noncrash",
                    Checked = draft.NonCrash,
                    CheckedChanged = value => store.SetServiceRecoveryNonCrash(value),
                    Rest = new AttributeDictionary { ["aria-label"] = Loc.T("非崩溃失败也触发恢复操作") },
                },
            ],
        });
        body.Add(new Div
        {
            Class = (ClassValue)"modal-actions",
            Children =
            [
                Ui.Button("svc-rec-cancel", Loc.T("取消"), _ => store.CloseServiceRecoveryDialog(), "btn", disabled: busy),
                Ui.Button("svc-rec-apply", busy ? Loc.T("正在保存…") : Loc.T("应用"), _ => store.RequestSaveServiceRecovery(),
                    "btn primary", disabled: busy, loading: busy),
            ],
        });

        return new Div
        {
            Id = "svc-recovery-backdrop",
            Class = (ClassValue)ThemeRuntime.ScopeClass(store, "overlay-backdrop app-scope"),
            Style = ThemeRuntime.RootStyle(store),
            OnPointerDown = e =>
            {
                if (e.Button == PointerButtons.Left && !busy) store.CloseServiceRecoveryDialog();
            },
            Children =
            [
                new Div
                {
                    Id = "svc-recovery-modal",
                    Class = (ClassValue)ArcDesign.Enter("modal service-recovery-modal"),
                    OnPointerDown = e => e.StopPropagation(),
                    OnClick = e => e.StopPropagation(),
                    Children = body,
                },
            ],
        };
    }
}
