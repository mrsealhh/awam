using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class StartupPage : Component
{
    readonly State<StartupItem[]> _items = new([]);
    readonly State<bool> _loading = new(true);
    readonly State<string?> _error = new((string?)null);
    int _seenReloadVersion;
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
                foreach (var item in list)
                {
                    string iconPath = !string.IsNullOrWhiteSpace(item.IconPath) ? item.IconPath : item.TargetPath;
                    if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
                        ProcessIcons.PreloadImage(iconPath);
                }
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
        int reloadVersion = store.StartupReloadVersion.Value;
        if (reloadVersion != _seenReloadVersion)
        {
            _seenReloadVersion = reloadVersion;
            _ = LoadAsync();
        }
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
                new Text(OperatingSystem.IsMacOS() ? Loc.F("启动配置 · {0} 项", items.Length) : Loc.F("{0} 个启动项 · {1} 个已启用", items.Length, enabledCount)) { Class = (ClassValue)"card-sub" },
                new Div { Class = (ClassValue)"spacer" },
                Ui.Button("startup-refresh", Loc.T("刷新"), _ => Refresh(), "btn sm", loading: loading),
            ],
        };

        Node body;
        if (loading && items.Length == 0)
        {
            body = Empty(Loc.T("正在读取启动项…"), OperatingSystem.IsMacOS() ? Loc.T("显示用户和本机的 LaunchAgents 与 LaunchDaemons 配置文件。文件存在不代表已启用。") : Loc.T("正在读取当前用户与所有用户的 Run 注册表、启动文件夹和应用包启动任务。"));
        }
        else if (!string.IsNullOrEmpty(error) && items.Length == 0)
        {
            body = Empty(Loc.T("无法读取启动项"), error!);
        }
        else if (items.Length == 0)
        {
            body = Empty(OperatingSystem.IsMacOS() ? Loc.T("没有找到启动配置") : Loc.T("没有发现启动项"), OperatingSystem.IsMacOS() ? Loc.T("显示用户和本机的 LaunchAgents 与 LaunchDaemons 配置文件。文件存在不代表已启用。") : Loc.T("当前用户与所有用户的 Run 注册表、启动文件夹和应用包中都没有登录启动项。"));
        }
        else
        {
            var columns = new DataTableColumn[]
            {
                new("name", Loc.T("名称"), 280, 160, 700),
                new("command", Loc.T("命令"), 300, 180, 1200, Flexible: true),
                new("location", Loc.T("位置"), 176, 110, 520),
                new("state", Loc.T("启用"), 164, 130, 280),
                new("actions", Loc.T("操作"), 86, 74, 200, AlignRight: true),
            };
            var tableState = store.GetDataTable("startup", () => DataTableLayout.Create(columns));
            var rows = new List<DataTableRow>(items.Length);
            foreach (var entry in items)
            {
                var sub = new NodeList();
                if (!string.IsNullOrWhiteSpace(entry.Publisher))
                    sub.Add(new Text(entry.Publisher));
                if (!string.IsNullOrWhiteSpace(entry.EntryName))
                {
                    if (sub.Count > 0) sub.Add(new Text(" · "));
                    sub.Add(new Text(entry.EntryName));
                }
                if (entry.HasMissingTarget)
                {
                    if (sub.Count > 0) sub.Add(new Text(" · "));
                    sub.Add(new Text(Loc.T("目标不存在")) { Class = (ClassValue)"startup-missing" });
                }
                string iconPath = !string.IsNullOrWhiteSpace(entry.IconPath) ? entry.IconPath : entry.TargetPath;
                string fallback = !string.IsNullOrWhiteSpace(entry.TargetPath) ? Path.GetFileName(entry.TargetPath) : entry.Name;
                var nameBox = new Div
                {
                    Class = (ClassValue)"startup-name",
                    Children =
                    [
                        ProcessIcons.IconForPath(iconPath, fallback, 22, 12),
                        new Div
                        {
                            Class = (ClassValue)"startup-name-text",
                            Children =
                            [
                                new Text(entry.Name) { Class = (ClassValue)"startup-name-main" },
                                new Div { Class = (ClassValue)"startup-name-sub", Children = sub },
                            ],
                        },
                    ],
                };
                nameBox.Attributes["title"] = string.IsNullOrWhiteSpace(entry.TargetPath) ? entry.Command : entry.TargetPath;

                string locationTitle = entry.IsScheduledTask
                    ? entry.EntryName
                    : entry.IsPackaged
                    ? (entry.PackageFullName + "\\" + entry.TaskId)
                    : !string.IsNullOrWhiteSpace(entry.FilePath)
                        ? entry.FilePath
                        : (entry.Hive == Microsoft.Win32.RegistryHive.CurrentUser ? "HKCU\\" : "HKLM\\") + (string.IsNullOrEmpty(entry.RunSubKey) ? entry.Location : entry.RunSubKey);
                var locationBox = new Div
                {
                    Class = (ClassValue)"tcell sub",
                    Children = [new Text(entry.Location)],
                };
                locationBox.Attributes["title"] = locationTitle;

                Node stateBox;
                if (OperatingSystem.IsMacOS())
                {
                    stateBox = new Div { Class = (ClassValue)"tcell vcenter startup-state", Children = [new Text("—") { Class = (ClassValue)"card-sub" }] };
                }
                else
                {
                    bool configurable = entry.UserConfigurable;
                    string checkId = entry.IsPackaged ? "startup-check-" + entry.Kind + "-" + entry.TaskId : "startup-check-" + entry.Kind + "-" + entry.EntryName;
                    var checkChildren = new NodeList
                    {
                        new Text(entry.Enabled ? Loc.T("已启用") : Loc.T("已禁用")),
                    };
                    if (entry.IsPackaged && !entry.UserConfigurable)
                        checkChildren.Add(new Text(Loc.T(" · 由应用管理")) { Class = (ClassValue)"startup-state-note" });
                    var checkbox = new AwAUI.Controls.CheckBox
                    {
                        IsChecked = entry.Enabled,
                        IsCheckedChanged = value =>
                        {
                            if (!configurable || !value.HasValue || value.Value == entry.Enabled) return;
                            store.RequestStartupToggle(entry, value.Value);
                        },
                        Disabled = !configurable,
                        Children = checkChildren,
                    };
                    var checkWrap = new Div
                    {
                        Id = checkId,
                        Class = (ClassValue)"startup-check",
                        Children = [checkbox],
                    };
                    stateBox = new Div
                    {
                        Class = (ClassValue)"tcell vcenter startup-state",
                        Children = [checkWrap],
                    };
                }

                Node actions;
                if (OperatingSystem.IsMacOS())
                {
                    actions = new Div { Class = (ClassValue)"tcell actions", Children = [new Text(Loc.T("只读")) { Class = (ClassValue)"card-sub" }] };
                }
                else if (entry.IsPackaged)
                {
                    actions = new Div { Class = (ClassValue)"tcell actions", Children = [new Text(entry.UserConfigurable ? "—" : Loc.T("由应用管理")) { Class = (ClassValue)"card-sub" }] };
                }
                else
                {
                    actions = new Div
                    {
                        Class = (ClassValue)"tcell actions",
                        Children =
                        [
                            Ui.Button("startup-delete-" + entry.Kind + "-" + entry.EntryName, Loc.T("删除"), _ => store.RequestStartupDelete(entry), "btn sm danger"),
                        ],
                    };
                }

                var cells = new Dictionary<string, Node?>
                {
                    ["name"] = new Div { Class = (ClassValue)"tcell", Children = [nameBox] },
                    ["command"] = new Div { Class = (ClassValue)"tcell mono", Children = [new Text(entry.Command)] },
                    ["location"] = locationBox,
                    ["state"] = stateBox,
                    ["actions"] = actions,
                };
                var rowEntry = entry;
                rows.Add(new DataTableRow(
                    $"{entry.Kind}-{entry.Hive}-{entry.PackageFamily}-{entry.EntryName}",
                    cells,
                    OnPointerDown: e =>
                    {
                        if (e.Button == PointerButtons.Right)
                        {
                            e.PreventDefault();
                            store.OpenStartupContextMenu(rowEntry, e.Position.X, e.Position.Y);
                        }
                    },
                    DomId: "startup-row-" + entry.Kind + "-" + (entry.IsPackaged ? entry.TaskId : entry.EntryName)));
            }
            body = DataTableWidget.Build(store, tableState, columns, rows);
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
                        new Text(OperatingSystem.IsMacOS() ? Loc.T("显示用户和本机的 LaunchAgents 与 LaunchDaemons 配置文件。文件存在不代表已启用。") : Loc.T("勾选或取消复选框即可启用/禁用启动项：Run 与启动文件夹写入 Explorer StartupApproved，应用包启动任务写入应用状态，非系统计划任务通过任务计划程序启用/禁用；删除会移除对应注册表值、启动文件、计划任务或标记应用任务。修改所有用户或系统项需要管理员权限。")) { Class = (ClassValue)"history-hint" },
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
}
