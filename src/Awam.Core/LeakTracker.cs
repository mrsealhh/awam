using System;
using System.Collections.Generic;

namespace Awam.Core;

public enum LeakKind
{
    Memory,
    Handles,
}

/// <summary>Why a finding was raised. Extreme handle counts are flagged immediately as an absolute condition, not as a trend.</summary>
public enum LeakTrigger
{
    Trend,
    ExtremeHandles,
}

/// <summary>
/// A suspected resource leak found by <see cref="LeakTracker"/>. The detector intentionally requires a long
/// observation window and a rising low-point floor, so transient spikes (opening many windows, a cache growing
/// once) do not trigger a false alarm. <see cref="Simulated"/> is only true for the explicit demo data source.
/// </summary>
public sealed record LeakFinding(
    LeakKind Kind,
    int Pid,
    long CreateTime100ns,
    string Name,
    long Baseline,
    long Current,
    long Growth,
    long SpanMs,
    bool Simulated = false,
    LeakTrigger Trigger = LeakTrigger.Trend)
{
    public double ObservedMinutes => Math.Max(0, SpanMs / 60000.0);

    public bool Matches(in ProcessInfo p) => p.Pid == Pid && p.CreateTime100ns == CreateTime100ns;
}

/// <summary>
/// Passive resource-leak detector adapted to Awam's commit-memory metric: records every 30 seconds, keeps the
/// last 60 minutes and flags a process only after at least 10 minutes when the 20%-segment floors rise
/// monotonically and the linear trend explains the series (r² ≥ 0.8). This mirrors Argus-style floor/trend
/// detection while focusing on private commit memory ("提交内存") and handles.
/// </summary>
public sealed class LeakTracker
{
    public const long RecordIntervalMs = 30_000;
    public const long RetainMs = 60 * 60_000;
    public const long MinimumSpanMs = 10 * 60_000;
    public const long MinimumMemoryGrowthBytes = 64L * 1024 * 1024;
    public const int MinimumHandles = 1_000;
    public const int ExtremeHandles = 100_000;

    readonly object _gate = new();
    readonly Dictionary<int, Instance> _instances = new();
    readonly HashSet<int> _live = [];
    readonly Dictionary<(int Pid, long Created), LeakFinding> _findings = new();
    LeakFinding[] _snapshot = [];
    long _lastRecordedMs = long.MinValue;

    sealed class Instance
    {
        public long Created;
        public long TimeBaseMs;
        public string Name = "";
        // Most processes are observed only a handful of times. Grow with the 30 s history.
        public readonly List<Sample> Samples = new(4);
    }

    // 16 bytes (long + int + int): seconds are relative to Instance.TimeBaseMs so the per-process
    // 60-minute sample history stays compact instead of carrying a full 24-byte timestamp record.
    readonly struct Sample
    {
        public readonly long CommitBytes;
        public readonly int TimeSec;
        public readonly int Handles;

        public Sample(int timeSec, long commitBytes, int handles)
        {
            TimeSec = timeSec;
            CommitBytes = commitBytes;
            Handles = handles;
        }
    }

    public LeakFinding[] Findings
    {
        get { lock (_gate) return _snapshot; }
    }

    public LeakFinding? Find(in ProcessInfo p)
    {
        lock (_gate)
            return _findings.TryGetValue((p.Pid, p.CreateTime100ns), out var finding) ? finding : null;
    }

    public void Reset()
    {
        lock (_gate) ResetCore();
    }

    void ResetCore()
    {
        _instances.Clear();
        _findings.Clear();
        _snapshot = [];
        _lastRecordedMs = long.MinValue;
    }

