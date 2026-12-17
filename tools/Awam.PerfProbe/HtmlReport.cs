using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Awam.PerfProbe;

internal static class HtmlReport
{
    internal sealed class RunMetrics
    {
        public double StartupMs;
        public int Samples;
        public int PipeSnapshots;
        public double AppCpuMed;
        public double SampleMsMed;
        public double SampleMsP95;
        public double TreeCpuMed;
        public double TreeCpuMax;
        public double PrivateMedMiB;
        public double PrivateLastMiB;
        public double WsMedMiB;
        public double WsLastMiB;
        public int ThreadsMax;
        public int HandlesMax;
        public double SysBusyMed;
        public double AvailMedMiB;
        public double TreeGpuMed;
        public double TreeGpuMax;
        public bool WgcAvailable;
        public bool WgcDiffAvailable;
        public int WgcFrames;
        public int WgcChangedFrames;
        public double WgcFps;
        public double WgcIntervalP50;
        public double WgcIntervalP95;
        public double WgcIntervalP99;
        public double WgcChangedFps;
        public double WgcChangedIntervalP50;
        public double WgcChangedIntervalP95;
        public double WgcChangedIntervalP99;
        public double WgcFirstFrameMs;
        public string WindowTitle = "";
        public int WindowSamples;
        public int WindowVisibleSamples;
        public int WindowForegroundSamples;
        public int WindowWidth;
        public int WindowHeight;
        public int Frames;
        public int RenderedFrames;
        public long DroppedMax;
        public double Fps;
        public double FrameIntervalP50;
        public double FrameIntervalP95;
        public double FrameIntervalP99;
        public double FrameIntervalMax;
        public double FrameTotalP50;
        public double FrameTotalP95;
        public double FrameBuildP95;
        public double FrameRasterP95;
        public double FramePaintP95;
        public int NavAckCount;
        public int NavRenderedCount;
        public int NavTimedOut;
        public double NavDispatchP50;
        public double NavDispatchP95;
        public double NavRenderP50;
        public double NavRenderP95;
        public double NavTotalP50;
        public double NavTotalP95;
    }

