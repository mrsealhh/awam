using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Awam.Core;

public readonly record struct HistorySample(long TimestampMs, float Cpu, float Memory, float Disk, float Net, float Gpu, float NetRecv = 0, float NetSend = 0);

public enum HistoryMetric
{
    Cpu,
    Memory,
    Disk,
    Net,
    Gpu,
}

/// <summary>One query result for a history chart. Arrays are bucket-aligned; NaN means "no sample for this bucket".</summary>
public sealed class HistoryFrame
{
    public static readonly HistoryFrame Empty = new()
    {
        Cpu = [], Memory = [], Disk = [], Net = [], Gpu = [], NetRecv = [], NetSend = [],
        BucketCount = 0, StartMs = 0, EndMs = 0, BucketMs = 0, SamplesInRange = 0,
    };

    public float[] Cpu { get; init; } = [];
    public float[] Memory { get; init; } = [];
    public float[] Disk { get; init; } = [];
    public float[] Net { get; init; } = [];
    public float[] Gpu { get; init; } = [];
    public float[] NetRecv { get; init; } = [];
    public float[] NetSend { get; init; } = [];
    // Raw live frames use actual sample times; aggregated history keeps its regular bucket axis.
    public long[]? SampleTimes { get; init; }
    public int BucketCount { get; init; }
    public long StartMs { get; init; }
    public long EndMs { get; init; }
    public double BucketMs { get; init; }
    public int SamplesInRange { get; init; }

    public float[] For(HistoryMetric metric) => metric switch
    {
        HistoryMetric.Cpu => Cpu,
        HistoryMetric.Memory => Memory,
        HistoryMetric.Disk => Disk,
        HistoryMetric.Net => Net,
        _ => Gpu,
    };

    public float Max(HistoryMetric metric)
    {
        var data = For(metric);
        float max = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float v = data[i];
            if (!float.IsNaN(v) && v > max) max = v;
        }
        return max;
    }
}

public readonly record struct TopProcessEntry(int Pid, float CpuPercent, float MemoryPercent, string Name, long CreateTime100ns = 0);

public sealed class TopProcessSet
{
    public TopProcessSet(long timestampMs, TopProcessEntry[] entries)
    {
        TimestampMs = timestampMs;
        Entries = entries;
    }

    public long TimestampMs { get; }
    public TopProcessEntry[] Entries { get; }
}

/// <summary>
/// Fixed-capacity, chunked ring buffer for long history. Chunks are allocated lazily, so an idle app only pays for
/// samples it has actually collected. Each sample is stored in a compact 22-byte form (Int64 timestamp, percent
/// values in 1/100 units, rates as IEEE half floats) instead of a padded 40-byte struct: 30 days at 1 Hz takes about
/// 57 MB fully grown instead of ~104 MB, while queries reconstruct <see cref="HistorySample"/> values.
/// </summary>
public sealed class HistoryStore
{
    public const int ChunkSize = 4096;
    public const int DefaultCapacity = 30 * 24 * 60 * 60;
    /// <summary>Resident live-history window; older days remain in the journal and are queried from disk.</summary>
    public const int DefaultMemoryCapacity = 24 * 60 * 60;
    public const int DefaultTopCapacity = 17280; // ~4.8 h at 1 Hz
    public const int BytesPerSample = 22; // Int64 timestamp + 3x ushort percent + 4x Half rates
    public const int DefaultMaxEventScanSamples = 120_000; // upper bound for range copies feeding event detection
    static readonly ConcurrentDictionary<int, HistoryFrame> s_emptyFrames = new();

    sealed class SampleChunk
    {
        public readonly long[] Timestamps = new long[ChunkSize];
        public readonly ushort[] Cpu = new ushort[ChunkSize];
        public readonly ushort[] Memory = new ushort[ChunkSize];
        public readonly ushort[] Gpu = new ushort[ChunkSize];
        public readonly Half[] Disk = new Half[ChunkSize];
        public readonly Half[] Net = new Half[ChunkSize];
        public readonly Half[] NetRecv = new Half[ChunkSize];
        public readonly Half[] NetSend = new Half[ChunkSize];
    }

    readonly SampleChunk?[] _chunks;
    readonly int _capacity;
    readonly object _gate = new();
    long _total;
    int _count;

    TopProcessSet?[] _top;
    readonly int _topCapacity;
    int _topCount;
    int _topHead;

