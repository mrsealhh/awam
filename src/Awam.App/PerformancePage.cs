using System;
using System.Collections.Generic;
using Awam.Core;
using AwAUI;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class PerformancePage : Component
{
    readonly State<int> _selectedCore = new(-1);
    readonly State<int> _columns = new(5);
    readonly State<int> _gpuEngine = new(0); // 0 = overall, 1..8 = GpuEngineValues slot + 1
    readonly State<bool> _gpuEngineMenu = new(false);
    readonly Ref<Element> _grid = new();
    readonly ChartPaintCache _gpuPlot = new(2 << 20);
    readonly ChartPaintCache[] _enginePlots = CreateEnginePlots();

    static ChartPaintCache[] CreateEnginePlots()
    {
        var plots = new ChartPaintCache[GpuEngineValues.Count];
        for (int i = 0; i < plots.Length; i++) plots[i] = new ChartPaintCache(192 << 10);
        return plots;
    }
    // The grid and the CPU overview are mutually exclusive. Share an 8 MiB budget.
    const int CpuPlotBytes = 8 << 20;
    ChartPaintCache[] _plots = [];
    readonly ChartPaintCache _total = new(CpuPlotBytes);

    void SetPlotCount(int count)
    {
        if (_plots.Length == count) return;
        foreach (var plot in _plots) plot.Dispose();
        _plots = count == 0 ? [] : new ChartPaintCache[count];
        for (int i = 0; i < count; i++) _plots[i] = new ChartPaintCache(CpuPlotBytes / count);
    }
    Action? _measure;

    void MeasureGrid()
    {
        if (_grid.Current is not { IsAttached: true } grid || _plots.Length == 0) return;
        var width = grid.BoundingRect.Width;
        if (width <= 0) return;
        // Balance the last row within a bounded canvas: smaller tiles fit more cores per row,
        // while the viewport scrolls internally instead of pushing CPU basics off the page.
        int capacity = Math.Clamp((int)((width + 6) / 86), 1, 12);
        int rows = (_plots.Length + capacity - 1) / capacity;
        int columns = (_plots.Length + rows - 1) / rows;
        if (_columns.Peek() != columns) _columns.Value = columns;
    }
    readonly ChartPreviewCache _previews = new(1 << 20, 16);
    ChartMotionTicker? _ticker;

    protected override void OnUnmount()
    {
        SetPlotCount(0);
        _total.Dispose();
        _gpuPlot.Dispose();
        for (int i = 0; i < _enginePlots.Length; i++) _enginePlots[i].Dispose();
        _previews.Dispose();
        _ticker?.Dispose();
        _ticker = null;
        base.OnUnmount();
    }

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _ = store.HardwareVersion.Value;
        var snap = store.Snapshot.Value;
        int device = Math.Clamp(store.PerformanceDevice.Value, 1, 5);
        bool classic = store.PerformanceClassic.Value;
        var palette = classic
            ? ChartPalette.WindowsLight
            : (store.IsLight.Value ? ChartPalette.Light : ChartPalette.Dark);
        var frame = store.History.LiveMinute();
        var ticker = _ticker ??= new ChartMotionTicker(() => store.IsWindowVisibleForAnimation);
        ticker.Active = !snap.IsEmpty && !store.Paused.Value && !store.ReduceMotion.Value;
        var scroll = new ChartScroll(frame.EndMs, 60_000, store.IntervalMs.Value, ticker.Active) { SampleTimes = frame.SampleTimes };
        ticker.Begin(Root, scroll);

        return new Div
        {
            Class = (ClassValue)(classic ? "perf-page perf-classic" : "perf-page"),
            Children =
            [
                BuildRail(store, snap, device, store.PerformanceSubDevice.Value, frame, palette, ticker, scroll),
                new Div
                {
                    Class = (ClassValue)"perf-main",
                    Children = [BuildDetail(store, snap, frame, device, store.PerformanceSubDevice.Value, palette, ticker, scroll)],
                },
            ],
        };
    }

    static ChartScroll ScrollFor(long[] sampleTimes, int intervalMs, bool active)
    {
        if (sampleTimes.Length < 2 || sampleTimes[^1] <= sampleTimes[0]) return default;
        return new ChartScroll(sampleTimes[^1], 60_000, intervalMs, active) { SampleTimes = sampleTimes };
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

    Node BuildRail(AwamStore store, MonitorSnapshot snap, int current, string? subDevice, HistoryFrame frame, ChartPalette palette, ChartMotionTicker ticker, ChartScroll scroll)
    {
        bool empty = snap.IsEmpty;
        bool classic = store.PerformanceClassic.Value;
        var hardware = store.Hardware;
        float diskMax = ChartRenderer.NiceMax(frame.Max(HistoryMetric.Disk), 1f);
        float netMax = ChartRenderer.NiceMax(frame.Max(HistoryMetric.Net), 1f);
        var railChildren = new NodeList();
        bool active(int index, string? sub = null) => current == index && string.Equals(subDevice, sub, StringComparison.Ordinal);

        void AddButton(string id, string title, string sub, float[] series, float max, Color color, string kind, bool isActive, Action onClick, int cacheSlot, bool nested = false, string? meta = null, ChartScroll? deviceScroll = null)
        {
            var cache = _previews.ForDevice(cacheSlot, !empty && ticker.Active && series.Length > 1);
            var chartScroll = deviceScroll ?? scroll;
            // Rail miniatures refresh with the 1 Hz sample like Windows Task Manager; only the main detail chart
            // runs a frame animation. This keeps 10+ thumbnails from competing with the focused graph.
            var thumb = new DrawingSurface
            {
                Class = (ClassValue)"rail-thumb-chart",
                Draw = ctx => ChartRenderer.DrawSparkline(ctx.DrawingContext, ctx.ContentBox, empty ? [] : series, color, max, palette.Grid, palette.GridStrong, 0f, cache, chartScroll, ctx.Scale, endMarker: !classic),
            };
            var text = new NodeList
            {
                new Text(title) { Class = (ClassValue)"rail-title" },
                new Text(sub) { Class = (ClassValue)"rail-sub" },
            };
            if (!string.IsNullOrEmpty(meta)) text.Add(new Text(meta) { Class = (ClassValue)"rail-meta" });
            var button = new Button
            {
                Id = id,
                Class = (ClassValue)((nested ? "rail-item sub" : "rail-item") + (isActive ? " is-active" : "")),
                OnClick = _ => onClick(),
                Children =
                [
                    new Div { Class = (ClassValue)"rail-text", Children = text },
                    new Div { Class = (ClassValue)("rail-thumb " + kind), Children = [thumb] },
                ],
            };
            railChildren.Add(button);
        }

        string cpuMeta = empty ? "—" : snap.CpuFrequencyMHz > 0 ? $"{Formatting.PercentWhole(snap.CpuPercent)} · {snap.CpuFrequencyMHz / 1000.0:0.00} GHz" : Formatting.PercentWhole(snap.CpuPercent);
        AddButton("perf-device-1", "CPU", hardware.CpuName, frame.Cpu, 100f, palette.Cpu, "cpu", active(1), () => store.SelectPerformanceDevice(1), 1, meta: cpuMeta);
        AddButton("perf-device-2", Loc.T("内存"), empty ? "—" : HardwareFormat.MemorySpec(hardware), frame.Memory, 100f, palette.Memory, "memory", active(2), () => store.SelectPerformanceDevice(2), 2,
            meta: empty ? "—" : $"{Formatting.Bytes(snap.MemoryUsedBytes)} / {Formatting.Bytes(snap.MemoryTotalBytes)} ({Formatting.PercentWhole(snap.MemoryPercent)})");

        // Windows Task Manager's original style lists every device directly (no section headings or aggregate rows).
        if (!classic)
        {
            railChildren.Add(new Text(Loc.T("磁盘")) { Class = (ClassValue)"rail-section" });
            AddButton("perf-device-3", Loc.T("总计"), Loc.T("磁盘"), frame.Disk, diskMax, palette.Disk, "disk", active(3), () => store.SelectPerformanceDevice(3), 3,
                meta: empty ? "—" : Formatting.RatePair(Loc.T("读"), snap.DiskReadBytesPerSec, Loc.T("写"), snap.DiskWriteBytesPerSec));
        }
        if (!empty && snap.DiskDevices.Length > 0)
        {
            for (int i = 0; i < snap.DiskDevices.Length; i++)
            {
                var d = snap.DiskDevices[i];
                string seriesKey = "disk:" + d.Id;
                var series = store.DeviceHistory.GetSeries(seriesKey, 2, 60_000, out long[] sampleTimes);
                var deviceScroll = ScrollFor(sampleTimes, store.IntervalMs.Value, ticker.Active);
                float max = ChartRenderer.NiceMax(MaxOf(series), 1f);
                string detail = string.IsNullOrWhiteSpace(d.Detail) ? Loc.T("磁盘") : d.Detail;
                AddButton("perf-disk-" + i, d.Name, detail, series, max, palette.Disk, "disk", active(3, d.Id), () => store.SelectPerformanceDevice(3, d.Id), 6 + i, nested: true,
                    meta: $"{Formatting.PercentWhole(d.ActivePercent)} · {Formatting.Rate(d.ReadBytesPerSec + d.WriteBytesPerSec)}", deviceScroll: deviceScroll);
            }
        }

        if (!classic)
        {
            railChildren.Add(new Text(Loc.T("网络")) { Class = (ClassValue)"rail-section" });
            AddButton("perf-device-4", Loc.T("总计"), Loc.T("网络"), frame.Net, netMax, palette.Net, "net", active(4), () => store.SelectPerformanceDevice(4), 4,
                meta: empty ? "—" : Formatting.RatePair(Loc.T("收"), snap.NetRecvBytesPerSec, Loc.T("发"), snap.NetSendBytesPerSec));
        }
        if (!empty && snap.NetworkDevices.Length > 0)
        {
            for (int i = 0; i < snap.NetworkDevices.Length; i++)
            {
                var n = snap.NetworkDevices[i];
                string seriesKey = "net:" + n.Id;
                var series = store.DeviceHistory.GetSeries(seriesKey, 2, 60_000, out long[] sampleTimes);
                var deviceScroll = ScrollFor(sampleTimes, store.IntervalMs.Value, ticker.Active);
                float max = ChartRenderer.NiceMax(MaxOf(series), 1f);
                string detail = string.IsNullOrWhiteSpace(n.Detail) ? Loc.T("网络适配器") : n.Detail;
                AddButton("perf-net-" + i, n.Name, detail, series, max, palette.Net, "net", active(4, n.Id), () => store.SelectPerformanceDevice(4, n.Id), 6 + 32 + i, nested: true,
                    meta: Formatting.RatePair(Loc.T("收"), n.RecvBytesPerSec, Loc.T("发"), n.SendBytesPerSec), deviceScroll: deviceScroll);
            }
        }

        if (!classic) railChildren.Add(new Text("GPU") { Class = (ClassValue)"rail-section" });
        if (!empty && snap.GpuDevices.Length > 0)
        {
            for (int i = 0; i < snap.GpuDevices.Length; i++)
            {
                var g = snap.GpuDevices[i];
                string? subKey = i == 0 ? null : g.Id;
                var series = store.DeviceHistory.GetSeries("gpu:" + g.Id, 0, 60_000, out long[] sampleTimes);
                var deviceScroll = ScrollFor(sampleTimes, store.IntervalMs.Value, ticker.Active);
                bool isActive = current == 5 && (i == 0 ? subDevice is null : string.Equals(subDevice, g.Id, StringComparison.Ordinal));
                string id = i == 0 ? "perf-device-5" : "perf-gpu-" + i;
                AddButton(id, g.Name, string.IsNullOrWhiteSpace(g.Detail) ? Loc.T("显卡") : g.Detail, series, 100f, palette.Gpu, "gpu",
                    isActive, () => store.SelectPerformanceDevice(5, subKey), 5 + i, meta: HardwareFormat.GpuDeviceStatus(g), deviceScroll: deviceScroll);
            }
        }
        else
        {
            AddButton("perf-device-5", "GPU", empty ? "—" : Loc.T("不可用"), snap.GpuAvailable ? frame.Gpu : [], 100f, palette.Gpu, "gpu", active(5), () => store.SelectPerformanceDevice(5), 5,
                meta: empty || !snap.GpuAvailable ? "—" : HardwareFormat.GpuDeviceStatus(new GpuDeviceSample("primary", "GPU", hardware.GpuName, snap.GpuPercent, snap.GpuDedicatedBytes, snap.GpuSharedBytes, snap.GpuTemperatureC, snap.GpuPowerWatts, default, hardware.GpuMemoryBytes, hardware.Gpus.Length > 0 ? hardware.Gpus[0].SharedMemoryBytes : 0)));
        }
        return new Div { Class = (ClassValue)"perf-rail", Children = railChildren };
    }

    static string RailKind(int index) => index switch { 1 => "cpu", 2 => "memory", 3 => "disk", 4 => "net", _ => "gpu" };

    Node BuildDetail(AwamStore store, MonitorSnapshot snap, HistoryFrame frame, int device, string? subDevice, ChartPalette palette, ChartMotionTicker ticker, ChartScroll scroll)
    {
        bool empty = snap.IsEmpty;
        if (empty || device != 1) SetPlotCount(0);
        if (empty || device != 1 || store.PerformanceShowCores.Value || !ticker.Active) _total.Raster?.ReleaseBuffer();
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
                bool classic = store.PerformanceClassic.Value;
                bool showCores = classic || store.PerformanceShowCores.Value;
                int coreCount = Math.Min(snap.CpuPerCore.Length, 64);
                int selected = _selectedCore.Value;
                bool single = !classic && showCores && selected >= 0 && selected < coreCount;
                string title = single ? Loc.F("核心 {0}", selected) : "CPU";
                var card = new Div { Class = (ClassValue)"card perf-card perf-device" };
                var titleChildren = new NodeList();
                if (single)
                {
                    titleChildren.Add(Ui.IconTextButton("perf-core-back", UiIcons.ArrowLeft, Loc.T("返回每个核心"),
                        _ => { _selectedCore.Value = -1; }, "btn sm ghost", iconSize: "12px"));
                }
                titleChildren.Add(new Text(title) { Class = (ClassValue)"perf-device-title" });
                titleChildren.Add(new Div
                {
                    Class = (ClassValue)"seg",
                    Children =
                    [
                        Ui.Button("perf-cpu-cores", Loc.T("每个核心"), _ => { _selectedCore.Value = -1; store.PerformanceShowCores.Value = true; }, showCores && !single ? "seg-btn is-active" : "seg-btn"),
                        Ui.Button("perf-cpu-total", Loc.T("总体"), _ => store.PerformanceShowCores.Value = false, showCores ? "seg-btn" : "seg-btn is-active"),
                    ],
                });
                titleChildren.Add(new Div { Class = (ClassValue)"spacer" });
                titleChildren.Add(new Text(Loc.T(hardware.CpuName)) { Class = (ClassValue)"perf-model" });
                card.Children.Add(new Div
                {
                    Class = (ClassValue)"perf-title-row",
                    Children = titleChildren,
                });
                if (showCores && coreCount > 0)
                    scroll = scroll with { SampleTimes = store.CoreHistory.GetSampleTimes() };
                SetPlotCount(showCores && !single ? coreCount : 0);
                if (classic)
                {
                    // Windows Task Manager layout: the total utilization graph stays primary, with the
                    // compact per-core grid underneath before the basic information block.
                    card.Children.Add(new Div
                    {
                        Class = (ClassValue)"perf-chart-wrap classic-main-chart",
                        Children = [ChartRenderer.InteractiveChart([new ChartSeries("CPU", frame.Cpu, palette.Cpu)], 100f, palette,
                            strokeWidth: 1.4f, grid: true, smooth: true, endDots: false, className: "chart-main chart-h240", ticker: ticker, scroll: scroll, cache: _total)],
                    });
                }
                if (_plots.Length > 0)
                {
                    int columns = Math.Min(coreCount, _columns.Value);
                    Root?.RequestAfterLayout(_measure ??= MeasureGrid);
                    var grid = new Div { Class = (ClassValue)"cores-grid", Ref = _grid, Style = CoreGridStyle(columns) };
                    for (int i = 0; i < coreCount; i++)
                    {
                        int coreIndex = i;
                        var series = store.CoreHistory.GetSeries(coreIndex);
                        var plot = _plots[coreIndex];
                        var coreChart = new DrawingSurface
                        {
                            Class = (ClassValue)"core-spark",
                            Draw = ctx => ChartRenderer.DrawSparkline(ctx.DrawingContext, ctx.ContentBox, series, palette.Cpu, 100f,
                                palette.Grid, palette.GridStrong, 0f, plot, scroll, ctx.Scale, endMarker: !classic),
                        };
                        grid.Children.Add(new Div
                        {
                            Id = "perf-core-" + coreIndex,
                            OnClick = classic ? null : _ => _selectedCore.Value = coreIndex,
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
                    card.Children.Add(new Div { Class = (ClassValue)"cores-viewport", Children = [grid] });
                }
                else if (!classic)
                {
                    card.Children.Add(new Div
                    {
                        Class = (ClassValue)"perf-chart-wrap",
                        Children = [ChartRenderer.InteractiveChart([new ChartSeries(title, single ? store.CoreHistory.GetSeries(selected) : frame.Cpu, palette.Cpu)], 100f, palette, strokeWidth: 2f, grid: true, smooth: true, endDots: true, className: "chart-main chart-h240", ticker: ticker, scroll: scroll,
                            cache: single ? null : _total)],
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
                        (Loc.T("速度"), snap.CpuFrequencyMHz <= 0 ? "—" : $"{snap.CpuFrequencyMHz / 1000.0:0.00}", snap.CpuFrequencyMHz <= 0 ? "" : "GHz"),
                        (Loc.T("进程"), Formatting.Count(snap.TotalProcesses), ""),
                        (Loc.T("线程"), Formatting.Count(snap.TotalThreads), ""),
                        (Loc.T("句柄"), Formatting.Count(snap.TotalHandles), ""),
                        (Loc.T("正常运行时间"), Formatting.Uptime(TimeSpan.FromMilliseconds(Environment.TickCount64)), ""),
                    ],
                    [
                        (Loc.T("物理核心"), hardware.PhysicalCores > 0 ? hardware.PhysicalCores.ToString(System.Globalization.CultureInfo.InvariantCulture) : "—"),
                        (Loc.T("逻辑处理器"), Math.Max(1, snap.CpuPerCore.Length).ToString(System.Globalization.CultureInfo.InvariantCulture)),
                        (Loc.T("基准速度"), hardware.CpuBaseMHz > 0 ? $"{hardware.CpuBaseMHz / 1000.0:0.00} GHz" : "—"),
                        (Loc.T("架构"), hardware.Architecture),
                        (Loc.T("温度"), snap.CpuTemperatureC is { } cpuTemp ? $"{cpuTemp:0.#} °C" : "—"),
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
                        Ui.KV(Loc.T("规格"), HardwareFormat.MemorySpec(hardware)),
                        Ui.KV(Loc.T("频率"), hardware.MemorySpeedMTs > 0 ? $"{hardware.MemorySpeedMTs} MT/s" : "—"),
                        Ui.KV(Loc.T("插槽"), hardware.MemorySlotsTotal > 0 ? Loc.F("{0} / {1} 使用", hardware.MemorySlotsUsed, hardware.MemorySlotsTotal) : "—"),
                    ],
                };
                return new Fragment([card, composition]);
            }
            case 3:
            {
                if (subDevice is not null)
                {
                    for (int i = 0; i < snap.DiskDevices.Length; i++)
                    {
                        var d = snap.DiskDevices[i];
                        if (d.Id != subDevice) continue;
                        string key = "disk:" + d.Id;
                        var subReadSeries = store.DeviceHistory.GetSeries(key, 0, 60_000, out long[] sampleTimes);
                        var subWriteSeries = store.DeviceHistory.GetSeries(key, 1, 60_000, out _);
                        var subScroll = ScrollFor(sampleTimes, store.IntervalMs.Value, ticker.Active);
                        float subMax = ChartRenderer.NiceMax(Math.Max(MaxOf(subReadSeries), MaxOf(subWriteSeries)), 1f);
                        var subLegend = new NodeList
                        {
                            new Div { Class = (ClassValue)"legend-item", Children = [new Div { Class = (ClassValue)"legend-dot disk" }, new Text(Loc.T("读取速率"))] },
                            new Div { Class = (ClassValue)"legend-item", Children = [new Div { Class = (ClassValue)"legend-dot send" }, new Text(Loc.T("写入速率"))] },
                        };
                        var diskRate = Formatting.StatRate(d.ReadBytesPerSec + d.WriteBytesPerSec);
                        return DetailCard(
                            Loc.T("总吞吐量"), diskRate.Value, diskRate.Unit, d.Name,
                            Loc.F("最近 60 秒 · 读 {0} · 写 {1}", Formatting.Rate(d.ReadBytesPerSec), Formatting.Rate(d.WriteBytesPerSec)),
                            [
                                (Loc.T("活动时间"), Formatting.Percent(d.ActivePercent)),
                                (Loc.T("读取速率"), Formatting.Rate(d.ReadBytesPerSec)),
                                (Loc.T("写入速率"), Formatting.Rate(d.WriteBytesPerSec)),
                                (Loc.T("设备"), string.IsNullOrWhiteSpace(d.Detail) ? d.Name : d.Detail),
                            ],
                            [new ChartSeries(Loc.T("读取"), subReadSeries, palette.Disk), new ChartSeries(Loc.T("写入"), subWriteSeries, palette.Net)],
                            subMax, palette, subLegend, "chart-h200", ticker, subScroll);
                    }
                }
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
                            new Text(Loc.T("类型")) { Class = (ClassValue)"col-mid" },
                            new Text(Loc.T("文件系统")) { Class = (ClassValue)"col-narrow" },
                            new Text(Loc.T("容量")) { Class = (ClassValue)"col-mid" },
                            new Text(Loc.T("盘符")) { Class = (ClassValue)"col-narrow" },
                        ],
                    });
                    for (int i = 0; i < hardware.Disks.Length; i++)
                    {
                        var d = hardware.Disks[i];
                        string storageType = HardwareFormat.StorageTypeLabel(d);
                        list.Children.Add(new Div
                        {
                            Class = (ClassValue)"list-row",
                            Children =
                            [
                                new Text(d.Name) { Class = (ClassValue)"col-name strong-text" },
                                new Text(string.IsNullOrWhiteSpace(d.Label) ? "—" : d.Label) { Class = (ClassValue)"col-mid" },
                                new Text(storageType.Length > 0 ? storageType : "—") { Class = (ClassValue)"col-mid" },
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
                if (subDevice is not null)
                {
                    for (int i = 0; i < snap.NetworkDevices.Length; i++)
                    {
                        var n = snap.NetworkDevices[i];
                        if (n.Id != subDevice) continue;
                        string key = "net:" + n.Id;
                        var subRecvSeries = store.DeviceHistory.GetSeries(key, 0, 60_000, out long[] sampleTimes);
                        var subSendSeries = store.DeviceHistory.GetSeries(key, 1, 60_000, out _);
                        var subScroll = ScrollFor(sampleTimes, store.IntervalMs.Value, ticker.Active);
                        float subMax = ChartRenderer.NiceMax(Math.Max(MaxOf(subRecvSeries), MaxOf(subSendSeries)), 1f);
                        var subLegend = new NodeList
                        {
                            new Div { Class = (ClassValue)"legend-item", Children = [new Div { Class = (ClassValue)"legend-dot net" }, new Text(Loc.T("接收速率"))] },
                            new Div { Class = (ClassValue)"legend-item", Children = [new Div { Class = (ClassValue)"legend-dot send" }, new Text(Loc.T("发送速率"))] },
                        };
                        string link = "—", address = "—";
                        for (int a = 0; a < hardware.Adapters.Length; a++)
                        {
                            var adapter = hardware.Adapters[a];
                            if (!string.Equals(adapter.Description, n.Detail, StringComparison.OrdinalIgnoreCase) &&
                                !string.Equals(adapter.Name, n.Name, StringComparison.OrdinalIgnoreCase)) continue;
                            link = Formatting.BitRate(adapter.LinkSpeedBps);
                            address = adapter.Addresses;
                            break;
                        }
                        var netRate = Formatting.StatRate(n.RecvBytesPerSec + n.SendBytesPerSec);
                        return DetailCard(
                            Loc.T("当前吞吐量"), netRate.Value, netRate.Unit, n.Name,
                            Loc.F("最近 60 秒 · 接收 {0} · 发送 {1}", Formatting.Rate(n.RecvBytesPerSec), Formatting.Rate(n.SendBytesPerSec)),
                            [
                                (Loc.T("接收速率"), Formatting.Rate(n.RecvBytesPerSec)),
                                (Loc.T("发送速率"), Formatting.Rate(n.SendBytesPerSec)),
                                (Loc.T("链路速度"), link),
                                (Loc.T("地址"), address),
                            ],
                            [new ChartSeries(Loc.T("接收"), subRecvSeries, palette.Net), new ChartSeries(Loc.T("发送"), subSendSeries, palette.Disk)],
                            subMax, palette, subLegend, "chart-h200", ticker, subScroll);
                    }
                }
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
                if (!snap.GpuAvailable && snap.GpuDevices.Length == 0)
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
                GpuDeviceSample? selectedGpu = null;
                if (subDevice is not null)
                {
                    for (int i = 0; i < snap.GpuDevices.Length; i++)
                    {
                        if (snap.GpuDevices[i].Id == subDevice) { selectedGpu = snap.GpuDevices[i]; break; }
                    }
                }
                selectedGpu ??= snap.GpuDevices.Length > 0 ? snap.GpuDevices[0] : null;
                GpuDeviceSample selectedGpuValue = selectedGpu ?? new GpuDeviceSample(
                    "primary", "GPU", hardware.GpuName, snap.GpuPercent, snap.GpuDedicatedBytes, snap.GpuSharedBytes,
                    snap.GpuTemperatureC, snap.GpuPowerWatts, default, hardware.GpuMemoryBytes,
                    hardware.Gpus.Length > 0 ? hardware.Gpus[0].SharedMemoryBytes : 0);
                return BuildGpuDetail(store, snap, frame, hardware, selectedGpuValue, palette, ticker);
            }
        }
    }

    static GpuHardwareInfo? FindGpuHardware(HardwareInfo hardware, GpuDeviceSample gpu)
    {
        var gpus = hardware.Gpus;
        for (int i = 0; i < gpus.Length; i++)
        {
            if (!string.IsNullOrEmpty(gpu.Detail) && string.Equals(gpus[i].Name, gpu.Detail, StringComparison.OrdinalIgnoreCase))
                return gpus[i];
            if (gpu.Id.Length == 20 && gpu.Id.StartsWith("gpu:", StringComparison.Ordinal) && gpus[i].Luid != 0 &&
                string.Equals(gpu.Id[4..], gpus[i].Luid.ToString("x16", System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase))
                return gpus[i];
        }
        return gpus.Length == 1 ? gpus[0] : null;
    }

    static string PairWithMax(long used, long total)
    {
        if (total <= 0) return Formatting.Bytes(used);
        return BytePair(Math.Max(0, used), Math.Max(0, total));
    }

    static string GpuEngineLabel(int selection) => selection switch
    {
        0 => Loc.T("总体"),
        1 => "3D",
        2 => "Copy",
        3 => Loc.T("视频解码"),
        4 => Loc.T("视频编码"),
        5 => Loc.T("视频处理"),
        6 => Loc.T("计算"),
        7 => Loc.T("叠加"),
        _ => Loc.T("其他"),
    };

    static Node BuildGpuStats(GpuDeviceSample gpu, GpuHardwareInfo? hw, double utilizationPercent,
        long dedicatedUsed, long sharedUsed, long dedicatedTotal, long sharedTotal)
    {
        var grid = new Div { Class = (ClassValue)"gpu-stats-grid" };
        void Add(string label, string value) => grid.Children.Add(new Div
        {
            Class = (ClassValue)"gpu-stat",
            Children =
            [
                new Text(label) { Class = (ClassValue)"gpu-stat-label" },
                new Text(value) { Class = (ClassValue)"gpu-stat-value" },
            ],
        });
        long usedTotal = dedicatedUsed > long.MaxValue - sharedUsed ? long.MaxValue : Math.Max(0, dedicatedUsed) + Math.Max(0, sharedUsed);
        long maxTotal = dedicatedTotal > long.MaxValue - sharedTotal ? long.MaxValue : Math.Max(0, dedicatedTotal) + Math.Max(0, sharedTotal);
        Add(Loc.T("利用率"), Formatting.PercentWhole(utilizationPercent));
        Add(Loc.T("温度"), gpu.TemperatureC is { } temp ? $"{temp:0} °C" : "—");
        Add(Loc.T("功率"), gpu.PowerWatts is { } watts ? $"{watts:0.#} W" : "—");
        Add(Loc.T("专用 GPU 内存"), PairWithMax(dedicatedUsed, dedicatedTotal));
        Add(Loc.T("共享 GPU 内存"), PairWithMax(sharedUsed, sharedTotal));
        Add(Loc.T("GPU 内存"), PairWithMax(usedTotal, maxTotal));
        Add(Loc.T("显存频率"), gpu.MemoryClockMHz is { } clock ? $"{clock:0} MHz" : "—");
        Add(Loc.T("风扇转速"), gpu.FanRpm is { } rpm ? $"{rpm:0} RPM" : "—");
        Add(Loc.T("驱动版本"), string.IsNullOrEmpty(hw?.DriverVersion) ? "—" : hw.DriverVersion);
        Add(Loc.T("驱动日期"), string.IsNullOrEmpty(hw?.DriverDate) ? "—" : hw.DriverDate);
        Add(Loc.T("DirectX 版本"), string.IsNullOrEmpty(hw?.DirectXVersion) ? "—" : hw.DirectXVersion);
        Add(Loc.T("物理位置"), hw is { HasPciLocation: true }
            ? Loc.F("PCI 总线 {0}、设备 {1}、功能 {2}", hw.BusNumber, hw.DeviceNumber, hw.FunctionNumber)
            : "—");
        Add(Loc.T("为硬件保留的内存"), hw is { HardwareReservedBytes: > 0 } ? Formatting.Bytes(hw.HardwareReservedBytes) : "—");
        return grid;
    }

    Node BuildGpuEngineMenu(GpuDeviceSample gpu, int selected)
    {
        var panel = new Div { Class = (ClassValue)"gpu-engine-menu" };
        panel.Children.Add(new Text(Loc.T("选择 GPU 图表")) { Class = (ClassValue)"gpu-engine-menu-title" });
        for (int i = 0; i <= GpuEngineValues.Count; i++)
        {
            int choice = i;
            double percent = choice == 0 ? gpu.UtilizationPercent : gpu.Engines[choice - 1];
            var item = new Div
            {
                Id = "perf-gpu-engine-" + choice.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Class = (ClassValue)(choice == selected ? "gpu-engine-option is-active" : "gpu-engine-option"),
                OnClick = _ =>
                {
                    _gpuEngine.Value = choice;
                    _gpuEngineMenu.Value = false;
                },
                Children =
                [
                    new Text(GpuEngineLabel(choice)) { Class = (ClassValue)"gpu-engine-option-label" },
                    new Text(Formatting.PercentWhole(percent)) { Class = (ClassValue)"gpu-engine-option-value" },
                ],
            };
            item.Attributes["role"] = "menuitem";
            item.Attributes["data-gpu-engine"] = choice.ToString(System.Globalization.CultureInfo.InvariantCulture);
            panel.Children.Add(item);
        }
        return panel;
    }

    Node BuildGpuDetail(AwamStore store, MonitorSnapshot snap, HistoryFrame frame, HardwareInfo hardware,
        GpuDeviceSample gpu, ChartPalette palette, ChartMotionTicker ticker)
    {
        var hw = FindGpuHardware(hardware, gpu);
        long dedicatedUsed = gpu.DedicatedBytes;
        long sharedUsed = gpu.SharedBytes;
        long dedicatedTotal = hw is { MemoryBytes: > 0 } ? hw.MemoryBytes : gpu.DedicatedTotalBytes;
        long sharedTotal = hw is { SharedMemoryBytes: > 0 } ? hw.SharedMemoryBytes : gpu.SharedTotalBytes;
        string gpuKey = "gpu:" + gpu.Id;
        string gpuModel = !string.IsNullOrEmpty(gpu.Detail) ? gpu.Detail : hardware.GpuName;
        if (store.PerformanceClassic.Value)
            return BuildClassicGpu(store, snap, hardware, gpu, hw, gpuKey, gpuModel, dedicatedUsed, sharedUsed, dedicatedTotal, sharedTotal, palette, ticker);

        int selection = Math.Clamp(_gpuEngine.Value, 0, GpuEngineValues.Count);
        bool overall = selection == 0;
        int engineSlot = selection - 1;
        string chartLabel = GpuEngineLabel(selection);
        double selectedPercent = overall ? gpu.UtilizationPercent : gpu.Engines[engineSlot];
        float[] series = overall
            ? store.DeviceHistory.GetSeries(gpuKey, 0, 60_000, out long[] sampleTimes)
            : store.DeviceHistory.GetGpuEngineSeries(gpuKey, engineSlot, 60_000, out sampleTimes);
        if (series.Length == 0)
        {
            series = [(float)Math.Clamp(selectedPercent, 0, 100)];
            sampleTimes = [snap.Timestamp.ToUnixTimeMilliseconds()];
        }
        var chartScroll = ScrollFor(sampleTimes, store.IntervalMs.Value, ticker.Active);

        var card = new Div { Class = (ClassValue)"card perf-card perf-device" };
        var titleChildren = new NodeList
        {
            new Text(gpu.Name) { Class = (ClassValue)"perf-device-title" },
            new Div
            {
                Class = (ClassValue)"gpu-chart-picker",
                Children =
                [
                    Ui.Button("perf-gpu-engine-toggle", chartLabel + " ▾", _ => _gpuEngineMenu.Value = !_gpuEngineMenu.Value,
                        "btn sm gpu-engine-toggle", tooltip: Loc.T("选择 GPU 图表")),
                ],
            },
            new Div { Class = (ClassValue)"spacer" },
            new Text(Loc.F("最近 60 秒 · {0}", gpuModel)) { Class = (ClassValue)"perf-model" },
        };
        card.Children.Add(new Div { Class = (ClassValue)"perf-title-row", Children = titleChildren });
        if (_gpuEngineMenu.Value) card.Children.Add(BuildGpuEngineMenu(gpu, selection));
        card.Children.Add(new Div
        {
            Class = (ClassValue)"perf-chart-wrap",
            Children =
            [
                ChartRenderer.InteractiveChart([new ChartSeries(chartLabel, series, palette.Gpu)], 100f, palette,
                    strokeWidth: 2f, grid: true, smooth: true, endDots: true, className: "chart-main chart-h240",
                    ticker: ticker, scroll: chartScroll, cache: _gpuPlot),
            ],
        });
        card.Children.Add(BuildGpuStats(gpu, hw, selectedPercent, dedicatedUsed, sharedUsed, dedicatedTotal, sharedTotal));
        return card;
    }

    Node BuildClassicGpu(AwamStore store, MonitorSnapshot snap, HardwareInfo hardware, GpuDeviceSample gpu,
        GpuHardwareInfo? hw, string gpuKey, string gpuModel, long dedicatedUsed, long sharedUsed,
        long dedicatedTotal, long sharedTotal, ChartPalette palette, ChartMotionTicker ticker)
    {
        long timestampMs = snap.Timestamp.ToUnixTimeMilliseconds();
        var card = new Div { Class = (ClassValue)"card perf-card perf-device gpu-classic-card" };
        card.Children.Add(new Div
        {
            Class = (ClassValue)"perf-title-row",
            Children =
            [
                new Text("GPU") { Class = (ClassValue)"perf-device-title" },
                new Div { Class = (ClassValue)"spacer" },
                new Text(gpuModel) { Class = (ClassValue)"perf-model" },
            ],
        });

        var activeEngines = new List<int>(GpuEngineValues.Count);
        var engineSeries = new float[GpuEngineValues.Count][];
        var engineTimes = new long[GpuEngineValues.Count][];
        for (int slot = 0; slot < GpuEngineValues.Count; slot++)
        {
            engineSeries[slot] = store.DeviceHistory.GetGpuEngineSeries(gpuKey, slot, 60_000, out engineTimes[slot]);
            if (gpu.Engines[slot] > 0.01f || MaxOf(engineSeries[slot]) > 0.01f) activeEngines.Add(slot);
        }
        if (activeEngines.Count == 0)
        {
            activeEngines.Add(0);
            activeEngines.Add(1);
            activeEngines.Add(2);
            activeEngines.Add(4);
        }
        var engineGrid = new Div { Class = (ClassValue)"classic-gpu-engine-grid" };
        foreach (int slot in activeEngines)
        {
            float current = gpu.Engines[slot];
            float[] values = engineSeries[slot];
            long[] times = engineTimes[slot];
            if (values.Length == 0)
            {
                values = [current, current];
                times = [timestampMs - 1000, timestampMs];
            }
            string label = GpuEngineLabel(slot + 1);
            engineGrid.Children.Add(new Div
            {
                Class = (ClassValue)"classic-engine-cell",
                Children =
                [
                    new Div
                    {
                        Class = (ClassValue)"classic-engine-head",
                        Children =
                        [
                            new Text(label),
                            new Text(Formatting.PercentWhole(gpu.Engines[slot])) { Class = (ClassValue)"classic-engine-value" },
                        ],
                    },
                    ChartRenderer.InteractiveChart([new ChartSeries(label, values, palette.Gpu)], 100f, palette,
                        strokeWidth: 1.4f, grid: true, smooth: true, endDots: false, className: "classic-engine-chart",
                        ticker: ticker, scroll: ScrollFor(times, store.IntervalMs.Value, ticker.Active), cache: _enginePlots[slot]),
                ],
            });
        }
        card.Children.Add(engineGrid);

        bool useShared = hw is { IsDiscrete: false } || (hw is null && dedicatedTotal <= 0);
        int memoryChannel = useShared ? 4 : 3;
        long memoryUsed = useShared ? sharedUsed : dedicatedUsed;
        long memoryTotal = useShared ? sharedTotal : dedicatedTotal;
        if (memoryTotal <= 0 && dedicatedTotal > 0)
        {
            useShared = false;
            memoryChannel = 3;
            memoryUsed = dedicatedUsed;
            memoryTotal = dedicatedTotal;
        }
        float[] memorySeries = store.DeviceHistory.GetSeries(gpuKey, memoryChannel, 60_000, out long[] memoryTimes);
        if (memorySeries.Length == 0)
        {
            memorySeries = [(float)(memoryUsed / 1048576.0), (float)(memoryUsed / 1048576.0)];
            memoryTimes = [timestampMs - 1000, timestampMs];
        }
        float memoryMax = memoryTotal > 0 ? (float)(memoryTotal / 1048576.0) : ChartRenderer.NiceMax(MaxOf(memorySeries), 1f);
        string memoryLabel = useShared ? Loc.T("共享 GPU 内存使用量") : Loc.T("专用 GPU 内存使用量");
        card.Children.Add(new Div
        {
            Class = (ClassValue)"classic-memory-section",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"classic-engine-head",
                    Children =
                    [
                        new Text(memoryLabel),
                        new Text(PairWithMax(memoryUsed, memoryTotal)) { Class = (ClassValue)"classic-engine-value" },
                    ],
                },
                ChartRenderer.InteractiveChart([new ChartSeries(memoryLabel, memorySeries, palette.Gpu)], Math.Max(1f, memoryMax), palette,
                    strokeWidth: 1.4f, grid: true, smooth: true, endDots: false, className: "classic-memory-chart",
                    ticker: ticker, scroll: ScrollFor(memoryTimes, store.IntervalMs.Value, ticker.Active), cache: _gpuPlot),
            ],
        });
        card.Children.Add(BuildClassicGpuStats(gpu, hw, gpu.UtilizationPercent, dedicatedUsed, sharedUsed, dedicatedTotal, sharedTotal));
        return card;
    }

    static Node BuildClassicGpuStats(GpuDeviceSample gpu, GpuHardwareInfo? hw, double utilizationPercent,
        long dedicatedUsed, long sharedUsed, long dedicatedTotal, long sharedTotal)
    {
        var block = new Div { Class = (ClassValue)"classic-gpu-stats" };
        NodeList BigColumn(out Node col)
        {
            var list = new NodeList();
            col = new Div { Class = (ClassValue)"classic-gpu-stat-col", Children = list };
            return list;
        }
        void Big(NodeList column, string label, string value) => column.Add(new Div
        {
            Class = (ClassValue)"classic-gpu-stat",
            Children =
            [
                new Text(label) { Class = (ClassValue)"gpu-stat-label" },
                new Text(value) { Class = (ClassValue)"gpu-stat-value" },
            ],
        });

        // Task Manager keeps the live headline numbers in two columns, with quiet spec rows beside them.
        var primary = BigColumn(out var primaryCol);
        Big(primary, Loc.T("利用率"), Formatting.PercentWhole(utilizationPercent));
        Big(primary, Loc.T("专用 GPU 内存"), PairWithMax(dedicatedUsed, dedicatedTotal));
        Big(primary, Loc.T("温度"), gpu.TemperatureC is { } temp ? $"{temp:0} °C" : "—");

        var memory = BigColumn(out var memoryCol);
        Big(memory, Loc.T("共享 GPU 内存"), PairWithMax(sharedUsed, sharedTotal));
        long usedTotal = dedicatedUsed > long.MaxValue - sharedUsed ? long.MaxValue : Math.Max(0, dedicatedUsed) + Math.Max(0, sharedUsed);
        long maxTotal = dedicatedTotal > long.MaxValue - sharedTotal ? long.MaxValue : Math.Max(0, dedicatedTotal) + Math.Max(0, sharedTotal);
        Big(memory, Loc.T("GPU 内存"), PairWithMax(usedTotal, maxTotal));
        Big(memory, Loc.T("功率"), gpu.PowerWatts is { } watts ? $"{watts:0.#} W" : "—");

        var spec = new Div { Class = (ClassValue)"classic-gpu-specs" };
        void Spec(string label, string value) => spec.Children.Add(new Div
        {
            Class = (ClassValue)"classic-gpu-spec-row",
            Children =
            [
                new Text(label) { Class = (ClassValue)"classic-gpu-spec-label" },
                new Text(value) { Class = (ClassValue)"classic-gpu-spec-value" },
            ],
        });
        Spec(Loc.T("驱动版本"), string.IsNullOrEmpty(hw?.DriverVersion) ? "—" : hw.DriverVersion);
        Spec(Loc.T("驱动日期"), string.IsNullOrEmpty(hw?.DriverDate) ? "—" : hw.DriverDate);
        Spec(Loc.T("DirectX 版本"), string.IsNullOrEmpty(hw?.DirectXVersion) ? "—" : hw.DirectXVersion);
        Spec(Loc.T("物理位置"), hw is { HasPciLocation: true }
            ? Loc.F("PCI 总线 {0}、设备 {1}、功能 {2}", hw.BusNumber, hw.DeviceNumber, hw.FunctionNumber)
            : "—");
        Spec(Loc.T("显存频率"), gpu.MemoryClockMHz is { } clock ? $"{clock:0} MHz" : "—");
        Spec(Loc.T("风扇转速"), gpu.FanRpm is { } rpm ? $"{rpm:0} RPM" : "—");
        Spec(Loc.T("为硬件保留的内存"), hw is { HardwareReservedBytes: > 0 } ? Formatting.Bytes(hw.HardwareReservedBytes) : "—");

        block.Children.Add(primaryCol);
        block.Children.Add(memoryCol);
        block.Children.Add(spec);
        return block;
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
