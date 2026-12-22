using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Awam.Core;

public interface IMonitorSampler : IDisposable
{
    string Name { get; }
    bool IsDemo { get; }
    MonitorSnapshot Sample(DateTimeOffset timestamp);
}

/// <summary>Deterministic demo sampler. Useful for UI validation, tests, screenshots, and machines without telemetry.</summary>
public sealed class DemoSystemSampler : IMonitorSampler
{
    readonly int _seed;
    long _tick;

    public DemoSystemSampler(DateTimeOffset start, long initialTick = 0, int seed = 20261215)
    {
        Start = start;
        _tick = Math.Max(0, initialTick);
        _seed = seed;
    }

    public DateTimeOffset Start { get; }
    public string Name => Localizer.T("演示采样器");
    public bool IsDemo => true;
    public long Tick => _tick;

    public MonitorSnapshot Sample(DateTimeOffset timestamp) =>
        DemoSnapshotFactory.Create(_tick++, timestamp, _seed);

    public void Dispose()
    {
    }
}

/// <summary>Fixed ring buffers for per-logical-core usage, used by the performance page grid.</summary>
public sealed class CoreUsageHistory
{
    public const int Capacity = 120;
    readonly long[] _times = new long[Capacity];
    float[][] _series = [];
    int _head;
    int _count;

    public int CoreCount => _series.Length;
    public int Count => _count;

    public void Append(ReadOnlySpan<float> cores, long timestampMs = 0)
    {
        if (_series.Length != cores.Length)
        {
            _series = new float[cores.Length][];
            for (int i = 0; i < _series.Length; i++) _series[i] = new float[Capacity];
            _head = 0;
            _count = 0;
        }
        int slot = _head;
        _times[slot] = timestampMs;
        for (int i = 0; i < cores.Length; i++)
            _series[i][slot] = cores[i];
        _head = (_head + 1) % Capacity;
        if (_count < Capacity) _count++;
    }

    /// <summary>Chronological timestamps aligned with the per-core series.</summary>
    public long[] GetSampleTimes()
    {
        var result = new long[_count];
        int start = (_head - _count + Capacity) % Capacity;
        for (int i = 0; i < result.Length; i++) result[i] = _times[(start + i) % Capacity];
        return result;
    }

    public float[] GetSeries(int core)
    {
        if ((uint)core >= (uint)_series.Length) return [];
        var result = new float[_count];
        int start = (_head - _count + Capacity * 2) % Capacity;
        for (int i = 0; i < _count; i++) result[i] = _series[core][(start + i) % Capacity];
        return result;
    }

    public void Clear()
    {
        _head = 0;
        _count = 0;
    }
}

public sealed class MonitorEngine : IDisposable
{
    readonly object _sampleGate = new();
    readonly object _loopGate = new();
    CancellationTokenSource? _cts;
    Task? _loopTask;
    long _sequence;
    long _lastProgressTicks = Stopwatch.GetTimestamp();

    public MonitorEngine(IMonitorSampler sampler, HistoryStore? history = null, CoreUsageHistory? coreHistory = null)
    {
        Sampler = sampler ?? throw new ArgumentNullException(nameof(sampler));
        History = history ?? new HistoryStore();
        CoreHistory = coreHistory ?? new CoreUsageHistory();
    }

    public IMonitorSampler Sampler { get; }
    public HistoryStore History { get; }
    public CoreUsageHistory CoreHistory { get; }
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(1);
    public volatile bool IsPaused;
    public MonitorSnapshot? LastSnapshot { get; private set; }
    public long SampleCount => _sequence;
    public string? LastError { get; private set; }
    /// <summary><see cref="Stopwatch"/> timestamp of the last sampling tick (written on the sampling thread).</summary>
    public long LastProgressTicks => Volatile.Read(ref _lastProgressTicks);

    /// <summary>Resets the liveness clock (used when starting/resuming so a paused engine is never treated as stalled).</summary>
    public void ResetProgressClock() => Volatile.Write(ref _lastProgressTicks, Stopwatch.GetTimestamp());

    /// <summary>Raised on the sampling thread after each successful sample and history append.</summary>
    public event Action<MonitorSnapshot>? SnapshotProduced;

    public void Start()
    {
        lock (_loopGate)
        {
            if (_cts is not null) return;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            ResetProgressClock();
            _loopTask = Task.Run(() => RunLoopAsync(token), token);
        }
    }

    public void Stop()
    {
        lock (_loopGate)
        {
            if (_cts is null) return;
            _cts.Cancel();
            _cts.Dispose();
            _cts = null;
            _loopTask = null;
        }
    }