    public static RunMetrics Compute(RunResult run)
    {
        var sys = run.SystemSamples;
        var treeCpu = sys.Select(s => s.ProcessTree.Sum(p => p.CpuPercent)).ToArray();
        var priv = sys.Select(s => s.ProcessTree.Sum(p => (double)p.PrivateBytes) / 1048576.0).ToArray();
        var ws = sys.Select(s => s.ProcessTree.Sum(p => (double)p.WorkingSetBytes) / 1048576.0).ToArray();
        var treeGpu = sys.Select(s => s.ProcessTree.Length > 0 ? s.ProcessTree.Max(p => p.GpuPercent) : 0).ToArray();
        var visibleFrames = run.Frames.Where(f => f.Visible).OrderBy(f => f.Number).ToList();
        var intervals = new List<double>();
        for (int i = 1; i < visibleFrames.Count; i++) intervals.Add(Math.Max(0, (visibleFrames[i].TimestampUtc - visibleFrames[i - 1].TimestampUtc).TotalMilliseconds));
        double frameSpanSec = visibleFrames.Count > 1 ? (visibleFrames[^1].TimestampUtc - visibleFrames[0].TimestampUtc).TotalSeconds : 0;
        var navs = run.NavigationAcks;
        var appliedNavs = navs.Where(n => !n.TimedOut).ToList();
        var renderedNavs = navs.Where(n => n.Rendered && !n.TimedOut).ToList();
        var wgcFrames = run.WgcFrames.OrderBy(f => f.RelativeMs).ToList();
        var wgcIntervals = new List<double>();
        for (int i = 1; i < wgcFrames.Count; i++) wgcIntervals.Add(Math.Max(0, wgcFrames[i].RelativeMs - wgcFrames[i - 1].RelativeMs));
        double wgcSpanSec = wgcFrames.Count > 1 ? (wgcFrames[^1].RelativeMs - wgcFrames[0].RelativeMs) / 1000.0 : 0;
        var wgcChangedFrames = wgcFrames.Where(f => f.DiffAvailable && f.Changed).ToList();
        var wgcChangedIntervals = new List<double>();
        for (int i = 1; i < wgcChangedFrames.Count; i++) wgcChangedIntervals.Add(Math.Max(0, wgcChangedFrames[i].RelativeMs - wgcChangedFrames[i - 1].RelativeMs));
        double wgcChangedSpanSec = wgcChangedFrames.Count > 1 ? (wgcChangedFrames[^1].RelativeMs - wgcChangedFrames[0].RelativeMs) / 1000.0 : 0;
        var lastTree = sys.Count > 0 ? sys[^1].ProcessTree : run.Metrics;
        return new RunMetrics
        {
            StartupMs = run.StartupMs,
            Samples = run.Samples.Count,
            PipeSnapshots = run.PipeSnapshots,
            AppCpuMed = Median(run.Samples.Select(s => s.CpuPercent)) ?? 0,
            SampleMsMed = Median(run.Samples.Select(s => s.SampleDurationMs)) ?? 0,
            SampleMsP95 = Percentile(run.Samples.Select(s => s.SampleDurationMs), 0.95) ?? 0,
            TreeCpuMed = Median(treeCpu) ?? 0,
            TreeCpuMax = treeCpu.Length > 0 ? treeCpu.Max() : 0,
            PrivateMedMiB = Median(priv) ?? 0,
            PrivateLastMiB = lastTree.Sum(p => p.PrivateBytes) / 1048576.0,
            WsMedMiB = Median(ws) ?? 0,
            WsLastMiB = lastTree.Sum(p => p.WorkingSetBytes) / 1048576.0,
            ThreadsMax = sys.Count > 0 ? sys.Max(s => s.ThreadCount) : (run.Metrics.Length > 0 ? run.Metrics.Sum(p => p.ThreadCount) : 0),
            HandlesMax = sys.Count > 0 ? sys.Max(s => s.HandleCount) : (run.Metrics.Length > 0 ? run.Metrics.Sum(p => p.HandleCount) : 0),
            SysBusyMed = Median(sys.Select(s => s.BusyPercent)) ?? 0,
            AvailMedMiB = Median(sys.Select(s => (double)s.AvailableMemoryBytes / 1048576.0)) ?? 0,
            TreeGpuMed = Median(treeGpu) ?? 0,
            TreeGpuMax = treeGpu.Length > 0 ? treeGpu.Max() : 0,
            WgcAvailable = run.WgcAvailable,
            WgcDiffAvailable = wgcFrames.Any(f => f.DiffAvailable),
            WgcFrames = wgcFrames.Count,
            WgcChangedFrames = wgcChangedFrames.Count,
            WgcFps = wgcSpanSec > 0.001 ? (wgcFrames.Count - 1) / wgcSpanSec : 0,
            WgcIntervalP50 = Median(wgcIntervals) ?? 0,
            WgcIntervalP95 = Percentile(wgcIntervals, 0.95) ?? 0,
            WgcIntervalP99 = Percentile(wgcIntervals, 0.99) ?? 0,
            WgcChangedFps = wgcChangedSpanSec > 0.001 ? (wgcChangedFrames.Count - 1) / wgcChangedSpanSec : 0,
            WgcChangedIntervalP50 = Median(wgcChangedIntervals) ?? 0,
            WgcChangedIntervalP95 = Percentile(wgcChangedIntervals, 0.95) ?? 0,
            WgcChangedIntervalP99 = Percentile(wgcChangedIntervals, 0.99) ?? 0,
            WgcFirstFrameMs = run.WgcFirstFrameMs,
            WindowTitle = sys.LastOrDefault(s => !string.IsNullOrEmpty(s.WindowTitle))?.WindowTitle ?? "",
            WindowSamples = sys.Count,
            WindowVisibleSamples = sys.Count(s => s.WindowVisible),
            WindowForegroundSamples = sys.Count(s => s.WindowForeground),
            WindowWidth = sys.LastOrDefault(s => s.WindowWidth > 0)?.WindowWidth ?? 0,
            WindowHeight = sys.LastOrDefault(s => s.WindowWidth > 0)?.WindowHeight ?? 0,
            Frames = visibleFrames.Count,
            RenderedFrames = visibleFrames.Count(f => f.Rendered),
            DroppedMax = visibleFrames.Count > 0 ? visibleFrames.Max(f => f.DroppedFrames) : 0,
            Fps = frameSpanSec > 0.001 ? visibleFrames.Count / frameSpanSec : 0,
            FrameIntervalP50 = Median(intervals) ?? 0,
            FrameIntervalP95 = Percentile(intervals, 0.95) ?? 0,
            FrameIntervalP99 = Percentile(intervals, 0.99) ?? 0,
            FrameIntervalMax = intervals.Count > 0 ? intervals.Max() : 0,
            FrameTotalP50 = Median(visibleFrames.Select(f => f.TotalMs)) ?? 0,
            FrameTotalP95 = Percentile(visibleFrames.Select(f => f.TotalMs), 0.95) ?? 0,
            FrameBuildP95 = Percentile(visibleFrames.Select(f => f.BuildMs), 0.95) ?? 0,
            FrameRasterP95 = Percentile(visibleFrames.Select(f => f.RasterMs), 0.95) ?? 0,
            FramePaintP95 = Percentile(visibleFrames.Select(f => f.PaintMs), 0.95) ?? 0,
            NavAckCount = appliedNavs.Count,
            NavRenderedCount = renderedNavs.Count,
            NavTimedOut = navs.Count(n => n.TimedOut),
            NavDispatchP50 = Median(appliedNavs.Select(n => n.DispatchMs)) ?? 0,
            NavDispatchP95 = Percentile(appliedNavs.Select(n => n.DispatchMs), 0.95) ?? 0,
            NavRenderP50 = Median(renderedNavs.Select(n => n.RenderMs)) ?? 0,
            NavRenderP95 = Percentile(renderedNavs.Select(n => n.RenderMs), 0.95) ?? 0,
            NavTotalP50 = Median(renderedNavs.Select(n => n.TotalMs)) ?? 0,
            NavTotalP95 = Percentile(renderedNavs.Select(n => n.TotalMs), 0.95) ?? 0,
        };
    }

