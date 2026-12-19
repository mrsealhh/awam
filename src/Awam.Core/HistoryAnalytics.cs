using System;
using System.Collections.Generic;

namespace Awam.Core;

/// <summary>
/// Per-metric high-load thresholds used by <see cref="HistoryAnalytics.DetectEvents"/>. CPU, memory and GPU are
/// percentages (0-100); disk and network are MiB/s. Non-finite or negative values disable that metric.
/// </summary>
public readonly record struct HistoryThresholds(
    double Cpu = 80d,
    double Memory = 85d,
    double Gpu = 80d,
    double Disk = 50d,
    double Net = 50d)
{
    public static HistoryThresholds Default => new(80d, 85d, 80d, 50d, 50d);
}

/// <summary>One contiguous period during which a metric stayed at or above its threshold.</summary>
public sealed record HistoryThresholdEvent(
    HistoryMetric Metric,
    long StartMs,
    long EndMs,
    long DurationMs,
    double PeakValue,
    long PeakTimestampMs,
    int Samples,
    double Threshold,
    string? Label = null);

public enum HistoryProcessSort
{
    AvgCpu,
    MaxCpu,
    PeakMemory,
}

/// <summary>
/// Aggregated per-process activity over a time range, built from the in-memory per-sample Top 5 snapshots only
/// (no per-process history is persisted or fabricated for older samples).
/// </summary>
public sealed record HistoryProcessAggregate(
    int Pid,
    string Name,
    int Samples,
    double AvgCpuPercent,
    double MaxCpuPercent,
    double AvgMemoryPercent,
    double PeakMemoryPercent,
    double TotalMemoryPercent,
    long FirstSeenMs,
    long LastSeenMs);

/// <summary>Pure, allocation-light history diagnostics shared by the UI and tests.</summary>
public static class HistoryAnalytics
{
    const int MetricCount = 5;

    /// <summary>
    /// Detects contiguous over-threshold runs in chronological samples. Runs are merged across gaps of at most
    /// 2× <paramref name="sampleIntervalMs"/>; a below-threshold sample or a larger gap ends the run.
    /// Results are ranked by peak value, then duration, then start time and limited to <paramref name="limit"/>.
    /// </summary>
    public static HistoryThresholdEvent[] DetectEvents(
        ReadOnlySpan<HistorySample> samples,
        long fromMs,
        long toMs,
        double sampleIntervalMs = 1000d,
        HistoryThresholds? thresholds = null,
        int limit = 10,
        int maxCandidates = 512)
    {
        if (samples.Length == 0 || fromMs > toMs || limit <= 0 || maxCandidates <= 0)
            return [];

        var limits = thresholds ?? HistoryThresholds.Default;
        Span<double> metricThresholds = stackalloc double[MetricCount];
        metricThresholds[0] = limits.Cpu;
        metricThresholds[1] = limits.Memory;
        metricThresholds[2] = limits.Gpu;
        metricThresholds[3] = limits.Disk;
        metricThresholds[4] = limits.Net;

        Span<bool> enabled = stackalloc bool[MetricCount];
        for (int m = 0; m < MetricCount; m++)
        {
            double threshold = metricThresholds[m];
            enabled[m] = double.IsFinite(threshold) && threshold >= 0d;
            if (!enabled[m]) metricThresholds[m] = double.NaN;
        }

        double interval = double.IsFinite(sampleIntervalMs) && sampleIntervalMs > 0d ? sampleIntervalMs : 1000d;
        long maxGapMs = Math.Max(1L, (long)Math.Ceiling(interval * 2d));

        Span<MetricRun> runs = stackalloc MetricRun[MetricCount];
        var candidates = new List<HistoryThresholdEvent>(Math.Min(maxCandidates, 32));
        int worstIndex = -1;

        void Finish(int metricIndex, in MetricRun run)
        {
            if (!run.Active || run.Samples <= 0) return;
            var candidate = new HistoryThresholdEvent(
                MetricFor(metricIndex),
                run.StartMs,
                run.EndMs,
                run.EndMs - run.StartMs,
                run.PeakValue,
                run.PeakTimestampMs,
                run.Samples,
                run.Threshold);
            if (candidates.Count < maxCandidates)
            {
                candidates.Add(candidate);
                if (candidates.Count == maxCandidates) worstIndex = FindWorst(candidates);
                return;
            }
            if (worstIndex < 0 || worstIndex >= candidates.Count) worstIndex = FindWorst(candidates);
            if (CompareRank(candidate, candidates[worstIndex]) < 0)
            {
                candidates[worstIndex] = candidate;
                worstIndex = FindWorst(candidates);
            }
        }

        for (int i = 0; i < samples.Length; i++)
        {
            HistorySample sample = samples[i];
            long ts = sample.TimestampMs;
            if (ts < fromMs || ts > toMs) continue;
            for (int m = 0; m < MetricCount; m++)
            {
                if (!enabled[m]) continue;
                double threshold = metricThresholds[m];
                double value = MetricValue(in sample, m);
                ref MetricRun run = ref runs[m];
                if (double.IsFinite(value) && value >= threshold)
                {
                    if (!run.Active)
                    {
                        run.Start(ts, value, threshold);
                    }
                    else if (ts - run.EndMs > maxGapMs)
                    {
                        Finish(m, in run);
                        run.Start(ts, value, threshold);
                    }
                    else
                    {
                        run.Add(ts, value);
                    }
                }
                else if (run.Active)
                {
                    Finish(m, in run);
                    run = default;
                }
            }
        }

        for (int m = 0; m < MetricCount; m++)
        {
            if (runs[m].Active) Finish(m, in runs[m]);
        }

        if (candidates.Count == 0) return [];
        candidates.Sort(static (a, b) => CompareRank(a, b));
        int count = Math.Min(limit, candidates.Count);
        var result = new HistoryThresholdEvent[count];
        for (int i = 0; i < count; i++) result[i] = candidates[i];
        return result;
    }

