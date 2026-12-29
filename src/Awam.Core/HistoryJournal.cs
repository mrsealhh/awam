using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Awam.Core;

public sealed class HistoryJournalOptions
{
    public string DirectoryPath { get; set; } = string.Empty;
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(30);
    public int FlushBatchSize { get; set; } = 15;
}

/// <summary>
/// Append-only, day-sharded binary journal for real monitor samples. Each file is
/// <c>history-yyyyMMdd.bin</c> (UTC day) with an 8-byte magic header followed by fixed 36-byte little-endian records:
/// Int64 unix-ms timestamp + 7 floats (CPU, memory, disk MiB/s, net MiB/s, GPU, net recv MiB/s, net send MiB/s).
/// Demo/synthetic snapshots are never written. Writes are batched (default 15 samples, i.e. about 15 seconds at 1 Hz);
/// callers flush on data-source switch and shutdown. Files older than the retention window are pruned on load.
/// </summary>
public sealed class HistoryJournal : IDisposable
{
    public const int RecordSize = 36;
    public const int FlushBatchDefault = 15;
    public static readonly TimeSpan DefaultMemoryWindow = TimeSpan.FromHours(24);
    static readonly byte[] s_magic = "AWAMH1\0\0"u8.ToArray();

    readonly string _directory;
    readonly TimeSpan _retention;
    readonly int _flushBatch;
    readonly object _gate = new();
    readonly List<HistorySample> _pending = new();
    byte[] _writeBuffer = Array.Empty<byte>();
    bool _disposed;

    public HistoryJournal(HistoryJournalOptions? options = null)
    {
        options ??= new HistoryJournalOptions();
        _directory = string.IsNullOrWhiteSpace(options.DirectoryPath) ? DefaultDirectory : Path.GetFullPath(options.DirectoryPath);
        _retention = options.Retention > TimeSpan.Zero ? options.Retention : TimeSpan.FromDays(30);
        _flushBatch = Math.Max(1, options.FlushBatchSize);
    }

    public static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Awam", "history");

    public string DirectoryPath => _directory;
    public TimeSpan Retention => _retention;
    public int FlushBatchSize => _flushBatch;
    public string? LastError { get; private set; }
    public int LoadedCount { get; private set; }
    public int PendingCount { get { lock (_gate) return _pending.Count; } }