    public static string Build(AggregateReport report)
    {
        var metrics = report.Runs.ToDictionary(r => r, Compute);
        string cards = BuildStressCard(report);
        string charts = BuildCharts(report, metrics);
        string table = BuildSummaryTable(report, metrics);
        string ab = report.Mode == "ab" ? BuildAbSection(report, metrics) : "";
        string missing = $"""
            <section class="card"><h2>口径、缺测与边界 / Metrics, missing items &amp; limits</h2>
            <div class="note" style="{(report.Wgc.Available ? "border-left-color:#10b981;background:#0f1b17;color:#cfe9df" : "")}"><b>外部 WGC 抓帧：{(report.Wgc.Available ? "已采集" : "本轮未采集/不可用")}。</b> {Esc(report.Wgc.Reason)}</div>
            <div class="note" style="margin-top:8px"><b>GPU 硬件执行级单帧耗时：缺测。</b> {Esc(report.GpuFrameCost.Reason)}</div>
            <div class="note" style="margin-top:8px"><b>逐进程 GPU engine counters：{(report.GpuCounters.Available ? "已采集" : "缺测")}。</b> {Esc(report.GpuCounters.Reason)}</div>
            <p class="muted">探针 v{esc(report.ProbeVersion)} 采集启动 wall time、AWAM 应用快照或外部目标进程树、CPU/GPU Engine/Private/WorkingSet/线程/句柄、系统 CPU/内存、外部窗口可见/前台状态；<code>--visible</code> 额外采集 AWAM 进程内 AwAUI 帧遥测（FPS、帧间隔 P50/P95/P99、Build/Paint/Layout/Raster/Total 工作耗时、DroppedFrames）与导航 ack 调度/渲染延迟；<code>Windows.Graphics.Capture</code> 对任意可见目标窗口（AWAM / external 任意 EXE 如 Argus）采集外部 WGC 帧与 SystemRelativeTime 间隔；<code>external</code> 模式支持无适配器同机配对。绝对数值受机器后台负载、OS/DPI、renderer、窗口尺寸与数据源影响；A/B 与跨应用对比为单机方向性结果，不构成统计显著性结论。</p></section>
            """;
        string json = JsonSerializer.Serialize(report, JsonOptions.Compact).Replace("</", "<\\/");
        string rows = table;
        return $$"""
            <!doctype html><html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Awam PerfProbe · {{esc(report.Mode)}}</title>
            <style>
            :root{--bg:#0b0e14;--panel:#10151d;--plot:#131922;--line:#242d39;--grid:#232c38;--ink:#dbe3ec;--muted:#8b98a8;--teal:#10b981;--orange:#f97316;--blue:#38bdf8}*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--ink);font:14px/1.6 "Segoe UI","Microsoft YaHei",sans-serif}.wrap{max-width:1220px;margin:auto;padding:24px}header,.card{background:var(--panel);border:1px solid var(--line);border-radius:12px;padding:18px;margin:14px 0}h1{margin:0 0 6px;font-size:28px}h2{font-size:17px;margin:0 0 12px}.muted{color:var(--muted)}table{width:100%;border-collapse:collapse;background:#0d1219;font-size:13px}th,td{text-align:left;padding:8px 9px;border-bottom:1px solid #222b36;vertical-align:top}th{background:#151c26;color:#aebbc9;font-size:12px}code,pre{background:#18202b;color:#c9d6e5;padding:2px 5px;border-radius:4px}pre{padding:12px;overflow:auto;max-height:420px}.note{border-left:3px solid var(--orange);background:#1d1914;color:#ecd6b8;padding:10px 12px;border-radius:6px}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(360px,1fr));gap:14px}.chart{background:var(--plot);border:1px solid var(--line);border-radius:10px;padding:10px}.legend{display:flex;gap:14px;font-size:12px;color:var(--muted);margin:2px 4px 6px}.dot{display:inline-block;width:9px;height:9px;border-radius:2px;margin-right:5px;vertical-align:middle}.pos{color:#34d399}.neg{color:#fb923c}
            </style></head><body><div class="wrap">
            <header><h1>Awam.PerfProbe</h1><div class="muted">模式：{{esc(report.Mode)}} · 探针 v{{esc(report.ProbeVersion)}} · UTC：{{esc(report.GeneratedAtUtc.ToString("O", CultureInfo.InvariantCulture))}} · 机器：{{esc(report.Machine)}} · OS：{{esc(report.OperatingSystem)}} · 逻辑处理器：{{report.ProcessorCount}}</div></header>
            {{cards}}
            <section class="card"><h2>柱状图 / Charts</h2>{{charts}}</section>
            <section class="card"><h2>运行汇总 / Runs（median / P95 / peak / last）</h2>{{rows}}</section>
            <p class="muted">窗口状态来自 user32 EnumWindows/IsWindowVisible/GetForegroundWindow 的外部采样；“前台”仅表示采样瞬间目标进程拥有前台窗口，共享交互桌面上可能被其他窗口抢占。</p>
            {{ab}}
            {{missing}}
            <details class="card"><summary>内嵌原始 JSON（含逐样本数据）</summary><pre id="raw"></pre></details>
            </div><script type="application/json" id="data">{{json}}</script><script>document.getElementById('raw').textContent=JSON.stringify(JSON.parse(document.getElementById('data').textContent),null,2)</script></body></html>
            """;
    }

