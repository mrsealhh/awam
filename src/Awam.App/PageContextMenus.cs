using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI;
using AwAUI.Platform;
using AwAUI.Svg;
using AwAUI.UI;

namespace Awam.App;

/// <summary>Argus-style context menu for Startup rows: enable/disable, open location, copy command, delete.</summary>
public sealed partial class StartupContextMenuOverlay : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var request = store.StartupContextMenu.Value;
        if (request is null) return new Div();
        var item = request.Item;
        var viewport = Root?.ViewportSize ?? new Size(1340, 800);
        const double width = 300, margin = 8;
        double estimated = 420;
        double x = Math.Clamp(request.X, margin, Math.Max(margin, viewport.Width - width - margin));
        double y = Math.Clamp(request.Y, margin, Math.Max(margin, viewport.Height - Math.Min(estimated, viewport.Height - margin * 2) - margin));
        string path = !string.IsNullOrWhiteSpace(item.TargetPath) && (File.Exists(item.TargetPath) || Directory.Exists(item.TargetPath))
            ? item.TargetPath
            : item.FilePath;
        bool canOpen = !string.IsNullOrWhiteSpace(path) && (File.Exists(path) || Directory.Exists(path));
        if (!canOpen && !string.IsNullOrWhiteSpace(item.TargetPath))
        {
            path = item.TargetPath;
            canOpen = File.Exists(path) || Directory.Exists(path);
        }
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
                            new Text(item.Name) { Class = (ClassValue)"ctx-title" },
                            new Text(item.Enabled ? Loc.T("已启用") : Loc.T("已禁用")) { Class = (ClassValue)"ctx-badge" },
                        ],
                    },
                    new Text(string.IsNullOrWhiteSpace(item.EntryName) ? item.Location : item.EntryName + " · " + item.Location) { Class = (ClassValue)"ctx-sub" },
                    new Text(string.IsNullOrWhiteSpace(item.Publisher) ? item.Command : item.Publisher) { Class = (ClassValue)"ctx-meta" },
                ],
            },
            MenuItem("startup-menu-toggle",
                item.Enabled ? Loc.T("禁用") : Loc.T("启用"),
                item.Enabled ? UiIcons.Pause : UiIcons.Play,
                () =>
                {
                    store.CloseStartupContextMenu();
                    store.RequestStartupToggle(item, !item.Enabled);
                },
                disabled: !OperatingSystem.IsWindows() || !item.UserConfigurable),
            new Div { Class = (ClassValue)"ctx-sep" },
            MenuItem("startup-menu-open-location", Loc.T("打开文件位置"), UiIcons.Folder, () =>
            {
                store.CloseStartupContextMenu();
                store.RequestOpenPathLocation(path, item.Name);
            }, disabled: !canOpen),
            MenuItem("startup-menu-copy-command", Loc.T("复制命令"), UiIcons.Copy, () =>
                Copy(store, item.Command, Loc.T("命令")), disabled: string.IsNullOrWhiteSpace(item.Command)),
            new Div { Class = (ClassValue)"ctx-sep" },
            MenuItem("startup-menu-delete", Loc.T("删除"), UiIcons.Power, () =>
            {
                store.CloseStartupContextMenu();
                store.RequestStartupDelete(item);
            }, danger: true, disabled: !OperatingSystem.IsWindows() || item.IsPackaged),
        };
        return new Div
        {
            Id = "startup-context-backdrop",
            Class = (ClassValue)ThemeRuntime.ScopeClass(store, "ctx-backdrop app-scope"),
            Style = ThemeRuntime.RootStyle(store),
            OnPointerDown = e =>
            {
                if (e.Button == PointerButtons.Left)
                {
                    e.PreventDefault();
                    store.CloseStartupContextMenu();
                }
            },
            Children =
            [
                new Div
                {
                    Id = "startup-context-menu",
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
        store.CloseStartupContextMenu();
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

    static Node MenuItem(string id, string label, SvgDocument? icon, Action onClick, bool danger = false, bool disabled = false) =>
        PageContextMenuUi.Item(id, label, icon, onClick, danger, disabled);
}

/// <summary>Argus-style context menu for Connections rows: go to process, end process, close connection and copy endpoints.</summary>
public sealed partial class ConnectionContextMenuOverlay : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var request = store.ConnectionContextMenu.Value;
        if (request is null) return new Div();
        var conn = request.Connection;
        var process = conn.Pid > 0 ? store.Snapshot.Peek().FindProcess(conn.Pid) : null;
        string name = process?.FriendlyName is { Length: > 0 } friendly
            ? friendly
            : !string.IsNullOrWhiteSpace(conn.FriendlyName) ? conn.FriendlyName : "PID " + conn.Pid.ToString(CultureInfo.InvariantCulture);
        bool canGo = process is not null;
        bool canEnd = process is not null && !ProcessActions.IsProtected(conn.Pid);
        bool hasRemote = !string.IsNullOrEmpty(conn.RemoteAddress) && !(conn.RemotePort == 0 && conn.IsUdp);
        var viewport = Root?.ViewportSize ?? new Size(1340, 800);
        const double width = 296, margin = 8;
        double estimated = 380;
        double x = Math.Clamp(request.X, margin, Math.Max(margin, viewport.Width - width - margin));
        double y = Math.Clamp(request.Y, margin, Math.Max(margin, viewport.Height - Math.Min(estimated, viewport.Height - margin * 2) - margin));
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
                            new Text(name) { Class = (ClassValue)"ctx-title" },
                            new Text(conn.Protocol) { Class = (ClassValue)"ctx-badge" },
                        ],
                    },
                    new Text(conn.LocalEndpoint + " → " + (hasRemote ? conn.RemoteEndpoint : "—")) { Class = (ClassValue)"ctx-sub mono" },
                    new Text("PID " + conn.Pid.ToString(CultureInfo.InvariantCulture) + (string.IsNullOrWhiteSpace(conn.State) ? "" : " · " + conn.State)) { Class = (ClassValue)"ctx-meta" },
                ],
            },
            MenuItem("conn-menu-goto", Loc.T("转到进程"), UiIcons.Activity, () =>
            {
                store.CloseConnectionContextMenu();
                store.ShowProcess(conn.Pid, name);
            }, disabled: !canGo),
            MenuItem("conn-menu-end", Loc.F("结束 {0}", name), UiIcons.Power, () =>
            {
                store.CloseConnectionContextMenu();
                store.RequestKillPid(conn.Pid, name);
            }, danger: true, disabled: !canEnd),
            new Div { Class = (ClassValue)"ctx-sep" },
            MenuItem("conn-menu-disconnect", Loc.T("断开连接"), UiIcons.Close, () =>
            {
                store.CloseConnectionContextMenu();
                store.RequestDisconnect(conn);
            }, disabled: !conn.CanDisconnect),
            new Div { Class = (ClassValue)"ctx-sep" },
            MenuItem("conn-menu-copy-local", Loc.T("复制本地地址"), UiIcons.Copy, () =>
                Copy(store, conn.LocalEndpoint, Loc.T("本地地址"))),
            MenuItem("conn-menu-copy-remote", Loc.T("复制远程地址"), UiIcons.Copy, () =>
                Copy(store, conn.RemoteEndpoint, Loc.T("远程地址")), disabled: !hasRemote),
        };
        return new Div
        {
            Id = "connection-context-backdrop",
            Class = (ClassValue)ThemeRuntime.ScopeClass(store, "ctx-backdrop app-scope"),
            Style = ThemeRuntime.RootStyle(store),
            OnPointerDown = e =>
            {
                if (e.Button == PointerButtons.Left)
                {
                    e.PreventDefault();
                    store.CloseConnectionContextMenu();
                }
            },
            Children =
            [
                new Div
                {
                    Id = "connection-context-menu",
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
        store.CloseConnectionContextMenu();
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

    static Node MenuItem(string id, string label, SvgDocument? icon, Action onClick, bool danger = false, bool disabled = false) =>
        PageContextMenuUi.Item(id, label, icon, onClick, danger, disabled);
}

internal static class PageContextMenuUi
{
    public static Node Item(string id, string label, SvgDocument? icon, Action onClick, bool danger = false, bool disabled = false)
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
