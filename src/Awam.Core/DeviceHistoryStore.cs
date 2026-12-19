using System;
using System.Collections.Generic;

namespace Awam.Core;

/// <summary>
/// Small fixed-size per-device history (180 samples) for the Performance rail sparklines and per-device detail charts.
/// Values are stored in MB/s (rates) or percent (disk active time). The aggregate 60 s history continues to live in
/// <see cref="HistoryStore"/>; this store only carries the per-disk / per-adapter split.
/// </summary>
public sealed class DeviceHistoryStore
{
    public const int Capacity = 180;
    public const int ChannelCount = 4;

    // At the default 1 Hz sampling interval, 600 consecutive snapshots without a device is about
    // 10 minutes. That is long enough to ride out transient sensor/probe misses (hot-unplug, driver
    // restart) while still reclaiming series for removed disks, NICs and GPUs.
    internal const int DefaultGraceAppends = 600;

    sealed class Series
    {
        public readonly float[][] Channels = new float[ChannelCount][];
        public int Head;
        public int Count;
        public long LastSeenSequence;

        public Series()
        {
            for (int i = 0; i < Channels.Length; i++) Channels[i] = new float[Capacity];
        }

        public void Append(float a, float b, float c, float d)
        {
            int slot = Head;
            Channels[0][slot] = a;
            Channels[1][slot] = b;
            Channels[2][slot] = c;
            Channels[3][slot] = d;
            Head = (Head + 1) % Capacity;
            if (Count < Capacity) Count++;
        }

        public float[] ToArray(int channel)
        {
            if ((uint)channel >= ChannelCount || Count == 0) return [];
            var result = new float[Count];
            int start = (Head - Count + Capacity * 2) % Capacity;
            for (int i = 0; i < Count; i++) result[i] = Channels[channel][(start + i) % Capacity];
            return result;
        }
    }

    // Keys are stored without their type prefix so the sample loop never concatenates
    // per-device key strings; public GetSeries still accepts the prefixed keys.
    readonly Dictionary<string, Series> _diskSeries = new(StringComparer.Ordinal);
    readonly Dictionary<string, Series> _networkSeries = new(StringComparer.Ordinal);
    readonly Dictionary<string, Series> _gpuSeries = new(StringComparer.Ordinal);
    readonly int _graceAppends;
    long _sequence;

    public DeviceHistoryStore() : this(DefaultGraceAppends) { }

    internal DeviceHistoryStore(int graceAppends)
    {
        if (graceAppends <= 0) throw new ArgumentOutOfRangeException(nameof(graceAppends));
        _graceAppends = graceAppends;
    }

    internal int GraceAppends => _graceAppends;
    internal int SeriesCount => _diskSeries.Count + _networkSeries.Count + _gpuSeries.Count;

    public void Append(MonitorSnapshot snapshot)
    {
        // Empty snapshots are treated as sampler startup/failure and ignored entirely: they must not
        // create series, count as device absence, or advance the prune clock.
        if (snapshot.IsEmpty) return;
        long sequence = ++_sequence;
        var disks = snapshot.DiskDevices;
        for (int i = 0; i < disks.Length; i++)
        {
            var d = disks[i];
            const double toMb = 1.0 / 1048576.0;
            var series = Get(_diskSeries, d.Id);
            series.LastSeenSequence = sequence;
            series.Append(
                (float)(d.ReadBytesPerSec * toMb),
                (float)(d.WriteBytesPerSec * toMb),
                (float)((d.ReadBytesPerSec + d.WriteBytesPerSec) * toMb),
                (float)d.ActivePercent);
        }
        var nets = snapshot.NetworkDevices;
        for (int i = 0; i < nets.Length; i++)
        {
            var n = nets[i];
            const double toMb = 1.0 / 1048576.0;
            var series = Get(_networkSeries, n.Id);
            series.LastSeenSequence = sequence;
            series.Append(
                (float)(n.RecvBytesPerSec * toMb),
                (float)(n.SendBytesPerSec * toMb),
                (float)((n.RecvBytesPerSec + n.SendBytesPerSec) * toMb),
                0);
        }
        var gpus = snapshot.GpuDevices;
        for (int i = 0; i < gpus.Length; i++)
        {
            var g = gpus[i];
            var series = Get(_gpuSeries, g.Id);
            series.LastSeenSequence = sequence;
            series.Append(
                (float)g.UtilizationPercent,
                (float)(g.TemperatureC ?? 0),
                (float)(g.PowerWatts ?? 0),
                (float)(g.DedicatedBytes / 1048576.0));
        }
        PruneMissing();
    }