    static string BuildStressCard(AggregateReport report)
    {
        var run = report.Runs.FirstOrDefault(r => r.StressCommandsSent > 0 || r.StressAppIntervalMs > 0);
        if (run is null) return "";
        var m = Compute(run);
        string windowMode = run.VisibleRequested ? "可见窗口" : "隐藏窗口";
        string frameText = m.Frames > 0
            ? $"{m.Fps:0.0} FPS · 帧间隔 P50/P95/P99 {m.FrameIntervalP50:0.0}/{m.FrameIntervalP95:0.0}/{m.FrameIntervalP99:0.0} ms · 帧总耗时 P50/P95 {m.FrameTotalP50:0.00}/{m.FrameTotalP95:0.00} ms · 丢弃峰值 {m.DroppedMax}"
            : "未产生可见渲染帧（隐藏窗口）";
        string wgcText = m.WgcFrames > 0
            ? $"WGC 交付 {m.WgcFps:0.0} FPS（{m.WgcFrames} 帧，间隔 P95 {m.WgcIntervalP95:0.0} ms）；内容变化 {m.WgcChangedFps:0.0} FPS（{m.WgcChangedFrames} 帧，变化间隔 P50/P95/P99 {m.WgcChangedIntervalP50:0.0}/{m.WgcChangedIntervalP95:0.0}/{m.WgcChangedIntervalP99:0.0} ms）{(m.WgcDiffAvailable ? "" : "；像素差分不可用")}"
            : "WGC 未采集到帧：" + run.WgcReason;
        string navText = run.NavigationAcks.Count > 0
            ? $"调度 P50/P95 {m.NavDispatchP50:0.0}/{m.NavDispatchP95:0.0} ms · 导航→首帧渲染 P50/P95 {m.NavRenderP50:0.0}/{m.NavRenderP95:0.0} ms · 端到端 P50/P95 {m.NavTotalP50:0.0}/{m.NavTotalP95:0.0} ms"
            : "无导航 ack";
        string note = run.VisibleRequested
            ? "说明：可见窗口压测通过命名管道适配器发送页面导航；可见窗口 ack 在 AwAUI 下一帧 Rendered 完成后触发，延迟包含调度与渲染。内部帧指标来自 AwAUI UIHost.FrameCompleted 进程内遥测；外部 WGC 帧由 Windows.Graphics.Capture 独立观察同一窗口（SystemRelativeTime，不复制像素）。GPU 硬件执行级单帧耗时仍缺测。"
            : "说明：页面切换通过 AWAM 受控命名管道测试适配器在隐藏窗口下调度；隐藏窗口不产生渲染帧，导航延迟只反映命名管道→UI 调度，不能代表可见窗口 FPS/交互耗时。使用 --visible 采集可见窗口帧与导航→首帧数据。";
        return $"""
            <section class="card"><h2>压测：{windowMode}页面轮切 / Stress navigation</h2>
            <p>应用采样间隔请求：<b>{run.StressAppIntervalMs} ms</b>（确认 {run.StressIntervalAcks} 次） · 导航命令发送：<b>{run.StressCommandsSent}</b> · 非超时 ack：<b>{m.NavAckCount}</b>（其中渲染确认 {m.NavRenderedCount}，超时 {m.NavTimedOut}） · 收到应用快照：<b>{run.PipeSnapshots}</b> · 测量样本：<b>{m.Samples}</b> · 退出码：<b>{run.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "—"}</b></p>
            <p>导航延迟：{navText}</p>
            <p>帧：{frameText}</p>
            <p>外部抓帧：{wgcText}</p>
            <p class="muted">{note}</p></section>
            """;
    }

