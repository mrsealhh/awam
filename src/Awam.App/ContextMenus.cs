using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AwAUI;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.Svg;
using AwAUI.UI;

namespace Awam.App;

/// <summary>
/// Single portal-rendered context menu for process rows, application parent rows and category group rows.
/// Keeps pointer coordinates from the real right-click event and closes on outside left press or Escape.
/// </summary>
public sealed partial class ContextMenuOverlay : Component
{
    const double MenuWidth = 274;

    protected override void OnMount()
    {
        // Escape should close the menu just like clicking outside. Handled by the root shortcut as well;
        // this capture handler is intentionally minimal (root handles navigation only).
    }

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var request = store.ContextMenu.Value;
        if (request is null) return new Div();

        var row = request.Row;
        bool priorityOpen = store.ContextPriorityOpen.Value;
        bool light = store.IsLight.Value;
        var viewport = Root?.ViewportSize ?? new Size(1340, 800);
        bool multi = row.Members.Length > 1;
        bool isGroup = row.IsGroup;
        bool hasChildren = row.IsGroup || (row.IsApplicationRoot && row.HasChildren) || row.HasChildren;
        bool anyUnprotected = false;
        if (!isGroup)
        {
            var members = row.Members.Length > 0 ? row.Members : [row.Process];
            for (int i = 0; i < members.Length; i++)
                if (!ProcessActions.IsProtected(members[i].Pid)) { anyUnprotected = true; break; }
        }

        double estimatedHeight = isGroup ? 132 : 396 + (priorityOpen ? 5 * 30 : 0);
        double x = Math.Clamp(request.X, 8, Math.Max(8, viewport.Width - MenuWidth - 8));
        double y = Math.Clamp(request.Y, 8, Math.Max(8, viewport.Height - Math.Min(estimatedHeight, viewport.Height - 16) - 8));

        var items = new NodeList();
        string subtitle = isGroup
            ? Loc.F("{0} 个进程 · 资源合计", row.Count)
            : multi
                ? Loc.F("{0} 个进程 · 应用合计", row.MemberCount)
                : $"{Formatting.ExeLabel(row.Process.Name)} · PID {row.Process.Pid}";
        items.Add(new Div
        {
            Class = (ClassValue)"ctx-head",
            Children =
            [
                new Text(row.Title) { Class = (ClassValue)"ctx-title" },
                new Text(subtitle) { Class = (ClassValue)"ctx-sub" },
                isGroup ? null : new Text(Loc.F("内存 {0} · 提交 {1}", Formatting.Bytes(row.MemoryBytes), Formatting.Bytes(row.CommitBytes))) { Class = (ClassValue)"ctx-meta" },
            ],
        });

        if (hasChildren)
        {
            string collapseLabel = row.Collapsed ? (row.IsGroup ? Loc.T("展开分组") : Loc.T("展开子进程")) : (row.IsGroup ? Loc.T("折叠分组") : Loc.T("折叠子进程"));
            string collapseId = row.Collapsed ? "ctx-expand" : "ctx-collapse";
            items.Add(Item(collapseId, collapseLabel, row.Collapsed ? UiIcons.ChevronRight : UiIcons.ChevronDown,
                () => { store.ToggleGroup(row.Key); store.CloseRowContextMenu(); }));
        }

