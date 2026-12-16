using System;
using System.Collections.Generic;
using System.Globalization;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.UI;
using ButtonNode = AwAUI.UI.Button;

namespace Awam.App;

public sealed partial class ProcessPage : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var snap = store.Snapshot.Value;
        var mode = store.ViewMode.Value;
        string query = store.Query.Value;
        var column = store.SortColumn.Value;
        bool descending = store.SortDescending.Value;
        int selectedPid = store.SelectedPid.Value;
        var layout = store.TableLayout.Value;
        string gridStyle = $"grid-template-columns:{layout.GridTemplate};";
        bool demo = store.IsDemo.Value;
        _ = store.LayoutVersion.Value; // group expand/collapse changes re-render the row list

        var rows = ProcessViewLogic.BuildRows(snap, mode, query, column, descending, store.IsCollapsed, store.GetLeak);
        ProcessInfo? selected = selectedPid != 0 ? snap.FindProcess(selectedPid) : null;

        string modeHint = mode switch
        {
            ProcessViewMode.Applications => Loc.T("按应用聚合 · 父行显示应用合计，可展开子进程"),
            ProcessViewMode.Tree => Loc.T("进程树 · 缩进表示父子关系"),
            _ => Loc.T("列表视图 · 全部进程平铺"),
        };
        if (!string.IsNullOrWhiteSpace(query)) modeHint += Loc.F(" · 筛选「{0}」", query.Trim());

        var toolbarChildren = new NodeList
        {
            new Text(Loc.F("{0} 个进程", snap.TotalProcesses)) { Class = (AwAUI.UI.ClassValue)"card-title" },
            new Text(modeHint) { Class = (AwAUI.UI.ClassValue)"card-sub" },
            new Div { Class = (AwAUI.UI.ClassValue)"spacer" },
        };

        var leaks = store.LeakFindings;
        if (leaks.Length > 0)
        {
            var names = new List<string>();
            for (int i = 0; i < leaks.Length && i < 4; i++)
                names.Add(Loc.F("{0}（{1}）", leaks[i].Name, leaks[i].Kind == LeakKind.Memory ? Loc.T("提交内存") : Loc.T("句柄")));
            var leakPill = new Div
            {
                Class = (AwAUI.UI.ClassValue)"pill warn leak-header-pill",
                Children =
                [
                    new Icon(UiIcons.Alert) { Size = "12px" },
                    new Text(Loc.F("疑似泄漏 {0}", leaks.Length)),
                ],
            };
            leakPill.Attributes["title"] = Loc.F("已发现疑似资源泄漏：{0}{1}", string.Join(Loc.T("、"), names), leaks.Length > 4 ? Loc.T(" 等") : "");
            toolbarChildren.Add(leakPill);
        }

        toolbarChildren.Add(Ui.IconTextButton(
            "kill-selected",
            UiIcons.Close,
            Loc.T("结束任务"),
            _ => { if (selected is { } p) store.RequestKill(p, false); },
            "btn danger",
            disabled: selected is null,
            tooltip: selected is null ? Loc.T("先选择进程或应用") : Loc.T("结束当前选中的进程或应用（右键可结束全部子进程）")));

        Node tableBody;
        if (snap.IsEmpty)
        {
            tableBody = new Div
            {
                Class = (AwAUI.UI.ClassValue)"empty-inline",
                Children =
                [
                    new Text(Loc.T("正在采集系统数据…")) { Class = (AwAUI.UI.ClassValue)"empty-title" },
                    new Text(Loc.T("原生 Windows 采样器正在读取进程、CPU、内存、磁盘、网络与 GPU 计数器。")) { Class = (AwAUI.UI.ClassValue)"empty-text" },
                ],
            };
        }
        else if (rows.Count == 0)
        {
            tableBody = new Div
            {
                Class = (AwAUI.UI.ClassValue)"empty-inline",
                Children =
                [
                    new Text(Loc.T("没有匹配的进程")) { Class = (AwAUI.UI.ClassValue)"empty-title" },
                    new Text(Loc.F("没有名称或 PID 包含「{0}」的进程。清除搜索条件即可查看全部进程。", query.Trim())) { Class = (AwAUI.UI.ClassValue)"empty-text" },
                    Ui.IconTextButton("clear-search-empty", UiIcons.Close, Loc.T("清除筛选"), _ => store.SetQuery(string.Empty), "btn"),
                ],
            };
        }
        else
        {
            var list = new Div { Class = (AwAUI.UI.ClassValue)"tbody" };
            list.Attributes["data-row-count"] = rows.Count.ToString(CultureInfo.InvariantCulture);
            for (int i = 0; i < rows.Count; i++)
                list.Children.Add(BuildRow(store, rows[i], column, selectedPid, snap.MemoryTotalBytes, layout, gridStyle, demo));
            tableBody = list;
        }

        var tableCard = new Div
        {
            Class = (AwAUI.UI.ClassValue)"card table-card",
            Children =
            [
                new Div { Class = (AwAUI.UI.ClassValue)"card-toolbar", Children = toolbarChildren },
                BuildHeader(store, column, descending, layout, gridStyle),
                tableBody,
            ],
        };

        Node side = selected is not null ? new ProcessDetailPanel() : new HardwarePanel();
        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"page",
            Children = [tableCard, side],
        };
    }

    static string HeaderId(ProcessSortColumn column) => column switch
    {
        ProcessSortColumn.Name => "name",
        ProcessSortColumn.Pid => "pid",
        ProcessSortColumn.Cpu => "cpu",
        ProcessSortColumn.Memory => "memory",
        ProcessSortColumn.DiskRead => "read",
        ProcessSortColumn.DiskWrite => "write",
        ProcessSortColumn.Gpu => "gpu",
        ProcessSortColumn.Threads => "threads",
        _ => "priority",
    };

    static string HeaderLabel(ProcessSortColumn column) => column switch
    {
        ProcessSortColumn.Name => Loc.T("名称"),
        ProcessSortColumn.Pid => "PID",
        ProcessSortColumn.Cpu => "CPU",
        ProcessSortColumn.Memory => Loc.T("内存"),
        ProcessSortColumn.DiskRead => Loc.T("磁盘读取"),
        ProcessSortColumn.DiskWrite => Loc.T("磁盘写入"),
        ProcessSortColumn.Gpu => "GPU",
        ProcessSortColumn.Threads => Loc.T("线程"),
        _ => Loc.T("优先级"),
    };

    static string HeaderTip(ProcessSortColumn column) => column switch
    {
        ProcessSortColumn.Name => Loc.T("按应用/进程名称排序"),
        ProcessSortColumn.Pid => Loc.T("按进程 ID 排序"),
        ProcessSortColumn.Cpu => Loc.T("按 CPU 使用率排序；应用父行显示所有子进程合计"),
        ProcessSortColumn.Memory => Loc.T("按专用工作集（进程独占且驻留物理内存的部分）排序；应用父行按子进程合计，共享页不重复计算。悬停内存单元格可查看提交内存与完整工作集。"),
        ProcessSortColumn.DiskRead => Loc.T("按磁盘读取速率排序"),
        ProcessSortColumn.DiskWrite => Loc.T("按磁盘写入速率排序"),
        ProcessSortColumn.Gpu => Loc.T("按 GPU 使用率排序"),
        ProcessSortColumn.Threads => Loc.T("按线程数排序"),
        _ => Loc.T("按优先级排序"),
    };

    static Div BuildHeader(AwamStore store, ProcessSortColumn current, bool descending, ProcessTableLayout layout, string gridStyle)
    {
        var children = new NodeList();
        foreach (var column in layout.Order)
        {
            var col = column;
            bool active = current == col;
            bool isName = col == ProcessSortColumn.Name;
            string cls = (isName ? "th name" : "th") + (active ? " is-active" : "");
            var headChildren = new NodeList { new Text(HeaderLabel(col)) };
            if (active)
                headChildren.Add(new Icon(descending ? UiIcons.ChevronDown : UiIcons.ChevronUp) { Size = "11px", Class = (AwAUI.UI.ClassValue)"th-arrow" });
            var head = new ButtonNode
            {
                Id = "sort-" + HeaderId(col),
                Class = (AwAUI.UI.ClassValue)cls,
                OnClick = _ =>
                {
                    if (store.ConsumeSortSuppression()) return;
                    store.SetSort(col);
                },
                OnPointerDown = e =>
                {
                    if (e.Button == PointerButtons.Left) store.BeginHeaderDrag(col, e.Position.X);
                },
                Children = headChildren,
            };
            head.Attributes["title"] = HeaderTip(col) + Loc.T(" · 拖动表头调整列顺序，拖动右边缘调整宽度");
            head.Attributes["data-column"] = HeaderId(col);
            var resizer = new Div
            {
                Id = "th-resize-" + HeaderId(col),
                Class = (AwAUI.UI.ClassValue)"th-resizer",
                OnPointerDown = e =>
                {
                    if (e.Button != PointerButtons.Left) return;
                    e.PreventDefault();
                    e.StopPropagation();
                    store.BeginColumnResize(col, e.Position.X);
                },
            };
            resizer.Attributes["title"] = Loc.T("拖动调整列宽");
            children.Add(new Div
            {
                Class = (AwAUI.UI.ClassValue)"th-wrap",
                Children = [head, resizer],
            });
        }
        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"thead",
            Style = gridStyle,
            Children = children,
        };
    }

    static Node BuildRow(AwamStore store, ProcessRow row, ProcessSortColumn sortColumn, int selectedPid, long totalMemory, ProcessTableLayout layout, string gridStyle, bool demo)
    {
        bool macLive = OperatingSystem.IsMacOS() && !store.IsDemo.Peek();
        void AttachPointer(ElementNode node)
        {
            node.OnPointerDown = e =>
            {
                if (e.Button != PointerButtons.Right) return;
                e.PreventDefault();
                store.OpenRowContextMenu(row, e.Position.X, e.Position.Y);
            };
        }

        var cells = new Dictionary<ProcessSortColumn, Node>(9);
        string rowClass;
        ProcessRow currentRow = row;

        if (row.IsGroup)
        {
            cells[ProcessSortColumn.Name] = new Div
            {
                Class = (AwAUI.UI.ClassValue)"tcell name",
                Children = BuildGroupNameChildren(row),
            };
            cells[ProcessSortColumn.Pid] = new Div { Class = (AwAUI.UI.ClassValue)"tcell num" };
            cells[ProcessSortColumn.Cpu] = new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(Formatting.Percent(row.CpuPercent))] };
            cells[ProcessSortColumn.Memory] = MemoryCell(row, "tcell num mono " + Ui.MemoryHeat(row.MemoryPercent), true, macLive);
            cells[ProcessSortColumn.DiskRead] = new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(Formatting.Rate(row.DiskRead))] };
            cells[ProcessSortColumn.DiskWrite] = new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(Formatting.Rate(row.DiskWrite))] };
            cells[ProcessSortColumn.Gpu] = new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(macLive ? "—" : Formatting.Percent(row.GpuPercent))] };
            cells[ProcessSortColumn.Threads] = new Div { Class = (AwAUI.UI.ClassValue)"tcell num" };
            cells[ProcessSortColumn.Priority] = new Div { Class = (AwAUI.UI.ClassValue)"tcell num" };
            rowClass = "trow group";
        }
        else
        {
            var p = row.Process;
            string indent = row.Depth switch { 1 => " pindent-1", 2 => " pindent-2", >= 3 => " pindent-3", _ => "" };
            bool selected = p.Pid == selectedPid;
            double memPercent = row.MemoryPercent;
            bool hasChildren = row.IsApplicationRoot && row.HasChildren;

            Node chevron;
            if (hasChildren)
            {
                var toggle = new Div
                {
                    Class = (AwAUI.UI.ClassValue)"chev app-chev",
                    OnClick = e =>
                    {
                        e.StopPropagation();
                        store.ToggleGroup(row.Key);
                    },
                    Children = [new Icon(row.Collapsed ? UiIcons.ChevronRight : UiIcons.ChevronDown) { Size = "12px" }],
                };
                toggle.Attributes["title"] = row.Collapsed ? Loc.T("展开子进程") : Loc.T("折叠子进程");
                toggle.Attributes["data-app-toggle"] = p.Pid.ToString(CultureInfo.InvariantCulture);
                chevron = toggle;
            }
            else
            {
                chevron = new Div { Class = (AwAUI.UI.ClassValue)"chev" };
            }

            var nameChildren = new NodeList
            {
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)("pname-wrap" + indent),
                    Children =
                    [
                        ProcessIcons.Node(p, demo, 23, 12),
                        new Div
                        {
                            Class = (AwAUI.UI.ClassValue)"pnames",
                            Children =
                            [
                                new Text(p.FriendlyName) { Class = (AwAUI.UI.ClassValue)"pfriendly" },
                                new Text(Formatting.ExeLabel(p.Meta.ExeName) + (row.IsApplicationRoot && row.MemberCount > 1 ? Loc.F(" · {0} 个进程", row.MemberCount) : "")) { Class = (AwAUI.UI.ClassValue)"pexename" },
                            ],
                        },
                    ],
                },
            };
            if (row.Leak is { } leak)
                nameChildren.Add(BuildLeakTag(leak));

            cells[ProcessSortColumn.Name] = new Div
            {
                Class = (AwAUI.UI.ClassValue)"tcell name",
                Children = new NodeList { chevron, new Div { Class = (AwAUI.UI.ClassValue)"spacer pname-fill", Children = nameChildren } },
            };
            cells[ProcessSortColumn.Pid] = new Div { Class = (AwAUI.UI.ClassValue)"tcell num mono", Children = [new Text(p.Pid.ToString(CultureInfo.InvariantCulture))] };
            cells[ProcessSortColumn.Cpu] = new Div
            {
                Class = (AwAUI.UI.ClassValue)("tcell num mono " + Ui.Heat(row.CpuPercent, 16.0)),
                Children = [new Text(Formatting.Percent(row.CpuPercent))],
            };
            cells[ProcessSortColumn.Memory] = MemoryCell(row, "tcell num mono " + Ui.MemoryHeat(memPercent), false, macLive);
            cells[ProcessSortColumn.DiskRead] = new Div
            {
                Class = (AwAUI.UI.ClassValue)("tcell num mono " + Ui.Heat(row.DiskRead / 1048576.0, 8.0)),
                Children = [new Text(Formatting.Rate(row.DiskRead))],
            };
            cells[ProcessSortColumn.DiskWrite] = new Div
            {
                Class = (AwAUI.UI.ClassValue)("tcell num mono " + Ui.Heat(row.DiskWrite / 1048576.0, 8.0)),
                Children = [new Text(Formatting.Rate(row.DiskWrite))],
            };
            cells[ProcessSortColumn.Gpu] = new Div
            {
                Class = (AwAUI.UI.ClassValue)("tcell num mono " + Ui.Heat(row.GpuPercent, 12.0)),
                Children = [new Text(macLive ? "—" : Formatting.Percent(row.GpuPercent))],
            };
            cells[ProcessSortColumn.Threads] = new Div { Class = (AwAUI.UI.ClassValue)"tcell num mono", Children = [new Text(row.Threads.ToString(CultureInfo.InvariantCulture))] };
            cells[ProcessSortColumn.Priority] = new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(macLive ? "—" : Formatting.Priority(p.PriorityClass))] };
            rowClass = "trow" + (selected ? " is-selected" : "") + (row.IsApplicationRoot ? " app-parent" : "");
        }

        var orderedCells = new NodeList();
        foreach (var column in layout.Order)
            orderedCells.Add(cells.TryGetValue(column, out var cell) ? cell : new Div { Class = (AwAUI.UI.ClassValue)"tcell num" });
        var div = new Div
        {
            Key = row.Key,
            Class = (AwAUI.UI.ClassValue)rowClass,
            Style = gridStyle,
            OnClick = row.IsGroup ? _ => store.ToggleGroup(row.Key) : _ => store.SelectProcess(row.Process.Pid),
            Children = orderedCells,
        };
        AttachPointer(div);
        if (row.IsGroup)
        {
            div.Attributes["data-group"] = row.Key;
            div.Attributes["data-collapsed"] = row.Collapsed ? "true" : "false";
            return div;
        }
        var proc = row.Process;
        div.Attributes["data-process-id"] = proc.Pid.ToString(CultureInfo.InvariantCulture);
        div.Attributes["data-process-name"] = proc.Name;
        if (row.IsApplicationRoot)
        {
            div.Attributes["data-app-parent"] = "true";
            div.Attributes["data-member-count"] = row.MemberCount.ToString(CultureInfo.InvariantCulture);
            div.Attributes["data-collapsed"] = row.Collapsed ? "true" : "false";
            div.Attributes["data-memory-bytes"] = row.MemoryBytes.ToString(CultureInfo.InvariantCulture);
        }
        if (row.Leak is { } rowLeak)
            div.Attributes["data-leak"] = rowLeak.Kind == LeakKind.Memory ? "memory" : "handles";
        return div;
    }

    static NodeList BuildGroupNameChildren(ProcessRow row)
    {
        var children = new NodeList
        {
            new Div
            {
                Class = (AwAUI.UI.ClassValue)"group-title",
                Children =
                [
                    new Icon(row.Collapsed ? UiIcons.ChevronRight : UiIcons.ChevronDown) { Size = "12px", Class = (AwAUI.UI.ClassValue)"chev" },
                    new Text(Loc.T(row.Title)),
                    new Div { Class = (AwAUI.UI.ClassValue)"group-count", Children = [new Text(row.Count.ToString(CultureInfo.InvariantCulture))] },
                ],
            },
        };
        if (row.Leak is { } leak)
            children.Add(BuildLeakTag(leak));
        return children;
    }

    static Div MemoryCell(ProcessRow row, string cls, bool aggregateOnly, bool macLive)
    {
        string tip = macLive ? Loc.T("内存列采用物理内存占用量，无法读取时使用常驻内存。磁盘速率为可见进程的读写合计。") : aggregateOnly
            ? Loc.F("{0}合计（{1} 个进程）\n专用工作集：{2}（占物理内存 {3:0.0}%）\n提交内存：{4}\n完整工作集（含共享页）：{5}", Loc.T(row.Title), row.Count, Formatting.Bytes(row.MemoryBytes), row.MemoryPercent, Formatting.Bytes(row.CommitBytes), Formatting.Bytes(row.WorkingSetBytes))
            : (row.IsApplicationRoot && row.MemberCount > 1)
                ? Loc.F("应用合计（{0} 个进程）\n专用工作集：{1}（占物理内存 {2:0.0}%）\n提交内存：{3}\n完整工作集（含共享页）：{4}", row.MemberCount, Formatting.Bytes(row.MemoryBytes), row.MemoryPercent, Formatting.Bytes(row.CommitBytes), Formatting.Bytes(row.WorkingSetBytes))
                : Loc.F("专用工作集（内存列）：{0}（占物理内存 {1:0.0}%）\n提交内存：{2}\n完整工作集（含共享页）：{3}", Formatting.Bytes(row.MemoryBytes), row.MemoryPercent, Formatting.Bytes(row.CommitBytes), Formatting.Bytes(row.WorkingSetBytes));
        var cell = new Div
        {
            Class = (AwAUI.UI.ClassValue)cls,
            Children = [new Text(Formatting.Bytes(row.MemoryBytes))],
        };
        cell.Attributes["title"] = tip;
        cell.Attributes["data-memory"] = row.MemoryBytes.ToString(CultureInfo.InvariantCulture);
        cell.Attributes["data-commit"] = row.CommitBytes.ToString(CultureInfo.InvariantCulture);
        return cell;
    }

    static Div BuildLeakTag(LeakFinding leak)
    {
        var tag = new Div
        {
            Class = (AwAUI.UI.ClassValue)"leak-tag",
            Children =
            [
                new Icon(UiIcons.Alert) { Size = "10px" },
                new Text(leak.Kind == LeakKind.Memory ? Loc.T("疑似内存泄漏") : Loc.T("句柄泄漏")),
            ],
        };
        tag.Attributes["title"] = LeakTooltip(leak);
        return tag;
    }

    internal static string LeakTooltip(LeakFinding leak)
    {
        string prefix = leak.Simulated ? Loc.T("演示数据模拟：") : "";
        string span = Loc.F("{0} 分钟", leak.ObservedMinutes.ToString("0", CultureInfo.InvariantCulture));
        return leak.Kind == LeakKind.Memory
            ? Loc.F("{0}提交内存从 {1} 持续上升到 {2}（+{3} / 观察 {4}）", prefix, Formatting.Bytes(leak.Baseline), Formatting.Bytes(leak.Current), Formatting.Bytes(leak.Growth), span)
            : Loc.F("{0}句柄数从 {1} 持续上升到 {2}（+{3} / 观察 {4}）", prefix, leak.Baseline, leak.Current, leak.Growth, span);
    }
}