    static string BuildCharts(AggregateReport report, Dictionary<RunResult, RunMetrics> metrics)
    {
        var labels = report.Runs.Select((r, i) => r.Pair is null ? r.Label : $"{r.Side} #{r.Pair}").ToArray();
        var colors = report.Runs.Select(SeriesColor).ToArray();
        var sb = new StringBuilder();
        sb.Append("<div class=\"grid\">");
        sb.Append(Chart("启动 wall time (ms)", labels, report.Runs.Select(r => metrics[r].StartupMs).ToArray(), colors, "ms", "0.0"));
        sb.Append(GroupedChart("目标进程树内存 (MiB, 中位)", labels,
            report.Runs.Select(r => metrics[r].PrivateMedMiB).ToArray(), report.Runs.Select(r => metrics[r].WsMedMiB).ToArray(), "Private (median)", "Working Set (median)", "0.0"));
        sb.Append(Chart("应用快照 CPU% 中位", labels, report.Runs.Select(r => metrics[r].AppCpuMed).ToArray(), colors, "%", "0.0"));
        sb.Append(GroupedChart("CPU 对比：应用快照 / 目标进程树 (中位 %)", labels,
            report.Runs.Select(r => metrics[r].AppCpuMed).ToArray(), report.Runs.Select(r => metrics[r].TreeCpuMed).ToArray(), "AWAM app snapshot CPU", "Target tree CPU", "0.0"));
        sb.Append(Chart("应用单次采样耗时中位 (ms)", labels, report.Runs.Select(r => metrics[r].SampleMsMed).ToArray(), colors, "ms", "0.000"));
        sb.Append(GroupedChart("系统忙碌中位 / 目标树 CPU 峰值 (%)", labels,
            report.Runs.Select(r => metrics[r].SysBusyMed).ToArray(), report.Runs.Select(r => metrics[r].TreeCpuMax).ToArray(), "System busy % (median)", "Target tree CPU % (max)", "0.0"));
        if (report.Runs.Any(r => metrics[r].Frames > 0))
        {
            sb.Append(Chart("可见窗口 FPS（AwAUI 进程内帧遥测）", labels, report.Runs.Select(r => metrics[r].Fps).ToArray(), colors, "fps", "0.0"));
            sb.Append(GroupedChart("帧间隔 / 帧总耗时 P95 (ms)", labels,
                report.Runs.Select(r => metrics[r].FrameIntervalP95).ToArray(), report.Runs.Select(r => metrics[r].FrameTotalP95).ToArray(), "Frame interval P95", "Frame work total P95", "0.00"));
            sb.Append(GroupedChart("帧工作耗时 P95 (ms)：Build / Raster", labels,
                report.Runs.Select(r => metrics[r].FrameBuildP95).ToArray(), report.Runs.Select(r => metrics[r].FrameRasterP95).ToArray(), "Build P95", "Raster P95", "0.00"));
        }
        if (report.Runs.Any(r => r.GpuCountersAvailable))
        {
            sb.Append(GroupedChart("目标进程树 GPU Engine 利用率 % (中位 / 峰值)", labels,
                report.Runs.Select(r => metrics[r].TreeGpuMed).ToArray(), report.Runs.Select(r => metrics[r].TreeGpuMax).ToArray(), "GPU median", "GPU peak", "0.00"));
        }
        if (report.Runs.Any(r => metrics[r].WgcFrames > 0))
        {
            sb.Append(Chart("WGC 交付帧 FPS（合成器节拍）", labels, report.Runs.Select(r => metrics[r].WgcFps).ToArray(), colors, "fps", "0.0"));
            sb.Append(Chart("WGC 内容变化 FPS（像素差分）", labels, report.Runs.Select(r => metrics[r].WgcChangedFps).ToArray(), colors, "fps", "0.0"));
            sb.Append(GroupedChart("内部宿主帧 FPS / WGC 内容变化 FPS", labels,
                report.Runs.Select(r => metrics[r].Fps).ToArray(), report.Runs.Select(r => metrics[r].WgcChangedFps).ToArray(), "Internal AwAUI host frames", "WGC content-changed frames", "0.0"));
            sb.Append(GroupedChart("内部帧间隔 P95 / WGC 内容变化间隔 P95 (ms)", labels,
                report.Runs.Select(r => metrics[r].FrameIntervalP95).ToArray(), report.Runs.Select(r => metrics[r].WgcChangedIntervalP95).ToArray(), "Internal interval P95", "WGC changed interval P95", "0.0"));
        }
        sb.Append("</div>");
        return sb.ToString();
    }

