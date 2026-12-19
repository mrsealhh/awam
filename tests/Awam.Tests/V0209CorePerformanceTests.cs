using System;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V0209CorePerformanceTests
{
    sealed class StubSampler : IMonitorSampler
    {
        readonly Func<DateTimeOffset, MonitorSnapshot> _sample;
        public int Calls;

        public StubSampler(Func<DateTimeOffset, MonitorSnapshot> sample) => _sample = sample;

        public string Name => "stub";
        public bool IsDemo => false;
        public MonitorSnapshot Sample(DateTimeOffset timestamp)
        {
            Calls++;
            return _sample(timestamp);
        }
        public void Dispose() { }
    }

    [Fact]
    public void DeviceSamples_AreValueTypesWithValueEquality()
    {
        Assert.True(typeof(DiskDeviceSample).IsValueType);
        Assert.True(typeof(NetworkDeviceSample).IsValueType);
        Assert.True(typeof(GpuDeviceSample).IsValueType);

        var disk = new DiskDeviceSample("d0", "Disk 0", "Model", 1, 2, 3);
        var diskCopy = disk with { ActivePercent = 3 };
        Assert.Equal(disk, diskCopy);
        Assert.NotEqual(disk, disk with { ActivePercent = 4 });

        var net = new NetworkDeviceSample("n0", "NIC", "Desc", 1, 2);
        Assert.Equal(net, new NetworkDeviceSample("n0", "NIC", "Desc", 1, 2));

        var gpu = new GpuDeviceSample("g0", "GPU 0", "RTX", 50, 1024, 2048, 55, 120);
        Assert.Equal(gpu, new GpuDeviceSample("g0", "GPU 0", "RTX", 50, 1024, 2048, 55, 120));
    }

    [Fact]
    public void MonitorEngine_SampleOnce_AssignsSequenceAndPreservesSnapshotFields()
    {
        var sourceCore = new[] { 10f, 20f, 30f };
        var sourceDisks = new[] { new DiskDeviceSample("d0", "Disk 0", "Model", 1048576, 0, 5) };
        var sourceNets = new[] { new NetworkDeviceSample("n0", "NIC", "Desc", 2097152, 0) };
        var sourceGpus = new[] { new GpuDeviceSample("g0", "GPU 0", "RTX", 45, 1048576, 0, 50, 100) };
        var sampler = new StubSampler(_ => new MonitorSnapshot
        {
            Timestamp = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero),
            Sequence = 500,
            IsDemo = false,
            IsEmpty = false,
            CpuPercent = 37.5,
            CpuPerCore = sourceCore,
            MemoryPercent = 62.5,
            DiskReadBytesPerSec = 1048576,
            NetRecvBytesPerSec = 2097152,
            GpuAvailable = true,
            GpuPercent = 45,
            DiskDevices = sourceDisks,
            NetworkDevices = sourceNets,
            GpuDevices = sourceGpus,
            TotalProcesses = 0,
            Warning = "原始警告",
        });
        var engine = new MonitorEngine(sampler, new HistoryStore(capacity: 100, topCapacity: 10));

        var first = engine.SampleOnce();

        Assert.Equal(1, first.Sequence);
        Assert.Equal(1, engine.SampleCount);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero), first.Timestamp);
        Assert.False(first.IsEmpty);
        Assert.Equal(37.5, first.CpuPercent);
        Assert.Equal(62.5, first.MemoryPercent);
        Assert.Equal(1048576.0, first.DiskReadBytesPerSec);
        Assert.Equal(2097152.0, first.NetRecvBytesPerSec);
        Assert.True(first.GpuAvailable);
        Assert.Equal(45.0, first.GpuPercent);
        Assert.Same(sourceCore, first.CpuPerCore);
        Assert.Equal(sourceDisks, first.DiskDevices);
        Assert.Equal(sourceNets, first.NetworkDevices);
        Assert.Equal(sourceGpus, first.GpuDevices);
        Assert.Equal("原始警告", first.Warning);
        Assert.Same(first, engine.LastSnapshot);
        Assert.Equal(1, engine.History.Count);
        Assert.Equal(1, engine.CoreHistory.Count);

        var second = engine.SampleOnce();

        Assert.Equal(2, second.Sequence);
        Assert.Equal(2, engine.SampleCount);
        Assert.Equal(2, engine.History.Count);
        Assert.NotSame(first, second);
        Assert.Equal(1, first.Sequence);
    }

    [Fact]
    public void MonitorEngine_FailurePath_IncrementsSequenceWithoutAppendingHistory()
    {
        int calls = 0;
        var sampler = new StubSampler(timestamp =>
        {
            calls++;
            if (calls == 2) throw new InvalidOperationException("boom");
            return new MonitorSnapshot
            {
                Timestamp = timestamp,
                IsEmpty = false,
                CpuPercent = calls * 10,
                CpuPerCore = [50f],
            };
        });
        var engine = new MonitorEngine(sampler, new HistoryStore(capacity: 100, topCapacity: 10));

        var s1 = engine.SampleOnce();
        Assert.Equal(1, s1.Sequence);
        Assert.False(s1.IsEmpty);
        Assert.Equal(1, engine.History.Count);
        Assert.Equal(1, engine.CoreHistory.Count);

        var s2 = engine.SampleOnce();
        Assert.Equal(2, s2.Sequence);
        Assert.True(s2.IsEmpty);
        Assert.False(s2.IsDemo);
        Assert.NotNull(s2.Warning);
        Assert.Equal("boom", engine.LastError);
        Assert.Equal(2, engine.SampleCount);
        Assert.Equal(2, engine.LastSnapshot!.Sequence);
        Assert.Same(s2, engine.LastSnapshot);
        Assert.Equal(1, engine.History.Count);
        Assert.Equal(1, engine.CoreHistory.Count);

        var s3 = engine.SampleOnce();
        Assert.Equal(3, s3.Sequence);
        Assert.False(s3.IsEmpty);
        Assert.Equal(30.0, s3.CpuPercent);
        Assert.Equal(3, engine.SampleCount);
        Assert.Equal(2, engine.History.Count);
        Assert.Equal(2, engine.CoreHistory.Count);

        Assert.Equal(42, new MonitorSnapshot { Sequence = 42 }.Sequence);
    }

    [Fact]
    public void DeviceHistoryStore_TracksTypesAndChannelsIndependently()
    {
        var history = new DeviceHistoryStore();
        var snapshot = new MonitorSnapshot
        {
            IsEmpty = false,
            DiskDevices =
            [
                new DiskDeviceSample("shared", "Disk 0", "Model", 1048576, 2 * 1048576, 25),
                new DiskDeviceSample("disk-1", "Disk 1", "Model", 3 * 1048576, 4 * 1048576, 75),
            ],
            NetworkDevices =
            [
                new NetworkDeviceSample("shared", "NIC 0", "Desc", 2 * 1048576, 5 * 1048576),
            ],
            GpuDevices =
            [
                new GpuDeviceSample("gpu-0", "GPU 0", "RTX", 60, 10 * 1048576, 0, 55, 120),
                new GpuDeviceSample("gpu-1", "GPU 1", "iGPU", 5, 1048576, 0, null, null),
            ],
        };

        history.Append(snapshot);

        // disk channels: read MB/s, write MB/s, total MB/s, active percent
        Assert.Equal([1f], history.GetSeries("disk:shared", 0));
        Assert.Equal([2f], history.GetSeries("disk:shared", 1));
        Assert.Equal([3f], history.GetSeries("disk:shared", 2));
        Assert.Equal([25f], history.GetSeries("disk:shared", 3));
        Assert.Equal([3f], history.GetSeries("disk:disk-1", 0));
        Assert.Equal([4f], history.GetSeries("disk:disk-1", 1));
        Assert.Equal([7f], history.GetSeries("disk:disk-1", 2));
        Assert.Equal([75f], history.GetSeries("disk:disk-1", 3));

        // Same raw id in another device type must not collide with the disk series.
        Assert.Equal([2f], history.GetSeries("net:shared", 0));
        Assert.Equal([5f], history.GetSeries("net:shared", 1));
        Assert.Equal([7f], history.GetSeries("net:shared", 2));
        Assert.Equal([0f], history.GetSeries("net:shared", 3));
        Assert.Empty(history.GetSeries("net:disk-1", 0));

        // gpu channels: utilization, temperature (0 when null), power (0 when null), dedicated MB
        Assert.Equal([60f], history.GetSeries("gpu:gpu-0", 0));
        Assert.Equal([55f], history.GetSeries("gpu:gpu-0", 1));
        Assert.Equal([120f], history.GetSeries("gpu:gpu-0", 2));
        Assert.Equal([10f], history.GetSeries("gpu:gpu-0", 3));
        Assert.Equal([5f], history.GetSeries("gpu:gpu-1", 0));
        Assert.Equal([0f], history.GetSeries("gpu:gpu-1", 1));
        Assert.Equal([0f], history.GetSeries("gpu:gpu-1", 2));
        Assert.Equal([1f], history.GetSeries("gpu:gpu-1", 3));

        // Unknown prefixes, missing devices and invalid channels yield empty series.
        Assert.Empty(history.GetSeries("other:shared", 0));
        Assert.Empty(history.GetSeries("shared", 0));
        Assert.Empty(history.GetSeries("disk:missing", 0));
        Assert.Empty(history.GetSeries("disk:shared", -1));
        Assert.Empty(history.GetSeries("disk:shared", DeviceHistoryStore.ChannelCount));

        // Empty snapshots are ignored even when they carry device arrays.
        history.Append(new MonitorSnapshot
        {
            IsEmpty = true,
            DiskDevices = [new DiskDeviceSample("ignored", "Disk", "Model", 1048576, 0, 1)],
        });
        Assert.Empty(history.GetSeries("disk:ignored", 0));

        // An id containing a prefix-like prefix round-trips through the public key API.
        history.Append(new MonitorSnapshot
        {
            IsEmpty = false,
            NetworkDevices = [new NetworkDeviceSample("net:inner", "NIC", "Desc", 1048576, 0)],
        });
        Assert.Equal([1f], history.GetSeries("net:net:inner", 0));
    }

    [Fact]
    public void DeviceHistoryStore_ClearAndReuse_ResetsAndRingsInOrder()
    {
        var history = new DeviceHistoryStore();
        history.Append(new MonitorSnapshot
        {
            IsEmpty = false,
            DiskDevices = [new DiskDeviceSample("d0", "Disk 0", "Model", 1048576, 0, 1)],
            NetworkDevices = [new NetworkDeviceSample("n0", "NIC", "Desc", 1048576, 0)],
            GpuDevices = [new GpuDeviceSample("g0", "GPU 0", "RTX", 10, 0, 0, null, null)],
        });
        Assert.Equal([1f], history.GetSeries("disk:d0", 0));
        Assert.Equal([1f], history.GetSeries("net:n0", 0));
        Assert.Equal([10f], history.GetSeries("gpu:g0", 0));

        history.Clear();
        Assert.Empty(history.GetSeries("disk:d0", 0));
        Assert.Empty(history.GetSeries("net:n0", 0));
        Assert.Empty(history.GetSeries("gpu:g0", 0));

        // Reusing the same ids after Clear starts fresh series at capacity-independent order.
        history.Append(new MonitorSnapshot
        {
            IsEmpty = false,
            DiskDevices = [new DiskDeviceSample("d0", "Disk 0", "Model", 7 * 1048576, 8 * 1048576, 9)],
        });
        Assert.Equal([7f], history.GetSeries("disk:d0", 0));
        Assert.Equal([8f], history.GetSeries("disk:d0", 1));
        Assert.Equal([15f], history.GetSeries("disk:d0", 2));
        Assert.Equal([9f], history.GetSeries("disk:d0", 3));

        // More than Capacity appends keeps the newest Capacity samples in chronological order.
        history.Clear();
        int total = DeviceHistoryStore.Capacity + 5;
        for (int i = 1; i <= total; i++)
        {
            history.Append(new MonitorSnapshot
            {
                IsEmpty = false,
                DiskDevices = [new DiskDeviceSample("ring", "Disk", "Model", i * 1048576.0, 0, 0)],
            });
        }
        float[] series = history.GetSeries("disk:ring", 0);
        Assert.Equal(DeviceHistoryStore.Capacity, series.Length);
        Assert.Equal(6f, series[0]);
        Assert.Equal((float)total, series[DeviceHistoryStore.Capacity - 1]);
    }
}
