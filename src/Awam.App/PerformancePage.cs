using System;
using System.Collections.Generic;
using Awam.Core;
using AwAUI;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class PerformancePage : Component
{
    const int ChartBuckets = 180;
    readonly State<int> _selectedCore = new(-1);
    readonly State<int> _columns = new(5);
    readonly Ref<Element> _grid = new();
    int _count;
    Action? _measure;

    void MeasureGrid()
    {
        if (_grid.Current is not { IsAttached: true } grid || _count == 0) return;
        var width = grid.BoundingRect.Width;
        if (width <= 0) return;
        // Balance the last row without exceeding the available tile width.
        int capacity = Math.Clamp((int)((width + 8) / 132), 1, 10);
        int rows = (_count + capacity - 1) / capacity;
        int columns = (_count + rows - 1) / rows;
        if (_columns.Peek() != columns) _columns.Value = columns;
    }
    ChartMotionTicker? _ticker;

    protected override void OnUnmount()
    {
        _ticker?.Dispose();
        _ticker = null;
        base.OnUnmount();
    }

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var snap = store.Snapshot.Value;
        int device = Math.Clamp(store.PerformanceDevice.Value, 1, 5);
        var palette = store.IsLight.Value ? ChartPalette.Light : ChartPalette.Dark;
        var frame = store.History.Query(TimeSpan.FromSeconds(60), ChartBuckets);
        var ticker = _ticker ??= new ChartMotionTicker(() => store.IsWindowVisibleForAnimation);
        ticker.Active = !snap.IsEmpty && !store.Paused.Peek();
        ticker.Begin(Root);
        var scroll = new ChartScroll(frame.EndMs, 60_000, store.IntervalMs.Peek(), ticker.Active);

        return new Div
        {
            Class = (ClassValue)"perf-page",
            Children =
            [
                BuildRail(store, snap, device, frame, palette, ticker, scroll),
                new Div
                {
                    Class = (ClassValue)"perf-main",
                    Children = [BuildDetail(store, snap, frame, device, palette, ticker, scroll)],
                },
            ],
        };
    }

    /// <summary>Cached "grid-template-columns:1fr 1fr …;" styles (1..10 columns): no per-build string joins.</summary>
    static readonly string[] s_coreGridStyles = BuildCoreGridStyles();

    static string[] BuildCoreGridStyles()
    {
        var styles = new string[11];
        for (int i = 1; i < styles.Length; i++)
            styles[i] = "grid-template-columns:" + string.Join(' ', System.Linq.Enumerable.Repeat("1fr", i)) + ";";
        return styles;
    }

    static string CoreGridStyle(int columns) => s_coreGridStyles[Math.Clamp(columns, 1, s_coreGridStyles.Length - 1)];

    static Node BuildRail(AwamStore store, MonitorSnapshot snap, int current, HistoryFrame frame, ChartPalette palette, ChartMotionTicker ticker, ChartScroll scroll)
    {
        bool empty = snap.IsEmpty;
        var hw = store.Hardware;
        float diskMax = ChartRenderer.NiceMax(frame.Max(HistoryMetric.Disk), 1f);
        float netMax = ChartRenderer.NiceMax(frame.Max(HistoryMetric.Net), 1f);
        string diskName = Loc.T("磁盘");
        string netName = Loc.T("网络");
        var items = new (int Index, string Title, string Sub, float[] Series, float Max, Color Color)[]
        {
            (1, "CPU", empty ? "—" : snap.CpuFrequencyMHz > 0 ? $"{Formatting.PercentWhole(snap.CpuPercent)} · {snap.CpuFrequencyMHz / 1000.0:0.00} GHz" : Formatting.PercentWhole(snap.CpuPercent), frame.Cpu, 100f, palette.Cpu),
            (2, Loc.T("内存"), empty ? "—" : $"{Formatting.Bytes(snap.MemoryUsedBytes)} / {Formatting.Bytes(snap.MemoryTotalBytes)}（{Formatting.PercentWhole(snap.MemoryPercent)}）", frame.Memory, 100f, palette.Memory),
            (3, diskName, empty ? "—" : Formatting.Rate(snap.DiskTotalBytesPerSec), frame.Disk, diskMax, palette.Disk),
            (4, netName, empty ? "—" : Formatting.RatePair(Loc.T("收"), snap.NetRecvBytesPerSec, Loc.T("发"), snap.NetSendBytesPerSec), frame.Net, netMax, palette.Net),
            (5, "GPU", empty ? "—" : snap.GpuAvailable ? Formatting.PercentWhole(snap.GpuPercent) : Loc.T("不可用"), snap.GpuAvailable ? frame.Gpu : [], 100f, palette.Gpu),
        };
        var railChildren = new NodeList();
        foreach (var item in items)
        {
            int index = item.Index;
            var series = item.Series;
            float max = item.Max;
            var color = item.Color;
            var cache = new ChartPaintCache();
            var thumb = new DrawingSurface
            {
                Class = (ClassValue)"rail-thumb-chart",
                Ref = ticker.Track(),
                Draw = ctx => ChartRenderer.DrawSparkline(ctx.DrawingContext, ctx.ContentBox, empty ? [] : series, color, max, palette.Grid, palette.GridStrong, scroll.Fraction(), cache),
            };
            railChildren.Add(new Button
            {
                Id = "perf-device-" + index,
                Class = (ClassValue)(current == index ? "rail-item is-active" : "rail-item"),
                OnClick = _ => store.PerformanceDevice.Value = index,
                Children =
                [
                    new Div
                    {
                        Class = (ClassValue)"rail-text",
                        Children =
                        [
                            new Text(item.Title) { Class = (ClassValue)"rail-title" },
                            new Text(item.Sub) { Class = (ClassValue)"rail-sub" },
                        ],
                    },
                    new Div { Class = (ClassValue)("rail-thumb " + RailKind(index)), Children = [thumb] },
                ],
            });
        }
        return new Div { Class = (ClassValue)"perf-rail", Children = railChildren };
    }

    static string RailKind(int index) => index switch { 1 => "cpu", 2 => "memory", 3 => "disk", 4 => "net", _ => "gpu" };

    Node BuildDetail(AwamStore store, MonitorSnapshot snap, HistoryFrame frame, int device, ChartPalette palette, ChartMotionTicker ticker, ChartScroll scroll)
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
                bool showCores = store.PerformanceShowCores.Value;
                int coreCount = Math.Min(snap.CpuPerCore.Length, 64);
                int selected = _selectedCore.Value;
                bool single = showCores && selected >= 0 && selected < coreCount;
                string title = single ? Loc.F("核心 {0}", selected) : "CPU";
                var card = new Div { Class = (ClassValue)"card perf-card perf-device" };
                card.Children.Add(new Div
                {
                    Class = (ClassValue)"perf-title-row",
                    Children =
                    [
                        new Text(title) { Class = (ClassValue)"perf-device-title" },
                        new Div
                        {
                            Class = (ClassValue)"seg",
                            Children =
                            [
                                Ui.Button("perf-cpu-cores", Loc.T("每个核心"), _ => { _selectedCore.Value = -1; store.PerformanceShowCores.Value = true; }, showCores && !single ? "seg-btn is-active" : "seg-btn"),
                                Ui.Button("perf-cpu-total", Loc.T("总体"), _ => store.PerformanceShowCores.Value = false, showCores ? "seg-btn" : "seg-btn is-active"),
                            ],
                        },
                        new Div { Class = (ClassValue)"spacer" },
                        new Text(Loc.T(hardware.CpuName)) { Class = (ClassValue)"perf-model" },
                    ],
                });
                if (showCores && coreCount > 0 && !single)
                {
                    _count = coreCount;
                    int columns = Math.Min(coreCount, _columns.Value);
                    Root?.RequestAfterLayout(_measure ??= MeasureGrid);
                    var grid = new Div { Class = (ClassValue)"cores-grid", Ref = _grid, Style = CoreGridStyle(columns) };
                    for (int i = 0; i < coreCount; i++)
                    {
                        int coreIndex = i;
                        var series = store.CoreHistory.GetSeries(coreIndex);
                        var coreCache = new ChartPaintCache();
                        var coreChart = new DrawingSurface
                        {
                            Class = (ClassValue)"core-spark",
                            Ref = ticker.Track(),
                            Draw = ctx => ChartRenderer.DrawSparkline(ctx.DrawingContext, ctx.ContentBox, series, palette.Cpu, 100f, palette.Grid, palette.GridStrong, scroll.Fraction(), coreCache),
                        };
                        grid.Children.Add(new Div
                        {
                            Id = "perf-core-" + coreIndex,
                            OnClick = _ => _selectedCore.Value = coreIndex,
                            Class = (ClassValue)"core-tile",
                            Children =
                            [
                                new Div
                                {
                                    Class = (ClassValue)"core-head",
                                    Children =
                                    [
                                        new Text(coreIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                                        new Text(Formatting.PercentWhole(snap.CpuPerCore[coreIndex])) { Class = (ClassValue)"strong-text" },
                                    ],
                                },
                                new Div { Class = (ClassValue)"core-box", Children = [coreChart] },
                            ],
                        });
                    }
                    card.Children.Add(grid);
                }
                else
                {
                    card.Children.Add(new Div
                    {
                        Class = (ClassValue)"perf-chart-wrap",
                        Children = [ChartRenderer.InteractiveChart([new ChartSeries(title, single ? store.CoreHistory.GetSeries(selected) : frame.Cpu, palette.Cpu)], 100f, palette, strokeWidth: 2f, grid: true, smooth: true, endDots: true, className: "chart-main chart-h240", ticker: ticker, scroll: scroll)],
                    });
                }
                var diskNet = new Div
                {
                    Class = (ClassValue)"perf-io-row",
                    Children =
                    [
                        IoGroup(Loc.T("磁盘"), "disk",
                        [
                            ("perf-disk-read", Loc.T("读取速率"), Formatting.Rate(snap.DiskReadBytesPerSec)),
                            ("perf-disk-write", Loc.T("写入速率"), Formatting.Rate(snap.DiskWriteBytesPerSec)),
                        ]),
                        IoGroup(Loc.T("网络"), "net",
                        [
                            ("perf-net-recv", Loc.T("接收速率"), Formatting.Rate(snap.NetRecvBytesPerSec)),
                            ("perf-net-send", Loc.T("发送速率"), Formatting.Rate(snap.NetSendBytesPerSec)),
                        ]),
                    ],
                };
                card.Children.Add(StatsBlock(
                    [
                        (Loc.T("利用率"), Formatting.StatPercent(single ? snap.CpuPerCore[selected] : snap.CpuPercent), "%"),
                        (Loc.T("基准速度"), snap.CpuFrequencyMHz <= 0 ? "—" : $"{snap.CpuFrequencyMHz / 1000.0:0.00}", snap.CpuFrequencyMHz <= 0 ? "" : "GHz"),
                        (Loc.T("进程"), Formatting.Count(snap.TotalProcesses), ""),
                        (Loc.T("线程"), Formatting.Count(snap.TotalThreads), ""),
                        (Loc.T("句柄"), Formatting.Count(snap.TotalHandles), ""),
                        (Loc.T("正常运行时间"), Formatting.Uptime(TimeSpan.FromMilliseconds(Environment.TickCount64)), ""),
                    ],
                    [
                        (Loc.T("物理核心"), hardware.PhysicalCores > 0 ? hardware.PhysicalCores.ToString(System.Globalization.CultureInfo.InvariantCulture) : "—"),
                        (Loc.T("逻辑处理器"), Math.Max(1, snap.CpuPerCore.Length).ToString(System.Globalization.CultureInfo.InvariantCulture)),
                        (Loc.T("架构"), hardware.Architecture),
                    ],
                    diskNet));
                return card;
            }
            case 2:
            {
                var used = Formatting.StatBytes(snap.MemoryUsedBytes);
                double usable = Math.Max(0, snap.MemoryTotalBytes - snap.MemoryUsedBytes);
                var card = DetailCard(
                    Loc.T("正在使用"), used.Value, used.Unit, Loc.T("内存"),
                    Loc.F("最近 60 秒 · 共 {0} · 已用 {1:0.0}%", Formatting.Bytes(snap.MemoryTotalBytes), snap.MemoryPercent),
                    [(Loc.T("正在使用"), Formatting.Bytes(snap.MemoryUsedBytes)), (Loc.T("可用"), Formatting.Bytes((long)usable)), (Loc.T("已提交"), snap.CommitLimitBytes <= 0 ? "—" : BytePair(snap.CommitUsedBytes, snap.CommitLimitBytes)), (Loc.T("已缓存"), snap.SystemCacheBytes > 0 ? Formatting.Bytes(snap.SystemCacheBytes) : "—")],
                    [new ChartSeries(Loc.T("内存"), frame.Memory, palette.Memory)], 100f, palette, legend: null, chartClass: "chart-h200", ticker, scroll);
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
                    [new ChartSeries(Loc.T("磁盘"), frame.Disk, palette.Disk)], max, palette, legend: null, chartClass: "chart-h200", ticker, scroll);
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
                    [recvSeries, sendSeries], max, palette, legend, chartClass: "chart-h200", ticker, scroll);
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
                    [(Loc.T("利用率"), Formatting.Percent(snap.GpuPercent)), (Loc.T("专用显存"), Formatting.Bytes(snap.GpuDedicatedBytes)), (Loc.T("共享显存"), Formatting.Bytes(snap.GpuSharedBytes)), (Loc.T("数据来源"), "GPU Engine")],
                    [new ChartSeries("GPU", frame.Gpu, palette.Gpu)], 100f, palette, legend: null, chartClass: "chart-h200", ticker, scroll);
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

    static string BytePair(long used, long limit)
    {
        var u = Formatting.StatBytes(used);
        var l = Formatting.StatBytes(limit);
        return string.Equals(u.Unit, l.Unit, StringComparison.Ordinal)
            ? $"{u.Value} / {l.Value} {l.Unit}"
            : $"{Formatting.Bytes(used)} / {Formatting.Bytes(limit)}";
    }

    /// <summary>Large headline figures on the left, quiet spec key/values on the right.</summary>
    static Node StatsBlock((string Label, string Value, string Unit)[] stats, (string Label, string Value)[] specs, Node? sideExtra = null)
    {
        var grid = new Div { Class = (ClassValue)"perf-statgrid" };
        foreach (var stat in stats)
        {
            grid.Children.Add(new Div
            {
                Class = (ClassValue)"perf-stat",
                Children =
                [
                    new Text(stat.Label) { Class = (ClassValue)"perf-stat-label" },
                    new Div
                    {
                        Class = (ClassValue)"perf-stat-row",
                        Children =
                        [
                            new Text(stat.Value) { Class = (ClassValue)"perf-stat-value" },
                            string.IsNullOrEmpty(stat.Unit) ? null : new Text(stat.Unit) { Class = (ClassValue)"perf-stat-unit" },
                        ],
                    },
                ],
            });
        }
        if (specs.Length == 0 && sideExtra is null)
        {
            // Detail pages (memory/disk/network/GPU) show all headline stats across the full card width
            // instead of leaving the right 40% of the bottom block empty.
            grid.Style = $"grid-template-columns:repeat({Math.Min(Math.Max(1, stats.Length), 5)},minmax(0,1fr));";
            return new Div { Class = (ClassValue)"perf-stats-block single", Children = [grid] };
        }
        var lower = new Div { Class = (ClassValue)"perf-bottom-row" };
        if (specs.Length > 0)
        {
            var spec = new Div { Class = (ClassValue)"perf-spec" };
            foreach (var item in specs) spec.Children.Add(Ui.KV(item.Label, item.Value));
            lower.Children.Add(spec);
        }
        if (sideExtra is not null) lower.Children.Add(sideExtra);
        return new Div { Class = (ClassValue)"perf-stats-block column", Children = [grid, lower] };
    }

    static Node IoGroup(string title, string section, (string Id, string Label, string Value)[] rows)
    {
        var box = new Div { Class = (ClassValue)"perf-io" };
        box.Attributes["data-perf-section"] = section;
        box.Children.Add(new Text(title) { Class = (ClassValue)"perf-io-title" });
        foreach (var row in rows)
        {
            box.Children.Add(new Div
            {
                Id = row.Id,
                Class = (ClassValue)"kv",
                Children =
                [
                    new Text(row.Label) { Class = (ClassValue)"kv-key" },
                    new Text(row.Value) { Class = (ClassValue)"kv-val" },
                ],
            });
        }
        return box;
    }

    static Node DetailCard(
        string bigLabel, string bigValue, string bigUnit, string title, string desc,
        (string Label, string Value)[] stats, ChartSeries[] series, float yMax, ChartPalette palette,
        NodeList? legend, string chartClass, ChartMotionTicker ticker, ChartScroll scroll)
    {
        var header = new Div
        {
            Class = (ClassValue)"perf-title-row",
            Children =
            [
                new Text(title) { Class = (ClassValue)"perf-device-title" },
                new Div { Class = (ClassValue)"spacer" },
                new Text(desc) { Class = (ClassValue)"perf-model" },
            ],
        };
        var chart = ChartRenderer.InteractiveChart(series, yMax, palette, strokeWidth: 2f, grid: true, smooth: true, endDots: true, className: "chart-main chart-h240", ticker: ticker, scroll: scroll);
        var children = new NodeList { header };
        if (legend is not null) children.Add(new Div { Class = (ClassValue)"perf-legend", Children = legend });
        children.Add(new Div { Class = (ClassValue)"perf-chart-wrap", Children = [chart] });
        var headline = new (string, string, string)[stats.Length + 1];
        headline[0] = (bigLabel, bigValue, bigUnit);
        for (int i = 0; i < stats.Length; i++) headline[i + 1] = (stats[i].Label, stats[i].Value, "");
        children.Add(StatsBlock(headline, []));
        _ = chartClass;
        return new Div { Class = (ClassValue)"card perf-card perf-device", Children = children };
    }
}