    /// <summary>Removes per-device series that have not appeared for at least the configured grace appends.</summary>
    internal void PruneMissing()
    {
        Prune(_diskSeries, _sequence, _graceAppends);
        Prune(_networkSeries, _sequence, _graceAppends);
        Prune(_gpuSeries, _sequence, _graceAppends);
    }

    static void Prune(Dictionary<string, Series> seriesById, long sequence, int graceAppends)
    {
        if (seriesById.Count == 0) return;
        List<string>? stale = null;
        foreach (var pair in seriesById)
        {
            if (sequence - pair.Value.LastSeenSequence >= graceAppends)
            {
                stale ??= new List<string>();
                stale.Add(pair.Key);
            }
        }
        if (stale is null) return;
        for (int i = 0; i < stale.Count; i++) seriesById.Remove(stale[i]);
    }

    /// <summary>Seeds plausible demo split history from the aggregate demo history frame, so previews show full charts.</summary>
    public void SeedDemo(HistoryFrame frame)
    {
        if (frame.BucketCount == 0) return;
        for (int i = 0; i < frame.BucketCount; i++)
        {
            float disk = frame.Disk.Length > i && float.IsFinite(frame.Disk[i]) ? frame.Disk[i] : 0;
            float recv = frame.NetRecv.Length > i && float.IsFinite(frame.NetRecv[i]) ? frame.NetRecv[i] : 0;
            float send = frame.NetSend.Length > i && float.IsFinite(frame.NetSend[i]) ? frame.NetSend[i] : 0;
            float active = Math.Clamp(3.5f + disk * 2.4f, 0, 100);
            AppendDemo(_diskSeries, "demo-disk-0", disk * 0.66f, disk * 0.72f, disk * 0.69f, Math.Clamp(active * 1.15f, 0, 100));
            AppendDemo(_diskSeries, "demo-disk-1", disk * 0.34f, disk * 0.28f, disk * 0.31f, Math.Clamp(active * 0.72f, 0, 100));
            AppendDemo(_networkSeries, "demo-net-0", recv * 0.86f, send * 0.74f, recv * 0.86f + send * 0.74f, 0);
            AppendDemo(_networkSeries, "demo-net-1", recv * 0.14f, send * 0.26f, recv * 0.14f + send * 0.26f, 0);
            float gpu = frame.Gpu.Length > i && float.IsFinite(frame.Gpu[i]) ? frame.Gpu[i] : 0;
            float gpuTemp = 52 + gpu * 0.24f;
            float gpuPower = 18 + gpu * 0.52f;
            AppendDemo(_gpuSeries, "demo-gpu-0", gpu, gpuTemp, gpuPower, 2300 + gpu * 21);
            AppendDemo(_gpuSeries, "demo-gpu-1", 1.8f + 1.0f * MathF.Sin(i * 0.2f), 0, 0, 128);
        }
    }

    void AppendDemo(Dictionary<string, Series> seriesById, string id, float a, float b, float c, float d)
    {
        var series = Get(seriesById, id);
        // Demo series are seeded once before/alongside demo snapshots; mark them seen at the current
        // sequence so the absence grace period counts from the seed instead of sequence zero.
        series.LastSeenSequence = _sequence;
        series.Append(a, b, c, d);
    }

    static Series Get(Dictionary<string, Series> seriesById, string id)
    {
        if (!seriesById.TryGetValue(id, out var series))
        {
            series = new Series();
            seriesById[id] = series;
        }
        return series;
    }

    public float[] GetSeries(string key, int channel)
    {
        if (key.StartsWith("disk:", StringComparison.Ordinal))
            return GetSeries(_diskSeries, key, 5, channel);
        if (key.StartsWith("net:", StringComparison.Ordinal))
            return GetSeries(_networkSeries, key, 4, channel);
        if (key.StartsWith("gpu:", StringComparison.Ordinal))
            return GetSeries(_gpuSeries, key, 4, channel);
        return [];
    }

    static float[] GetSeries(Dictionary<string, Series> seriesById, string key, int prefixLength, int channel) =>
        seriesById.TryGetValue(key[prefixLength..], out var series) ? series.ToArray(channel) : [];

    public void Clear()
    {
        _diskSeries.Clear();
        _networkSeries.Clear();
        _gpuSeries.Clear();
        _sequence = 0;
    }
}
