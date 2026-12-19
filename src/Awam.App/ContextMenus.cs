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
/// Laid out as a card matrix instead of a tall list so every action stays visible near the bottom of the window.
/// </summary>
public sealed partial class ContextMenuOverlay : Component
{
    const double MinMenuWidth = 300;
    const double MaxMenuWidth = 620;
    const double ViewportMargin = 8;
    const double TileHeight = 32;
    const double TileGap = 5;
    const double CardPadding = 16;
    const double CardTitleHeight = 22;

    readonly Ref<Element> _menuRef = new();
    readonly KeyValuePair<string, string>[] _positionStyle = new KeyValuePair<string, string>[2];
    Action? _positionMenu;
    double _requestX;
    double _requestY;
    double _lastX;
    double _lastY;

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
        bool rulePriorityOpen = store.ContextRulePriorityOpen.Value;
        bool isGroup = row.IsGroup;
        bool multi = row.Members.Length > 1;
        var viewport = Root?.ViewportSize ?? new Size(1340, 800);
        bool hasChildren = row.IsGroup || (row.IsApplicationRoot && row.HasChildren) || row.HasChildren;
        _ = store.FavoritesVersion.Value;
        ProcessInfo[] members = isGroup ? [] : row.Members.Length > 0 ? row.Members : [row.Process];
        bool anyUnprotected = false;
        bool allFavorite = !isGroup && members.Length > 0;
        for (int i = 0; i < members.Length; i++)
        {
            if (!ProcessActions.IsProtected(members[i].Pid)) anyUnprotected = true;
            if (allFavorite && !store.IsFavorite(members[i])) allFavorite = false;
        }