    /// <summary>Median positive spacing between consecutive samples (bounded sample set, no heap allocation).</summary>
    public static double EstimateSampleIntervalMs(ReadOnlySpan<HistorySample> samples, double fallbackMs = 1000d)
    {
        double fallback = double.IsFinite(fallbackMs) && fallbackMs > 0d ? fallbackMs : 1000d;
        if (samples.Length < 2) return fallback;

        const int MaxDeltas = 127;
        Span<long> deltas = stackalloc long[MaxDeltas];
        int count = 0;
        int step = Math.Max(1, (samples.Length - 1) / MaxDeltas);
        for (int i = 0; i + 1 < samples.Length && count < MaxDeltas; i += step)
        {
            long delta = samples[i + 1].TimestampMs - samples[i].TimestampMs;
            if (delta > 0) deltas[count++] = delta;
        }
        if (count == 0) return fallback;

        for (int i = 1; i < count; i++)
        {
            long value = deltas[i];
            int j = i - 1;
            while (j >= 0 && deltas[j] > value)
            {
                deltas[j + 1] = deltas[j];
                j--;
            }
            deltas[j + 1] = value;
        }
        return deltas[count / 2];
    }

    /// <summary>
    /// Aggregates Top process snapshots in [<paramref name="fromMs"/>, <paramref name="toMs"/>] by PID + process
    /// name (case-insensitive). Each snapshot entry counts as one sample for that process.
    /// </summary>
    public static HistoryProcessAggregate[] AggregateTopProcesses(
        IReadOnlyList<TopProcessSet>? sets,
        long fromMs,
        long toMs,
        int limit = 10,
        HistoryProcessSort sort = HistoryProcessSort.AvgCpu)
    {
        if (sets is null || sets.Count == 0 || fromMs > toMs || limit <= 0)
            return [];

        var indexByKey = new Dictionary<(int Pid, string Name), int>(32, ProcessKeyComparer.Instance);
        var accumulators = new List<Accumulator>(32);
        for (int s = 0; s < sets.Count; s++)
        {
            var set = sets[s];
            if (set is null) continue;
            long ts = set.TimestampMs;
            if (ts < fromMs || ts > toMs) continue;
            var entries = set.Entries;
            if (entries is null) continue;
            for (int e = 0; e < entries.Length; e++)
            {
                var entry = entries[e];
                string name = entry.Name ?? "";
                var key = (entry.Pid, name);
                if (!indexByKey.TryGetValue(key, out int index))
                {
                    index = accumulators.Count;
                    indexByKey[key] = index;
                    accumulators.Add(new Accumulator(entry.Pid, name, ts));
                }
                double cpu = double.IsFinite(entry.CpuPercent) ? Math.Max(0d, entry.CpuPercent) : 0d;
                double memory = double.IsFinite(entry.MemoryPercent) ? Math.Max(0d, entry.MemoryPercent) : 0d;
                var accumulator = accumulators[index];
                accumulator.Samples++;
                accumulator.CpuSum += cpu;
                if (cpu > accumulator.MaxCpuPercent) accumulator.MaxCpuPercent = cpu;
                accumulator.MemorySum += memory;
                if (memory > accumulator.PeakMemoryPercent) accumulator.PeakMemoryPercent = memory;
                if (ts < accumulator.FirstSeenMs) accumulator.FirstSeenMs = ts;
                if (ts > accumulator.LastSeenMs) accumulator.LastSeenMs = ts;
            }
        }

        if (accumulators.Count == 0) return [];
        var result = new HistoryProcessAggregate[accumulators.Count];
        for (int i = 0; i < accumulators.Count; i++)
        {
            var accumulator = accumulators[i];
            double inverse = accumulator.Samples > 0 ? 1d / accumulator.Samples : 0d;
            result[i] = new HistoryProcessAggregate(
                accumulator.Pid,
                accumulator.Name,
                accumulator.Samples,
                accumulator.CpuSum * inverse,
                accumulator.MaxCpuPercent,
                accumulator.MemorySum * inverse,
                accumulator.PeakMemoryPercent,
                accumulator.MemorySum,
                accumulator.FirstSeenMs,
                accumulator.LastSeenMs);
        }

        Comparison<HistoryProcessAggregate> comparison = sort switch
        {
            HistoryProcessSort.MaxCpu => static (a, b) => CompareAggregates(a, b, HistoryProcessSort.MaxCpu),
            HistoryProcessSort.PeakMemory => static (a, b) => CompareAggregates(a, b, HistoryProcessSort.PeakMemory),
            _ => static (a, b) => CompareAggregates(a, b, HistoryProcessSort.AvgCpu),
        };
        Array.Sort(result, comparison);
        if (result.Length <= limit) return result;
        var trimmed = new HistoryProcessAggregate[limit];
        Array.Copy(result, trimmed, limit);
        return trimmed;
    }