    static string SeriesColor(RunResult run) => run.Side == "candidate" ? "#f97316" : run.Side == "base" ? "#10b981" : "#38bdf8";

    static string Chart(string title, string[] labels, double[] values, string[] colors, string unit, string fmt)
    {
        double max = Math.Max(1e-9, values.Length == 0 ? 1 : values.Where(double.IsFinite).DefaultIfEmpty(0).Max());
        return BarSvg(title, labels, [new Series(values, unit, null)], colors, max, fmt);
    }

    static string GroupedChart(string title, string[] labels, double[] a, double[] b, string nameA, string nameB, string fmt)
    {
        double max = Math.Max(1e-9, Math.Max(a.DefaultIfEmpty(0).Max(), b.DefaultIfEmpty(0).Max()));
        string legend = $"<div class=\"legend\"><span><i class=\"dot\" style=\"background:#10b981\"></i>{Esc(nameA)}</span><span><i class=\"dot\" style=\"background:#38bdf8\"></i>{Esc(nameB)}</span></div>";
        return legend + BarSvg(title, labels, [new Series(a, nameA, "#10b981"), new Series(b, nameB, "#38bdf8")], null, max, fmt);
    }

    sealed record Series(double[] Values, string Name, string? Color);

    static string BarSvg(string title, string[] labels, Series[] series, string[]? perBarColors, double max, string fmt)
    {
        const int W = 760, H = 210, left = 46, right = 14, top = 20, bottom = 48;
        int n = labels.Length;
        if (n == 0) return "";
        double plotW = W - left - right, plotH = H - top - bottom;
        var sb = new StringBuilder();
        sb.Append($"<div class=\"chart\"><div class=\"legend\"><span>{Esc(title)}</span></div><svg viewBox=\"0 0 {W} {H}\" width=\"100%\" role=\"img\" aria-label=\"{Esc(title)}\">");
        for (int g = 0; g <= 4; g++)
        {
            double y = top + plotH * g / 4.0;
            double tick = max * (4 - g) / 4.0;
            sb.Append($"<line x1=\"{left}\" y1=\"{y:0.0}\" x2=\"{W - right}\" y2=\"{y:0.0}\" stroke=\"#232c38\"/>");
            sb.Append($"<text x=\"{left - 6}\" y=\"{y + 4:0.0}\" fill=\"#8b98a8\" font-size=\"10\" text-anchor=\"end\">{tick.ToString(fmt, CultureInfo.InvariantCulture)}</text>");
        }
        int groupW = (int)(plotW / n);
        int barsPerGroup = series.Length;
        double barW = Math.Max(4, Math.Min(28, groupW * 0.62 / barsPerGroup));
        for (int i = 0; i < n; i++)
        {
            double groupCx = left + groupW * (i + 0.5);
            for (int s = 0; s < barsPerGroup; s++)
            {
                double v = i < series[s].Values.Length && double.IsFinite(series[s].Values[i]) ? Math.Max(0, series[s].Values[i]) : 0;
                double h = Math.Min(plotH, v / max * plotH);
                double x = groupCx - (barsPerGroup * barW) / 2.0 + s * barW;
                double y = top + plotH - h;
                string color = series[s].Color ?? (perBarColors is not null && i < perBarColors.Length ? perBarColors[i] : "#10b981");
                sb.Append($"<rect x=\"{x:0.0}\" y=\"{y:0.0}\" width=\"{Math.Max(1, barW - 2):0.0}\" height=\"{h:0.0}\" rx=\"3\" fill=\"{color}\"/>");
                if (barsPerGroup == 1 && n <= 12)
                    sb.Append($"<text x=\"{groupCx:0.0}\" y=\"{Math.Max(10, y - 4):0.0}\" fill=\"#dbe3ec\" font-size=\"9\" text-anchor=\"middle\">{v.ToString(fmt, CultureInfo.InvariantCulture)}</text>");
            }
            string label = labels[i].Length > 15 ? labels[i][..14] + "…" : labels[i];
            sb.Append($"<text x=\"{groupCx:0.0}\" y=\"{H - bottom + 16}\" fill=\"#8b98a8\" font-size=\"10\" text-anchor=\"middle\">{Esc(label)}</text>");
        }
        sb.Append("</svg></div>");
        return sb.ToString();
    }