    public void Observe(MonitorSnapshot snapshot)
    {
        if (snapshot.IsEmpty || snapshot.IsDemo) return;
        long now = snapshot.Timestamp.ToUnixTimeMilliseconds();
        lock (_gate)
        {
            if (_lastRecordedMs != long.MinValue)
            {
                if (now < _lastRecordedMs)
                {
                    ResetCore();
                }
                else if (now - _lastRecordedMs < RecordIntervalMs)
                {
                    PruneFindings(snapshot);
                    return;
                }
            }
            _lastRecordedMs = now;

            var live = _live; // reused across samples
            live.Clear();
            live.EnsureCapacity(snapshot.Processes.Length);
            for (int i = 0; i < snapshot.Processes.Length; i++)
            {
                var p = snapshot.Processes[i];
                live.Add(p.Pid);
                if (!_instances.TryGetValue(p.Pid, out var instance) || instance.Created != p.CreateTime100ns)
                {
                    instance = new Instance { Created = p.CreateTime100ns, TimeBaseMs = now };
                    _instances[p.Pid] = instance;
                }
                instance.Name = p.FriendlyName;
                Record(instance, now, Math.Max(0, p.CommitBytes), Math.Max(0, p.Handles));
            }

            // Remove processes that exited (or whose PID was reused).
            if (_instances.Count > live.Count)
            {
                List<int>? dead = null;
                foreach (var pair in _instances)
                    if (!live.Contains(pair.Key)) (dead ??= []).Add(pair.Key);
                if (dead is not null)
                    foreach (int pid in dead) _instances.Remove(pid);
            }

            // O(n): walk the snapshot once and look instances up by PID (was O(n²) via FindProcess per instance).
            _findings.Clear();
            var processes = snapshot.Processes;
            for (int i = 0; i < processes.Length; i++)
            {
                ref readonly var process = ref processes[i];
                if (!_instances.TryGetValue(process.Pid, out var instance)) continue;
                var finding = Evaluate(instance, process);
                if (finding is not null) _findings[(finding.Pid, finding.CreateTime100ns)] = finding;
            }
            _snapshot = BuildSnapshot();
        }
    }

    void PruneFindings(MonitorSnapshot snapshot)
    {
        if (_findings.Count == 0) return;
        List<(int, long)>? gone = null;
        foreach (var key in _findings.Keys)
        {
            var p = snapshot.FindProcess(key.Pid);
            if (p is null || p.Value.CreateTime100ns != key.Created)
                (gone ??= []).Add(key);
        }
        if (gone is null) return;
        foreach (var key in gone) _findings.Remove(key);
        _snapshot = BuildSnapshot();
    }

    LeakFinding[] BuildSnapshot()
    {
        if (_findings.Count == 0) return [];
        var result = new LeakFinding[_findings.Count];
        int index = 0;
        foreach (var f in _findings.Values) result[index++] = f;
        Array.Sort(result, static (a, b) =>
        {
            int c = a.Kind.CompareTo(b.Kind);
            if (c != 0) return c;
            c = b.Growth.CompareTo(a.Growth);
            return c != 0 ? c : a.Pid.CompareTo(b.Pid);
        });
        return result;
    }

    static void Record(Instance instance, long nowMs, long commitBytes, int handles)
    {
        long offsetMs = Math.Max(0, nowMs - instance.TimeBaseMs);
        int timeSec = (int)Math.Clamp(offsetMs / 1000, 0, int.MaxValue);
        long cutoffSec = offsetMs / 1000 - RetainMs / 1000;
        var samples = instance.Samples;
        int drop = 0;
        while (drop < samples.Count && samples[drop].TimeSec < cutoffSec) drop++;
        if (drop > 0) samples.RemoveRange(0, drop);
        // Replace a same-timestamp record (for manual/replayed test clocks) instead of stacking duplicates.
        if (samples.Count > 0 && samples[^1].TimeSec == timeSec)
            samples[^1] = new Sample(timeSec, commitBytes, handles);
        else
            samples.Add(new Sample(timeSec, commitBytes, handles));
    }