    static int CompareAggregates(HistoryProcessAggregate a, HistoryProcessAggregate b, HistoryProcessSort sort)
    {
        int compare = sort switch
        {
            HistoryProcessSort.MaxCpu => b.MaxCpuPercent.CompareTo(a.MaxCpuPercent),
            HistoryProcessSort.PeakMemory => b.PeakMemoryPercent.CompareTo(a.PeakMemoryPercent),
            _ => b.AvgCpuPercent.CompareTo(a.AvgCpuPercent),
        };
        if (compare != 0) return compare;
        compare = b.MaxCpuPercent.CompareTo(a.MaxCpuPercent);
        if (compare != 0) return compare;
        compare = b.PeakMemoryPercent.CompareTo(a.PeakMemoryPercent);
        if (compare != 0) return compare;
        compare = b.Samples.CompareTo(a.Samples);
        if (compare != 0) return compare;
        compare = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        if (compare != 0) return compare;
        return a.Pid.CompareTo(b.Pid);
    }

    static int CompareRank(HistoryThresholdEvent a, HistoryThresholdEvent b)
    {
        int compare = b.PeakValue.CompareTo(a.PeakValue);
        if (compare != 0) return compare;
        compare = b.DurationMs.CompareTo(a.DurationMs);
        if (compare != 0) return compare;
        compare = a.StartMs.CompareTo(b.StartMs);
        if (compare != 0) return compare;
        compare = a.Metric.CompareTo(b.Metric);
        if (compare != 0) return compare;
        return b.Samples.CompareTo(a.Samples);
    }

    static int FindWorst(List<HistoryThresholdEvent> candidates)
    {
        int worst = 0;
        for (int i = 1; i < candidates.Count; i++)
        {
            if (CompareRank(candidates[worst], candidates[i]) < 0) worst = i;
        }
        return worst;
    }

    static HistoryMetric MetricFor(int index) => index switch
    {
        0 => HistoryMetric.Cpu,
        1 => HistoryMetric.Memory,
        2 => HistoryMetric.Gpu,
        3 => HistoryMetric.Disk,
        _ => HistoryMetric.Net,
    };

    static double MetricValue(in HistorySample sample, int index) => index switch
    {
        0 => sample.Cpu,
        1 => sample.Memory,
        2 => sample.Gpu,
        3 => sample.Disk,
        _ => sample.Net,
    };

    struct MetricRun
    {
        public bool Active;
        public long StartMs;
        public long EndMs;
        public long PeakTimestampMs;
        public double PeakValue;
        public int Samples;
        public double Threshold;

        public void Start(long timestampMs, double value, double threshold)
        {
            Active = true;
            StartMs = timestampMs;
            EndMs = timestampMs;
            PeakTimestampMs = timestampMs;
            PeakValue = value;
            Samples = 1;
            Threshold = threshold;
        }

        public void Add(long timestampMs, double value)
        {
            if (timestampMs > EndMs) EndMs = timestampMs;
            Samples++;
            if (value > PeakValue)
            {
                PeakValue = value;
                PeakTimestampMs = timestampMs;
            }
        }
    }

    sealed class Accumulator
    {
        public Accumulator(int pid, string name, long firstSeenMs)
        {
            Pid = pid;
            Name = name;
            FirstSeenMs = firstSeenMs;
            LastSeenMs = firstSeenMs;
        }

        public int Pid { get; }
        public string Name { get; }
        public int Samples;
        public double CpuSum;
        public double MaxCpuPercent;
        public double MemorySum;
        public double PeakMemoryPercent;
        public long FirstSeenMs;
        public long LastSeenMs;
    }

    sealed class ProcessKeyComparer : IEqualityComparer<(int Pid, string Name)>
    {
        public static ProcessKeyComparer Instance { get; } = new();

        public bool Equals((int Pid, string Name) x, (int Pid, string Name) y) =>
            x.Pid == y.Pid && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((int Pid, string Name) obj) =>
            HashCode.Combine(obj.Pid, StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Name ?? ""));
    }
}
