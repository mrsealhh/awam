using System;
using Awam.Core;
using AwAUI.UI;
using ClassValue = AwAUI.UI.ClassValue;

namespace Awam.App;

/// <summary>
/// Local machine hardware summary shown in the process page side pane when no single process is selected.
/// Restored from v0.12 and exposed again from the nav bar hardware button.
/// </summary>
public sealed partial class HardwarePanel : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _ = store.HardwareVersion.Value;
        var hw = store.Hardware;
        var snap = store.Snapshot.Value;
        bool hardwareReady = store.HardwareReady;
        string Hw(string value) => Loc.T(value);

        var scroll = new Div { Class = (ClassValue)"side-scroll" };

        var hardware = new Div { Class = (ClassValue)"side-section" };
        hardware.Children.Add(new Text(Loc.T("本机硬件")) { Class = (ClassValue)"section-label" });
        if (!hardwareReady)
        {
            // Hardware discovery (notably NetworkInterface enumeration) runs off the UI thread after first paint.
            hardware.Children.Add(Ui.HwRow("cpu", "CPU", Loc.T("处理器"), Loc.T("正在检测硬件…"),
                Loc.T("正在后台读取 CPU、内存、显卡、磁盘与网络信息，完成后会自动显示。")));
        }
        else
        {
            string coreText = hw.PhysicalCores > 0
                ? Loc.F("{0} 核心 · {1} 线程", hw.PhysicalCores, hw.LogicalCores)
                : Loc.F("{0} 线程", hw.LogicalCores);
            hardware.Children.Add(Ui.HwRow("cpu", "CPU", Loc.T("处理器"), Loc.T(hw.CpuName),
                hw.CpuBaseMHz <= 0 ? coreText : $"{coreText} · {Loc.F("基准 {0:0.00} GHz", hw.CpuBaseMHz / 1000.0)}"));

            double memPercent = snap.MemoryTotalBytes > 0 ? snap.MemoryUsedBytes * 100.0 / snap.MemoryTotalBytes : 0;
            hardware.Children.Add(Ui.HwRow("mem", "RAM", Loc.T("内存"),
                hw.MemoryTypeName.Length > 0 ? HardwareFormat.MemorySpec(hw) : Formatting.Bytes(hw.MemoryTotalBytes) + " " + HardwareFormat.MemoryTypeLabel(hw),
                HardwareFormat.MemoryDetail(hw, memPercent)));

            if (hw.Gpus.Length > 0)
            {
                for (int i = 0; i < Math.Min(hw.Gpus.Length, 3); i++)
                {
                    var gpu = hw.Gpus[i];
                    hardware.Children.Add(Ui.HwRow("gpu", "GPU", i == 0 ? Loc.T("显卡") : $"{Loc.T("显卡")} {i}", gpu.Name, HardwareFormat.GpuMemoryLabel(gpu)));
                }
            }
            else if (hw.GpuMemoryBytes > 0 && !string.IsNullOrWhiteSpace(hw.GpuName) &&
                     hw.GpuName != Loc.T("未检测到 GPU") && hw.GpuName != Loc.T("正在检测硬件…"))
            {
                string vram = hw.GpuMemoryBytes > 0 ? Loc.F("{0} 显存", Formatting.Bytes(hw.GpuMemoryBytes)) : Loc.T("已启用硬件计数器采样");
                hardware.Children.Add(Ui.HwRow("gpu", "GPU", Loc.T("显卡"), Loc.T(hw.GpuName), vram));
            }

            for (int i = 0; i < Math.Min(hw.Disks.Length, 4); i++)
            {
                var disk = hw.Disks[i];
                string title = string.IsNullOrWhiteSpace(disk.Name) ? Loc.T("固定磁盘") : Hw(disk.Name);
                string detail = HardwareFormat.DiskDetail(disk);
                var diskRow = Ui.HwRow("disk", HardwareFormat.DiskBadge(disk), title, string.IsNullOrWhiteSpace(detail) ? Hw(disk.FileSystem) : detail, $"{Formatting.Bytes(disk.TotalBytes)} · {disk.DriveLetter}");
                string healthHint = HardwareFormat.DiskHealthHint(disk);
                if (healthHint.Length > 0) diskRow.Attributes["title"] = healthHint;
                hardware.Children.Add(diskRow);
            }

            for (int i = 0; i < Math.Min(hw.Adapters.Length, 3); i++)
            {
                var net = hw.Adapters[i];
                hardware.Children.Add(Ui.HwRow("net", "NET", Hw(net.Name), net.Description, $"{Formatting.BitRate(net.LinkSpeedBps)} · {Hw(net.Addresses)}"));
            }
        }
        scroll.Children.Add(hardware);

        if (hardwareReady)
        {
            var osSection = new Div { Class = (ClassValue)"side-section" };
            osSection.Children.Add(new Text(Loc.T("操作系统")) { Class = (ClassValue)"section-label" });
            osSection.Children.Add(Ui.KV(Loc.T("版本"), $"{Hw(hw.OsName)} {Hw(hw.OsVersion)}".Trim()));
            osSection.Children.Add(Ui.KV(Loc.T("架构"), hw.Architecture));
            osSection.Children.Add(Ui.KV(Loc.T("权限"), hw.IsAdministrator ? Loc.T("管理员") : Loc.T("标准用户")));
            osSection.Children.Add(Ui.KV(Loc.T("处理器"), Loc.F("{0} 核心 / {1} 线程", hw.PhysicalCores, hw.LogicalCores)));
            scroll.Children.Add(osSection);
        }

        var tips = new Div { Class = (ClassValue)"side-section" };
        tips.Children.Add(new Text(Loc.T("操作提示")) { Class = (ClassValue)"section-label" });
        tips.Children.Add(new Text(Loc.T("单击应用或进程行查看详细信息；右键单击行可打开卡片操作菜单（结束、优先级、效率模式、复制、打开文件位置等）。")) { Class = (ClassValue)"tip-line" });
        tips.Children.Add(new Text(OperatingSystem.IsMacOS() && !snap.IsDemo
            ? Loc.T("内存列采用物理内存占用量，无法读取时使用常驻内存。磁盘速率为可见进程的读写合计。")
            : Loc.T("内存列显示专用工作集（可跨进程合计）；悬停单元格或打开详情可对照提交内存与完整工作集。")) { Class = (ClassValue)"tip-line" });
        tips.Children.Add(new Text(Loc.T("结束进程、结束进程树与调整优先级前都会请求确认。")) { Class = (ClassValue)"tip-line" });
        scroll.Children.Add(tips);

        return new Div
        {
            Id = "hardware-panel",
            Class = (ClassValue)"card side-card hardware-panel",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"side-head",
                    Children =
                    [
                        new Div { Class = (ClassValue)"hw-icon cpu", Children = [new Icon(UiIcons.Monitor) { Size = "16px" }] },
                        new Div
                        {
                            Class = (ClassValue)"side-headtext",
                            Children =
                            [
                                new Text(Loc.T("本机配置")) { Class = (ClassValue)"side-title" },
                                new Text($"{hw.MachineName} · {Hw(hw.UserName)}") { Class = (ClassValue)"side-sub" },
                            ],
                        },
                    ],
                },
                scroll,
            ],
        };
    }
}