    static string BuildSummaryTable(AggregateReport report, Dictionary<RunResult, RunMetrics> metrics)
    {
        var sb = new StringBuilder();
        sb.Append("<div style=\"overflow-x:auto\"><table><tr><th>运行</th><th>窗口</th><th>窗口状态（采样）</th><th>启动 ms</th><th>样本 / 快照 / 帧</th><th>App CPU 中位 %</th><th>采样耗时 中位 / P95 ms</th><th>内部帧 FPS / 间隔P95 / 总耗时P95 ms</th><th>WGC 交付FPS / 内容变化FPS / 变化间隔P95 ms</th><th>目标树 CPU 中位 / 峰值 %</th><th>目标树 GPU 中位 / 峰值 %</th><th>Private 中位 / 末次 MiB</th><th>Working Set 中位 / 末次 MiB</th><th>线程 / 句柄峰值</th><th>系统忙碌中位 %</th><th>可用内存中位 MiB</th><th>退出码</th><th>SHA-256</th></tr>");
        foreach (var run in report.Runs)
        {
            var m = metrics[run];
            string name = $"{Esc(run.Label)}" + (run.Pair is null ? "" : $" <span class=\"muted\">#{run.Pair} {Esc(run.Side ?? "")}</span>");
            string sha = run.ExecutableSha256.Length > 12 ? run.ExecutableSha256[..12] + "…" : run.ExecutableSha256;
            string frameCell = m.Frames > 0 ? $"{m.Fps:0.0} / {m.FrameIntervalP95:0.0} / {m.FrameTotalP95:0.00}" : "—";
            string wgcCell = m.WgcFrames > 0 ? $"{m.WgcFps:0.0} / {m.WgcChangedFps:0.0} / {m.WgcChangedIntervalP95:0.0}" : "—";
            string gpuCell = run.GpuCountersAvailable ? $"{m.TreeGpuMed:0.00} / {m.TreeGpuMax:0.00}" : "—";
            string windowCell = m.WindowVisibleSamples == 0 ? (run.External ? "外部(无可见窗口)" : "隐藏") : $"可见 {m.WindowVisibleSamples}/{m.WindowSamples} · 前台 {m.WindowForegroundSamples}/{m.WindowSamples}" + (m.WindowWidth > 0 ? $" · {m.WindowWidth}×{m.WindowHeight}" : "");
            string titleAttr = m.WindowTitle.Length > 0 ? $" title=\"{Esc(m.WindowTitle)}\"" : "";
            string modeCell = run.External ? "外部" : (run.VisibleRequested ? "可见" : "隐藏");
            string samplesCell = run.External ? $"{m.Samples} 系统样本 / WGC {m.WgcFrames}" : $"{m.Samples} / {m.PipeSnapshots} / {m.Frames}";
            sb.Append($"<tr><td>{name}</td><td>{modeCell}</td><td{titleAttr}>{windowCell}</td><td>{m.StartupMs:0.0}</td><td>{samplesCell}</td><td>{m.AppCpuMed:0.00}</td><td>{m.SampleMsMed:0.000} / {m.SampleMsP95:0.000}</td><td>{frameCell}</td><td>{wgcCell}</td><td>{m.TreeCpuMed:0.00} / {m.TreeCpuMax:0.00}</td><td>{gpuCell}</td><td>{m.PrivateMedMiB:0.0} / {m.PrivateLastMiB:0.0}</td><td>{m.WsMedMiB:0.0} / {m.WsLastMiB:0.0}</td><td>{m.ThreadsMax} / {m.HandlesMax}</td><td>{m.SysBusyMed:0.00}</td><td>{m.AvailMedMiB:0}</td><td>{run.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "—"}</td><td><code title=\"{Esc(run.ExecutableSha256)}\">{Esc(sha)}</code></td></tr>");
        }
        sb.Append("</table></div>");
        return sb.ToString();
    }