    public HistoryStore(int capacity = DefaultCapacity, int topCapacity = DefaultTopCapacity)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        _capacity = capacity;
        _chunks = new SampleChunk?[ChunkCapacityCount(capacity)];
        _topCapacity = Math.Max(1, topCapacity);
        _top = [];
    }

    public int Capacity => _capacity;
    public int TopCapacity => _topCapacity;
    /// <summary>Upper bound for all chunk + top-process rings when fully populated (30 days at 1 Hz is ~57.2 MB).</summary>
    public long FullyGrownEstimatedBytes => (long)_capacity * BytesPerSample + (long)_topCapacity * IntPtr.Size + 4096;
    public long Version { get; private set; }
    /// <summary>Incremented when the Top-process ring changes (sample-only appends leave it untouched).</summary>
    public long TopVersion { get; private set; }

    public int Count
    {
        get { lock (_gate) return _count; }
    }

    public long TotalAppended
    {
        get { lock (_gate) return _total; }
    }

    public bool IsEmpty => Count == 0;

    /// <summary>True when the retained in-memory ring already reaches back to <paramref name="timestampMs"/>.</summary>
    public bool CoversSince(long timestampMs)
    {
        lock (_gate)
        {
            if (_count == 0) return false;
            return GetAt(_total - _count).TimestampMs <= timestampMs;
        }
    }

    /// <summary>Returns the timestamps of the oldest and newest retained samples. False when the buffer is empty.</summary>
    public bool TryGetTimeRange(out long oldestTimestampMs, out long newestTimestampMs)
    {
        lock (_gate)
        {
            if (_count == 0)
            {
                oldestTimestampMs = newestTimestampMs = 0;
                return false;
            }
            oldestTimestampMs = GetAt(_total - _count).TimestampMs;
            newestTimestampMs = GetAt(_total - 1).TimestampMs;
            return true;
        }
    }

    public long EstimatedBytes
    {
        get
        {
            lock (_gate)
            {
                int allocated = 0;
                for (int i = 0; i < _chunks.Length; i++)
                    if (_chunks[i] is not null) allocated++;
                return (long)allocated * ChunkSize * BytesPerSample + (long)_top.Length * IntPtr.Size + 4096;
            }
        }
    }

    static int ChunkCapacityCount(int capacity) => (capacity + ChunkSize - 1) / ChunkSize;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static ushort EncodePercent(float value) =>
        float.IsFinite(value) ? (ushort)Math.Round(Math.Clamp(value, 0f, 655.35f) * 100f) : (ushort)0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Half EncodeRate(float value) => float.IsFinite(value) ? (Half)Math.Clamp(value, -65504f, 65504f) : (Half)0;

    public void Append(in HistorySample sample)
    {
        lock (_gate)
        {
            AppendCore(sample);
            Version++;
        }
    }

    public void AppendMany(ReadOnlySpan<HistorySample> samples)
    {
        lock (_gate)
        {
            for (int i = 0; i < samples.Length; i++)
                AppendCore(samples[i]);
            if (samples.Length > 0) Version++;
        }
    }

    void AppendCore(in HistorySample sample)
    {
        _liveMinute = null;
        long slot = _total % _capacity;
        int chunkIndex = (int)(slot / ChunkSize);
        int index = (int)(slot % ChunkSize);
        var chunk = _chunks[chunkIndex];
        if (chunk is null)
        {
            chunk = new SampleChunk();
            _chunks[chunkIndex] = chunk;
        }
        chunk.Timestamps[index] = sample.TimestampMs;
        chunk.Cpu[index] = EncodePercent(sample.Cpu);
        chunk.Memory[index] = EncodePercent(sample.Memory);
        chunk.Gpu[index] = EncodePercent(sample.Gpu);
        chunk.Disk[index] = EncodeRate(sample.Disk);
        chunk.Net[index] = EncodeRate(sample.Net);
        chunk.NetRecv[index] = EncodeRate(sample.NetRecv);
        chunk.NetSend[index] = EncodeRate(sample.NetSend);
        _total++;
        if (_count < _capacity) _count++;
    }

    public void Clear()
    {
        lock (_gate)
        {
            _liveMinute = null;
            Array.Clear(_chunks);
            _total = 0;
            _count = 0;
            Array.Clear(_top);
            _topCount = 0;
            _topHead = 0;
            Version++;
            TopVersion++;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    HistorySample GetAt(long absoluteIndex)
    {
        // Absolute indexes are in [total - count, total). Append counter i always lands in slot i % capacity.
        long slot = absoluteIndex % _capacity;
        var chunk = _chunks[(int)(slot / ChunkSize)]!;
        int index = (int)(slot % ChunkSize);
        return new HistorySample(
            chunk.Timestamps[index],
            chunk.Cpu[index] / 100f,
            chunk.Memory[index] / 100f,
            (float)chunk.Disk[index],
            (float)chunk.Net[index],
            chunk.Gpu[index] / 100f,
            (float)chunk.NetRecv[index],
            (float)chunk.NetSend[index]);
    }

    /// <summary>Copies retained samples in chronological order (used by persistence, tests, and diagnostics).</summary>
    public HistorySample[] ToArray()
    {
        lock (_gate)
        {
            var result = new HistorySample[_count];
            long start = _total - _count;
            for (int i = 0; i < _count; i++)
                result[i] = GetAt(start + i);
            return result;
        }
    }

    /// <summary>
    /// Copies retained samples in [<paramref name="fromMs"/>, <paramref name="toMs"/>] in chronological order.
    /// When the range holds more than <paramref name="maxSamples"/> samples (0 or negative means unlimited), every
    /// <paramref name="stride"/>-th sample is copied to keep large ranges cheap for one-shot diagnostics.
    /// </summary>
    public HistorySample[] CopyRangeSamples(long fromMs, long toMs, out int stride, int maxSamples = DefaultMaxEventScanSamples)
    {
        stride = 1;
        if (fromMs > toMs) return [];
        lock (_gate)
        {
            if (_count == 0) return [];
            long firstAbsolute = _total - _count;
            long lo = LowerBound(firstAbsolute, _total, fromMs);
            long hi = UpperBound(lo, _total, toMs);
            long rangeCount = hi - lo;
            if (rangeCount <= 0) return [];
            if (maxSamples > 0 && rangeCount > maxSamples)
                stride = (int)((rangeCount + maxSamples - 1) / maxSamples);
            int outputCount = (int)((rangeCount + stride - 1) / stride);
            if (outputCount <= 0) return [];
            var result = new HistorySample[outputCount];
            long index = lo;
            for (int i = 0; i < outputCount; i++, index += stride)
                result[i] = GetAt(index);
            return result;
        }
    }

    /// <summary>Copies every retained sample in the range without a cap (prefer CopyRangeSamples for large spans).</summary>
    public HistorySample[] CopyRangeSamples(long fromMs, long toMs) => CopyRangeSamples(fromMs, toMs, out _, 0);

    /// <summary>
    /// Visits retained samples in [<paramref name="fromMs"/>, <paramref name="toMs"/>] while holding the store lock.
    /// Returns the number of visited samples. Keep the visitor fast and non-blocking.
    /// </summary>
    public int ForEachSample(long fromMs, long toMs, Action<HistorySample> visitor)
    {
        ArgumentNullException.ThrowIfNull(visitor);
        if (fromMs > toMs) return 0;
        lock (_gate)
        {
            if (_count == 0) return 0;
            long firstAbsolute = _total - _count;
            long lo = LowerBound(firstAbsolute, _total, fromMs);
            long hi = UpperBound(lo, _total, toMs);
            int visited = 0;
            for (long i = lo; i < hi; i++)
            {
                visitor(GetAt(i));
                visited++;
            }
            return visited;
        }
    }

    /// <summary>
    /// Detects contiguous over-threshold events in the raw samples within [<paramref name="fromMs"/>,
    /// <paramref name="toMs"/>] and returns the top events ranked by peak value and duration. Scans at most
    /// <paramref name="maxSamples"/> samples, striding large ranges; pass a positive
    /// <paramref name="sampleIntervalMs"/> for a fixed cadence or leave 0 to estimate the median sample spacing.
    /// </summary>
    public HistoryThresholdEvent[] FindThresholdEvents(
        long fromMs,
        long toMs,
        int limit = 10,
        HistoryThresholds? thresholds = null,
        double sampleIntervalMs = 0,
        int maxSamples = DefaultMaxEventScanSamples)
    {
        if (fromMs > toMs || limit <= 0) return [];
        var samples = CopyRangeSamples(fromMs, toMs, out int stride, maxSamples);
        if (samples.Length == 0) return [];
        double interval = double.IsFinite(sampleIntervalMs) && sampleIntervalMs > 0
            ? sampleIntervalMs * stride
            : HistoryAnalytics.EstimateSampleIntervalMs(samples, 1000d);
        return HistoryAnalytics.DetectEvents(samples, fromMs, toMs, interval, thresholds, limit);
    }

    public void AppendTop(TopProcessSet set)
    {
        lock (_gate)
        {
            // Before the first wrap all entries are contiguous. Grow only on a full buffer.
            if (_topCount == _top.Length && _topCount < _topCapacity)
                Array.Resize(ref _top, Math.Min(_topCapacity, Math.Max(64, _topCount * 2)));
            _top[_topHead] = set;
            _topHead = (_topHead + 1) % _topCapacity;
            if (_topCount < _topCapacity) _topCount++;
            TopVersion++;
        }
    }

    public TopProcessSet? FindNearestTopProcesses(long timestampMs, long toleranceMs)
    {
        lock (_gate)
        {
            if (_topCount == 0) return null;
            TopProcessSet? best = null;
            long bestDelta = long.MaxValue;
            // Ring size is bounded (17,280 entries by default); a linear scan over the window is ~microseconds.
            for (int i = 0; i < _topCount; i++)
            {
                int idx = (_topHead - 1 - i + _topCapacity * 2) % _topCapacity;
                var item = _top[idx];
                if (item is null) continue;
                long delta = Math.Abs(item.TimestampMs - timestampMs);
                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    best = item;
                    if (item.TimestampMs < timestampMs - toleranceMs) break;
                }
                if (item.TimestampMs < timestampMs - toleranceMs && best is not null) break;
            }
            return bestDelta <= toleranceMs ? best : null;
        }
    }

    /// <summary>Returns the timestamps of the oldest and newest retained Top-process snapshots.</summary>
    public bool TryGetTopTimeRange(out long oldestTimestampMs, out long newestTimestampMs)
    {
        lock (_gate)
        {
            if (_topCount == 0)
            {
                oldestTimestampMs = newestTimestampMs = 0;
                return false;
            }
            int oldestIndex = _topHead - _topCount;
            if (oldestIndex < 0) oldestIndex += _topCapacity;
            int newestIndex = _topHead - 1;
            if (newestIndex < 0) newestIndex += _topCapacity;
            if ((uint)oldestIndex >= (uint)_top.Length || (uint)newestIndex >= (uint)_top.Length)
            {
                oldestTimestampMs = newestTimestampMs = 0;
                return false;
            }
            var oldest = _top[oldestIndex];
            var newest = _top[newestIndex];
            if (oldest is null || newest is null)
            {
                oldestTimestampMs = newestTimestampMs = 0;
                return false;
            }
            oldestTimestampMs = oldest.TimestampMs;
            newestTimestampMs = newest.TimestampMs;
            return true;
        }
    }

    /// <summary>Copies Top-process snapshot references whose timestamps fall in [fromMs, toMs], oldest first.</summary>
    public TopProcessSet[] GetTopSets(long fromMs, long toMs)
    {
        if (fromMs > toMs) return [];
        lock (_gate)
        {
            if (_topCount == 0) return [];
            var result = new List<TopProcessSet>(Math.Min(_topCount, 64));
            int start = _topHead - _topCount;
            if (start < 0) start += _topCapacity;
            for (int i = 0; i < _topCount; i++)
            {
                int idx = start + i;
                if (idx >= _topCapacity) idx -= _topCapacity;
                if ((uint)idx >= (uint)_top.Length) break;
                var set = _top[idx];
                if (set is null) continue;
                long timestampMs = set.TimestampMs;
                if (timestampMs < fromMs || timestampMs > toMs) continue;
                result.Add(set);
            }
            return result.Count == 0 ? [] : result.ToArray();
        }
    }

    /// <summary>
    /// Aggregates the in-memory per-sample Top-process snapshots in [fromMs, toMs] by PID + name and returns the
    /// top <paramref name="limit"/> processes. Only the retained ring (about the latest 4.8 h at 1 Hz) is used;
    /// an empty array means the range has no retained Top snapshots.
    /// </summary>
    public HistoryProcessAggregate[] QueryTopProcesses(
        long fromMs,
        long toMs,
        int limit = 10,
        HistoryProcessSort sort = HistoryProcessSort.AvgCpu)
    {
        if (fromMs > toMs || limit <= 0) return [];
        var sets = GetTopSets(fromMs, toMs);
        if (sets.Length == 0) return [];
        return HistoryAnalytics.AggregateTopProcesses(sets, fromMs, toMs, limit, sort);
    }

    HistoryFrame? _liveMinute;

    /// <summary>Shared read-only snapshot for all live charts until a sample is appended or history is cleared.</summary>
    public HistoryFrame LiveMinute()
    {
        lock (_gate)
        {
            if (_count == 0) return HistoryFrame.Empty;
            if (_liveMinute is not null) return _liveMinute;
            long end = GetTimestampAt(_total - 1);
            long start = end - 60_000;
            long first = LowerBound(_total - _count, _total, start);
            int count = (int)(_total - first);
            // Retain enough history for one sample of playback delay and the crossing segment.
            first = LowerBound(_total - _count, first, start - 5000);
            if (first > _total - _count && start - GetTimestampAt(first - 1) <= 10_000) first--;
            int n = (int)(_total - first);
            var times = new long[n];
            var frame = new HistoryFrame
            {
                SampleTimes = times, StartMs = start, EndMs = end, BucketCount = n, SamplesInRange = count,
                Cpu = new float[n], Memory = new float[n], Disk = new float[n], Net = new float[n],
                Gpu = new float[n], NetRecv = new float[n], NetSend = new float[n],
            };
            for (int i = 0; i < n; i++)
            {
                var sample = GetAt(first + i);
                times[i] = sample.TimestampMs;
                frame.Cpu[i] = sample.Cpu;
                frame.Memory[i] = sample.Memory;
                frame.Gpu[i] = sample.Gpu;
                frame.Disk[i] = sample.Disk;
                frame.Net[i] = sample.Net;
                frame.NetRecv[i] = sample.NetRecv;
                frame.NetSend[i] = sample.NetSend;
            }
            return _liveMinute = frame;
        }
    }

    /// <summary>
    /// Downsamples the requested trailing window into <paramref name="buckets"/> aligned buckets. The query uses binary
    /// search to skip samples older than the window, then single-passes the retained range.
    /// </summary>
    public HistoryFrame Query(TimeSpan window, int buckets)
    {
        if (buckets < 1) buckets = 1;
        lock (_gate)
        {
            if (_count == 0)
                return EmptyFrame(buckets, 0, 0, 0);

            long newestTs = GetTimestampAt(_total - 1);
            long windowMs = Math.Max(1, (long)window.TotalMilliseconds);
            long startMs = newestTs - windowMs;
            double bucketMs = (double)windowMs / buckets;

            // Accumulate bucket sums directly in the output arrays (no separate sums arrays); normalize and carry
            // forward in-place afterwards. Cuts per-query managed allocations roughly in half.
            var cpu = new float[buckets];
            var mem = new float[buckets];
            var disk = new float[buckets];
            var net = new float[buckets];
            var gpu = new float[buckets];
            var netRecv = new float[buckets];
            var netSend = new float[buckets];
            int[] counts = ArrayPool<int>.Shared.Rent(buckets);
            try
            {
                Array.Clear(counts, 0, buckets);
                long firstAbsolute = _total - _count;
                long lo = LowerBound(firstAbsolute, _total, startMs + 1);
                int samplesInRange = 0;
                // Walk contiguous runs inside each chunk: avoids per-sample modulo/division and chunk lookups,
                // which dominated long-range (24 h) queries and held the append lock for ~1.7 ms.
                long i = lo;
                while (i < _total)
                {
                    long slot = i % _capacity;
                    int chunkIndex = (int)(slot / ChunkSize);
                    int index = (int)(slot % ChunkSize);
                    var chunk = _chunks[chunkIndex]!;
                    int run = (int)Math.Min(_total - i, Math.Min(ChunkSize - index, _capacity - slot));
                    for (int k = 0; k < run; k++, i++, index++)
                    {
                        long ts = chunk.Timestamps[index];
                        if (ts > newestTs) { i = _total; break; }
                        int b = (int)((ts - startMs) / bucketMs);
                        if (b < 0) b = 0;
                        else if (b >= buckets) b = buckets - 1;
                        cpu[b] += chunk.Cpu[index] / 100f;
                        mem[b] += chunk.Memory[index] / 100f;
                        disk[b] += (float)chunk.Disk[index];
                        net[b] += (float)chunk.Net[index];
                        gpu[b] += chunk.Gpu[index] / 100f;
                        netRecv[b] += (float)chunk.NetRecv[index];
                        netSend[b] += (float)chunk.NetSend[index];
                        counts[b]++;
                        samplesInRange++;
                    }
                }

                // Carry the previous bucket across sparse gaps so a 5 s sampling interval still produces continuous
                // curves in a 1 s-resolution chart. Leading buckets before the first sample stay NaN.
                float pc = float.NaN, pm = float.NaN, pd = float.NaN, pn = float.NaN, pg = float.NaN, pr = float.NaN, ps = float.NaN;
                bool started = false;
                for (int b = 0; b < buckets; b++)
                {
                    int c = counts[b];
                    if (c > 0)
                    {
                        float inv = 1f / c;
                        pc = cpu[b] * inv;
                        pm = mem[b] * inv;
                        pd = disk[b] * inv;
                        pn = net[b] * inv;
                        pg = gpu[b] * inv;
                        pr = netRecv[b] * inv;
                        ps = netSend[b] * inv;
                        started = true;
                    }
                    if (!started)
                    {
                        cpu[b] = mem[b] = disk[b] = net[b] = gpu[b] = netRecv[b] = netSend[b] = float.NaN;
                        continue;
                    }
                    cpu[b] = pc;
                    mem[b] = pm;
                    disk[b] = pd;
                    net[b] = pn;
                    gpu[b] = pg;
                    netRecv[b] = pr;
                    netSend[b] = ps;
                }

                return new HistoryFrame
                {
                    Cpu = cpu, Memory = mem, Disk = disk, Net = net, Gpu = gpu, NetRecv = netRecv, NetSend = netSend,
                    BucketCount = buckets,
                    StartMs = startMs,
                    EndMs = newestTs,
                    BucketMs = bucketMs,
                    SamplesInRange = samplesInRange,
                };
            }
            finally
            {
                ArrayPool<int>.Shared.Return(counts);
            }
        }
    }

    static HistoryFrame EmptyFrame(int buckets, long start, long end, double bucketMs)
    {
        var frame = s_emptyFrames.GetOrAdd(buckets, static count =>
        {
            var cpu = new float[count]; Array.Fill(cpu, float.NaN);
            var mem = new float[count]; Array.Fill(mem, float.NaN);
            var disk = new float[count]; Array.Fill(disk, float.NaN);
            var net = new float[count]; Array.Fill(net, float.NaN);
            var gpu = new float[count]; Array.Fill(gpu, float.NaN);
            var netRecv = new float[count]; Array.Fill(netRecv, float.NaN);
            var netSend = new float[count]; Array.Fill(netSend, float.NaN);
            return new HistoryFrame
            {
                Cpu = cpu, Memory = mem, Disk = disk, Net = net, Gpu = gpu, NetRecv = netRecv, NetSend = netSend,
                BucketCount = count, StartMs = 0, EndMs = 0, BucketMs = 0, SamplesInRange = 0,
            };
        });
        return new HistoryFrame
        {
            Cpu = frame.Cpu, Memory = frame.Memory, Disk = frame.Disk, Net = frame.Net, Gpu = frame.Gpu,
            NetRecv = frame.NetRecv, NetSend = frame.NetSend,
            BucketCount = buckets, StartMs = start, EndMs = end, BucketMs = bucketMs, SamplesInRange = 0,
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    long GetTimestampAt(long absoluteIndex)
    {
        long slot = absoluteIndex % _capacity;
        var chunk = _chunks[(int)(slot / ChunkSize)]!;
        return chunk.Timestamps[(int)(slot % ChunkSize)];
    }

    long LowerBound(long lo, long hi, long timestampMs)
    {
        while (lo < hi)
        {
            long mid = lo + ((hi - lo) >> 1);
            if (GetTimestampAt(mid) < timestampMs) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    long UpperBound(long lo, long hi, long timestampMs)
    {
        while (lo < hi)
        {
            long mid = lo + ((hi - lo) >> 1);
            if (GetTimestampAt(mid) <= timestampMs) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }
}