    async Task RunLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                if (!IsPaused) Emit();
                using var timer = new PeriodicTimer(Interval);
                while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                {
                    if (IsPaused) continue;
                    Emit();
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            ErrorLog.Record("sample", "Monitor loop failed: " + ex.Message, ex);
        }
    }

    void Emit()
    {
        // Stamp at tick start: a sampler or subscriber that hangs never reaches the next tick, so the store's
        // watchdog can detect the stalled engine and replace it without touching the UI thread.
        Volatile.Write(ref _lastProgressTicks, Stopwatch.GetTimestamp());
        try
        {
            var snapshot = SampleOnce();
            SnapshotProduced?.Invoke(snapshot);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
    }

    public MonitorSnapshot SampleOnce()
    {
        lock (_sampleGate)
        {
            var timestamp = DateTimeOffset.Now;
            MonitorSnapshot snapshot;
            try
            {
                snapshot = Sampler.Sample(timestamp);
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                ErrorLog.Record("sample", "Sampling failed: " + ex.Message, ex);
                snapshot = new MonitorSnapshot
                {
                    Timestamp = timestamp,
                    IsDemo = Sampler.IsDemo,
                    IsEmpty = true,
                    Warning = Localizer.F("采样失败：{0}", ex.Message),
                };
            }
            snapshot.Sequence = ++_sequence;
            if (!snapshot.IsEmpty)
            {
                var sample = ToHistorySample(snapshot);
                History.Append(sample);
                CoreHistory.Append(snapshot.CpuPerCore, sample.TimestampMs);
                var top = BuildTopSet(snapshot);
                if (top is not null) History.AppendTop(top);
            }
            LastSnapshot = snapshot;
            return snapshot;
        }
    }

    public static TopProcessSet? BuildTopSet(MonitorSnapshot snapshot)
    {
        int count = Math.Min(5, snapshot.Processes.Length);
        if (count == 0) return null;
        Span<int> indices = stackalloc int[5];
        Span<double> values = stackalloc double[5];
        int filled = 0;
        double memTotal = Math.Max(1, snapshot.MemoryTotalBytes);
        for (int i = 0; i < snapshot.Processes.Length; i++)
        {
            double cpu = snapshot.Processes[i].CpuPercent;
            if (filled < count)
            {
                indices[filled] = i;
                values[filled] = cpu;
                filled++;
                // insertion sort by descending CPU
                for (int j = filled - 1; j > 0 && values[j] > values[j - 1]; j--)
                {
                    (values[j], values[j - 1]) = (values[j - 1], values[j]);
                    (indices[j], indices[j - 1]) = (indices[j - 1], indices[j]);
                }
            }
            else if (cpu > values[count - 1])
            {
                int pos = count - 1;
                while (pos > 0 && cpu > values[pos - 1])
                {
                    values[pos] = values[pos - 1];
                    indices[pos] = indices[pos - 1];
                    pos--;
                }
                values[pos] = cpu;
                indices[pos] = i;
            }
        }

        var entries = new TopProcessEntry[count];
        for (int i = 0; i < count; i++)
        {
            var p = snapshot.Processes[indices[i]];
            entries[i] = new TopProcessEntry(p.Pid, (float)p.CpuPercent, (float)(p.EffectivePrivateWorkingSetBytes * 100.0 / memTotal), p.FriendlyName, p.CreateTime100ns);
        }
        return new TopProcessSet(snapshot.Timestamp.ToUnixTimeMilliseconds(), entries);
    }

    /// <summary>Appends a synthetic history frame without invoking the sampler (used to seed demo mode).</summary>
    public void AppendSeeded(in MonitorSnapshot snapshot)
    {
        var sample = ToHistorySample(snapshot);
        History.Append(sample);
        CoreHistory.Append(snapshot.CpuPerCore, sample.TimestampMs);
        var top = BuildTopSet(snapshot);
        if (top is not null) History.AppendTop(top);
    }

    public static HistorySample ToHistorySample(in MonitorSnapshot s) => new(
        s.Timestamp.ToUnixTimeMilliseconds(),
        (float)s.CpuPercent,
        (float)s.MemoryPercent,
        (float)(s.DiskTotalBytesPerSec / 1048576.0),
        (float)(s.NetTotalBytesPerSec / 1048576.0),
        (float)(s.GpuAvailable ? s.GpuPercent : 0),
        (float)(s.NetRecvBytesPerSec / 1048576.0),
        (float)(s.NetSendBytesPerSec / 1048576.0));

    public void Dispose()
    {
        Stop();
        Sampler.Dispose();
    }
}

public static class DemoHistorySeeder
{
    public static MonitorSnapshot Seed(MonitorEngine engine, DateTimeOffset now, TimeSpan span, TimeSpan step, long initialTick = 0, int seed = 20261215)
    {
        if (step <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(step));
        long count = (long)(span.TotalMilliseconds / step.TotalMilliseconds);
        var start = now - span;
        MonitorSnapshot last = MonitorSnapshot.Empty;
        for (long i = 0; i < count; i++)
        {
            var ts = start + TimeSpan.FromMilliseconds(i * step.TotalMilliseconds);
            var snap = DemoSnapshotFactory.Create(initialTick + i, ts, seed);
            engine.AppendSeeded(snap);
            last = snap;
        }
        return last;
    }
}