        if (!isGroup)
        {
            if (hasChildren)
                items.Add(Item("ctx-kill-all", Loc.F("结束全部 {0} 个进程", row.MemberCount), UiIcons.Close,
                    () => { store.RequestKillRow(row); store.CloseRowContextMenu(); }, danger: true, disabled: !anyUnprotected));

            if (!row.IsApplicationRoot || row.MemberCount <= 1)
            {
                items.Add(Item("ctx-kill", Loc.T("结束任务"), UiIcons.Close,
                    () => { store.RequestKill(row.Process, false); store.CloseRowContextMenu(); },
                    danger: true, disabled: ProcessActions.IsProtected(row.Process.Pid), hint: "Del"));
                items.Add(Item("ctx-kill-tree", Loc.T("结束进程树"), UiIcons.Tree,
                    () => { store.RequestKill(row.Process, true); store.CloseRowContextMenu(); },
                    danger: true, disabled: ProcessActions.IsProtected(row.Process.Pid)));
            }

            items.Add(Separator());
            items.Add(SectionLabel(Loc.T("优先级")));
            items.Add(Item("ctx-priority", Loc.T("设置优先级"), UiIcons.ChevronRight,
                () => store.ContextPriorityOpen.Value = !store.ContextPriorityOpen.Peek(),
                disabled: !OperatingSystem.IsWindows() || !anyUnprotected));
            if (priorityOpen)
            {
                items.Add(PriorityItem(store, row, "ctx-priority-high", Loc.T("高"), 0x80));
                items.Add(PriorityItem(store, row, "ctx-priority-above", Loc.T("高于正常"), 0x8000));
                items.Add(PriorityItem(store, row, "ctx-priority-normal", Loc.T("普通"), 0x20));
                items.Add(PriorityItem(store, row, "ctx-priority-below", Loc.T("低于正常"), 0x4000));
                items.Add(PriorityItem(store, row, "ctx-priority-low", Loc.T("低"), 0x40));
            }

            bool ecoSupported = !ProcessActions.IsProtected(row.Process.Pid);
            bool ecoEnabled = false;
            if (ecoSupported)
            {
                string? ecoError = ProcessActions.GetEfficiencyMode(row.Process.Pid, out ecoEnabled);
                if (ecoError is not null) ecoSupported = false;
            }
            items.Add(Item("ctx-eco",
                !ecoSupported ? Loc.T("效率模式（当前系统不支持）") : ecoEnabled ? Loc.T("关闭效率模式") : Loc.T("开启效率模式"),
                UiIcons.Leaf,
                () => { store.RequestEfficiencyRow(row, !ecoEnabled); store.CloseRowContextMenu(); },
                disabled: !ecoSupported || !anyUnprotected));

            items.Add(Separator());
            items.Add(SectionLabel(Loc.T("复制")));
            items.Add(Item("ctx-copy-name", Loc.T("复制名称"), UiIcons.Copy, () => Copy(store, row, "name", Loc.T("名称"))));
            items.Add(Item("ctx-copy-pid", Loc.T("复制 PID"), UiIcons.Copy, () => Copy(store, row, "pid", "PID")));
            string? path = ProcessActions.TryGetPath(row.Process.Pid);
            items.Add(Item("ctx-copy-path", Loc.T("复制进程路径"), UiIcons.Copy, () => Copy(store, row, "path", Loc.T("进程路径")), disabled: string.IsNullOrEmpty(path)));
            items.Add(Item("ctx-copy-details", Loc.T("复制详细信息"), UiIcons.Copy, () => Copy(store, row, "details", Loc.T("详细信息"))));

            items.Add(Separator());
            items.Add(Item("ctx-open-location", Loc.T("打开文件位置"), UiIcons.Folder,
                () => { store.RequestOpenFileLocation(row); store.CloseRowContextMenu(); },
                disabled: string.IsNullOrEmpty(path)));
        }

        return new Div
        {
            Id = "context-menu-backdrop",
            Class = (ClassValue)(light ? "ctx-backdrop app-scope theme-light" : "ctx-backdrop app-scope"),
            OnPointerDown = e =>
            {
                if (e.Button == PointerButtons.Left)
                {
                    e.PreventDefault();
                    store.CloseRowContextMenu();
                }
            },
            Children =
            [
                new Div
                {
                    Id = "context-menu",
                    Class = (ClassValue)ArcDesign.Enter("ctx-menu"),
                    Style = $"left:{x:0.#}px;top:{y:0.#}px;width:{MenuWidth:0.#}px;",
                    OnPointerDown = e => e.StopPropagation(),
                    OnClick = e => e.StopPropagation(),
                    Children = items,
                },
            ],
        };
    }

    void Copy(AwamStore store, ProcessRow row, string mode, string label)
    {
        var clipboard = Root?.Input.Clipboard;
        store.CloseRowContextMenu();
        _ = CopyAsync(store, clipboard, row, mode, label);
    }

    static async Task CopyAsync(AwamStore store, Clipboard? clipboard, ProcessRow row, string mode, string label)
    {
        string text = AwamStore.BuildRowClipboardText(row, mode);
        if (string.IsNullOrEmpty(text))
        {
            store.Notify(Loc.F("没有可复制的{0}（进程可能已退出或权限不足）。", label), NoticeKind.Error);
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

    static Node PriorityItem(AwamStore store, ProcessRow row, string id, string label, uint priorityClass) =>
        Item(id, label, null, () =>
        {
            store.RequestPriorityRow(row, priorityClass, label);
            store.CloseRowContextMenu();
        });

    static Node Item(string id, string label, SvgDocument? icon, Action onClick, bool danger = false, bool disabled = false, string? hint = null)
    {
        var children = new NodeList();
        if (icon is not null)
            children.Add(new Icon(icon) { Size = "14px", Class = (ClassValue)"ctx-icon" });
        else
            children.Add(new Div { Class = (ClassValue)"ctx-icon" });
        children.Add(new Text(label) { Class = (ClassValue)"ctx-label" });
        if (hint is not null)
        {
            children.Add(new Div { Class = (ClassValue)"spacer" });
            children.Add(new Text(hint) { Class = (ClassValue)"ctx-hint" });
        }
        string cls = "ctx-item" + (danger ? " danger" : "") + (disabled ? " disabled" : "");
        var item = new Div
        {
            Id = id,
            Class = (ClassValue)cls,
            OnClick = disabled ? null : _ => onClick(),
            Children = children,
        };
        item.Attributes["role"] = "menuitem";
        if (disabled) item.Attributes["aria-disabled"] = "true";
        return item;
    }

    static Node Separator() => new Div { Class = (ClassValue)"ctx-sep" };

    static Node SectionLabel(string text) => new Text(text) { Class = (ClassValue)"ctx-section" };
}
