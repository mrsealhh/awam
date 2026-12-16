using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class StartupPage : Component
{
    readonly State<StartupItem[]> _items = new([]);
    readonly State<bool> _loading = new(true);
    readonly State<string?> _error = new((string?)null);
    AwamStore? _store;

    protected override void OnMount()
    {
        base.OnMount();
        _ = LoadAsync();
    }

    void Refresh() { _ = LoadAsync(); }

    async Task LoadAsync()
    {
        _loading.Value = true;
        try
        {
            var result = await Task.Run(() =>
            {
                var list = StartupCatalog.Load(out string? err);
                return (List: list, Error: err);
            }).ConfigureAwait(true);
            _items.Value = result.List;
            _error.Value = result.Error;
        }
        catch (Exception ex)
        {
            _error.Value = ex.Message;
        }
        finally
        {
            _loading.Value = false;
        }
    }

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _store = store;
        var items = _items.Value;
        bool loading = _loading.Value;
        string? error = _error.Value;
        int enabledCount = 0;
        for (int i = 0; i < items.Length; i++) if (items[i].Enabled) enabledCount++;

        var toolbar = new Div
        {
            Class = (ClassValue)"toolbar-row",
            Children =
            [
                new Text(Loc.T("启动项")) { Class = (ClassValue)"card-title" },
                new Text(OperatingSystem.IsMacOS() ? Loc.F("启动配置 · {0} 项", items.Length) : Loc.F("{0} 个 Run 注册表启动项 · {1} 个已启用", items.Length, enabledCount)) { Class = (ClassValue)"card-sub" },
                new Div { Class = (ClassValue)"spacer" },
                Ui.Button("startup-refresh", Loc.T("刷新"), _ => Refresh(), "btn sm", loading: loading),
            ],
        };

        Node body;
        if (loading && items.Length == 0)
        {
            body = Empty(Loc.T("正在读取启动项…"), OperatingSystem.IsMacOS() ? Loc.T("显示用户和本机的 LaunchAgents 与 LaunchDaemons 配置文件。文件存在不代表已启用。") : Loc.T("从当前用户与所有用户的 Run 注册表键读取登录启动项。"));
        }
        else if (!string.IsNullOrEmpty(error) && items.Length == 0)
        {
            body = Empty(Loc.T("无法读取启动项"), error!);
        }
        else if (items.Length == 0)
        {
            body = Empty(OperatingSystem.IsMacOS() ? Loc.T("没有找到启动配置") : Loc.T("没有发现 Run 启动项"), OperatingSystem.IsMacOS() ? Loc.T("显示用户和本机的 LaunchAgents 与 LaunchDaemons 配置文件。文件存在不代表已启用。") : Loc.T("当前用户和所有用户的 Run 注册表键中都没有登录启动项。"));
        }
        else
        {
            var scroll = new Div { Class = (ClassValue)"list-scroll" };
            foreach (var item in items)
            {
                var entry = item;
                scroll.Children.Add(new Div
                {
                    Key = $"{entry.Hive}-{entry.View}-{entry.Name}",
                    Class = (ClassValue)"list-row",
                    Children =
                    [
                        new Text(entry.Name) { Class = (ClassValue)"col-name strong-text" },
                        new Text(entry.Command) { Class = (ClassValue)"col-wide mono" },
                        new Div
                        {
                            Class = (ClassValue)"col-mid",
                            Children =
                            [
                                new Text(entry.Location) { Class = (ClassValue)"card-sub" },
                            ],
                        },
                        new Div
                        {
                            Class = (ClassValue)"col-narrow",
                            Children =
                            [
                                new Text(OperatingSystem.IsMacOS() ? "—" : entry.Enabled ? Loc.T("已启用") : Loc.T("已禁用")) { Class = (ClassValue)("state-pill " + (entry.Enabled ? "ok" : "off")) },
                            ],
                        },
                        new Div
                        {
                            Class = (ClassValue)"col-actions",
                            Style = "width: 170px;",
                            Children = OperatingSystem.IsMacOS() ? [new Text(Loc.T("只读")) { Class = (ClassValue)"card-sub" }] :
                            [
                                Ui.Button("startup-toggle-" + entry.Name, entry.Enabled ? Loc.T("禁用") : Loc.T("启用"), _ => Toggle(entry, !entry.Enabled), "btn sm"),
                                Ui.Button("startup-delete-" + entry.Name, Loc.T("删除"), _ => RequestDelete(entry), "btn sm danger"),
                            ],
                        },
                    ],
                });
            }
            body = new Fragment(
            [
                new Div
                {
                    Class = (ClassValue)"list-head",
                    Children =
                    [
                        new Text(Loc.T("名称")) { Class = (ClassValue)"col-name" },
                        new Text(Loc.T("命令")) { Class = (ClassValue)"col-wide" },
                        new Text(Loc.T("位置")) { Class = (ClassValue)"col-mid" },
                        new Text(Loc.T("状态")) { Class = (ClassValue)"col-narrow" },
                        new Text(Loc.T("操作")) { Class = (ClassValue)"col-actions", Style = "width: 170px;" },
                    ],
                },
                scroll,
            ]);
        }

        return new Div
        {
            Class = (ClassValue)"content-page",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"card",
                    Style = "flex: 1; min-height: 0;",
                    Children =
                    [
                        toolbar,
                        body,
                        new Text(OperatingSystem.IsMacOS() ? Loc.T("显示用户和本机的 LaunchAgents 与 LaunchDaemons 配置文件。文件存在不代表已启用。") : Loc.T("启用/禁用通过写入 Explorer 的 StartupApproved\\Run 二进制状态完成；删除会移除 Run 条目。修改所有用户的启动项需要管理员权限。Windows 启动文件夹与计划任务不在本页范围内。")) { Class = (ClassValue)"history-hint" },
                    ],
                },
            ],
        };
    }

    static Div Empty(string title, string text) => new()
    {
        Class = (ClassValue)"empty-state",
        Children =
        [
            new Text(title) { Class = (ClassValue)"empty-title" },
            new Text(text) { Class = (ClassValue)"empty-text" },
        ],
    };

    void Toggle(StartupItem item, bool enable)
    {
        if (_store is not { } store) return;
        store.RequestConfirm(
            enable ? Loc.T("启用启动项") : Loc.T("禁用启动项"),
            enable ? Loc.F("将在下次登录时启用「{0}」。\n\n命令：{1}", item.Name, item.Command) : Loc.F("将在下次登录时禁用「{0}」。\n\n命令：{1}", item.Name, item.Command),
            enable ? Loc.T("启用") : Loc.T("禁用"),
            destructive: false,
            async () =>
            {
                string? error = await Task.Run(() => StartupCatalog.SetEnabled(item, enable)).ConfigureAwait(false);
                if (error is null) store.Notify(Loc.F("启动项「{0}」已{1}。", item.Name, enable ? Loc.T("启用") : Loc.T("禁用")), NoticeKind.Success);
                else store.Notify(error, NoticeKind.Error);
                await LoadAsync().ConfigureAwait(false);
            });
    }

    void RequestDelete(StartupItem item)
    {
        if (_store is not { } store) return;
        store.RequestConfirm(
            Loc.T("删除启动项"),
            Loc.F("将删除启动项「{0}」的 Run 注册表值及其审批状态。此操作不会删除程序本体，但程序将不再随登录自动启动。", item.Name),
            Loc.T("删除"),
            destructive: true,
            async () =>
            {
                string? error = await Task.Run(() => StartupCatalog.Delete(item)).ConfigureAwait(false);
                if (error is null) store.Notify(Loc.F("已删除启动项「{0}」。", item.Name), NoticeKind.Success);
                else store.Notify(error, NoticeKind.Error);
                await LoadAsync().ConfigureAwait(false);
            });
    }
}