    /// <summary>
    /// Loads retained real samples (oldest file first) into <paramref name="store"/>, deletes expired day shards and
    /// tolerates a truncated/corrupt trailing record. When <paramref name="memoryWindow"/> is set, only the most
    /// recent window is materialized in memory; older shards stay on disk for range queries. Returns the number of
    /// samples appended.
    /// </summary>
    public int Load(HistoryStore store, DateTimeOffset now, TimeSpan? memoryWindow = null)
    {
        int loaded = 0;
        LastError = null;
        try
        {
            if (!Directory.Exists(_directory))
            {
                LoadedCount = 0;
                return 0;
            }

            long cutoffMs = now.Subtract(_retention).ToUnixTimeMilliseconds();
            if (memoryWindow is { } window && window > TimeSpan.Zero)
            {
                long memoryCutoffMs = now.Subtract(window).ToUnixTimeMilliseconds();
                if (memoryCutoffMs > cutoffMs) cutoffMs = memoryCutoffMs;
            }
            long newestAllowedMs = now.AddMinutes(5).ToUnixTimeMilliseconds();
            var cutoffDate = now.Subtract(_retention).UtcDateTime.Date;

            string[] files = Directory.GetFiles(_directory, "history-*.bin");
            foreach (string file in files)
            {
                DateTime? day = ParseDay(Path.GetFileNameWithoutExtension(file));
                if (day is { } d && d.Date.AddDays(1) < cutoffDate)
                {
                    try { File.Delete(file); } catch { }
                }
            }

            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            var buffer = new byte[RecordSize * 2048];
            var chunk = new HistorySample[2048];
            Span<byte> header = stackalloc byte[8];
            foreach (string file in files)
            {
                if (!File.Exists(file)) continue;
                using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 64 * 1024, FileOptions.SequentialScan);
                if (fs.Length < s_magic.Length) continue;
                if (!TryReadExact(fs, header)) continue;
                if (!header.SequenceEqual(s_magic)) continue; // not an Awam journal shard

                int leftover = 0;
                int chunkCount = 0;
                while (true)
                {
                    int read = fs.Read(buffer, leftover, buffer.Length - leftover);
                    if (read <= 0) break;
                    int total = leftover + read;
                    int records = total / RecordSize;
                    for (int r = 0; r < records; r++)
                    {
                        int offset = r * RecordSize;
                        long timestamp = BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(offset, 8));
                        if (timestamp < cutoffMs || timestamp > newestAllowedMs) continue;
                        chunk[chunkCount++] = Decode(buffer.AsSpan(offset, RecordSize));
                        if (chunkCount == chunk.Length)
                        {
                            store.AppendMany(chunk);
                            loaded += chunkCount;
                            chunkCount = 0;
                        }
                    }
                    int consumed = records * RecordSize;
                    leftover = total - consumed;
                    if (leftover > 0)
                        Buffer.BlockCopy(buffer, consumed, buffer, 0, leftover);
                }
                if (chunkCount > 0)
                {
                    store.AppendMany(chunk.AsSpan(0, chunkCount));
                    loaded += chunkCount;
                }
            }
            LoadedCount = loaded;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            ErrorLog.Record("journal", "Journal load failed: " + ex.Message, ex);
        }
        return loaded;
    }

    /// <summary>
    /// Aggregates archived journal records in [<paramref name="fromMs"/>, <paramref name="toMs"/>] into a fixed
    /// number of buckets while reading shards sequentially. Only buffers a few dozen KB regardless of range, so
    /// long 7/30-day history views no longer require materializing the whole archive in memory.
    /// </summary>
    public HistoryFrame QueryFromDisk(long fromMs, long toMs, int buckets)
    {
        if (buckets < 1) buckets = 1;
        if (fromMs > toMs) return HistoryFrame.Empty;
        long rangeMs = Math.Max(1, toMs - fromMs);
        double bucketMs = (double)rangeMs / buckets;
        var empty = new HistoryFrame
        {
            Cpu = [], Memory = [], Disk = [], Net = [], Gpu = [], NetRecv = [], NetSend = [],
            BucketCount = buckets, StartMs = fromMs, EndMs = toMs, BucketMs = bucketMs, SamplesInRange = 0,
        };
        if (!Directory.Exists(_directory)) return empty;

        // Ensure the most recent batch is visible to the read (no-op when nothing is pending).
        Flush();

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
            long samplesInRange = 0;
            DateTime fromDay = DateTimeOffset.FromUnixTimeMilliseconds(fromMs).UtcDateTime.Date;
            DateTime toDay = DateTimeOffset.FromUnixTimeMilliseconds(toMs).UtcDateTime.Date;
            string[] files = Directory.GetFiles(_directory, "history-*.bin");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            var buffer = new byte[RecordSize * 2048];
            Span<byte> header = stackalloc byte[8];
            foreach (string file in files)
            {
                DateTime? day = ParseDay(Path.GetFileNameWithoutExtension(file));
                if (day is { } d && (d.Date.AddDays(1) <= fromDay || d.Date > toDay)) continue;
                if (!File.Exists(file)) continue;
                try
                {
                    using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.SequentialScan);
                    if (fs.Length < s_magic.Length) continue;
                    if (!TryReadExact(fs, header) || !header.SequenceEqual(s_magic)) continue;
                    int leftover = 0;
                    while (true)
                    {
                        int read = fs.Read(buffer, leftover, buffer.Length - leftover);
                        if (read <= 0) break;
                        int total = leftover + read;
                        int records = total / RecordSize;
                        for (int r = 0; r < records; r++)
                        {
                            int offset = r * RecordSize;
                            long timestamp = BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(offset, 8));
                            if (timestamp <= fromMs || timestamp > toMs) continue;
                            var sample = Decode(buffer.AsSpan(offset, RecordSize));
                            int bucket = (int)((timestamp - fromMs) / bucketMs);
                            if (bucket < 0) bucket = 0;
                            else if (bucket >= buckets) bucket = buckets - 1;
                            cpu[bucket] += sample.Cpu;
                            mem[bucket] += sample.Memory;
                            disk[bucket] += sample.Disk;
                            net[bucket] += sample.Net;
                            gpu[bucket] += sample.Gpu;
                            netRecv[bucket] += sample.NetRecv;
                            netSend[bucket] += sample.NetSend;
                            counts[bucket]++;
                            samplesInRange++;
                        }
                        int consumed = records * RecordSize;
                        leftover = total - consumed;
                        if (leftover > 0) Buffer.BlockCopy(buffer, consumed, buffer, 0, leftover);
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            if (samplesInRange == 0) return empty;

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
                cpu[b] = pc; mem[b] = pm; disk[b] = pd; net[b] = pn; gpu[b] = pg; netRecv[b] = pr; netSend[b] = ps;
            }
            return new HistoryFrame
            {
                Cpu = cpu, Memory = mem, Disk = disk, Net = net, Gpu = gpu, NetRecv = netRecv, NetSend = netSend,
                BucketCount = buckets, StartMs = fromMs, EndMs = toMs, BucketMs = bucketMs,
                SamplesInRange = (int)Math.Min(int.MaxValue, samplesInRange),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastError = ex.Message;
            return empty;
        }
        finally
        {
            ArrayPool<int>.Shared.Return(counts);
        }
    }

    static bool TryReadExact(Stream stream, Span<byte> destination)
    {
        int total = 0;
        while (total < destination.Length)
        {
            int n = stream.Read(destination[total..]);
            if (n <= 0) return false;
            total += n;
        }
        return true;
    }

    static DateTime? ParseDay(string stem)
    {
        const string prefix = "history-";
        if (!stem.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        string date = stem[prefix.Length..];
        return DateTime.TryParseExact(date, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed
            : null;
    }

    /// <summary>Queues a real snapshot; synthetic/demo or empty snapshots are ignored. Flushes when the batch is full.</summary>
    public void Enqueue(in MonitorSnapshot snapshot)
    {
        if (snapshot.IsEmpty || snapshot.IsDemo) return;
        Enqueue(MonitorEngine.ToHistorySample(snapshot));
    }

    public void Enqueue(in HistorySample sample)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _pending.Add(sample);
            if (_pending.Count >= _flushBatch) FlushLocked();
        }
    }

    public void Flush()
    {
        lock (_gate)
        {
            if (!_disposed) FlushLocked();
        }
    }

    void FlushLocked()
    {
        if (_pending.Count == 0) return;
        try
        {
            Directory.CreateDirectory(_directory);
            int required = _pending.Count * RecordSize;
            if (_writeBuffer.Length < required) _writeBuffer = new byte[required];

            int i = 0;
            while (i < _pending.Count)
            {
                var day = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(_pending[i].TimestampMs).UtcDateTime);
                int j = i;
                while (j < _pending.Count && DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(_pending[j].TimestampMs).UtcDateTime) == day)
                    j++;
                int count = j - i;
                for (int k = 0; k < count; k++)
                    Encode(_pending[i + k], _writeBuffer.AsSpan(k * RecordSize, RecordSize));

                string file = Path.Combine(_directory, $"history-{day:yyyyMMdd}.bin");
                using var fs = new FileStream(file, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read, 0, FileOptions.None);
                bool needsHeader = fs.Length == 0;
                fs.Seek(0, SeekOrigin.End);
                if (needsHeader) fs.Write(s_magic);
                fs.Write(_writeBuffer, 0, count * RecordSize);
                fs.Flush(flushToDisk: false);
                i = j;
            }
            _pending.Clear();
            LastError = null;
        }
        catch (Exception ex)
        {
            // Disk full / access denied must never crash monitoring. Drop this batch and surface the error in diagnostics.
            LastError = ex.Message;
            ErrorLog.Record("journal", "Journal write failed: " + ex.Message, ex);
            _pending.Clear();
        }
    }

    static void Encode(in HistorySample s, Span<byte> destination)
    {
        BinaryPrimitives.WriteInt64LittleEndian(destination[..8], s.TimestampMs);
        BinaryPrimitives.WriteSingleLittleEndian(destination.Slice(8, 4), s.Cpu);
        BinaryPrimitives.WriteSingleLittleEndian(destination.Slice(12, 4), s.Memory);
        BinaryPrimitives.WriteSingleLittleEndian(destination.Slice(16, 4), s.Disk);
        BinaryPrimitives.WriteSingleLittleEndian(destination.Slice(20, 4), s.Net);
        BinaryPrimitives.WriteSingleLittleEndian(destination.Slice(24, 4), s.Gpu);
        BinaryPrimitives.WriteSingleLittleEndian(destination.Slice(28, 4), s.NetRecv);
        BinaryPrimitives.WriteSingleLittleEndian(destination.Slice(32, 4), s.NetSend);
    }

    static HistorySample Decode(ReadOnlySpan<byte> source) => new(
        BinaryPrimitives.ReadInt64LittleEndian(source[..8]),
        BinaryPrimitives.ReadSingleLittleEndian(source.Slice(8, 4)),
        BinaryPrimitives.ReadSingleLittleEndian(source.Slice(12, 4)),
        BinaryPrimitives.ReadSingleLittleEndian(source.Slice(16, 4)),
        BinaryPrimitives.ReadSingleLittleEndian(source.Slice(20, 4)),
        BinaryPrimitives.ReadSingleLittleEndian(source.Slice(24, 4)),
        BinaryPrimitives.ReadSingleLittleEndian(source.Slice(28, 4)),
        BinaryPrimitives.ReadSingleLittleEndian(source.Slice(32, 4)));

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            FlushLocked();
            _disposed = true;
        }
    }
}