    static string BuildAbSection(AggregateReport report, Dictionary<RunResult, RunMetrics> metrics)
    {
        var pairs = report.Runs.Where(r => r.Pair is not null).GroupBy(r => r.Pair!.Value).OrderBy(g => g.Key).ToList();
        if (pairs.Count == 0) return "";
        var sb = new StringBuilder();
        sb.Append("<section class=\"card\"><h2>A/B 配对比较 / Paired comparison</h2><p class=\"muted\">每对交替顺序运行 base / candidate；差值为 candidate 相对 base 的百分比变化。负值表示 candidate 更低。单机噪声范围内不宣称统计显著或全面胜出。</p><div style=\"overflow-x:auto\"><table><tr><th>Pair</th><th>启动 Δ%</th><th>App CPU 中位 Δ%</th><th>采样耗时中位 Δ%</th><th>目标树 CPU 中位 Δ%</th><th>Private 中位 Δ%</th><th>Working Set 中位 Δ%</th><th>应用样本数 base / candidate</th></tr>");
        var deltas = new Dictionary<string, List<double>>
        {
            ["startup"] = [], ["appCpu"] = [], ["sampleMs"] = [], ["treeCpu"] = [], ["private"] = [], ["ws"] = [],
        };
        foreach (var group in pairs)
        {
            var b = group.FirstOrDefault(r => r.Side == "base");
            var c = group.FirstOrDefault(r => r.Side == "candidate");
            if (b is null || c is null) continue;
            var mb = metrics[b]; var mc = metrics[c];
            sb.Append($"<tr><td>#{group.Key}</td><td>{Delta(mb.StartupMs, mc.StartupMs, deltas["startup"])}</td><td>{Delta(mb.AppCpuMed, mc.AppCpuMed, deltas["appCpu"])}</td><td>{Delta(mb.SampleMsMed, mc.SampleMsMed, deltas["sampleMs"])}</td><td>{Delta(mb.TreeCpuMed, mc.TreeCpuMed, deltas["treeCpu"])}</td><td>{Delta(mb.PrivateMedMiB, mc.PrivateMedMiB, deltas["private"])}</td><td>{Delta(mb.WsMedMiB, mc.WsMedMiB, deltas["ws"])}</td><td>{mb.Samples} / {mc.Samples}</td></tr>");
        }
        sb.Append("</table></div><table style=\"margin-top:12px\"><tr><th>配对中位 Δ%</th><th>启动</th><th>App CPU</th><th>采样耗时</th><th>目标树 CPU</th><th>Private</th><th>Working Set</th></tr><tr><td>中位</td><td>");
        sb.Append(medianCell(deltas["startup"]));
        sb.Append("</td><td>"); sb.Append(medianCell(deltas["appCpu"]));
        sb.Append("</td><td>"); sb.Append(medianCell(deltas["sampleMs"]));
        sb.Append("</td><td>"); sb.Append(medianCell(deltas["treeCpu"]));
        sb.Append("</td><td>"); sb.Append(medianCell(deltas["private"]));
        sb.Append("</td><td>"); sb.Append(medianCell(deltas["ws"]));
        sb.Append("</td></tr></table></section>");
        return sb.ToString();
    }

    static string Delta(double baseValue, double candidateValue, List<double> values)
    {
        if (baseValue == 0 || !double.IsFinite(baseValue) || !double.IsFinite(candidateValue)) return "—";
        double d = (candidateValue - baseValue) / baseValue * 100.0;
        values.Add(d);
        string cls = d < -0.05 ? "pos" : d > 0.05 ? "neg" : "muted";
        return $"<span class=\"{cls}\">{d:+0.0;-0.0;0.0}%</span>";
    }

    static string medianCell(List<double> values)
    {
        var med = Median(values);
        return med is null ? "—" : $"{med:+0.0;-0.0;0.0}%";
    }

    static double? Median(IEnumerable<double> values)
    {
        var a = values.Where(double.IsFinite).OrderBy(x => x).ToArray();
        if (a.Length == 0) return null;
        int m = a.Length / 2;
        return a.Length % 2 == 0 ? (a[m - 1] + a[m]) / 2 : a[m];
    }

    static double? Percentile(IEnumerable<double> values, double p)
    {
        var a = values.Where(double.IsFinite).OrderBy(x => x).ToArray();
        if (a.Length == 0) return null;
        double rank = Math.Clamp(p, 0, 1) * (a.Length - 1);
        int lo = (int)Math.Floor(rank), hi = (int)Math.Ceiling(rank);
        return a[lo] + (a[hi] - a[lo]) * (rank - lo);
    }

    static string Esc(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
    static string esc(string s) => Esc(s);
}

internal static class ProbeCsv
{
    public static string Escape(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
}