public sealed partial class ProcessDetailPanel : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var snap = store.Snapshot.Value;
        int pid = store.SelectedPid.Value;
        var found = snap.FindProcess(pid);
        if (found is not { } p) return new HardwarePanel();

        string? path = ProcessActions.TryGetPath(p.Pid);
        string parentName = p.ParentPid == 0 ? Loc.T("系统根") : snap.FindProcess(p.ParentPid)?.FriendlyName ?? $"PID {p.ParentPid}";
        string category = p.Category switch
        {
            ProcessCategory.Application => Loc.T("应用"),
            ProcessCategory.Background => Loc.T("后台进程"),
            _ => Loc.T("Windows 系统进程"),
        };
        bool isProtected = ProcessActions.IsProtected(p.Pid);
        bool ecoEnabled = false;
        string? ecoError = isProtected ? Loc.T("受保护的进程不支持效率模式。") : ProcessActions.GetEfficiencyMode(p.Pid, out ecoEnabled);
        ProcessInfo[] members = [];
        ProcessAggregate aggregate = default;
        bool hasCluster = p.Category == ProcessCategory.Application
            && ProcessViewLogic.TryGetApplicationCluster(snap, p.Pid, out members, out aggregate)
            && members.Length > 1;
        LeakFinding? leak = store.GetLeak(p);
        if (leak is null && hasCluster)
        {
            for (int i = 0; i < members.Length; i++)
                if (store.GetLeak(members[i]) is { } memberLeak) { leak = memberLeak; break; }
        }
        string subtitle = hasCluster
            ? Loc.F("{0} · PID {1} · {2} 个进程", Formatting.ExeLabel(p.Name), p.Pid, members.Length)
            : Loc.F("{0} · PID {1} · {2}", Formatting.ExeLabel(p.Name), p.Pid, category);

        var children = new NodeList
        {
            new Div
            {
                Class = (AwAUI.UI.ClassValue)"side-head",
                Children =
                [
                    ProcessIcons.Node(p, store.IsDemo.Value, 34, 17),
                    new Div
                    {
                        Class = (AwAUI.UI.ClassValue)"spacer",
                        Style = "flex-direction: column; align-items: flex-start; min-width: 0;",
                        Children =
                        [
                            new Text(p.FriendlyName) { Class = (AwAUI.UI.ClassValue)"side-title" },
                            new Text(subtitle) { Class = (AwAUI.UI.ClassValue)"side-sub" },
                        ],
                    },
                    new Div { Class = (AwAUI.UI.ClassValue)(leak is null ? "pill success" : "pill warn"), Children = [new Text(leak is null ? Loc.T("运行中") : Loc.T("疑似泄漏"))] },
                ],
            },
            new Div
            {
                Class = (AwAUI.UI.ClassValue)"side-scroll",
                Children = BuildDetailSections(p, snap, path, parentName, isProtected, ecoEnabled, ecoError, hasCluster, members, aggregate, leak),
            },
            new Div
            {
                Class = (AwAUI.UI.ClassValue)"side-actions",
                Children =
                [
                    Ui.IconTextButton("detail-kill", UiIcons.Close, Loc.T("结束任务"), _ => store.RequestKill(p, false), "btn danger", disabled: isProtected),
                    Ui.IconTextButton("detail-kill-tree", UiIcons.Tree, Loc.T("结束进程树"), _ => store.RequestKill(p, true), "btn danger", disabled: isProtected),
                ],
            },
            new Div
            {
                Class = (AwAUI.UI.ClassValue)"side-actions",
                Children =
                [
                    new Text(Loc.T("优先级")) { Class = (AwAUI.UI.ClassValue)"card-sub" },
                    Ui.Button("prio-low", Loc.T("低"), _ => store.ChangePriority(p, 0x40, Loc.T("低")), "btn sm", disabled: !OperatingSystem.IsWindows() || isProtected),
                    Ui.Button("prio-normal", Loc.T("普通"), _ => store.ChangePriority(p, 0x20, Loc.T("普通")), "btn sm", disabled: !OperatingSystem.IsWindows() || isProtected),
                    Ui.Button("prio-high", Loc.T("高"), _ => store.ChangePriority(p, 0x80, Loc.T("高")), "btn sm", disabled: !OperatingSystem.IsWindows() || isProtected),
                ],
            },
            new Div
            {
                Class = (AwAUI.UI.ClassValue)"side-actions",
                Children =
                [
                    new Text(Loc.T("效率模式")) { Class = (AwAUI.UI.ClassValue)"card-sub" },
                    Ui.IconTextButton(
                        "detail-eco",
                        UiIcons.Leaf,
                        isProtected || ecoError is not null ? Loc.T("系统不支持") : ecoEnabled ? Loc.T("关闭效率模式") : Loc.T("开启效率模式"),
                        _ => store.SetEfficiencyMode(p, !ecoEnabled),
                        "btn sm",
                        disabled: isProtected || ecoError is not null,
                        tooltip: ecoError ?? Loc.T("EcoQoS：降低该进程的调度优先级，以减少耗电与发热（Windows 11 22H2+）"),
                        iconSize: "13px"),
                ],
            },
        };

        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"card side-card",
            Children = children,
        };
    }

    static NodeList BuildDetailSections(
        ProcessInfo p,
        MonitorSnapshot snap,
        string? path,
        string parentName,
        bool isProtected,
        bool ecoEnabled,
        string? ecoError,
        bool hasCluster,
        ProcessInfo[] members,
        ProcessAggregate aggregate,
        LeakFinding? leak)
    {
        var sections = new NodeList();
        if (leak is not null)
        {
            var leakBox = new Div
            {
                Class = (AwAUI.UI.ClassValue)"side-section leak-section",
                Children =
                [
                    new Text(Loc.T("资源泄漏提示")) { Class = (AwAUI.UI.ClassValue)"section-label" },
                    new Div
                    {
                        Class = (AwAUI.UI.ClassValue)"leak-reason",
                        Children =
                        [
                            new Icon(UiIcons.Alert) { Size = "13px" },
                            new Text(ProcessPage.LeakTooltip(leak)) { Class = (AwAUI.UI.ClassValue)"detail-text" },
                        ],
                    },
                    new Text(leak.Simulated
                        ? Loc.T("演示数据源为展示泄漏标记而模拟了持续上升；切换实时数据后，仅当提交内存或句柄连续观察至少 10 分钟仍持续增长才会标记。")
                        : Loc.T("判定依据：至少观察 10 分钟，按时间五等分后每段最低值持续抬高，且线性趋势解释度 ≥ 80%。建议检查缓存/集合是否只增不减，或句柄是否未释放。")) { Class = (AwAUI.UI.ClassValue)"tip-line" },
                ],
            };
            sections.Add(leakBox);
        }

        sections.Add(Section(Loc.T("资源使用"), [
            Ui.KV("CPU", Formatting.Percent(p.CpuPercent), true),
            Ui.KV("GPU", !snap.GpuAvailable ? "—" : Formatting.Percent(p.GpuPercent), true),
            Ui.KV(Loc.T("效率模式（EcoQoS）"), isProtected ? Loc.T("受保护") : ecoError is null ? (ecoEnabled ? Loc.T("已开启") : Loc.T("未开启")) : Loc.T("不可用")),
            Ui.KV(OperatingSystem.IsMacOS() && !snap.IsDemo ? Loc.T("内存") : Loc.T("内存（专用工作集）"), Loc.F("{0} · {1:0.0}%", Formatting.Bytes(p.EffectivePrivateWorkingSetBytes), p.EffectivePrivateWorkingSetBytes * 100.0 / Math.Max(1, snap.MemoryTotalBytes))),
            OperatingSystem.IsMacOS() && !snap.IsDemo ? null : Ui.KV(Loc.T("提交内存（Private Commit）"), Formatting.Bytes(p.CommitBytes)),
            Ui.KV(Loc.T("完整工作集（含共享页）"), Formatting.Bytes(p.WorkingSetBytes)),
            Ui.KV(Loc.T("磁盘读取"), Formatting.Rate(p.DiskReadBytesPerSec)),
            Ui.KV(Loc.T("磁盘写入"), Formatting.Rate(p.DiskWriteBytesPerSec)),
            Ui.KV(Loc.T("线程 / 句柄"), $"{p.Threads.ToString(CultureInfo.InvariantCulture)} / {p.Handles.ToString(CultureInfo.InvariantCulture)}"),
            Ui.KV(Loc.T("基础优先级"), OperatingSystem.IsMacOS() && !snap.IsDemo ? "—" : $"{Formatting.Priority(p.PriorityClass)} ({Formatting.PriorityRank(p.PriorityClass) switch { 0 => "Idle", 1 => "Below Normal", 2 => "Normal", 3 => "Above Normal", 4 => "High", _ => "Realtime" }})"),
        ]));

        if (hasCluster)
        {
            sections.Add(Section(Loc.F("应用整体（{0} 个进程）", members.Length), [
                Ui.KV(Loc.T("内存（专用工作集合计）"), Loc.F("{0} · {1:0.0}%", Formatting.Bytes(aggregate.PrivateWorkingSetBytes), aggregate.PrivateWorkingSetBytes * 100.0 / Math.Max(1, snap.MemoryTotalBytes)), true),
                Ui.KV(Loc.T("提交内存合计"), Formatting.Bytes(aggregate.CommitBytes), true),
                Ui.KV(Loc.T("完整工作集合计（含共享）"), Formatting.Bytes(aggregate.WorkingSetBytes)),
                Ui.KV(Loc.T("CPU / GPU 合计"), $"{Formatting.Percent(aggregate.CpuPercent)} / {Formatting.Percent(aggregate.GpuPercent)}"),
                Ui.KV(Loc.T("磁盘读 / 写合计"), $"{Formatting.Rate(aggregate.DiskRead)} / {Formatting.Rate(aggregate.DiskWrite)}"),
                Ui.KV(Loc.T("线程 / 句柄合计"), $"{aggregate.Threads.ToString(CultureInfo.InvariantCulture)} / {aggregate.Handles.ToString(CultureInfo.InvariantCulture)}"),
                new Text(Loc.T("应用内存按各子进程专用工作集合计，不重复计入进程间共享页。")) { Class = (AwAUI.UI.ClassValue)"tip-line" },
            ]));
        }

        sections.Add(Section(Loc.T("进程标识"), [
            Ui.KV("PID", p.Pid.ToString(CultureInfo.InvariantCulture), true),
            Ui.KV(Loc.T("父进程"), $"{parentName} ({p.ParentPid})"),
            Ui.KV(Loc.T("会话 ID"), p.SessionId.ToString(CultureInfo.InvariantCulture)),
            Ui.KV(Loc.T("启动时间"), Formatting.StartedAt(p.CreateTime100ns)),
            Ui.KV(Loc.T("实例"), Formatting.ExeLabel(p.Name)),
        ]));
        sections.Add(Section(Loc.T("可执行文件"), [
            Ui.KV(Loc.T("说明"), p.Meta.Description),
            new Text(path ?? Loc.T("无法读取完整路径（可能需要更高权限或进程已退出）。")) { Class = (AwAUI.UI.ClassValue)"detail-text" },
        ]));
        return sections;
    }

    static Div Section(string title, NodeList children)
    {
        var div = new Div { Class = (AwAUI.UI.ClassValue)"side-section" };
        div.Children.Add(new Text(title) { Class = (AwAUI.UI.ClassValue)"section-label" });
        foreach (var child in children) div.Children.Add(child);
        return div;
    }
}

