using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI;
using AwAUI.Platform;
using AwAUI.Svg;
using AwAUI.UI;
using Clipboard = AwAUI.Platform.Clipboard;

namespace Awam.App;

public sealed partial class ServicesPage : Component
{
    readonly State<ServiceInfo[]> _services = new([]);
    readonly State<bool> _loading = new(true);
    readonly State<string?> _error = new((string?)null);
    readonly State<string> _query = new(string.Empty);
    readonly State<int> _filter = new(0);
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
                var list = ServiceCatalog.Load(out string? err);
                return (List: list, Error: err);
            }).ConfigureAwait(true);
            _services.Value = result.List;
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
        int reloadVersion = store.ServiceReloadVersion.Value;
        if (reloadVersion != _seenReloadVersion)
        {
            _seenReloadVersion = reloadVersion;
            _ = LoadAsync();
        }
        var services = _services.Value;
        bool loading = _loading.Value;
        string? error = _error.Value;
        string query = _query.Value;
        int filter = _filter.Value;
        string selectedName = store.SelectedServiceName.Value;

        var filtered = new List<ServiceInfo>(services.Length);
        int running = 0;
        ServiceInfo? selected = null;
        for (int i = 0; i < services.Length; i++)
        {
            var s = services[i];
            if (s.IsRunning) running++;
            if (s.Name == selectedName) selected = s;
            if (filter == 1 && !s.IsRunning) continue;
            if (filter == 2 && s.IsRunning) continue;
            if (!string.IsNullOrWhiteSpace(query) &&
                !s.Name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !s.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !s.Description.Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;
            filtered.Add(s);
        }

        var toolbar = new Div
        {
            Class = (ClassValue)"toolbar-row",
            Children =
            [
                new Text(Loc.T("服务")) { Class = (ClassValue)"card-title" },
                new Text(Loc.F("{0} / {1} 个服务 · {2} 个正在运行", filtered.Count, services.Length, running)) { Class = (ClassValue)"card-sub" },
                new Div { Class = (ClassValue)"spacer" },
                new Input
                {
                    Id = "services-search",
                    Class = (ClassValue)"input-box",
                    Value = query,
                    Placeholder = Loc.T("搜索服务名、显示名称或描述…"),
                    OnInput = e => _query.Value = e.Value,
                },
                new AwA.Arc.SegmentedControl
                {
                    Value = filter.ToString(CultureInfo.InvariantCulture),
                    ValueChanged = key => _filter.Value = int.Parse(key, CultureInfo.InvariantCulture),
                    Size = AwA.Arc.ControlSize.Small,
                    Options =
                    [
                        new AwA.Arc.SegmentedOption("0", Loc.T("全部")),
                        new AwA.Arc.SegmentedOption("1", Loc.T("运行中")),
                        new AwA.Arc.SegmentedOption("2", Loc.T("已停止")),
                    ],
                },
                Ui.Button("services-refresh", Loc.T("刷新"), _ => Refresh(), "btn sm", loading: loading),
            ],
        };

        Node body;
        if (loading && services.Length == 0)
        {
            body = Empty(OperatingSystem.IsMacOS() ? Loc.T("正在读取当前会话服务…") : Loc.T("正在读取 Windows 服务…"), OperatingSystem.IsMacOS() ? Loc.T("仅列出当前会话的 launchd 服务。未运行的服务可能会按需启动。") : Loc.T("通过 Service Control Manager 枚举 Win32 服务、描述、当前状态与启动类型。"));
        }
        else if (!string.IsNullOrEmpty(error) && services.Length == 0)
        {
            body = Empty(Loc.T("无法读取服务列表"), error!);
        }
        else if (filtered.Count == 0)
        {
            body = Empty(Loc.T("没有匹配的服务"), Loc.T("调整搜索关键字或筛选条件后再试。"));
        }
        else
        {
            var columns = new DataTableColumn[]
            {
                new("name", Loc.T("服务名称"), 180, 120, 620, Flexible: false),
                new("display", Loc.T("显示名称"), 210, 130, 900),
                new("description", Loc.T("描述"), 340, 160, 1400, Flexible: true),
                new("state", Loc.T("状态"), 88, 68, 200),
                new("start", Loc.T("启动类型"), 96, 76, 240),
                new("pid", "PID", 64, 48, 160, AlignRight: true),
                new("actions", Loc.T("操作"), 132, 118, 320, AlignRight: true),
            };
            var tableState = store.GetDataTable("services", () => DataTableLayout.Create(columns));
            var rows = new List<DataTableRow>(filtered.Count);
            foreach (var svc in filtered)
            {
                var service = svc;
                string description = string.IsNullOrWhiteSpace(service.Description) ? "—" : service.Description;
                var descriptionBox = new Div { Class = (ClassValue)"tcell", Children = [new Text(description)] };
                descriptionBox.Attributes["title"] = description;
                var displayBox = new Div { Class = (ClassValue)"tcell", Children = [new Text(service.DisplayName)] };
                displayBox.Attributes["title"] = service.DisplayName;
                var cells = new Dictionary<string, Node?>
                {
                    ["name"] = new Div { Class = (ClassValue)"tcell strong", Children = [new Text(service.Name)] },
                    ["display"] = displayBox,
                    ["description"] = descriptionBox,
                    ["state"] = new Div
                    {
                        Class = (ClassValue)"tcell vcenter",
                        Children =
                        [
                            new Text(service.StateLabel)
                            {
                                Class = (ClassValue)("state-pill " + (service.IsRunning ? "ok" : service.State == ServiceState.Stopped ? "off" : "warn")),
                            },
                        ],
                    },
                    ["start"] = new Div { Class = (ClassValue)"tcell", Children = [new Text(service.StartTypeLabel)] },
                    ["pid"] = new Div { Class = (ClassValue)"tcell num mono", Children = [new Text(service.ProcessId > 0 ? service.ProcessId.ToString(CultureInfo.InvariantCulture) : "—")] },
                    ["actions"] = new Div
                    {
                        Class = (ClassValue)"tcell actions",
                        Children = OperatingSystem.IsMacOS() ? [new Text(Loc.T("只读")) { Class = (ClassValue)"card-sub" }] :
                        [
                            Ui.Button("svc-start-" + service.Name, Loc.T("启动"), _ => store.RequestServiceAction(service, ServiceActionKind.Start), "btn sm", disabled: !service.CanStart),
                            Ui.Button("svc-stop-" + service.Name, Loc.T("停止"), _ => store.RequestServiceAction(service, ServiceActionKind.Stop), "btn sm danger", disabled: !service.CanStop),
                        ],
                    },
                };
                rows.Add(new DataTableRow(
                    service.Name,
                    cells,
                    OnPointerDown: e =>
                    {
                        if (e.Button == PointerButtons.Right)
                        {
                            e.PreventDefault();
                            store.OpenServiceContextMenu(service, e.Position.X, e.Position.Y);
                        }
                        else if (e.Button == PointerButtons.Left)
                        {
                            store.SelectService(service.Name);
                        }
                    },
                    DomId: "service-row-" + service.Name));
            }
            body = DataTableWidget.Build(store, tableState, columns, rows);
        }

        var pageChildren = new NodeList
        {
            new Div
            {
                Class = (ClassValue)"card service-card",
                Style = "flex: 1; min-height: 0;",
                Children =
                [
                    toolbar,
                    body,
                    new Text(OperatingSystem.IsMacOS() ? Loc.T("仅列出当前会话的 launchd 服务。未运行的服务可能会按需启动。") : Loc.T("启动、停止或重启服务会请求服务控制管理器执行，可能需要管理员权限；右键服务行可打开操作与复制菜单。")) { Class = (ClassValue)"history-hint" },
                ],
            },
        };
        if (selected is not null)
        {
            var detail = new Div
            {
                Id = "service-detail",
                Class = (ClassValue)"card service-detail",
                Children =
                [
                    new Div
                    {
                        Class = (ClassValue)"service-detail-head",
                        Children =
                        [
                            new Div
                            {
                                Class = (ClassValue)"service-detail-titlewrap",
                                Children =
                                [
                                    new Text(selected.DisplayName) { Class = (ClassValue)"card-title" },
                                    new Text($"{selected.Name} · {selected.StateLabel} · {selected.StartTypeLabel}") { Class = (ClassValue)"card-sub" },
                                ],
                            },
                            Ui.IconButton("service-detail-close", UiIcons.Close, Loc.T("关闭服务详情"), _ => store.SelectService(string.Empty), "btn sm ghost icon-btn", size: "12px"),
                        ],
                    },
                    new Text(string.IsNullOrWhiteSpace(selected.Description) ? Loc.T("此服务没有提供描述。") : selected.Description) { Class = (ClassValue)"detail-text" },
                    new Text(string.IsNullOrWhiteSpace(selected.BinaryPath) ? Loc.T("可执行路径（未知）") : selected.BinaryPath) { Class = (ClassValue)"service-detail-path" },
                    new Text(Loc.F("恢复策略：{0}", selected.RecoveryLabel)) { Class = (ClassValue)"history-hint" },
                    new Div
                    {
                        Class = (ClassValue)"service-detail-actions",
                        Children = OperatingSystem.IsMacOS() ? [] :
                        [
                            Ui.Button("service-detail-start", Loc.T("启动"), _ => store.RequestServiceAction(selected, ServiceActionKind.Start), "btn sm", disabled: !selected.CanStart),
                            Ui.Button("service-detail-restart", Loc.T("重启"), _ => store.RequestServiceAction(selected, ServiceActionKind.Restart), "btn sm", disabled: !selected.CanRestart),
                            Ui.Button("service-detail-stop", Loc.T("停止"), _ => store.RequestServiceAction(selected, ServiceActionKind.Stop), "btn sm danger", disabled: !selected.CanStop),
                        ],
                    },
                ],
            };
            pageChildren.Add(detail);
        }

        return new Div
        {
            Class = (ClassValue)"content-page services-page",
            Children = pageChildren,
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

/// <summary>Context menu for service rows: lifecycle actions, detail drawer and clipboard helpers.</summary>
public sealed partial class ServiceContextMenuOverlay : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var request = store.ServiceContextMenu.Value;
        if (request is null) return new Div();
        var svc = request.Service;
        var viewport = Root?.ViewportSize ?? new Size(1340, 800);
        const double width = 304, margin = 8;
        double estimated = 700;
        double x = Math.Clamp(request.X, margin, Math.Max(margin, viewport.Width - width - margin));
        double y = Math.Clamp(request.Y, margin, Math.Max(margin, viewport.Height - Math.Min(estimated, viewport.Height - margin * 2) - margin));
        string? binary = ProcessActions.ServiceExecutablePath(svc.BinaryPath);
        bool canGoToProcess = svc.ProcessId > 0 && store.Snapshot.Peek().FindProcess(svc.ProcessId) is not null;
        bool recoveryOpen = store.ServiceRecoveryMenuOpen.Value;
        string currentStartType = svc.StartType == 2
            ? (svc.DelayedAutoStart ? "autoDelayed" : "auto")
            : svc.StartType == 3 ? "manual" : svc.StartType == 4 ? "disabled" : "";
        string StartTypeLabel(string key) => key switch
        {
            "auto" => Loc.T("自动"),
            "autoDelayed" => Loc.T("自动（延迟启动）"),
            "manual" => Loc.T("手动"),
            _ => Loc.T("已禁用"),
        };
        Node StartTypeItem(string id, string key, int startType, bool delayed) =>
            MenuItem(id, Loc.F("启动类型：{0}", StartTypeLabel(key)),
                currentStartType == key ? UiIcons.Check : null, () =>
                {
                    store.CloseServiceContextMenu();
                    store.RequestServiceStartType(svc, startType, delayed);
                }, disabled: !OperatingSystem.IsWindows() || currentStartType == key);
        var items = new NodeList
        {
            new Div
            {
                Class = (ClassValue)"ctx-head",
                Children =
                [
                    new Div
                    {
                        Class = (ClassValue)"ctx-head-top",
                        Children =
                        [
                            new Text(svc.DisplayName) { Class = (ClassValue)"ctx-title" },
                            new Text(svc.IsRunning ? Loc.T("正在运行") : Loc.T("已停止")) { Class = (ClassValue)"ctx-badge" },
                        ],
                    },
                    new Text(svc.Name + " · " + svc.StartTypeLabel) { Class = (ClassValue)"ctx-sub" },
                    new Text(string.IsNullOrWhiteSpace(svc.Description) ? Loc.T("无描述") : svc.Description) { Class = (ClassValue)"ctx-meta" },
                ],
            },
            MenuItem("svc-menu-detail", Loc.T("查看详细信息"), UiIcons.Info, () =>
            {
                store.SelectService(svc.Name);
                store.CloseServiceContextMenu();
            }),
            new Div { Class = (ClassValue)"ctx-sep" },
            MenuItem("svc-menu-start", Loc.T("启动服务"), UiIcons.Play, () =>
            {
                store.CloseServiceContextMenu();
                store.RequestServiceAction(svc, ServiceActionKind.Start);
            }, disabled: !svc.CanStart),
            MenuItem("svc-menu-stop", Loc.T("停止服务"), UiIcons.Pause, () =>
            {
                store.CloseServiceContextMenu();
                store.RequestServiceAction(svc, ServiceActionKind.Stop);
            }, disabled: !svc.CanStop),
            MenuItem("svc-menu-restart", Loc.T("重启服务"), UiIcons.Refresh, () =>
            {
                store.CloseServiceContextMenu();
                store.RequestServiceAction(svc, ServiceActionKind.Restart);
            }, disabled: !svc.CanRestart),
            new Div { Class = (ClassValue)"ctx-sep" },
            StartTypeItem("svc-menu-start-auto", "auto", 2, false),
            StartTypeItem("svc-menu-start-auto-delayed", "autoDelayed", 2, true),
            StartTypeItem("svc-menu-start-manual", "manual", 3, false),
            StartTypeItem("svc-menu-start-disabled", "disabled", 4, false),
            new Div { Class = (ClassValue)"ctx-sep" },
            MenuItem("svc-menu-recovery", Loc.F("恢复策略：{0}", svc.RecoveryLabel), UiIcons.Refresh,
                () => store.ServiceRecoveryMenuOpen.Value = !store.ServiceRecoveryMenuOpen.Peek(),
                disabled: !OperatingSystem.IsWindows()),
            recoveryOpen ? RecoveryItem("svc-menu-recovery-none", ServiceRecoveryPreset.None, Loc.T("失败时不执行操作"), svc, store) : null,
            recoveryOpen ? RecoveryItem("svc-menu-recovery-fast", ServiceRecoveryPreset.RestartFast, Loc.T("失败后重启（1 秒 / 5 秒 / 15 秒）"), svc, store) : null,
            recoveryOpen ? RecoveryItem("svc-menu-recovery-slow", ServiceRecoveryPreset.RestartSlow, Loc.T("失败后重启（1 分钟 / 5 分钟 / 15 分钟）"), svc, store) : null,
            recoveryOpen ? MenuItem("svc-menu-recovery-advanced", Loc.T("高级恢复策略…"), UiIcons.Layout, () =>
            {
                store.OpenServiceRecoveryDialog(svc);
            }, disabled: !OperatingSystem.IsWindows()) : null,
            new Div { Class = (ClassValue)"ctx-sep" },
            MenuItem("svc-menu-goto", Loc.T("转到进程"), UiIcons.Activity, () =>
            {
                store.CloseServiceContextMenu();
                store.ShowProcess(svc.ProcessId, svc.DisplayName);
            }, disabled: !canGoToProcess),
            MenuItem("svc-menu-open-location", Loc.T("打开文件位置"), UiIcons.Folder, () =>
            {
                store.CloseServiceContextMenu();
                store.RequestOpenPathLocation(binary, svc.DisplayName);
            }, disabled: string.IsNullOrWhiteSpace(binary)),
            MenuItem("svc-menu-copy-name", Loc.T("复制服务名称"), UiIcons.Copy, () => Copy(store, svc.Name, Loc.T("服务名称"))),
            MenuItem("svc-menu-copy-display", Loc.T("复制显示名称"), UiIcons.Copy, () => Copy(store, svc.DisplayName, Loc.T("显示名称"))),
            MenuItem("svc-menu-copy-path", Loc.T("复制可执行路径"), UiIcons.Copy, () => Copy(store, svc.BinaryPath, Loc.T("可执行路径")), disabled: string.IsNullOrWhiteSpace(svc.BinaryPath)),
            new Div { Class = (ClassValue)"ctx-sep" },
            MenuItem("svc-menu-delete", Loc.T("删除服务"), UiIcons.Power, () =>
            {
                store.CloseServiceContextMenu();
                store.RequestServiceDelete(svc);
            }, danger: true, disabled: !OperatingSystem.IsWindows()),
        };
        return new Div
        {
            Id = "service-context-backdrop",
            Class = (ClassValue)ThemeRuntime.ScopeClass(store, "ctx-backdrop app-scope"),
            Style = ThemeRuntime.RootStyle(store),
            OnPointerDown = e =>
            {
                if (e.Button == PointerButtons.Left)
                {
                    e.PreventDefault();
                    store.CloseServiceContextMenu();
                }
            },
            Children =
            [
                new Div
                {
                    Id = "service-context-menu",
                    Class = (ClassValue)"ctx-menu ctx-scroll",
                    Style = string.Create(CultureInfo.InvariantCulture, $"left:{x:0.#}px;top:{y:0.#}px;width:{width:0.#}px;"),
                    OnPointerDown = e => e.StopPropagation(),
                    OnClick = e => e.StopPropagation(),
                    Children = items,
                },
            ],
        };
    }

    void Copy(AwamStore store, string text, string label)
    {
        var clipboard = Root?.Input.Clipboard;
        store.CloseServiceContextMenu();
        _ = CopyAsync(store, clipboard, text, label);
    }

    static async Task CopyAsync(AwamStore store, Clipboard? clipboard, string text, string label)
    {
        if (string.IsNullOrEmpty(text))
        {
            store.Notify(Loc.F("没有可复制的{0}。", label), NoticeKind.Error);
            return;
        }
        bool ok = false;
        try
        {
            if (clipboard is not null) ok = await clipboard.SetTextAsync(text).ConfigureAwait(true);
        }
        catch
        {
            ok = false;
        }
        store.Notify(ok ? Loc.F("已复制{0}。", label) : Loc.T("复制失败：当前平台不支持剪贴板。"), ok ? NoticeKind.Success : NoticeKind.Error);
    }

    static Node RecoveryItem(string id, ServiceRecoveryPreset preset, string label, ServiceInfo svc, AwamStore store) =>
        MenuItem(id, label, svc.RecoveryPreset == preset ? UiIcons.Check : null, () =>
        {
            store.CloseServiceContextMenu();
            store.RequestServiceRecovery(svc, preset);
        }, disabled: !OperatingSystem.IsWindows() || svc.RecoveryPreset == preset);

    static Node MenuItem(string id, string label, SvgDocument? icon, Action onClick, bool danger = false, bool disabled = false)
    {
        var children = new NodeList();
        children.Add(icon is not null
            ? new Icon(icon) { Size = "14px", Class = (ClassValue)"ctx-icon" }
            : new Div { Class = (ClassValue)"ctx-icon" });
        children.Add(new Text(label) { Class = (ClassValue)"ctx-label" });
        var item = new Div
        {
            Id = id,
            Class = (ClassValue)("ctx-item" + (danger ? " danger" : "") + (disabled ? " disabled" : "")),
            OnClick = disabled ? null : _ => onClick(),
            Children = children,
        };
        item.Attributes["role"] = "menuitem";
        if (disabled) item.Attributes["aria-disabled"] = "true";
        return item;
    }
}
