using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class HistoryPage : Component
{
    const int Buckets = 320;
    const int EventLimit = 6;
    const int TopProcessLimit = 10;

    readonly State<int> _windowSeconds = new(3600);
    readonly State<HistoryMetric> _metric = new(HistoryMetric.Cpu);
    readonly State<long> _selectedMs = new(0);
    readonly State<int> _rankMode = new(0);
    HistoryFrame? _cachedFrame;
    int _cachedWindow;
    long _cachedVersion = -1;
    HistoryFrame? _diskFrame;
    int _diskFrameWindow = -1;
    bool _diskLoading;
    int _diskRequestedWindow = -1;
    long _diskRequestedAtMs = long.MinValue;
    readonly State<int> _diskRevision = new(0);
    HistoryThresholdEvent[]? _cachedEvents;
    long _cachedEventsVersion = -1;
    long _cachedEventsFrom;
    long _cachedEventsTo;
    int _cachedEventsWindow = -1;
    HistoryProcessAggregate[]? _cachedTopAggregates;
    long _cachedTopVersion = -1;
    long _cachedTopFrom;
    long _cachedTopTo;
    ChartMotionTicker? _ticker;
    AwamStore? _store;

    protected override void OnUnmount()
    {
        _ticker?.Dispose();
        _ticker = null;
        base.OnUnmount();
    }

    void RequestDiskFrame(HistoryJournal journal, int windowSeconds, long nowMs, long windowMs, long refreshMs)
    {
        if (_diskLoading) return;
        if (_diskRequestedWindow == windowSeconds && nowMs - _diskRequestedAtMs < Math.Max(500, refreshMs)) return;
        _diskLoading = true;
        _diskRequestedWindow = windowSeconds;
        _diskRequestedAtMs = nowMs;
        _ = LoadDiskFrameAsync(journal, windowSeconds, nowMs - windowMs, nowMs);
    }

    async Task LoadDiskFrameAsync(HistoryJournal journal, int windowSeconds, long fromMs, long toMs)
    {
        try
        {
            var frame = await Task.Run(() => journal.QueryFromDisk(fromMs, toMs, Buckets)).ConfigureAwait(false);
            _diskFrame = frame;
            _diskFrameWindow = windowSeconds;
            _diskRevision.Value = _diskRevision.Peek() + 1;
        }
        catch
        {
            // A missing/corrupt shard must not break the page; keep showing the in-memory fallback.
        }
        finally
        {
            _diskLoading = false;
        }
    }

    static readonly (int Seconds, string Label)[] s_windows =
    [
        (60, "1 分钟"),
        (900, "15 分钟"),
        (3600, "1 小时"),
        (21600, "6 小时"),
        (86400, "24 小时"),
        (604800, "7 天"),
        (2592000, "30 天"),
    ];

    static readonly (HistoryMetric Metric, string Label)[] s_metrics =
    [
        (HistoryMetric.Cpu, "CPU"),
        (HistoryMetric.Memory, "内存"),
        (HistoryMetric.Disk, "磁盘"),
        (HistoryMetric.Net, "网络"),
        (HistoryMetric.Gpu, "GPU"),
    ];

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _store = store;
        // Subscribe to the published snapshot so the history page refreshes automatically at the sampling cadence.
        var snapshot = store.Snapshot.Value;
        int windowSeconds = _windowSeconds.Value;
        var metric = _metric.Value;
        int rankMode = _rankMode.Value;
        long requestedSelected = _selectedMs.Value;
        bool light = store.IsLight.Value;
        _ = _diskRevision.Value;
        var palette = light ? ChartPalette.Light : ChartPalette.Dark;

        var window = TimeSpan.FromSeconds(windowSeconds);
        HistoryFrame frame;
        if (windowSeconds == 60)
        {
            frame = store.History.LiveMinute();
        }
        else
        {
            long version = store.History.Version;
            long nowMs = snapshot.Timestamp.ToUnixTimeMilliseconds();
            long refreshMs = windowSeconds >= 2592000 ? 5000 : windowSeconds >= 604800 ? 2000 : 0;
            long windowMs = (long)window.TotalMilliseconds;
            var journal = store.Journal;
            bool canReadArchive = nowMs > 0 && !snapshot.IsEmpty && journal is not null &&
                store.HistoryPersistenceEnabled && !store.IsDemo.Peek();
            // Only the most recent 24 h are materialized in memory on startup; older 7/30-day ranges are
            // bucketed straight from the day shards so they do not permanently grow the working set.
            bool archiveFallback = canReadArchive && windowSeconds > (int)HistoryJournal.DefaultMemoryWindow.TotalSeconds
                && !store.History.CoversSince(nowMs - windowMs);
            if (archiveFallback)
            {
                if (_diskFrame is not null && _diskFrameWindow == windowSeconds)
                {
                    frame = _diskFrame;
                    if (refreshMs > 0 && nowMs > _diskFrame.EndMs && nowMs - _diskFrame.EndMs >= refreshMs)
                        RequestDiskFrame(journal!, windowSeconds, nowMs, windowMs, refreshMs);
                }
                else
                {
                    RequestDiskFrame(journal!, windowSeconds, nowMs, windowMs, refreshMs);
                    frame = store.History.Query(window, Buckets);
                }
            }
            else if (_cachedFrame is not null && _cachedWindow == windowSeconds &&
                (_cachedVersion == version ||
                 (refreshMs > 0 && nowMs > _cachedFrame.EndMs && nowMs - _cachedFrame.EndMs < refreshMs)))
            {
                frame = _cachedFrame;
            }
            else
            {
                frame = store.History.Query(window, Buckets);
                _cachedFrame = frame;
                _cachedWindow = windowSeconds;
                _cachedVersion = version;
            }
        }
        bool hasData = frame.BucketCount > 0 && frame.SamplesInRange > 0 && frame.EndMs > frame.StartMs;
        var thresholds = HistoryThresholds.Default;
        HistoryThresholdEvent[] events = [];
        HistoryProcessAggregate[] topAggregates = [];
        if (hasData)
        {
            long fromMs = frame.StartMs;
            long toMs = frame.EndMs;
            long historyVersion = store.History.Version;
            if (_cachedEvents is null || _cachedEventsVersion != historyVersion ||
                _cachedEventsFrom != fromMs || _cachedEventsTo != toMs || _cachedEventsWindow != windowSeconds)
            {
                _cachedEvents = store.History.FindThresholdEvents(fromMs, toMs, EventLimit, thresholds);
                _cachedEventsVersion = historyVersion;
                _cachedEventsFrom = fromMs;
                _cachedEventsTo = toMs;
                _cachedEventsWindow = windowSeconds;
            }
            events = _cachedEvents;

            long topVersion = store.History.TopVersion;
            if (_cachedTopAggregates is null || _cachedTopVersion != topVersion ||
                _cachedTopFrom != fromMs || _cachedTopTo != toMs)
            {
                _cachedTopAggregates = store.History.QueryTopProcesses(fromMs, toMs, TopProcessLimit);
                _cachedTopVersion = topVersion;
                _cachedTopFrom = fromMs;
                _cachedTopTo = toMs;
            }
            topAggregates = _cachedTopAggregates;
        }
        var ticker = _ticker ??= new ChartMotionTicker(() => store.IsWindowVisibleForAnimation);
        long effectiveSelected = requestedSelected > 0 && hasData && requestedSelected >= frame.StartMs && requestedSelected <= frame.EndMs
            ? requestedSelected
            : frame.EndMs;
        bool isLatest = requestedSelected <= 0 || !hasData || effectiveSelected == frame.EndMs;
        bool liveScroll = hasData && isLatest && !store.Paused.Value;
        liveScroll &= !store.ReduceMotion.Value;
        ticker.Active = liveScroll;
        var scroll = new ChartScroll(frame.EndMs, (long)window.TotalMilliseconds, store.IntervalMs.Value, liveScroll) { SampleTimes = frame.SampleTimes };
        ticker.Begin(Root, scroll);
        double durationMs = Math.Max(1, frame.EndMs - frame.StartMs);
        float selectedRatio = hasData ? (float)Math.Clamp((effectiveSelected - frame.StartMs) / durationMs, 0.0, 1.0) : 1f;

        float[] seriesValues = hasData ? frame.For(metric) : [];
        Color color = MetricColor(metric, palette);
        float yMax = metric is HistoryMetric.Disk or HistoryMetric.Net
            ? ChartRenderer.NiceMax(frame.Max(metric), 1f)
            : 100f;
        bool percentUnit = metric is not (HistoryMetric.Disk or HistoryMetric.Net);

        float selectedValue = 0f;
        if (seriesValues.Length > 0)
        {
            int index = Math.Clamp((int)MathF.Round(selectedRatio * (seriesValues.Length - 1)), 0, seriesValues.Length - 1);
            float value = frame.SampleTimes is null ? seriesValues[index] : scroll.ValueAt(seriesValues, selectedRatio - 1f);
            selectedValue = float.IsFinite(value) ? value : 0f;
        }
        string bigValue = hasData ? selectedValue.ToString(percentUnit ? "0.0" : "0.0", CultureInfo.InvariantCulture) : "—";
        string bigUnit = hasData ? (percentUnit ? "%" : "MB/s") : "";

        var windowChips = new NodeList();
        foreach (var item in s_windows)
        {
            int seconds = item.Seconds;
            windowChips.Add(new Button
            {
                Id = "history-window-" + seconds,
                Class = (ClassValue)(seconds == windowSeconds ? "chip is-active" : "chip"),
                OnClick = _ => { _windowSeconds.Value = seconds; _selectedMs.Value = 0; },
                Children = [new Text(Loc.T(item.Label))],
            });
        }
        var metricChips = new NodeList();
        foreach (var item in s_metrics)
        {
            var value = item.Metric;
            metricChips.Add(new Button
            {
                Id = "history-metric-" + value.ToString().ToLowerInvariant(),
                Class = (ClassValue)(value == metric ? "chip is-active" : "chip"),
                OnClick = _ => _metric.Value = value,
                Children = [new Text(Loc.T(item.Label))],
            });
        }

        var toolbar = new Div
        {
            Class = (ClassValue)"history-toolbar",
            Children =
            [
                new Text(Loc.T("历史回溯")) { Class = (ClassValue)"card-title" },
                new Div { Class = (ClassValue)"seg", Children = windowChips },
                new Div { Class = (ClassValue)"spacer" },
                new Div { Class = (ClassValue)"seg", Children = metricChips },
                Ui.IconTextButton(
                    "history-export",
                    UiIcons.Download,
                    Loc.T("导出 CSV"),
                    _ => BeginExport(frame.SampleTimes is null ? frame : store.History.Query(window, Buckets), windowSeconds, metric),
                    "btn sm",
                    disabled: !hasData,
                    tooltip: Loc.T("将当前时间范围与指标粒度的降采样历史导出为 CSV 文件"),
                    iconSize: "12px"),
            ],
        };

        Node chart;
        if (hasData)
        {
            chart = ChartRenderer.InteractiveChart(
                [new ChartSeries(metric.ToString(), seriesValues, color)],
                yMax, palette, strokeWidth: 2f, grid: true, smooth: true, endDots: false,
                selectedRatio: selectedRatio,
                onClick: ratio =>
                {
                    long ts = frame.StartMs + (long)Math.Round(scroll.DataRatio(ratio) * (frame.EndMs - frame.StartMs));
                    _selectedMs.Value = ts;
                },
                className: "chart-main chart-h280",
                ticker: ticker,
                scroll: scroll);
        }
        else
        {
            chart = new DrawingSurface { Class = (ClassValue)"chart-main chart-h280" };
        }

        string metricLabel = MetricLabel(metric);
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
                        new Text(isLatest ? Loc.F("当前 {0}", metricLabel) : Loc.F("所选时刻 {0}", metricLabel)) { Class = (ClassValue)"perf-big-label" },
                        new Text(bigValue) { Class = (ClassValue)"perf-big-value" },
                        string.IsNullOrEmpty(bigUnit) ? null : new Text(bigUnit) { Class = (ClassValue)"perf-big-unit" },
                    ],
                },
                new Div
                {
                    Class = (ClassValue)"perf-head-right",
                    Children =
                    [
                        new Text(hasData ? windowSeconds switch { 60 => Loc.T("最近 1 分钟"), 900 => Loc.T("最近 15 分钟"), 3600 => Loc.T("最近 1 小时"), 21600 => Loc.T("最近 6 小时"), 86400 => Loc.T("最近 24 小时"), 604800 => Loc.T("最近 7 天"), _ => Loc.T("最近 30 天") } : Loc.T("暂无历史数据")) { Class = (ClassValue)"perf-title" },
                        new Text(hasData ? Loc.F("{0} 个采样 · {1} 个显示桶 · 单击曲线选择时刻", frame.SamplesInRange.ToString("N0", CultureInfo.InvariantCulture), frame.BucketCount) : Loc.T("开始采样后会自动写入环形缓冲区")) { Class = (ClassValue)"perf-desc" },
                    ],
                },
            ],
        };

        var axisChildren = new NodeList();
        for (int i = 0; i <= 4; i++)
        {
            long ts = hasData ? frame.StartMs + (long)(durationMs * i / 4.0) : 0;
            axisChildren.Add(new Text(hasData ? AxisLabel(ts, windowSeconds) : ""));
        }
        var axis = new Div { Class = (ClassValue)"history-axis", Children = axisChildren };

        var contextChildren = new NodeList
        {
            new Div { Class = (ClassValue)("legend-dot " + MetricDotClass(metric)) },
            new Text(isLatest ? Loc.F("最新 · {0}", Formatting.DateTimeShort(effectiveSelected)) : Loc.F("所选 · {0}", Formatting.DateTimeShort(effectiveSelected))) { Class = (ClassValue)"strong-text" },
            hasData ? new Text(Loc.F("CPU {0} · 内存 {1} · 磁盘 {2:0.0} MB/s · 网络 {3:0.0} MB/s · GPU {4}", Formatting.Percent(BucketValue(frame, effectiveSelected, HistoryMetric.Cpu)), Formatting.Percent(BucketValue(frame, effectiveSelected, HistoryMetric.Memory)), BucketValue(frame, effectiveSelected, HistoryMetric.Disk), BucketValue(frame, effectiveSelected, HistoryMetric.Net), Formatting.Percent(BucketValue(frame, effectiveSelected, HistoryMetric.Gpu)))) : null,
            new Div { Class = (ClassValue)"spacer" },
            isLatest ? null : Ui.IconTextButton("history-latest", UiIcons.Clock, Loc.T("回到最新"), _ => _selectedMs.Value = 0, "btn sm ghost", iconSize: "12px"),
        };
        var context = new Div { Class = (ClassValue)"history-context", Children = contextChildren };

        long oldestMs = 0, newestMs = 0;
        store.History.TryGetTimeRange(out oldestMs, out newestMs);
        string coverage = oldestMs > 0 ? Loc.F("{0} 至 {1}", Formatting.DateTimeShort(oldestMs), Formatting.DateTimeShort(newestMs)) : Loc.T("尚无样本");
        string storageHint = store.HistoryPersistenceEnabled
            ? Loc.F("真实历史每 {0} 记录一次并分批写入本机日志（{1}），保留最近 30 天，重新打开会从磁盘恢复；最忙进程快照仅保留最近约 4.8 小时。", AwamStore.FormatInterval(store.IntervalMs.Value), store.HistoryDirectory)
            : store.Journal is not null
                ? Loc.T("当前为演示数据源：合成历史仅保存在内存，不写入磁盘；切换回实时数据源会从本机历史日志恢复真实历史。")
                : Loc.T("历史仅保存在本机内存，退出后清空（以 --no-history 启动或未启用持久化时）。");
        string hintText = store.History.IsEmpty
            ? Loc.T("历史数据尚未产生。保持应用运行，或切换到“演示数据”立即载入 24 小时合成样本。")
            : Loc.F("环形缓冲覆盖 {0}（{1}）· {2} 若查看时长超过已记录范围，左侧曲线只绘制已有部分。", coverage, Formatting.DurationShort(TimeSpan.FromMilliseconds(Math.Max(0, newestMs - oldestMs))), storageHint);
        if (!string.IsNullOrEmpty(store.HistoryPersistenceError))
            hintText += Loc.F(" 上次历史日志写入失败：{0}", store.HistoryPersistenceError);
        var hint = new Text(hintText) { Class = (ClassValue)"history-hint" };

        var eventPanelChildren = new NodeList();
        var eventHeader = new Div
        {
            Style = "flex-shrink: 0; display: flex; flex-wrap: wrap; align-items: baseline; gap: 8px;",
            Children =
            [
                new Text(Loc.T("高负载事件")) { Class = (ClassValue)"strong-text" },
                new Text(Loc.F("阈值：CPU {0}% · 内存 {1}% · GPU {2}% · 磁盘 {3} MB/s · 网络 {4} MB/s",
                    thresholds.Cpu, thresholds.Memory, thresholds.Gpu, thresholds.Disk, thresholds.Net)) { Class = (ClassValue)"tip-line" },
                events.Length > 0 ? new Text(Loc.T("点击事件可跳转到峰值时刻")) { Class = (ClassValue)"tip-line" } : null,
            ],
        };
        eventPanelChildren.Add(eventHeader);
        if (events.Length == 0)
        {
            eventPanelChildren.Add(new Text(Loc.T("所选范围未检测到明显高负载时段")) { Class = (ClassValue)"tip-line" });
        }
        else
        {
            for (int i = 0; i < events.Length; i++)
            {
                var historyEvent = events[i];
                long targetMs = Math.Clamp(historyEvent.PeakTimestampMs, frame.StartMs, frame.EndMs);
                var eventRow = new Div
                {
                    Id = "history-event-" + i,
                    Class = (ClassValue)"list-row",
                    Style = "height: auto; min-height: 40px; flex-shrink: 0; padding: 6px 10px; gap: 9px; cursor: pointer; border: 1px solid var(--border-soft); border-radius: 7px; background-color: var(--card-2);",
                    OnClick = _ => _selectedMs.Value = targetMs,
                    Children =
                    [
                        new Div { Class = (ClassValue)("legend-dot " + MetricDotClass(historyEvent.Metric)) },
                        new Div
                        {
                            Style = "flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px;",
                            Children =
                            [
                                new Text(Loc.F("{0} · {1}–{2} · 峰值 {3}", EventLabel(historyEvent.Metric),
                                    Formatting.Clock(historyEvent.StartMs), Formatting.Clock(historyEvent.EndMs),
                                    EventPeakText(historyEvent))) { Class = (ClassValue)"strong-text" },
                                new Text(Loc.F("持续 {0} · {1} 个样本 · 阈值 {2}",
                                    Formatting.DurationShort(TimeSpan.FromMilliseconds(Math.Max(0, historyEvent.DurationMs))),
                                    historyEvent.Samples, EventThresholdText(historyEvent))) { Class = (ClassValue)"core-head" },
                            ],
                        },
                    ],
                };
                eventRow.Attributes["data-history-event"] = historyEvent.Metric.ToString().ToLowerInvariant();
                eventRow.Attributes["data-event-start"] = historyEvent.StartMs.ToString(CultureInfo.InvariantCulture);
                eventRow.Attributes["data-event-peak"] = historyEvent.PeakTimestampMs.ToString(CultureInfo.InvariantCulture);
                eventPanelChildren.Add(eventRow);
            }
        }
        var eventsPanel = new Div
        {
            Id = "history-events",
            Style = "flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 6px; padding: 8px 14px 10px 14px; border-top: 1px solid var(--border-soft);",
            Children = eventPanelChildren,
        };

        var main = new Div
        {
            Class = (ClassValue)"history-main",
            Children =
            [
                header,
                new Div { Class = (ClassValue)"history-chart-wrap", Children = [chart] },
                axis,
                context,
                hint,
                eventsPanel,
            ],
        };

        // Right column: busiest processes or longest-running processes near the selected timestamp.
        var sideChildren = new NodeList
        {
            new Div
            {
                Class = (ClassValue)"side-head",
                Children =
                [
                    new Div
                    {
                        Style = "flex: 1; min-width: 0; display: flex; flex-direction: column; align-items: flex-start;",
                        Children =
                        [
                            new Text(rankMode == 0 ? Loc.T("最忙进程") : Loc.T("耗时排行")) { Class = (ClassValue)"side-title" },
                            new Text(Loc.F("{0} 前后", Formatting.DateTimeShort(effectiveSelected))) { Class = (ClassValue)"side-sub" },
                        ],
                    },
                    new Div
                    {
                        Class = (ClassValue)"seg",
                        Children =
                        [
                            new Button
                            {
                                Id = "history-rank-cpu",
                                Class = (ClassValue)(rankMode == 0 ? "seg-btn is-active" : "seg-btn"),
                                OnClick = _ => _rankMode.Value = 0,
                                Children = [new Text(Loc.T("CPU 排行"))],
                            },
                            new Button
                            {
                                Id = "history-rank-duration",
                                Class = (ClassValue)(rankMode == 1 ? "seg-btn is-active" : "seg-btn"),
                                OnClick = _ => _rankMode.Value = 1,
                                Children = [new Text(Loc.T("耗时排行"))],
                            },
                        ],
                    },
                ],
            },
        };
        var sideScroll = new Div { Class = (ClassValue)"side-scroll" };
        var top = hasData ? store.History.FindNearestTopProcesses(effectiveSelected, 5500) : null;
        if (top is null)
        {
            sideScroll.Children.Add(new Div
            {
                Class = (ClassValue)"empty-inline",
                Children =
                [
                    new Text(hasData ? Loc.T("该时段没有最忙进程快照") : Loc.T("暂无数据")) { Class = (ClassValue)"empty-title" },
                    new Text(hasData ? Loc.T("最忙进程快照只保留每个采样点 CPU 最高的 5 个进程（默认约最近 4.8 小时）。更早的历史时刻仍可回看聚合指标曲线。") : Loc.T("历史曲线产生后，这里会列出所选时刻最忙的进程。")) { Class = (ClassValue)"empty-text" },
                ],
            });
        }
        else if (rankMode == 0)
        {
            sideScroll.Children.Add(new Text(Loc.T("按 CPU 使用率排序 · 该采样点 CPU 最高的进程")) { Class = (ClassValue)"tip-line" });
            for (int i = 0; i < top.Entries.Length; i++)
            {
                var entry = top.Entries[i];
                sideScroll.Children.Add(new Div
                {
                    Class = (ClassValue)"list-row",
                    Children =
                    [
                        new Div { Class = (ClassValue)"rank", Children = [new Text((i + 1).ToString(CultureInfo.InvariantCulture))] },
                        new Div
                        {
                            Style = "flex: 1; min-width: 0; display: flex; flex-direction: column;",
                            Children =
                            [
                                new Text(entry.Name) { Class = (ClassValue)"strong-text" },
                                new Text(Loc.F("PID {0} · 内存 {1:0.0}%", entry.Pid, entry.MemoryPercent)) { Class = (ClassValue)"core-head" },
                            ],
                        },
                        new Text(Formatting.Percent(entry.CpuPercent)) { Class = (ClassValue)"strong-text" },
                    ],
                });
            }
            sideScroll.Children.Add(new Text(Loc.F("快照时间：{0} · 与所选时刻相差 {1} 毫秒", Formatting.Clock(top.TimestampMs), Math.Abs(top.TimestampMs - effectiveSelected))) { Class = (ClassValue)"tip-line" });
        }
        else
        {
            sideScroll.Children.Add(new Text(Loc.T("按进程已运行时长排行 · 该采样点运行最久的进程")) { Class = (ClassValue)"tip-line" });
            static long UptimeMs(long createTime100ns, long snapshotMs)
            {
                if (createTime100ns <= 0) return 0;
                long createdMs = (createTime100ns - 116444736000000000L) / TimeSpan.TicksPerMillisecond;
                return Math.Max(0, snapshotMs - createdMs);
            }
            var durationRows = new List<(string Name, int Pid, float MemoryPercent, long UptimeMs)>(8);
            long rankingTimestampMs = top.TimestampMs;
            long liveSnapshotMs = snapshot.Timestamp.ToUnixTimeMilliseconds();
            bool snapshotNearby = !snapshot.IsEmpty && snapshot.Processes.Length > 0 &&
                Math.Abs(liveSnapshotMs - effectiveSelected) <= 5500;
            if (snapshotNearby)
            {
                rankingTimestampMs = liveSnapshotMs;
                double totalMemory = Math.Max(1, snapshot.MemoryTotalBytes);
                for (int i = 0; i < snapshot.Processes.Length; i++)
                {
                    var process = snapshot.Processes[i];
                    long uptime = UptimeMs(process.CreateTime100ns, liveSnapshotMs);
                    if (uptime <= 0) continue;
                    durationRows.Add((process.FriendlyName, process.Pid,
                        (float)(process.EffectivePrivateWorkingSetBytes * 100.0 / totalMemory), uptime));
                }
                if (durationRows.Count > 0)
                {
                    durationRows.Sort((a, b) =>
                    {
                        int c = b.UptimeMs.CompareTo(a.UptimeMs);
                        return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                    });
                    if (durationRows.Count > 8) durationRows.RemoveRange(8, durationRows.Count - 8);
                }
            }
            if (durationRows.Count == 0)
            {
                for (int i = 0; i < top.Entries.Length; i++)
                {
                    var entry = top.Entries[i];
                    durationRows.Add((entry.Name, entry.Pid, entry.MemoryPercent, UptimeMs(entry.CreateTime100ns, top.TimestampMs)));
                }
                durationRows.Sort((a, b) =>
                {
                    int c = b.UptimeMs.CompareTo(a.UptimeMs);
                    return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                });
            }
            for (int rank = 0; rank < durationRows.Count; rank++)
            {
                var entry = durationRows[rank];
                string duration = entry.UptimeMs > 0 ? Formatting.DurationShort(TimeSpan.FromMilliseconds(entry.UptimeMs)) : "—";
                sideScroll.Children.Add(new Div
                {
                    Class = (ClassValue)"list-row",
                    Children =
                    [
                        new Div { Class = (ClassValue)"rank", Children = [new Text((rank + 1).ToString(CultureInfo.InvariantCulture))] },
                        new Div
                        {
                            Style = "flex: 1; min-width: 0; display: flex; flex-direction: column;",
                            Children =
                            [
                                new Text(entry.Name) { Class = (ClassValue)"strong-text" },
                                new Text(Loc.F("PID {0} · 内存 {1:0.0}%", entry.Pid, entry.MemoryPercent)) { Class = (ClassValue)"core-head" },
                            ],
                        },
                        new Text(duration) { Class = (ClassValue)"strong-text" },
                    ],
                });
            }
            sideScroll.Children.Add(new Text(Loc.F("快照时间：{0} · 与所选时刻相差 {1} 毫秒", Formatting.Clock(rankingTimestampMs), Math.Abs(rankingTimestampMs - effectiveSelected))) { Class = (ClassValue)"tip-line" });
        }
        var aggregateSection = new Div
        {
            Id = "history-top-processes",
            Class = (ClassValue)"side-section",
            Style = "flex-shrink: 0; gap: 6px; margin-top: 2px;",
        };
        aggregateSection.Children.Add(new Text(Loc.T("时段 Top 进程")) { Class = (ClassValue)"strong-text" });
        aggregateSection.Children.Add(new Text(Loc.T("所选时间范围内按采样点 Top 5 快照聚合（仅覆盖最近约 4.8 小时内存快照）")) { Class = (ClassValue)"tip-line" });
        if (topAggregates.Length == 0)
        {
            aggregateSection.Children.Add(new Text(Loc.T("该时段没有 Top 进程快照")) { Class = (ClassValue)"strong-text" });
            aggregateSection.Children.Add(new Text(Loc.T("仅使用内存中保留的最近约 4.8 小时 Top 5 快照，不伪造更早的逐进程历史。")) { Class = (ClassValue)"tip-line" });
        }
        else
        {
            aggregateSection.Children.Add(new Text(Loc.T("按平均 CPU 排序 · 所选时间范围内聚合")) { Class = (ClassValue)"tip-line" });
            for (int i = 0; i < topAggregates.Length; i++)
            {
                var aggregate = topAggregates[i];
                var aggregateRow = new Div
                {
                    Class = (ClassValue)"list-row",
                    Style = "height: auto; min-height: 38px; flex-shrink: 0; padding: 5px 10px; gap: 8px; border: 1px solid var(--border-soft); border-radius: 7px; background-color: var(--card-2);",
                    Children =
                    [
                        new Div { Class = (ClassValue)"rank", Children = [new Text((i + 1).ToString(CultureInfo.InvariantCulture))] },
                        new Div
                        {
                            Style = "flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 1px;",
                            Children =
                            [
                                new Text(aggregate.Name) { Class = (ClassValue)"strong-text" },
                                new Text(Loc.F("PID {0} · 样本 {1} · 峰值内存 {2:0.0}%", aggregate.Pid, aggregate.Samples, aggregate.PeakMemoryPercent)) { Class = (ClassValue)"core-head" },
                            ],
                        },
                        new Text(Loc.F("均 CPU {0}", Formatting.Percent(aggregate.AvgCpuPercent))) { Class = (ClassValue)"strong-text" },
                    ],
                };
                aggregateRow.Attributes["data-top-process"] = aggregate.Pid.ToString(CultureInfo.InvariantCulture);
                aggregateSection.Children.Add(aggregateRow);
            }
        }
        sideScroll.Children.Add(aggregateSection);
        sideChildren.Add(sideScroll);
        var side = new Div { Class = (ClassValue)"history-side", Children = sideChildren };

        return new Div
        {
            Class = (ClassValue)"content-page",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"card",
                    Style = "flex: 1; min-height: 0;",
                    Children =
                    [
                        toolbar,
                        new Div { Class = (ClassValue)"history-layout", Children = [main, side] },
                    ],
                },
            ],
        };
    }

    void BeginExport(HistoryFrame frame, int windowSeconds, HistoryMetric metric) => _ = ExportCsvAsync(frame, windowSeconds, metric);

    async Task ExportCsvAsync(HistoryFrame frame, int windowSeconds, HistoryMetric metric)
    {
        if (_store is not { } store) return;
        string suggested = $"awam-history-{windowSeconds}s-{metric.ToString().ToLowerInvariant()}-{DateTime.Now:yyyyMMdd-HHmmss}.csv";
        var result = await FileExport.SaveTextAsync(
            Root?.StorageProvider,
            Loc.T("导出历史 CSV"),
            suggested,
            "csv",
            Loc.T("CSV 文件"),
            "*.csv",
            HistoryCsv.Build(frame)).ConfigureAwait(true);
        if (result.Saved) store.Notify(Loc.F("已导出 {0} 个时间桶的历史数据（UTC 时间戳 + 5 项指标）为 CSV。", frame.BucketCount), NoticeKind.Success);
        else if (!result.Canceled) store.Notify(Loc.F("导出 CSV 失败：{0}", result.Error), NoticeKind.Error);
    }

    static string EventLabel(HistoryMetric metric) => metric switch
    {
        HistoryMetric.Cpu => Loc.T("CPU 高峰"),
        HistoryMetric.Memory => Loc.T("内存高峰"),
        HistoryMetric.Disk => Loc.T("磁盘高峰"),
        HistoryMetric.Net => Loc.T("网络高峰"),
        _ => Loc.T("GPU 高峰"),
    };

    static string EventPeakText(HistoryThresholdEvent historyEvent) => historyEvent.Metric is HistoryMetric.Disk or HistoryMetric.Net
        ? historyEvent.PeakValue.ToString("0.0", CultureInfo.InvariantCulture) + " MB/s"
        : Formatting.Percent(historyEvent.PeakValue);

    static string EventThresholdText(HistoryThresholdEvent historyEvent) => historyEvent.Metric is HistoryMetric.Disk or HistoryMetric.Net
        ? historyEvent.Threshold.ToString("0.#", CultureInfo.InvariantCulture) + " MB/s"
        : historyEvent.Threshold.ToString("0.#", CultureInfo.InvariantCulture) + "%";

    static string MetricLabel(HistoryMetric metric) => metric switch
    {
        HistoryMetric.Cpu => Loc.T("CPU 利用率"),
        HistoryMetric.Memory => Loc.T("内存使用率"),
        HistoryMetric.Disk => Loc.T("磁盘吞吐量"),
        HistoryMetric.Net => Loc.T("网络吞吐量"),
        _ => Loc.T("GPU 利用率"),
    };

    static string MetricDotClass(HistoryMetric metric) => metric switch
    {
        HistoryMetric.Cpu => "cpu",
        HistoryMetric.Memory => "memory",
        HistoryMetric.Disk => "disk",
        HistoryMetric.Net => "net",
        _ => "gpu",
    };

    static Color MetricColor(HistoryMetric metric, ChartPalette palette) => metric switch
    {
        HistoryMetric.Cpu => palette.Cpu,
        HistoryMetric.Memory => palette.Memory,
        HistoryMetric.Disk => palette.Disk,
        HistoryMetric.Net => palette.Net,
        _ => palette.Gpu,
    };

    static float BucketValue(HistoryFrame frame, long timestampMs, HistoryMetric metric)
    {
        var values = frame.For(metric);
        if (values.Length == 0 || frame.EndMs <= frame.StartMs) return 0f;
        double ratio = Math.Clamp((timestampMs - frame.StartMs) / (double)(frame.EndMs - frame.StartMs), 0.0, 1.0);
        int index = Math.Clamp((int)Math.Round(ratio * (values.Length - 1)), 0, values.Length - 1);
        return float.IsFinite(values[index]) ? values[index] : 0f;
    }

    static string AxisLabel(long timestampMs, int windowSeconds)
    {
        var t = DateTimeOffset.FromUnixTimeMilliseconds(timestampMs).ToLocalTime();
        if (windowSeconds >= 86400 * 2) return t.ToString("MM-dd", CultureInfo.InvariantCulture);
        if (windowSeconds >= 86400) return t.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
        return t.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
    }
}