        double width = Math.Clamp(viewport.Width - ViewportMargin * 2, 240, MaxMenuWidth);
        int columns = width >= 560 ? 2 : 1;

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
                new Div
                {
                    Class = (ClassValue)"ctx-head-top",
                    Children =
                    [
                        new Text(row.Title) { Class = (ClassValue)"ctx-title" },
                        new Text(isGroup ? Loc.T("分组") : Loc.T("进程")) { Class = (ClassValue)"ctx-badge" },
                    ],
                },
                new Text(subtitle) { Class = (ClassValue)"ctx-sub" },
                isGroup ? null : new Text(Loc.F("内存 {0} · 提交 {1}", Formatting.Bytes(row.MemoryBytes), Formatting.Bytes(row.CommitBytes))) { Class = (ClassValue)"ctx-meta" },
            ],
        });

        if (hasChildren)
        {
            string collapseLabel = row.Collapsed ? (row.IsGroup ? Loc.T("展开分组") : Loc.T("展开子进程")) : (row.IsGroup ? Loc.T("折叠分组") : Loc.T("折叠子进程"));
            string collapseId = row.Collapsed ? "ctx-expand" : "ctx-collapse";
            items.Add(Card(Loc.T("视图"), [
                Grid(columns < 2 ? 1 : 2, [
                    Item(collapseId, collapseLabel, row.Collapsed ? UiIcons.ChevronRight : UiIcons.ChevronDown,
                        () => { store.ToggleGroup(row.Key); store.CloseRowContextMenu(); }),
                ]),
            ]));
        }

        if (!isGroup)
        {
            var actions = new NodeList();
            if (hasChildren)
                actions.Add(Item("ctx-kill-all", Loc.F("结束全部 {0} 个进程", row.MemberCount), UiIcons.Close,
                    () => { store.RequestKillRow(row); store.CloseRowContextMenu(); }, danger: true, disabled: !anyUnprotected));
            if (!row.IsApplicationRoot || row.MemberCount <= 1)
            {
                actions.Add(Item("ctx-kill", Loc.T("结束任务"), UiIcons.Close,
                    () => { store.RequestKill(row.Process, false); store.CloseRowContextMenu(); },
                    danger: true, disabled: ProcessActions.IsProtected(row.Process.Pid), hint: "Del"));
                actions.Add(Item("ctx-kill-tree", Loc.T("结束进程树"), UiIcons.Tree,
                    () => { store.RequestKill(row.Process, true); store.CloseRowContextMenu(); },
                    danger: true, disabled: ProcessActions.IsProtected(row.Process.Pid)));
            }
            bool processProtected = ProcessActions.IsProtected(row.Process.Pid);
            bool suspensionSupported = ProcessActions.IsSuspensionSupported;
            bool suspendDisabled = !suspensionSupported || processProtected;
            bool ecoSupported = !processProtected;
            bool ecoEnabled = false;
            if (ecoSupported)
            {
                string? ecoError = ProcessActions.GetEfficiencyMode(row.Process.Pid, out ecoEnabled);
                if (ecoError is not null) ecoSupported = false;
            }
            actions.Add(Item("ctx-eco",
                !ecoSupported ? Loc.T("效率模式（当前系统不支持）") : ecoEnabled ? Loc.T("关闭效率模式") : Loc.T("开启效率模式"),
                UiIcons.Leaf,
                () => { store.RequestEfficiencyRow(row, !ecoEnabled); store.CloseRowContextMenu(); },
                disabled: !ecoSupported || !anyUnprotected));
            actions.Add(Item("ctx-favorite",
                allFavorite ? Loc.T("从我的关注移除") : Loc.T("添加到我的关注"),
                allFavorite ? UiIcons.StarFilled : UiIcons.Star,
                () =>
                {
                    store.SetFavoriteGroup(members, !allFavorite);
                    store.CloseRowContextMenu();
                }));
            if (OperatingSystem.IsWindows() && ProcessActions.IsExplorerImage(row.Process.Name))
            {
                actions.Add(Item("ctx-restart-explorer", Loc.T("重启资源管理器"), UiIcons.Refresh,
                    () => { store.RequestRestartExplorer(); store.CloseRowContextMenu(); },
                    hint: Loc.T("任务栏将短暂消失")));
            }
            // Suspend/resume go after the existing action tiles so legacy grid positions (e.g. kill-all next to eco) stay stable.
            actions.Add(Item("ctx-suspend",
                suspensionSupported ? Loc.T("暂停进程") : Loc.T("暂停进程（当前系统不支持）"),
                UiIcons.Pause,
                () => { store.RequestSuspend(row.Process.Pid, true, row.Title); store.CloseRowContextMenu(); },
                disabled: suspendDisabled));
            actions.Add(Item("ctx-resume",
                suspensionSupported ? Loc.T("恢复进程") : Loc.T("恢复进程（当前系统不支持）"),
                UiIcons.Play,
                () => { store.RequestSuspend(row.Process.Pid, false, row.Title); store.CloseRowContextMenu(); },
                disabled: suspendDisabled));

            var priorityNodes = new NodeList
            {
                Item("ctx-priority", Loc.T("设置优先级"), UiIcons.ArrowUpDown,
                    () =>
                    {
                        store.ContextPriorityOpen.Value = !store.ContextPriorityOpen.Peek();
                        store.ContextRulePriorityOpen.Value = false;
                    },
                    disabled: !OperatingSystem.IsWindows() || !anyUnprotected,
                    trailing: priorityOpen ? UiIcons.ChevronDown : UiIcons.ChevronRight),
            };
            if (priorityOpen)
            {
                priorityNodes.Add(PriorityItem(store, row, "ctx-priority-high", Loc.T("高"), 0x80));
                priorityNodes.Add(PriorityItem(store, row, "ctx-priority-above", Loc.T("高于正常"), 0x8000));
                priorityNodes.Add(PriorityItem(store, row, "ctx-priority-normal", Loc.T("普通"), 0x20));
                priorityNodes.Add(PriorityItem(store, row, "ctx-priority-below", Loc.T("低于正常"), 0x4000));
                priorityNodes.Add(PriorityItem(store, row, "ctx-priority-low", Loc.T("低"), 0x40));
            }
            items.Add(Card(Loc.T("进程操作"), [
                Grid(columns, actions),
                Grid(columns < 2 ? 1 : (priorityOpen ? 3 : 2), priorityNodes, compact: priorityOpen),
            ], danger: actions.Count > 0));

            if (OperatingSystem.IsWindows())
            {
                var existingRule = store.FindRule(row.Process);
                var ruleNodes = new NodeList
                {
                    Item("ctx-rule-priority", Loc.T("启动时优先级"), UiIcons.ArrowUpDown,
                        () =>
                        {
                            store.ContextRulePriorityOpen.Value = !store.ContextRulePriorityOpen.Peek();
                            store.ContextPriorityOpen.Value = false;
                        },
                        disabled: !anyUnprotected,
                        trailing: rulePriorityOpen ? UiIcons.ChevronDown : UiIcons.ChevronRight),
                };
                if (rulePriorityOpen)
                {
                    ruleNodes.Add(RulePriorityItem(store, row, "ctx-rule-priority-high", Loc.T("高"), 0x80));
                    ruleNodes.Add(RulePriorityItem(store, row, "ctx-rule-priority-above", Loc.T("高于正常"), 0x8000));
                    ruleNodes.Add(RulePriorityItem(store, row, "ctx-rule-priority-normal", Loc.T("正常"), 0x20));
                    ruleNodes.Add(RulePriorityItem(store, row, "ctx-rule-priority-below", Loc.T("低于正常"), 0x4000));
                    ruleNodes.Add(RulePriorityItem(store, row, "ctx-rule-priority-low", Loc.T("低"), 0x40));
                }
                ruleNodes.Add(Item("ctx-rule-eco",
                    existingRule?.EfficiencyMode == true ? Loc.T("取消启动时效率模式") : Loc.T("启动时自动开启效率模式"),
                    UiIcons.Leaf,
                    () => { store.SetRuleEfficiency(row.Process, existingRule?.EfficiencyMode != true); store.CloseRowContextMenu(); },
                    disabled: !anyUnprotected));
                if (existingRule is not null)
                {
                    ruleNodes.Add(Item("ctx-rule-remove", Loc.T("清除此程序的启动规则"), UiIcons.Refresh,
                        () => { store.RemoveRule(existingRule.ImageName); store.CloseRowContextMenu(); }));
                }
                items.Add(Card(Loc.T("启动规则"), [
                    Grid(columns < 2 ? 1 : (rulePriorityOpen ? 3 : 2), ruleNodes, compact: rulePriorityOpen),
                ]));
            }

            bool windowDisabled = !OperatingSystem.IsWindows() || processProtected;
            Node WindowItem(string id, string label, AwAUI.Svg.SvgDocument icon, ProcessWindowAction action, bool danger = false) =>
                Item(id, label, icon,
                    () =>
                    {
                        store.RequestWindowAction(row.Process.Pid, action, row.Process.CreateTime100ns, row.Title);
                        store.CloseRowContextMenu();
                    },
                    danger: danger, disabled: windowDisabled);
            items.Add(Card(Loc.T("窗口操作"), [
                Grid(columns, [
                    WindowItem("ctx-window-front", Loc.T("置于前台"), UiIcons.AppWindow, ProcessWindowAction.BringToFront),
                    WindowItem("ctx-window-restore", Loc.T("还原窗口"), UiIcons.Restore, ProcessWindowAction.Restore),
                    WindowItem("ctx-window-minimize", Loc.T("最小化窗口"), UiIcons.Minus, ProcessWindowAction.Minimize),
                    WindowItem("ctx-window-maximize", Loc.T("最大化窗口"), UiIcons.Maximize, ProcessWindowAction.Maximize),
                    WindowItem("ctx-window-close", Loc.T("关闭窗口"), UiIcons.Close, ProcessWindowAction.Close, danger: true),
                ]),
            ]));

            string? path = ProcessActions.TryGetPath(row.Process.Pid);
            items.Add(Card(Loc.T("复制与位置"), [
                Grid(columns, [
                    Item("ctx-copy-name", Loc.T("复制名称"), UiIcons.Copy, () => Copy(store, row, "name", Loc.T("名称"))),
                    Item("ctx-copy-pid", Loc.T("复制 PID"), UiIcons.Copy, () => Copy(store, row, "pid", "PID")),
                    Item("ctx-copy-path", Loc.T("复制进程路径"), UiIcons.Copy, () => Copy(store, row, "path", Loc.T("进程路径")), disabled: string.IsNullOrEmpty(path)),
                    Item("ctx-copy-details", Loc.T("复制详细信息"), UiIcons.Copy, () => Copy(store, row, "details", Loc.T("详细信息"))),
                    Item("ctx-open-location", Loc.T("打开文件位置"), UiIcons.Folder,
                        () => { store.RequestOpenFileLocation(row); store.CloseRowContextMenu(); },
                        disabled: string.IsNullOrEmpty(path)),
                ]),
            ]));
        }

        double estimatedHeight = EstimateHeight(isGroup, hasChildren, row, anyUnprotected, priorityOpen, rulePriorityOpen, columns);

        // First pass uses a conservative estimate; after layout the real card height clamps/flips the menu so
        // nothing is ever clipped below the bottom or beyond the right edge of the window.
        double x = Math.Clamp(request.X, ViewportMargin, Math.Max(ViewportMargin, viewport.Width - width - ViewportMargin));
        double y = Math.Clamp(request.Y, ViewportMargin, Math.Max(ViewportMargin, viewport.Height - Math.Min(estimatedHeight, viewport.Height - ViewportMargin * 2) - ViewportMargin));
        _requestX = request.X;
        _requestY = request.Y;
        _lastX = x;
        _lastY = y;
        Root?.RequestAfterLayout(_positionMenu ??= PositionMenu);

        return new Div
        {
            Id = "context-menu-backdrop",
            Class = (ClassValue)ThemeRuntime.ScopeClass(store, "ctx-backdrop app-scope"),
            Style = ThemeRuntime.RootStyle(store),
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
                    Ref = _menuRef,
                    Class = (ClassValue)ArcDesign.Enter("ctx-menu ctx-matrix"),
                    Style = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"left:{x:0.#}px;top:{y:0.#}px;width:{width:0.#}px;"),
                    OnPointerDown = e => e.StopPropagation(),
                    OnClick = e => e.StopPropagation(),
                    Children = items,
                },
            ],
        };
    }

    void PositionMenu()
    {
        if (_menuRef.Current is not { IsAttached: true } el) return;
        var viewport = Root?.ViewportSize;
        if (viewport is not { } vp || vp.Width <= 0 || vp.Height <= 0) return;
        var rect = el.BoundingRect;
        double w = rect.Width > 0 ? rect.Width : MinMenuWidth;
        double h = rect.Height > 0 ? rect.Height : 0;
        double maxX = Math.Max(ViewportMargin, vp.Width - w - ViewportMargin);
        double maxY = Math.Max(ViewportMargin, vp.Height - h - ViewportMargin);
        double x = _requestX;
        double y = _requestY;
        if (y + h > vp.Height - ViewportMargin)
        {
            // Prefer opening above the cursor when the menu would overflow the bottom edge.
            double above = _requestY - h;
            y = above >= ViewportMargin ? above : maxY;
        }
        x = Math.Clamp(x, ViewportMargin, maxX);
        y = Math.Clamp(y, ViewportMargin, maxY);
        _lastX = x;
        _lastY = y;
        _positionStyle[0] = new("left", FormattableString.Invariant($"{x:0.##}px"));
        _positionStyle[1] = new("top", FormattableString.Invariant($"{y:0.##}px"));
        el.SetStyleOverrides(_positionStyle);
    }

    static double EstimateHeight(bool isGroup, bool hasChildren, ProcessRow row, bool anyUnprotected, bool priorityOpen, bool rulePriorityOpen, int columns)
    {
        int totalRows = 0;
        if (hasChildren) totalRows += 1; // collapse/expand
        if (!isGroup)
        {
            int actions = 4; // eco + favorite + suspend + resume
            if (OperatingSystem.IsWindows() && ProcessActions.IsExplorerImage(row.Process.Name)) actions++;
            if (hasChildren) actions++;
            if (!row.IsApplicationRoot || row.MemberCount <= 1) actions += 2;
            totalRows += (actions + columns - 1) / columns;
            int priorityCols = columns < 2 ? 1 : priorityOpen ? 3 : 2;
            int priorityCount = 1 + (priorityOpen ? 5 : 0);
            totalRows += (priorityCount + priorityCols - 1) / priorityCols;
            if (OperatingSystem.IsWindows())
            {
                int ruleCols = columns < 2 ? 1 : rulePriorityOpen ? 3 : 2;
                int ruleCount = 1 + (rulePriorityOpen ? 5 : 0) + 1 + 1;
                totalRows += (ruleCount + ruleCols - 1) / ruleCols;
            }
            totalRows += (5 + columns - 1) / columns;
            totalRows += (5 + columns - 1) / columns; // window actions
        }
        int cards = isGroup ? (hasChildren ? 1 : 0) : 4 + (OperatingSystem.IsWindows() ? 1 : 0);
        if (hasChildren) cards += isGroup ? 0 : 1;
        else if (isGroup) cards = 0;
        // Only count view card for non-group (group already counted via collapse).
        double height = 72; // header
        height += cards * (CardPadding + CardTitleHeight);
        height += totalRows * (TileHeight + TileGap);
        height += cards * 9;
        return Math.Max(140, height + 8);
    }

    static Node Card(string title, NodeList children, bool danger = false)
    {
        var card = new Div { Class = (ClassValue)(danger ? "ctx-card ctx-card-danger" : "ctx-card") };
        card.Children.Add(new Text(title) { Class = (ClassValue)"ctx-card-title" });
        foreach (var child in children) card.Children.Add(child);
        return card;
    }

    static Node Grid(int cols, NodeList children, bool compact = false)
    {
        var grid = new Div { Class = (ClassValue)("ctx-grid" + (compact ? " compact" : "") + (cols == 1 ? " single" : "")) };
        foreach (var child in children) grid.Children.Add(child);
        return grid;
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

    static Node RulePriorityItem(AwamStore store, ProcessRow row, string id, string label, uint priorityClass) =>
        Item(id, label, null, () =>
        {
            store.SetRulePriority(row.Process, priorityClass);
            store.CloseRowContextMenu();
        }, disabled: ProcessActions.IsProtected(row.Process.Pid));

    static Node Item(string id, string label, SvgDocument? icon, Action onClick, bool danger = false, bool disabled = false, string? hint = null, SvgDocument? trailing = null)
    {
        var children = new NodeList();
        if (icon is not null)
            children.Add(new Icon(icon) { Size = "14px", Class = (ClassValue)"ctx-icon" });
        else
            children.Add(new Div { Class = (ClassValue)"ctx-icon" });
        children.Add(new Text(label) { Class = (ClassValue)"ctx-label" });
        if (hint is not null)
            children.Add(new Text(hint) { Class = (ClassValue)"ctx-hint" });
        if (trailing is not null)
            children.Add(new Icon(trailing) { Size = "12px", Class = (ClassValue)"ctx-arrow" });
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
        if (trailing is not null) item.Attributes["aria-haspopup"] = "true";
        return item;
    }

    static Node Separator() => new Div { Class = (ClassValue)"ctx-sep" };

    static Node SectionLabel(string text) => new Text(text) { Class = (ClassValue)"ctx-section" };
}
