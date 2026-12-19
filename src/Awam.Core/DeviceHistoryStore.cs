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

    sealed class Series
    {
        public readonly float[][] Channels = new float[ChannelCount][];
        public int Head;
        public int Count;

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

    public void Append(MonitorSnapshot snapshot)
    {
        if (snapshot.IsEmpty) return;
        var disks = snapshot.DiskDevices;
        for (int i = 0; i < disks.Length; i++)
        {
            var d = disks[i];
            const double toMb = 1.0 / 1048576.0;
            Get(_diskSeries, d.Id).Append(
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
            Get(_networkSeries, n.Id).Append(
                (float)(n.RecvBytesPerSec * toMb),
                (float)(n.SendBytesPerSec * toMb),
                (float)((n.RecvBytesPerSec + n.SendBytesPerSec) * toMb),
                0);
        }
        var gpus = snapshot.GpuDevices;
        for (int i = 0; i < gpus.Length; i++)
        {
            var g = gpus[i];
            Get(_gpuSeries, g.Id).Append(
                (float)g.UtilizationPercent,
                (float)(g.TemperatureC ?? 0),
                (float)(g.PowerWatts ?? 0),
                (float)(g.DedicatedBytes / 1048576.0));
        }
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
            Get(_diskSeries, "demo-disk-0").Append(disk * 0.66f, disk * 0.72f, disk * 0.69f, Math.Clamp(active * 1.15f, 0, 100));
            Get(_diskSeries, "demo-disk-1").Append(disk * 0.34f, disk * 0.28f, disk * 0.31f, Math.Clamp(active * 0.72f, 0, 100));
            Get(_networkSeries, "demo-net-0").Append(recv * 0.86f, send * 0.74f, recv * 0.86f + send * 0.74f, 0);
            Get(_networkSeries, "demo-net-1").Append(recv * 0.14f, send * 0.26f, recv * 0.14f + send * 0.26f, 0);
            float gpu = frame.Gpu.Length > i && float.IsFinite(frame.Gpu[i]) ? frame.Gpu[i] : 0;
            float gpuTemp = 52 + gpu * 0.24f;
            float gpuPower = 18 + gpu * 0.52f;
            Get(_gpuSeries, "demo-gpu-0").Append(gpu, gpuTemp, gpuPower, 2300 + gpu * 21);
            Get(_gpuSeries, "demo-gpu-1").Append(1.8f + 1.0f * MathF.Sin(i * 0.2f), 0, 0, 128);
        }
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
    }
}
