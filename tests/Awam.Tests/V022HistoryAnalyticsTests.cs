using System;
using System.Globalization;
using System.Linq;
using Awam.App;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V022HistoryAnalyticsTests
{
    const long BaseMs = 1_700_000_000_000L;

    static HistorySample Sample(long timestampMs, float cpu = 0f, float memory = 30f, float disk = 0f, float net = 0f, float gpu = 0f) =>
        new(timestampMs, cpu, memory, disk, net, gpu);

    static HistoryProcessAggregate FindByPid(HistoryProcessAggregate[] items, int pid)
    {
        for (int i = 0; i < items.Length; i++)
            if (items[i].Pid == pid) return items[i];
        Assert.Fail("PID " + pid.ToString(CultureInfo.InvariantCulture) + " not found.");
        return null!;
    }

    [Fact]
    public void DefaultThresholds_MatchMcpHistory()
    {
        var thresholds = HistoryThresholds.Default;
        Assert.Equal(80d, thresholds.Cpu);
        Assert.Equal(85d, thresholds.Memory);
        Assert.Equal(80d, thresholds.Gpu);
        Assert.Equal(50d, thresholds.Disk);
        Assert.Equal(50d, thresholds.Net);
    }

    [Fact]
    public void DetectEvents_MergesCpuRuns_SplitsOnBelowAndGap_AndRanksByPeak()
    {
        var samples = new[]
        {
            Sample(0, 50f),
            Sample(1000, 85f),
            Sample(2000, 90f),
            Sample(3000, 86f),
            Sample(4000, 50f),
            Sample(5000, 81f),
            Sample(7000, 88f),
            Sample(10_000, 91f),
        };

        var events = HistoryAnalytics.DetectEvents(samples, 0, 20_000, sampleIntervalMs: 1000);

        Assert.Equal(3, events.Length);

        // Run 3: single isolated high sample, highest peak so it ranks first.
        Assert.Equal(HistoryMetric.Cpu, events[0].Metric);
        Assert.Equal(10_000, events[0].StartMs);
        Assert.Equal(10_000, events[0].EndMs);
        Assert.Equal(0, events[0].DurationMs);
        Assert.Equal(91d, events[0].PeakValue, 3);
        Assert.Equal(10_000, events[0].PeakTimestampMs);
        Assert.Equal(1, events[0].Samples);
        Assert.Equal(80d, events[0].Threshold, 3);

        // Run 1: 3 consecutive samples between 1000 and 3000, peak at 2000.
        Assert.Equal(HistoryMetric.Cpu, events[1].Metric);
        Assert.Equal(1000, events[1].StartMs);
        Assert.Equal(3000, events[1].EndMs);
        Assert.Equal(2000, events[1].DurationMs);
        Assert.Equal(90d, events[1].PeakValue, 3);
        Assert.Equal(2000, events[1].PeakTimestampMs);
        Assert.Equal(3, events[1].Samples);

        // Run 2: gap of 2000 ms (<= 2x interval) is bridged; a 3000 ms gap splits.
        Assert.Equal(HistoryMetric.Cpu, events[2].Metric);
        Assert.Equal(5000, events[2].StartMs);
        Assert.Equal(7000, events[2].EndMs);
        Assert.Equal(2000, events[2].DurationMs);
        Assert.Equal(88d, events[2].PeakValue, 3);
        Assert.Equal(7000, events[2].PeakTimestampMs);
        Assert.Equal(2, events[2].Samples);
    }

    [Fact]
    public void DetectEvents_DetectsMemoryGpuDiskAndNetEvents()
    {
        var samples = new[]
        {
            Sample(0, 10f, 20f, 0f, 0f, 0f),
            Sample(1000, 10f, 86f, 51f, 52f, 81f),
            Sample(2000, 10f, 90f, 55f, 60f, 85f),
            Sample(3000, 10f, 20f, 10f, 10f, 20f),
        };

        var events = HistoryAnalytics.DetectEvents(samples, 0, 4000, sampleIntervalMs: 1000);

        Assert.Equal(4, events.Length);
        Assert.Equal(HistoryMetric.Memory, events[0].Metric);
        Assert.Equal(90d, events[0].PeakValue, 3);
        Assert.Equal(85d, events[0].Threshold, 3);
        Assert.Equal(1000, events[0].StartMs);
        Assert.Equal(2000, events[0].EndMs);
        Assert.Equal(1000, events[0].DurationMs);
        Assert.Equal(2, events[0].Samples);

        Assert.Equal(HistoryMetric.Gpu, events[1].Metric);
        Assert.Equal(85d, events[1].PeakValue, 3);
        Assert.Equal(80d, events[1].Threshold, 3);

        Assert.Equal(HistoryMetric.Net, events[2].Metric);
        Assert.Equal(60d, events[2].PeakValue, 3);
        Assert.Equal(50d, events[2].Threshold, 3);

        Assert.Equal(HistoryMetric.Disk, events[3].Metric);
        Assert.Equal(55d, events[3].PeakValue, 3);
        Assert.Equal(50d, events[3].Threshold, 3);
    }

    [Fact]
    public void DetectEvents_SupportsCustomThresholds_AndDisabledMetrics()
    {
        var samples = new[]
        {
            new HistorySample(1000, 55f, 60f, 20f, 20f, 30f),
            new HistorySample(2000, 40f, 40f, 0f, 0f, 0f),
        };
        var custom = new HistoryThresholds(Cpu: 50, Memory: 50, Gpu: 20, Disk: 10, Net: 15);
        var events = HistoryAnalytics.DetectEvents(samples, 0, 5000, 1000, custom);
        Assert.Equal(5, events.Length);
        foreach (var item in events)
        {
            switch (item.Metric)
            {
                case HistoryMetric.Cpu:
                    Assert.Equal(50d, item.Threshold, 3);
                    Assert.Equal(55d, item.PeakValue, 3);
                    break;
                case HistoryMetric.Memory:
                    Assert.Equal(50d, item.Threshold, 3);
                    Assert.Equal(60d, item.PeakValue, 3);
                    break;
                case HistoryMetric.Gpu:
                    Assert.Equal(20d, item.Threshold, 3);
                    Assert.Equal(30d, item.PeakValue, 3);
                    break;
                case HistoryMetric.Disk:
                    Assert.Equal(10d, item.Threshold, 3);
                    Assert.Equal(20d, item.PeakValue, 3);
                    break;
                case HistoryMetric.Net:
                    Assert.Equal(15d, item.Threshold, 3);
                    Assert.Equal(20d, item.PeakValue, 3);
                    break;
            }
            Assert.Equal(1000, item.StartMs);
            Assert.Equal(1, item.Samples);
        }

        var cpuOnly = new HistoryThresholds(Cpu: 50, Memory: double.NaN, Gpu: double.PositiveInfinity, Disk: -1, Net: double.PositiveInfinity);
        var filtered = HistoryAnalytics.DetectEvents(samples, 0, 5000, 1000, cpuOnly);
        Assert.Single(filtered);
        Assert.Equal(HistoryMetric.Cpu, filtered[0].Metric);
        Assert.Equal(55d, filtered[0].PeakValue, 3);
    }

    [Fact]
    public void DetectEvents_ReturnsEmptyAndHonorsRangeLimitAndCandidateCap()
    {
        var low = new[] { Sample(0, 10f, 10f), Sample(1000, 20f, 20f), Sample(2000, 30f, 30f) };
        Assert.Empty(HistoryAnalytics.DetectEvents(low, 0, 3000, 1000));

        var ranged = new[]
        {
            Sample(1000, 90f, 10f),
            Sample(5000, 50f, 10f),
            Sample(10_000, 95f, 10f),
        };
        var within = HistoryAnalytics.DetectEvents(ranged, 5000, 15_000, 1000);
        Assert.Single(within);
        Assert.Equal(10_000, within[0].StartMs);
        Assert.Equal(95d, within[0].PeakValue, 3);

        Assert.Empty(HistoryAnalytics.DetectEvents(ranged, 10, 5, 1000));
        Assert.Empty(HistoryAnalytics.DetectEvents(ranged, 0, 20_000, 1000, limit: 0));

        var multiMetric = new[] { new HistorySample(1000, 82f, 90f, 0f, 0f, 85f) };
        var limited = HistoryAnalytics.DetectEvents(multiMetric, 0, 2000, 1000, limit: 2);
        Assert.Equal(2, limited.Length);
        Assert.Equal(HistoryMetric.Memory, limited[0].Metric);
        Assert.Equal(HistoryMetric.Gpu, limited[1].Metric);

        var capped = HistoryAnalytics.DetectEvents(multiMetric, 0, 2000, 1000, limit: 5, maxCandidates: 1);
        Assert.Single(capped);
        Assert.Equal(90d, capped[0].PeakValue, 3);
        Assert.Equal(HistoryMetric.Memory, capped[0].Metric);
    }

    [Fact]
    public void EstimateSampleIntervalMs_UsesMedianPositiveSpacing()
    {
        var samples = new[]
        {
            Sample(0), Sample(1000), Sample(2000), Sample(3000), Sample(8000), Sample(9000),
        };
        Assert.Equal(1000d, HistoryAnalytics.EstimateSampleIntervalMs(samples), 3);
        Assert.Equal(1000d, HistoryAnalytics.EstimateSampleIntervalMs(new[] { Sample(0) }), 3);
    }

    [Fact]
    public void AggregateTopProcesses_MergesCaseInsensitive_ComputesStats_FiltersAndSorts()
    {
        var sets = new[]
        {
            new TopProcessSet(0, new[]
            {
                new TopProcessEntry(1, 10f, 5f, "alpha"),
                new TopProcessEntry(2, 30f, 10f, "beta"),
                new TopProcessEntry(4, 35f, 1f, "delta"),
            }),
            new TopProcessSet(1000, new[]
            {
                new TopProcessEntry(1, 30f, 15f, "ALPHA"),
                new TopProcessEntry(2, 10f, 60f, "beta"),
                new TopProcessEntry(4, 35f, 1f, "delta"),
            }),
            new TopProcessSet(2000, new[]
            {
                new TopProcessEntry(1, 40f, 10f, "alpha"),
            }),
            new TopProcessSet(3000, new[]
            {
                new TopProcessEntry(1, 99f, 99f, "alpha"),
            }),
        };

        var byAvg = HistoryAnalytics.AggregateTopProcesses(sets, 0, 2000, limit: 10);
        Assert.Equal(3, byAvg.Length);
        Assert.Equal("delta", byAvg[0].Name);
        Assert.Equal("alpha", byAvg[1].Name);
        Assert.Equal("beta", byAvg[2].Name);

        var alpha = FindByPid(byAvg, 1);
        Assert.Equal("alpha", alpha.Name); // first-seen casing preserved while ALPHA merged by name
        Assert.Equal(3, alpha.Samples);
        Assert.Equal(80d / 3d, alpha.AvgCpuPercent, 6);
        Assert.Equal(40d, alpha.MaxCpuPercent, 6);
        Assert.Equal(10d, alpha.AvgMemoryPercent, 6);
        Assert.Equal(15d, alpha.PeakMemoryPercent, 6);
        Assert.Equal(30d, alpha.TotalMemoryPercent, 6);
        Assert.Equal(0, alpha.FirstSeenMs);
        Assert.Equal(2000, alpha.LastSeenMs);

        var beta = FindByPid(byAvg, 2);
        Assert.Equal(2, beta.Samples);
        Assert.Equal(20d, beta.AvgCpuPercent, 6);
        Assert.Equal(30d, beta.MaxCpuPercent, 6);
        Assert.Equal(35d, beta.AvgMemoryPercent, 6);
        Assert.Equal(60d, beta.PeakMemoryPercent, 6);
        Assert.Equal(70d, beta.TotalMemoryPercent, 6);

        var byMax = HistoryAnalytics.AggregateTopProcesses(sets, 0, 2000, limit: 10, sort: HistoryProcessSort.MaxCpu);
        Assert.Equal("alpha", byMax[0].Name);
        Assert.Equal("delta", byMax[1].Name);
        Assert.Equal("beta", byMax[2].Name);

        var byMemory = HistoryAnalytics.AggregateTopProcesses(sets, 0, 2000, limit: 10, sort: HistoryProcessSort.PeakMemory);
        Assert.Equal("beta", byMemory[0].Name);

        var limited = HistoryAnalytics.AggregateTopProcesses(sets, 0, 2000, limit: 2);
        Assert.Equal(2, limited.Length);
        Assert.Equal("delta", limited[0].Name);
        Assert.Equal("alpha", limited[1].Name);

        var single = HistoryAnalytics.AggregateTopProcesses(sets, 0, 2000, limit: 1);
        Assert.Single(single);
        Assert.Equal("delta", single[0].Name);

        var subset = HistoryAnalytics.AggregateTopProcesses(sets, 900, 1500, limit: 10);
        Assert.Equal(3, subset.Length);
        Assert.All(subset, item => Assert.Equal(1, item.Samples));

        Assert.Empty(HistoryAnalytics.AggregateTopProcesses(sets, 5000, 6000));
        Assert.Empty(HistoryAnalytics.AggregateTopProcesses(sets, 2000, 1000));
        Assert.Empty(HistoryAnalytics.AggregateTopProcesses(sets, 0, 2000, limit: 0));
        Assert.Empty(HistoryAnalytics.AggregateTopProcesses(null, 0, 2000));
        Assert.Empty(HistoryAnalytics.AggregateTopProcesses(Array.Empty<TopProcessSet>(), 0, 2000));
    }

    [Fact]
    public void HistoryStore_CopyRangeSamples_ForEachAndStride()
    {
        var store = new HistoryStore(capacity: 200, topCapacity: 8);
        for (int i = 0; i < 100; i++)
            store.Append(new HistorySample(i * 1000L, i, i, i, i, i));

        var range = store.CopyRangeSamples(10_000, 20_000, out int stride, maxSamples: 100);
        Assert.Equal(1, stride);
        Assert.Equal(11, range.Length);
        Assert.Equal(10_000, range[0].TimestampMs);
        Assert.Equal(20_000, range[^1].TimestampMs);

        var capped = store.CopyRangeSamples(10_000, 20_000, out int cappedStride, maxSamples: 5);
        Assert.Equal(3, cappedStride);
        Assert.Equal(4, capped.Length); // indices 10, 13, 16, 19
        Assert.Equal(10_000, capped[0].TimestampMs);
        Assert.Equal(13_000, capped[1].TimestampMs);
        Assert.Equal(19_000, capped[^1].TimestampMs);

        var all = store.CopyRangeSamples(10_000, 12_000);
        Assert.Equal(3, all.Length);
        Assert.Empty(store.CopyRangeSamples(5000, 4000, out _));
        Assert.Empty(store.CopyRangeSamples(200_000, 300_000, out _));

        int visited = 0;
        long previous = -1;
        bool ordered = true;
        int count = store.ForEachSample(10_000, 12_000, sample =>
        {
            visited++;
            if (sample.TimestampMs < previous) ordered = false;
            previous = sample.TimestampMs;
        });
        Assert.Equal(3, count);
        Assert.Equal(3, visited);
        Assert.True(ordered);
        Assert.Equal(0, store.ForEachSample(5000, 4000, _ => { Assert.Fail("out-of-range sample visited"); }));
    }

    [Fact]
    public void HistoryStore_FindThresholdEvents_FiltersRangeAndSupportsThresholds()
    {
        var store = new HistoryStore(capacity: 100, topCapacity: 4);
        var samples = new[]
        {
            Sample(0, 10f),
            Sample(1000, 85f),
            Sample(2000, 90f),
            Sample(3000, 82f),
            Sample(4000, 10f),
            Sample(5000, 50f),
            Sample(10_000, 95f),
            Sample(11_000, 96f),
        };
        store.AppendMany(samples);

        var all = store.FindThresholdEvents(0, 20_000);
        Assert.Equal(2, all.Length);
        Assert.Equal(96d, all[0].PeakValue, 3);
        Assert.Equal(10_000, all[0].StartMs);
        Assert.Equal(11_000, all[0].EndMs);
        Assert.Equal(2, all[0].Samples);
        Assert.Equal(90d, all[1].PeakValue, 3);
        Assert.Equal(1000, all[1].StartMs);
        Assert.Equal(3000, all[1].EndMs);
        Assert.Equal(3, all[1].Samples);

        var early = store.FindThresholdEvents(0, 5000, sampleIntervalMs: 1000);
        Assert.Single(early);
        Assert.Equal(1000, early[0].StartMs);
        Assert.Equal(90d, early[0].PeakValue, 3);

        var late = store.FindThresholdEvents(4000, 20_000, sampleIntervalMs: 1000);
        Assert.Single(late);
        Assert.Equal(10_000, late[0].StartMs);
        Assert.Equal(96d, late[0].PeakValue, 3);

        var custom = new HistoryThresholds(Cpu: 45, Memory: double.NaN, Gpu: double.NaN, Disk: double.NaN, Net: double.NaN);
        var lowered = store.FindThresholdEvents(0, 20_000, thresholds: custom);
        Assert.Equal(3, lowered.Length);
        Assert.Equal(96d, lowered[0].PeakValue, 3);
        Assert.Equal(90d, lowered[1].PeakValue, 3);
        Assert.Equal(50d, lowered[2].PeakValue, 3);
        Assert.Equal(5000, lowered[2].StartMs);
        Assert.All(lowered, item => Assert.Equal(45d, item.Threshold, 3));

        Assert.Empty(store.FindThresholdEvents(20_000, 10_000));
        Assert.Empty(store.FindThresholdEvents(0, 20_000, limit: 0));
        Assert.Empty(store.FindThresholdEvents(30_000, 40_000));
    }

    [Fact]
    public void HistoryStore_QueryTopProcesses_FiltersWrapsAndAggregates()
    {
        var store = new HistoryStore(capacity: 100, topCapacity: 4);
        long initialTopVersion = store.TopVersion;
        for (int i = 0; i < 5; i++)
        {
            store.AppendTop(new TopProcessSet(i * 1000L, new[]
            {
                new TopProcessEntry(10, 10f + i * 5f, 4f + i, "worker"),
                new TopProcessEntry(20, 2f, 10f, "helper"),
            }));
        }
        Assert.Equal(initialTopVersion + 5, store.TopVersion);
        Assert.True(store.TryGetTopTimeRange(out long topOldest, out long topNewest));
        Assert.Equal(1000, topOldest);
        Assert.Equal(4000, topNewest);

        Assert.Empty(store.GetTopSets(0, 500));
        var sets = store.GetTopSets(1000, 3000);
        Assert.Equal(3, sets.Length);
        Assert.Equal(1000, sets[0].TimestampMs);
        Assert.Equal(2000, sets[1].TimestampMs);
        Assert.Equal(3000, sets[2].TimestampMs);

        var aggregated = store.QueryTopProcesses(1000, 3000);
        Assert.Equal(2, aggregated.Length);
        var worker = aggregated[0];
        Assert.Equal(10, worker.Pid);
        Assert.Equal("worker", worker.Name);
        Assert.Equal(3, worker.Samples);
        Assert.Equal(20d, worker.AvgCpuPercent, 3);
        Assert.Equal(25d, worker.MaxCpuPercent, 3);
        Assert.Equal(6d, worker.AvgMemoryPercent, 3);
        Assert.Equal(7d, worker.PeakMemoryPercent, 3);
        Assert.Equal(18d, worker.TotalMemoryPercent, 3);
        Assert.Equal(1000, worker.FirstSeenMs);
        Assert.Equal(3000, worker.LastSeenMs);

        var helper = aggregated[1];
        Assert.Equal(20, helper.Pid);
        Assert.Equal(3, helper.Samples);
        Assert.Equal(2d, helper.AvgCpuPercent, 3);
        Assert.Equal(10d, helper.PeakMemoryPercent, 3);
        Assert.Equal(30d, helper.TotalMemoryPercent, 3);

        var topOne = store.QueryTopProcesses(1000, 3000, limit: 1);
        Assert.Single(topOne);
        Assert.Equal(10, topOne[0].Pid);

        var maxSorted = store.QueryTopProcesses(1000, 3000, limit: 10, sort: HistoryProcessSort.MaxCpu);
        Assert.Equal(10, maxSorted[0].Pid);
        var memorySorted = store.QueryTopProcesses(1000, 3000, limit: 10, sort: HistoryProcessSort.PeakMemory);
        Assert.Equal(20, memorySorted[0].Pid);

        var subset = store.QueryTopProcesses(2000, 3000);
        Assert.Equal(10, subset[0].Pid);
        Assert.Equal(2, subset[0].Samples);
        Assert.Equal(22.5d, subset[0].AvgCpuPercent, 3);

        Assert.Empty(store.QueryTopProcesses(0, 500));
        Assert.Empty(store.QueryTopProcesses(5000, 6000));
        Assert.Empty(store.QueryTopProcesses(3000, 1000));
        Assert.Empty(store.QueryTopProcesses(1000, 3000, limit: 0));

        long previousVersion = store.TopVersion;
        store.Clear();
        Assert.True(store.TopVersion > previousVersion);
        Assert.False(store.TryGetTopTimeRange(out _, out _));
        Assert.Empty(store.GetTopSets(long.MinValue, long.MaxValue));
        Assert.Empty(store.QueryTopProcesses(long.MinValue, long.MaxValue));
    }

    [Fact]
    public void HistoryPage_Demo_ShowsEventsAndTopProcesses_AndEventClickSelectsPeak()
    {
        Loc.Set(AppLanguage.ZhHans);
        try
        {
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.History, light: true, frames: 6);

            var eventsPanel = session.FindById("history-events");
            Assert.NotNull(eventsPanel);
            var topPanel = session.FindById("history-top-processes");
            Assert.NotNull(topPanel);
            Assert.NotNull(session.FindById("history-export"));
            Assert.NotNull(session.FindById("history-window-60"));
            Assert.NotNull(session.FindById("history-metric-memory"));

            Assert.Contains("高负载事件", eventsPanel!.TextContent);
            Assert.Contains("时段 Top 进程", topPanel!.TextContent);

            var event0 = session.FindById("history-event-0");
            Assert.NotNull(event0);
            string peakText = event0!.GetAttribute("data-event-peak") ?? "";
            Assert.True(long.TryParse(peakText, NumberStyles.Integer, CultureInfo.InvariantCulture, out long peakMs));
            Assert.True(peakMs > 0);

            session.Click(event0);
            Assert.NotNull(session.FindById("history-latest"));
            var header = session.Descendants().First(e => e.ClassName.Contains("perf-header", StringComparison.Ordinal));
            Assert.Contains("所选时刻", header.TextContent);
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(AppLanguage.ZhHans);
        }
    }

    [Fact]
    public void HistoryPage_InjectedHistory_ShowsCpuEventAndTopAggregates_AndClickJumpsToPeak()
    {
        Loc.Set(AppLanguage.ZhHans);
        try
        {
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            store.History.Clear();
            for (int i = 0; i < 60; i++)
            {
                long ts = BaseMs + i * 1000L;
                float cpu = i is >= 10 and <= 20 ? (i == 15 ? 95f : 90f) : 20f;
                store.History.Append(new HistorySample(ts, cpu, 40f, 0f, 0f, 0f));
                store.History.AppendTop(new TopProcessSet(ts, new[]
                {
                    new TopProcessEntry(100, 25f, 12f, "worker.exe"),
                    new TopProcessEntry(200, 5f, 8f, "helper.exe"),
                }));
            }

            using var session = HeadlessSession.Start(store, AwamPage.History, light: true, frames: 6);
            var event0 = session.FindById("history-event-0");
            Assert.NotNull(event0);
            Assert.Equal("cpu", event0!.GetAttribute("data-history-event"));
            Assert.Equal((BaseMs + 15_000).ToString(CultureInfo.InvariantCulture), event0.GetAttribute("data-event-peak"));
            Assert.Contains("CPU 高峰", event0.TextContent);
            Assert.Contains("峰值 95.0%", event0.TextContent);
            Assert.Contains("11 个样本", event0.TextContent);
            Assert.Contains("阈值 80%", event0.TextContent);

            var topPanel = session.FindById("history-top-processes");
            Assert.NotNull(topPanel);
            Assert.Contains("worker.exe", topPanel!.TextContent);
            Assert.Contains("helper.exe", topPanel.TextContent);
            Assert.Contains("PID 100", topPanel.TextContent);
            Assert.Contains("样本 60", topPanel.TextContent);
            Assert.Contains("峰值内存 12.0%", topPanel.TextContent);

            session.Click(event0);
            Assert.NotNull(session.FindById("history-latest"));
            var header = session.Descendants().First(e => e.ClassName.Contains("perf-header", StringComparison.Ordinal));
            Assert.Contains("所选时刻", header.TextContent);
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(AppLanguage.ZhHans);
        }
    }

    [Fact]
    public void HistoryPage_EmptyHistory_ShowsContainersAndEmptyStates()
    {
        Loc.Set(AppLanguage.ZhHans);
        try
        {
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            store.History.Clear();
            using var session = HeadlessSession.Start(store, AwamPage.History, light: true, frames: 5);

            var eventsPanel = session.FindById("history-events");
            Assert.NotNull(eventsPanel);
            var topPanel = session.FindById("history-top-processes");
            Assert.NotNull(topPanel);
            Assert.Contains("所选范围未检测到明显高负载时段", eventsPanel!.TextContent);
            Assert.Contains("该时段没有 Top 进程快照", topPanel!.TextContent);
            Assert.Null(session.FindById("history-event-0"));
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(AppLanguage.ZhHans);
        }
    }

    [Fact]
    public void HistoryPage_TopProcessPanel_UpdatesWhenOnlyTopSetArrives()
    {
        Loc.Set(AppLanguage.ZhHans);
        try
        {
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            store.History.Clear();
            for (int i = 0; i < 10; i++)
            {
                long ts = BaseMs + i * 1000L;
                store.History.Append(new HistorySample(ts, 20f, 30f, 0f, 0f, 0f));
            }
            store.History.AppendTop(new TopProcessSet(BaseMs + 5000, new[]
            {
                new TopProcessEntry(1, 20f, 5f, "old.exe"),
            }));

            using var session = HeadlessSession.Start(store, AwamPage.History, light: true, frames: 6);
            var panel = session.FindById("history-top-processes");
            Assert.NotNull(panel);
            Assert.Contains("old.exe", panel!.TextContent);

            store.History.AppendTop(new TopProcessSet(BaseMs + 6000, new[]
            {
                new TopProcessEntry(2, 30f, 8f, "new.exe"),
            }));
            var snapshot = store.Snapshot.Peek();
            store.Snapshot.Value = snapshot with { Sequence = snapshot.Sequence + 1 };
            session.Settle(4);

            panel = session.FindById("history-top-processes");
            Assert.NotNull(panel);
            Assert.Contains("new.exe", panel!.TextContent);
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(AppLanguage.ZhHans);
        }
    }

    [Fact]
    public void V022HistoryStrings_HaveAllSevenTranslationsAndPreservePlaceholders()
    {
        string[] keys =
        [
            "高负载事件",
            "阈值：CPU {0}% · 内存 {1}% · GPU {2}% · 磁盘 {3} MB/s · 网络 {4} MB/s",
            "点击事件可跳转到峰值时刻",
            "所选范围未检测到明显高负载时段",
            "CPU 高峰",
            "内存高峰",
            "磁盘高峰",
            "网络高峰",
            "GPU 高峰",
            "{0} · {1}–{2} · 峰值 {3}",
            "持续 {0} · {1} 个样本 · 阈值 {2}",
            "时段 Top 进程",
            "所选时间范围内按采样点 Top 5 快照聚合（仅覆盖最近约 4.8 小时内存快照）",
            "该时段没有 Top 进程快照",
            "仅使用内存中保留的最近约 4.8 小时 Top 5 快照，不伪造更早的逐进程历史。",
            "按平均 CPU 排序 · 所选时间范围内聚合",
            "PID {0} · 样本 {1} · 峰值内存 {2:0.0}%",
            "均 CPU {0}",
        ];

        var languages = Enum.GetValues<AppLanguage>();
        Assert.Equal(7, languages.Length);
        Localizer.ClearMissingKeys();
        try
        {
            foreach (var language in languages)
            {
                foreach (string key in keys)
                {
                    string translated = Localizer.Translate(language, key);
                    Assert.False(string.IsNullOrWhiteSpace(translated), language + ": " + key);
                    for (int placeholder = 0; placeholder <= 4; placeholder++)
                    {
                        if (HasPlaceholder(key, placeholder))
                            Assert.True(HasPlaceholder(translated, placeholder), language + " lost placeholder {" + placeholder + "}: " + key);
                    }
                    string formatted = Localizer.Format(language, key, 80d, 85d, 80d, 50d, 50d);
                    Assert.False(string.IsNullOrWhiteSpace(formatted));
                }
            }
            Assert.Empty(Localizer.MissingKeys);
        }
        finally
        {
            Localizer.ClearMissingKeys();
        }
        Assert.Equal("High-load events", Localizer.Translate(AppLanguage.English, "高负载事件"));
        Assert.Equal("CPU peak", Localizer.Translate(AppLanguage.English, "CPU 高峰"));
        Assert.Equal("CPU 高峰", Localizer.Translate(AppLanguage.ZhHans, "CPU 高峰"));
    }

    static bool HasPlaceholder(string text, int index)
    {
        string token = "{" + index.ToString(CultureInfo.InvariantCulture);
        int position = 0;
        while ((position = text.IndexOf(token, position, StringComparison.Ordinal)) >= 0)
        {
            int after = position + token.Length;
            if (after < text.Length && (text[after] == '}' || text[after] == ':')) return true;
            position = after;
        }
        return false;
    }
}