public sealed partial class HardwarePanel : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var hw = store.Hardware;
        var snap = store.Snapshot.Value;
        string Hw(string value) => Loc.T(value);
        var scroll = new Div { Class = (AwAUI.UI.ClassValue)"side-scroll" };
        scroll.Children.Add(new Div
        {
            Class = (AwAUI.UI.ClassValue)"side-section",
            Children =
            [
                new Text(Loc.T("操作提示")) { Class = (AwAUI.UI.ClassValue)"section-label" },
                new Text(Loc.T("单击应用或进程行查看详细信息；右键单击行可打开操作菜单（结束、优先级、效率模式、复制、打开文件位置等）。")) { Class = (AwAUI.UI.ClassValue)"tip-line" },
                new Text(OperatingSystem.IsMacOS() && !snap.IsDemo ? Loc.T("内存列采用物理内存占用量，无法读取时使用常驻内存。磁盘速率为可见进程的读写合计。") : Loc.T("内存列显示专用工作集（可跨进程合计）；悬停单元格或打开详情可对照提交内存与完整工作集。")) { Class = (AwAUI.UI.ClassValue)"tip-line" },
                new Text(Loc.T("结束进程、结束进程树与调整优先级前都会请求确认。")) { Class = (AwAUI.UI.ClassValue)"tip-line" },
            ],
        });

        string coreText = hw.PhysicalCores > 0 && hw.PhysicalCores != hw.LogicalCores
            ? Loc.F("{0} 个物理核心 · {1} 个逻辑处理器", hw.PhysicalCores, hw.LogicalCores)
            : Loc.F("{0} 个逻辑处理器", hw.LogicalCores);
        scroll.Children.Add(Ui.HwRow("cpu", "CPU", Loc.T("处理器"), Loc.T(hw.CpuName), hw.CpuBaseMHz <= 0 ? coreText : $"{coreText} · {Loc.F("基准 {0:0.00} GHz", hw.CpuBaseMHz / 1000.0)}"));

        double memPercent = snap.MemoryTotalBytes > 0 ? snap.MemoryUsedBytes * 100.0 / snap.MemoryTotalBytes : 0;
        scroll.Children.Add(Ui.HwRow("mem", "RAM", Loc.T("内存"), Formatting.Bytes(hw.MemoryTotalBytes), Loc.F("当前已用 {0:0.0}% · {1}", memPercent, Hw(hw.MemoryType))));

        if (hw.GpuName != "未检测到 GPU")
        {
            string vram = hw.GpuMemoryBytes > 0 ? Loc.F("{0} 显存", Formatting.Bytes(hw.GpuMemoryBytes)) : Loc.T("已启用硬件计数器采样");
            scroll.Children.Add(Ui.HwRow("gpu", "GPU", Loc.T("显卡"), Loc.T(hw.GpuName), vram));
        }

        for (int i = 0; i < Math.Min(hw.Disks.Length, 3); i++)
        {
            var disk = hw.Disks[i];
            string title = string.IsNullOrWhiteSpace(disk.Name) ? Loc.T("固定磁盘") : Hw(disk.Name);
            string detail = string.IsNullOrWhiteSpace(disk.Label) ? Hw(disk.FileSystem) : $"{Hw(disk.Label)} · {Hw(disk.FileSystem)}";
            scroll.Children.Add(Ui.HwRow("disk", "SSD", title, detail, $"{Formatting.Bytes(disk.TotalBytes)} · {disk.DriveLetter}"));
        }

        for (int i = 0; i < Math.Min(hw.Adapters.Length, 2); i++)
        {
            var net = hw.Adapters[i];
            scroll.Children.Add(Ui.HwRow("net", "NET", Hw(net.Name), net.Description, $"{Formatting.BitRate(net.LinkSpeedBps)} · {Hw(net.Addresses)}"));
        }

        var osSection = new Div { Class = (AwAUI.UI.ClassValue)"side-section" };
        osSection.Children.Add(new Text(Loc.T("操作系统")) { Class = (AwAUI.UI.ClassValue)"section-label" });
        osSection.Children.Add(Ui.KV(Loc.T("版本"), $"{Hw(hw.OsName)} {Hw(hw.OsVersion)}".Trim()));
        osSection.Children.Add(Ui.KV(Loc.T("架构"), hw.Architecture));
        osSection.Children.Add(Ui.KV(Loc.T("权限"), hw.IsAdministrator ? Loc.T("管理员") : Loc.T("标准用户")));
        scroll.Children.Add(osSection);

        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"card side-card",
            Children =
            [
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"side-head",
                    Children =
                    [
                        new Text(Loc.T("本机配置")) { Class = (AwAUI.UI.ClassValue)"side-title" },
                        new Text($"{hw.MachineName} · {Hw(hw.UserName)}") { Class = (AwAUI.UI.ClassValue)"side-sub" },
                    ],
                },
                scroll,
            ],
        };
    }
}