    LeakFinding? Evaluate(Instance instance, in ProcessInfo process)
    {
        var samples = instance.Samples;
        if (samples.Count == 0) return null;
        long span = (samples[^1].TimeSec - samples[0].TimeSec) * 1000L;

        // Handle count far beyond normal operation is reported immediately (System pid 4 excluded).
        if (process.Pid != 4 && process.Handles >= ExtremeHandles)
            return new LeakFinding(LeakKind.Handles, process.Pid, process.CreateTime100ns, instance.Name,
                process.Handles, process.Handles, 0, span, Trigger: LeakTrigger.ExtremeHandles);

        if (samples.Count < 2) return null;

        if (TryGrowingFloor(samples, span, static s => s.CommitBytes, MinimumMemoryGrowthBytes, 2, out long memFloor, out long memGrowth))
            return new LeakFinding(LeakKind.Memory, process.Pid, process.CreateTime100ns, instance.Name,
                memFloor, Math.Max(0, process.CommitBytes), memGrowth, span);

        if (process.Handles >= MinimumHandles
            && TryGrowingFloor(samples, span, static s => s.Handles, MinimumHandles, 2, out long handleFloor, out long handleGrowth))
            return new LeakFinding(LeakKind.Handles, process.Pid, process.CreateTime100ns, instance.Name,
                handleFloor, Math.Max(0, process.Handles), handleGrowth, span);

        return null;
    }

    /// <summary>
    /// Argus-style floor/trend check: split the observed window into five equal time segments, require each
    /// segment's minimum ("floor") to be non-decreasing, require total floor rise to reach both an absolute
    /// minimum and half the starting floor, and require the linear fit to explain at least 80% of variance.
    /// </summary>
    static bool TryGrowingFloor(
        IReadOnlyList<Sample> samples,
        long span,
        Func<Sample, long> valueSelector,
        long absoluteMinimum,
        int relativeDivisor,
        out long firstFloor,
        out long rise)
    {
        firstFloor = 0;
        rise = 0;
        if (samples.Count < 2 || span < MinimumSpanMs) return false;

        long startTime = samples[0].TimeSec * 1000L;
        int Boundary(int segment)
        {
            for (int i = 0; i < samples.Count; i++)
                if ((samples[i].TimeSec * 1000L - startTime) * 5 >= span * segment) return i;
            return samples.Count;
        }

        int start = Boundary(1);
        if (start <= 0) return false;
        long floor = long.MaxValue;
        for (int i = 0; i < start; i++) floor = Math.Min(floor, valueSelector(samples[i]));
        if (floor == long.MaxValue) return false;
        long initialFloor = floor;
        long required = Math.Max(absoluteMinimum, initialFloor / Math.Max(1, relativeDivisor));

        long latest = valueSelector(samples[^1]);
        if (latest - initialFloor < required) return false;

        long previous = initialFloor;
        for (int segment = 2; segment <= 5; segment++)
        {
            int end = segment == 5 ? samples.Count : Boundary(segment);
            if (end <= start) return false;
            long segmentFloor = long.MaxValue;
            for (int i = start; i < end; i++) segmentFloor = Math.Min(segmentFloor, valueSelector(samples[i]));
            if (segmentFloor == long.MaxValue || segmentFloor < previous) return false;
            previous = segmentFloor;
            start = end;
        }
        long growth = previous - initialFloor;
        if (growth < required) return false;

        // Linear regression on offset x/y (milliseconds and byte/count units kept as doubles).
        double firstValue = valueSelector(samples[0]);
        double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0;
        for (int i = 0; i < samples.Count; i++)
        {
            double x = samples[i].TimeSec * 1000L - startTime;
            double y = valueSelector(samples[i]) - firstValue;
            sx += x; sy += y; sxx += x * x; syy += y * y; sxy += x * y;
        }
        double n = samples.Count;
        double covariance = n * sxy - sx * sy;
        double variance = (n * sxx - sx * sx) * (n * syy - sy * sy);
        if (!(covariance > 0 && variance > 0 && covariance * covariance >= 0.8 * variance)) return false;

        firstFloor = initialFloor;
        rise = growth;
        return true;
    }
}
