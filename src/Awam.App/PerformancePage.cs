using System;
using System.Collections.Generic;
using Awam.Core;
using AwAUI;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class PerformancePage : Component
{
    const int ChartBuckets = 180;

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var snap = store.Snapshot.Value;
        int device = store.PerformanceDevice.Value;
        var palette = store.IsLight.Value ? ChartPalette.Light : ChartPalette.Dark;
        var frame = store.History.Query(TimeSpan.FromSeconds(60), ChartBuckets);

        return new Div
        {
            Class = (ClassValue)"perf-page",
            Children =
            [
                BuildRail(store, snap, device),
                new Div
                {
                    Class = (ClassValue)"perf-main",
                    Children = [device == 0 ? BuildOverview(store, snap, frame, palette) : BuildDetail(store, snap, frame, device, palette)],
                },
            ],
        };
    }

    static Node BuildRail(AwamStore store, MonitorSnapshot snap, int current)
    {
        bool empty = snap.IsEmpty;
        var items = new (int Index, string Title, string Glyph, string IconClass, string Kind, string Sub)[]
        {
            (0, Loc.T("总览"), Loc.T("总"), "all", "", Loc.T("所有设备")),
            (1, "CPU", "CPU", "cpu", "cpu", empty ? "—" : Formatting.PercentWhole(snap.CpuPercent)),
            (2, Loc.T("内存"), "RAM", "mem", "memory", empty ? "—" : Formatting.Bytes(snap.MemoryUsedBytes)),
            (3, Loc.T("磁盘"), Loc.T("盘"), "disk", "disk", empty ? "—" : Formatting.Rate(snap.DiskTotalBytesPerSec)),
            (4, Loc.T("网络"), Loc.T("网"), "net", "net", empty ? "—" : Formatting.Rate(snap.NetTotalBytesPerSec)),
            (5, "GPU", "GPU", "gpu", "gpu", empty ? "—" : snap.GpuAvailable ? Formatting.PercentWhole(snap.GpuPercent) : Loc.T("不可用")),
        };
        var railChildren = new NodeList();
        foreach (var item in items)
        {
            int index = item.Index;
            var children = new NodeList
            {
                new Div { Class = (ClassValue)("rail-icon " + item.IconClass), Children = [new Text(item.Glyph)] },
                new Div
                {
                    Class = (ClassValue)"rail-text",
                    Children =
                    [
                        new Text(item.Title) { Class = (ClassValue)"rail-title" },
                        new Text(item.Sub) { Class = (ClassValue)"rail-sub" },
                    ],
                },
            };
            railChildren.Add(new Button
            {
                Id = "perf-device-" + index,
                Class = (ClassValue)(current == index ? "rail-item is-active" : "rail-item"),
                OnClick = _ => store.PerformanceDevice.Value = index,
                Children = children,
            });
        }
        return new Div { Class = (ClassValue)"perf-rail", Children = railChildren };
    }

    static Node BuildOverview(AwamStore store, MonitorSnapshot snap, HistoryFrame frame, ChartPalette palette)
    {
        bool empty = snap.IsEmpty;
        float diskMax = ChartRenderer.NiceMax(frame.Max(HistoryMetric.Disk), 1f);
        float netMax = ChartRenderer.NiceMax(frame.Max(HistoryMetric.Net), 1f);
        var tiles = new NodeList
        {
            Tile(store, 1, "CPU", "cpu", "100%", palette.Cpu, empty ? "—" : Formatting.PercentWhole(snap.CpuPercent), "%",
                empty ? Loc.T("线程与核心利用率") : snap.CpuFrequencyMHz <= 0 ? store.Hardware.CpuName : Loc.F("{0} 个逻辑处理器 · {1:0.00} GHz 基准", snap.CpuPerCore.Length, snap.CpuFrequencyMHz / 1000.0),
                frame.Cpu, 100f, palette.Cpu, "chart-h136"),
            Tile(store, 2, Loc.T("内存"), "memory", "100%", palette.Memory, empty ? "—" : Formatting.StatBytes(snap.MemoryUsedBytes).Value,
                empty ? "" : Formatting.StatBytes(snap.MemoryUsedBytes).Unit,
                empty ? Loc.T("物理内存使用量") : Loc.F("共 {0} · 已用 {1:0.0}%", Formatting.Bytes(snap.MemoryTotalBytes), snap.MemoryPercent),
                frame.Memory, 100f, palette.Memory, "chart-h136"),
            Tile(store, 3, Loc.T("磁盘"), "disk", $"{diskMax:0.#} MB/s", palette.Disk, empty ? "—" : Formatting.StatRate(snap.DiskTotalBytesPerSec).Value,
                empty ? "" : Formatting.StatRate(snap.DiskTotalBytesPerSec).Unit,
                empty ? Loc.T("所有物理磁盘合计") : Loc.F("读 {0} · 写 {1}", Formatting.Rate(snap.DiskReadBytesPerSec), Formatting.Rate(snap.DiskWriteBytesPerSec)),
                frame.Disk, diskMax, palette.Disk, "chart-h136"),
            Tile(store, 4, Loc.T("网络"), "net", $"{netMax:0.#} MB/s", palette.Net, empty ? "—" : Formatting.StatRate(snap.NetTotalBytesPerSec).Value,
                empty ? "" : Formatting.StatRate(snap.NetTotalBytesPerSec).Unit,
                empty ? Loc.T("所有活动适配器合计") : Loc.F("接收 {0} · 发送 {1}", Formatting.Rate(snap.NetRecvBytesPerSec), Formatting.Rate(snap.NetSendBytesPerSec)),
                frame.Net, netMax, palette.Net, "chart-h136"),
            Tile(store, 5, "GPU", "gpu", "100%", palette.Gpu, empty || !snap.GpuAvailable ? "—" : Formatting.PercentWhole(snap.GpuPercent),
                empty || !snap.GpuAvailable ? "" : "%",
                empty ? Loc.T("图形处理器利用率") : !snap.GpuAvailable ? Loc.T("未检测到 GPU 性能计数器") : Loc.F("{0} · 专用显存 {1}", store.Hardware.GpuName, Formatting.Bytes(snap.GpuDedicatedBytes)),
                snap.GpuAvailable ? frame.Gpu : [], 100f, palette.Gpu, "chart-h136"),
        };
        return new Div { Class = (ClassValue)"overview-tiles", Children = tiles };
    }

    static Node Tile(AwamStore store, int device, string title, string dotClass, string scale, Color scaleColor, string value, string unit, string sub, float[] series, float yMax, Color color, string chartClass)
    {
        var chart = ChartRenderer.InteractiveChart([new ChartSeries(title, series, color)], yMax, store.IsLight.Value ? ChartPalette.Light : ChartPalette.Dark,
            strokeWidth: 1.8f, grid: true, smooth: true, endDots: true, className: "chart-main " + chartClass);
        return new Div
        {
            Class = (ClassValue)"card overview-tile",
            OnClick = _ => store.PerformanceDevice.Value = device,
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"tile-head",
                    Children =
                    [
                        new Div
                        {
                            Class = (ClassValue)"tile-title",
                            Children =
                            [
                                new Div { Class = (ClassValue)("dot " + dotClass) },
                                new Text(title),
                            ],
                        },
                        new Div
                        {
                            Class = (ClassValue)"tile-value-row",
                            Children =
                            [
                                new Text(value) { Class = (ClassValue)"tile-value" },
                                string.IsNullOrEmpty(unit) ? null : new Text(unit) { Class = (ClassValue)"tile-unit" },
                            ],
                        },
                    ],
                },
                new Text(sub) { Class = (ClassValue)"tile-sub" },
                new Div { Class = (ClassValue)"tile-chart", Children = [chart] },
            ],
        };
    }

    static Node BuildDetail(AwamStore store, MonitorSnapshot snap, HistoryFrame frame, int device, ChartPalette palette)
    {
        bool empty = snap.IsEmpty;
        if (empty)
        {
            return new Div
            {
                Class = (ClassValue)"card",
                Children =
                [
                    new Div
                    {
                        Class = (ClassValue)"empty-inline",
                        Children =
                        [
                            new Text(Loc.T("等待遥测数据…")) { Class = (ClassValue)"empty-title" },
                            new Text(Loc.T("第一次原生采样完成后，性能页会显示最近 60 秒的历史曲线。")) { Class = (ClassValue)"empty-text" },
                        ],
                    },
                ],
            };
        }

        var hardware = store.Hardware;
        bool light = store.IsLight.Value;
        switch (device)
        {
            case 1:
            {
                var cpu = new ChartSeries("CPU", frame.Cpu, palette.Cpu);
                var card = DetailCard(
                    Loc.T("当前利用率"), Formatting.StatPercent(snap.CpuPercent), "%", Loc.T("CPU 利用率"),
                    Loc.F("最近 60 秒 · 全部 {0} 个逻辑处理器", Math.Max(1, snap.CpuPerCore.Length)),
                    [(Loc.T("利用率"), Formatting.Percent(snap.CpuPercent)), (Loc.T("基准速度"), snap.CpuFrequencyMHz <= 0 ? "—" : $"{snap.CpuFrequencyMHz / 1000.0:0.00} GHz"), (Loc.T("逻辑处理器"), Math.Max(1, snap.CpuPerCore.Length).ToString()), (Loc.T("物理核心"), hardware.PhysicalCores.ToString())],
                    [cpu], 100f, palette, legend: null, chartClass: "chart-h200");
                var cores = new Div { Class = (ClassValue)"card perf-card cores-card" };
                cores.Children.Add(new Text(Loc.T("各逻辑处理器")) { Class = (ClassValue)"cores-heading" });
                int coreCount = Math.Min(snap.CpuPerCore.Length, 32);
                if (coreCount == 0)
                {
                    cores.Children.Add(new Div { Class = (ClassValue)"empty-inline", Children = [new Text(Loc.T("没有可用的核心遥测数据。")) { Class = (ClassValue)"empty-text" }] });
                }
                else
                {
                    var grid = new Div { Class = (ClassValue)"cores-grid" };
                    for (int i = 0; i < coreCount; i++)
                    {
                        int coreIndex = i;
                        var series = store.CoreHistory.GetSeries(coreIndex);
                        float current = snap.CpuPerCore[coreIndex];
                        var coreChart = new DrawingSurface
                        {
                            Class = (ClassValue)"core-spark",
                            Draw = ctx => ChartRenderer.DrawSparkline(ctx.DrawingContext, ctx.ContentBox, series, palette.Cpu, 100f, palette.Grid, palette.GridStrong),
                        };
                        grid.Children.Add(new Div
                        {
                            Class = (ClassValue)"core-tile",
                            Children =
                            [
                                new Div
                                {
                                    Class = (ClassValue)"core-head",
                                    Children =
                                    [
                                        new Text($"CPU {coreIndex}"),
                                        new Text(Formatting.PercentWhole(current)) { Class = (ClassValue)"strong-text" },
                                    ],
                                },
                                coreChart,
                            ],
                        });
                    }
                    cores.Children.Add(grid);
                }
                return new Fragment([card, cores]);
            }
            case 2:
            {
                var used = Formatting.StatBytes(snap.MemoryUsedBytes);
                double usable = Math.Max(0, snap.MemoryTotalBytes - snap.MemoryUsedBytes);
                var card = DetailCard(
                    Loc.T("正在使用"), used.Value, used.Unit, Loc.T("内存"),
                    Loc.F("最近 60 秒 · 共 {0} · 已用 {1:0.0}%", Formatting.Bytes(snap.MemoryTotalBytes), snap.MemoryPercent),
                    [(Loc.T("正在使用"), Formatting.Bytes(snap.MemoryUsedBytes)), (Loc.T("可用"), Formatting.Bytes((long)usable)), (Loc.T("已提交"), snap.CommitLimitBytes <= 0 ? "—" : $"{Formatting.Bytes(snap.CommitUsedBytes)} / {Formatting.Bytes(snap.CommitLimitBytes)}"), (Loc.T("已缓存"), snap.SystemCacheBytes > 0 ? Formatting.Bytes(snap.SystemCacheBytes) : "—")],
                    [new ChartSeries(Loc.T("内存"), frame.Memory, palette.Memory)], 100f, palette, legend: null, chartClass: "chart-h200");
                double memPct = Math.Clamp(snap.MemoryPercent, 0, 100);
                var composition = new Div
                {
                    Class = (ClassValue)"card settings-card",
                    Children =
                    [
                        new Text(Loc.T("内存组成")) { Class = (ClassValue)"settings-title" },
                        new Div
                        {
                            Class = (ClassValue)"meter-track",
                            Children = [new Div { Class = (ClassValue)"meter-used", Style = $"width: {memPct:0.##}%;" }],
                        },
                        new Text(snap.CommitLimitBytes <= 0 ? Loc.T("内存列采用物理内存占用量，无法读取时使用常驻内存。磁盘速率为可见进程的读写合计。") : Loc.F("物理内存已使用 {0:0.0}%，剩余 {1} 可用。提交使用量为 {2}，提交上限为 {3}。", memPct, Formatting.Bytes((long)usable), Formatting.Bytes(snap.CommitUsedBytes), Formatting.Bytes(snap.CommitLimitBytes))) { Class = (ClassValue)"settings-desc" },
                    ],
                };
                return new Fragment([card, composition]);
            }
            case 3:
            {
                var rate = Formatting.StatRate(snap.DiskTotalBytesPerSec);
                float max = ChartRenderer.NiceMax(frame.Max(HistoryMetric.Disk), 1f);
                var card = DetailCard(
                    Loc.T("总吞吐量"), rate.Value, rate.Unit, Loc.T("磁盘"),
                    Loc.F("最近 60 秒 · 读 {0} · 写 {1}", Formatting.Rate(snap.DiskReadBytesPerSec), Formatting.Rate(snap.DiskWriteBytesPerSec)),
                    [(Loc.T("活动时间"), OperatingSystem.IsMacOS() && !snap.IsDemo ? "—" : Formatting.Percent(snap.DiskActivePercent)), (Loc.T("读取速率"), Formatting.Rate(snap.DiskReadBytesPerSec)), (Loc.T("写入速率"), Formatting.Rate(snap.DiskWriteBytesPerSec)), (Loc.T("物理磁盘"), hardware.Disks.Length.ToString())],
                    [new ChartSeries(Loc.T("磁盘"), frame.Disk, palette.Disk)], max, palette, legend: null, chartClass: "chart-h200");
                var list = new Div { Class = (ClassValue)"card perf-card" };
                list.Children.Add(new Div { Class = (ClassValue)"cores-heading", Children = [new Text(Loc.T("物理磁盘"))] });
                if (hardware.Disks.Length == 0) list.Children.Add(new Div { Class = (ClassValue)"empty-inline", Children = [new Text(Loc.T("未发现固定磁盘。")) { Class = (ClassValue)"empty-text" }] });
                else
                {
                    list.Children.Add(new Div
                    {
                        Class = (ClassValue)"list-head",
                        Children =
                        [
                            new Text(Loc.T("名称")) { Class = (ClassValue)"col-name" },
                            new Text(Loc.T("卷标")) { Class = (ClassValue)"col-mid" },
                            new Text(Loc.T("文件系统")) { Class = (ClassValue)"col-narrow" },
                            new Text(Loc.T("容量")) { Class = (ClassValue)"col-mid" },
                            new Text(Loc.T("盘符")) { Class = (ClassValue)"col-narrow" },
                        ],
                    });
                    for (int i = 0; i < hardware.Disks.Length; i++)
                    {
                        var d = hardware.Disks[i];
                        list.Children.Add(new Div
                        {
                            Class = (ClassValue)"list-row",
                            Children =
                            [
                                new Text(d.Name) { Class = (ClassValue)"col-name strong-text" },
                                new Text(string.IsNullOrWhiteSpace(d.Label) ? "—" : d.Label) { Class = (ClassValue)"col-mid" },
                                new Text(d.FileSystem) { Class = (ClassValue)"col-narrow" },
                                new Text(Formatting.Bytes(d.TotalBytes)) { Class = (ClassValue)"col-mid" },
                                new Text(d.DriveLetter) { Class = (ClassValue)"col-narrow" },
                            ],
                        });
                    }
                }
                return new Fragment([card, list]);
            }
            case 4:
            {
                var rate = Formatting.StatRate(snap.NetTotalBytesPerSec);
                float peakRecv = frame.NetRecv.Length > 0 ? MaxOf(frame.NetRecv) : 0f;
                float peakSend = frame.NetSend.Length > 0 ? MaxOf(frame.NetSend) : 0f;
                float max = ChartRenderer.NiceMax(Math.Max(peakRecv, peakSend), 1f);
                var recvSeries = new ChartSeries(Loc.T("接收"), frame.NetRecv, palette.Net);
                var sendSeries = new ChartSeries(Loc.T("发送"), frame.NetSend, palette.Disk);
                var legend = new NodeList
                {
                    new Div { Class = (ClassValue)"legend-item", Children = [new Div { Class = (ClassValue)"legend-dot net" }, new Text(Loc.T("接收速率"))] },
                    new Div { Class = (ClassValue)"legend-item", Children = [new Div { Class = (ClassValue)"legend-dot send" }, new Text(Loc.T("发送速率"))] },
                };
                var card = DetailCard(
                    Loc.T("当前吞吐量"), rate.Value, rate.Unit, Loc.T("网络"),
                    Loc.F("最近 60 秒 · 接收 {0} · 发送 {1}", Formatting.Rate(snap.NetRecvBytesPerSec), Formatting.Rate(snap.NetSendBytesPerSec)),
                    [(Loc.T("接收速率"), Formatting.Rate(snap.NetRecvBytesPerSec)), (Loc.T("发送速率"), Formatting.Rate(snap.NetSendBytesPerSec)), (Loc.T("峰值"), $"{max:0.#} MB/s"), (Loc.T("活动适配器"), hardware.Adapters.Length.ToString())],
                    [recvSeries, sendSeries], max, palette, legend, chartClass: "chart-h200");
                var list = new Div { Class = (ClassValue)"card perf-card" };
                list.Children.Add(new Div { Class = (ClassValue)"cores-heading", Children = [new Text(Loc.T("网络适配器"))] });
                if (hardware.Adapters.Length == 0) list.Children.Add(new Div { Class = (ClassValue)"empty-inline", Children = [new Text(Loc.T("未发现活动网络适配器。")) { Class = (ClassValue)"empty-text" }] });
                else
                {
                    list.Children.Add(new Div
                    {
                        Class = (ClassValue)"list-head",
                        Children =
                        [
                            new Text(Loc.T("名称")) { Class = (ClassValue)"col-name" },
                            new Text(Loc.T("描述")) { Class = (ClassValue)"col-wide" },
                            new Text(Loc.T("链路速度")) { Class = (ClassValue)"col-mid" },
                            new Text(Loc.T("地址")) { Class = (ClassValue)"col-mid" },
                        ],
                    });
                    foreach (var a in hardware.Adapters)
                    {
                        list.Children.Add(new Div
                        {
                            Class = (ClassValue)"list-row",
                            Children =
                            [
                                new Text(a.Name) { Class = (ClassValue)"col-name strong-text" },
                                new Text(a.Description) { Class = (ClassValue)"col-wide" },
                                new Text(Formatting.BitRate(a.LinkSpeedBps)) { Class = (ClassValue)"col-mid" },
                                new Text(a.Addresses) { Class = (ClassValue)"col-mid" },
                            ],
                        });
                    }
                }
                return new Fragment([card, list]);
            }
            default:
            {
                if (!snap.GpuAvailable)
                {
                    return new Div
                    {
                        Class = (ClassValue)"card settings-card",
                        Children =
                        [
                            new Text(Loc.T("GPU 遥测不可用")) { Class = (ClassValue)"settings-title" },
                            new Text(OperatingSystem.IsMacOS() ? Loc.T("未检测到 GPU 性能计数器") : Loc.F("当前系统没有提供可读取的 Windows GPU Engine 性能计数器。已检测到的显卡：{0}。", hardware.GpuName)) { Class = (ClassValue)"settings-desc" },
                            new Text(Loc.T("进程、CPU、内存、磁盘与网络采样不受影响。")) { Class = (ClassValue)"settings-desc" },
                        ],
                    };
                }
                var card = DetailCard(
                    Loc.T("当前利用率"), Formatting.StatPercent(snap.GpuPercent), "%", "GPU",
                    Loc.F("最近 60 秒 · {0}", hardware.GpuName),
                    [(Loc.T("利用率"), Formatting.Percent(snap.GpuPercent)), (Loc.T("专用显存"), Formatting.Bytes(snap.GpuDedicatedBytes)), (Loc.T("共享显存"), Formatting.Bytes(snap.GpuSharedBytes)), (Loc.T("数据来源"), Loc.T("GPU Engine 计数器"))],
                    [new ChartSeries("GPU", frame.Gpu, palette.Gpu)], 100f, palette, legend: null, chartClass: "chart-h200");
                return card;
            }
        }
    }

    static float MaxOf(float[] values)
    {
        float max = 0;
        for (int i = 0; i < values.Length; i++)
            if (float.IsFinite(values[i]) && values[i] > max) max = values[i];
        return max;
    }

    static Node DetailCard(
        string bigLabel, string bigValue, string bigUnit, string title, string desc,
        (string Label, string Value)[] stats, ChartSeries[] series, float yMax, ChartPalette palette,
        NodeList? legend, string chartClass)
    {
        var statNodes = new NodeList();
        for (int i = 0; i < stats.Length; i++)
        {
            statNodes.Add(new Div
            {
                Class = (ClassValue)(i == stats.Length - 1 ? "perf-stat last" : "perf-stat"),
                Children =
                [
                    new Text(stats[i].Label) { Class = (ClassValue)"perf-stat-label" },
                    new Text(stats[i].Value) { Class = (ClassValue)"perf-stat-value" },
                ],
            });
        }

        var header = new Div
        {
            Class = (ClassValue)"perf-header",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"perf-big",
                    Children =
                    [
                        new Text(bigLabel) { Class = (ClassValue)"perf-big-label" },
                        new Text(bigValue) { Class = (ClassValue)"perf-big-value" },
                        string.IsNullOrEmpty(bigUnit) ? null : new Text(bigUnit) { Class = (ClassValue)"perf-big-unit" },
                    ],
                },
                new Div
                {
                    Class = (ClassValue)"perf-head-right",
                    Children =
                    [
                        new Text(title) { Class = (ClassValue)"perf-title" },
                        new Text(desc) { Class = (ClassValue)"perf-desc" },
                    ],
                },
            ],
        };
        var chart = ChartRenderer.InteractiveChart(series, yMax, palette, strokeWidth: 2f, grid: true, smooth: true, endDots: true, className: "chart-main " + chartClass);
        var children = new NodeList
        {
            header,
            new Div { Class = (ClassValue)"perf-stats", Children = statNodes },
        };
        if (legend is not null) children.Add(new Div { Class = (ClassValue)"perf-legend", Children = legend });
        children.Add(new Div { Class = (ClassValue)"perf-chart-wrap", Children = [chart] });
        return new Div { Class = (ClassValue)"card perf-card", Children = children };
    }
}
