using System;
using System.Collections.Generic;
using System.Linq;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class NewFeaturesTests
{
    [Fact]
    public void ProcessView_SortsAndAggregatesIoNetworkHandles()
    {
        var meta = ProcessCatalog.Get("worker.exe");
        var a = new ProcessInfo(100, 0, 1, "worker.exe", meta, ProcessCategory.Application, 2, 10, 20,
            1000, 2000, 4, 30, 0x20, 1, 0, 10,
            DiskOtherBytesPerSec: 500, NetRecvBytesPerSec: 3000, NetSendBytesPerSec: 1000);
        var b = new ProcessInfo(101, 100, 1, "worker.exe", meta, ProcessCategory.Application, 1, 10, 20,
            500, 500, 2, 10, 0x20, 1, 0, 10,
            DiskOtherBytesPerSec: 0, NetRecvBytesPerSec: 100, NetSendBytesPerSec: 200);
        var c = new ProcessInfo(200, 0, 1, "other.exe", ProcessCatalog.Get("other.exe"), ProcessCategory.Background, 0, 1, 1,
            0, 0, 1, 5, 0x20, 1);
        var snapshot = new MonitorSnapshot
        {
            Timestamp = DateTimeOffset.Now,
            IsEmpty = false,
            MemoryTotalBytes = 1024,
            Processes = [a, b, c],
            TotalProcesses = 3,
        };

        Assert.Equal(3500, a.IoBytesPerSec);
        Assert.Equal(4000, a.NetBytesPerSec);

        var byNet = ProcessViewLogic.FilterAndSort(snapshot.Processes, null, ProcessSortColumn.Net, descending: true, out _);
        Assert.Equal(100, byNet[0].Pid);
        Assert.Equal(200, byNet[2].Pid);
        var byHandles = ProcessViewLogic.FilterAndSort(snapshot.Processes, null, ProcessSortColumn.Handles, descending: true, out _);
        Assert.Equal(100, byHandles[0].Pid);

        var rows = ProcessViewLogic.BuildRows(snapshot, ProcessViewMode.List, null, ProcessSortColumn.Name, false, _ => false);
        var rowA = rows.Single(r => r.Process.Pid == 100);
        Assert.Equal(3500, rowA.Io);
        Assert.Equal(4000, rowA.Net);

        var aggregate = ProcessViewLogic.Aggregate([a, b]);
        Assert.Equal(500, aggregate.DiskOther);
        Assert.Equal(4500, aggregate.DiskRead + aggregate.DiskWrite + aggregate.DiskOther);
        Assert.Equal(3100, aggregate.NetRecv);
        Assert.Equal(1200, aggregate.NetSend);
        Assert.Equal(40, aggregate.Handles);
    }

    [Fact]
    public void DeviceHistoryStore_RecordsDeviceSeries()
    {
        var history = new DeviceHistoryStore();
        var snap = DemoSnapshotFactory.Create(3, DateTimeOffset.Now);
        history.Append(snap);
        Assert.Single(history.GetSeries("disk:" + snap.DiskDevices[0].Id, 2));
        Assert.Single(history.GetSeries("net:" + snap.NetworkDevices[0].Id, 2));
        history.Clear();
        Assert.Empty(history.GetSeries("disk:" + snap.DiskDevices[0].Id, 2));
    }

    [Fact]
    public void StartupCatalog_LoadsMetadataForAllSupportedSources()
    {
        if (!OperatingSystem.IsWindows()) return;
        var items = StartupCatalog.Load(out string? error);
        Assert.Null(error);
        Assert.NotNull(items);
        Assert.All(items, item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Name));
            Assert.False(string.IsNullOrWhiteSpace(item.Location));
            Assert.False(string.IsNullOrWhiteSpace(item.Scope));
            Assert.False(string.IsNullOrWhiteSpace(item.EntryName));
            if (item.Kind == StartupItemKind.Run) Assert.False(string.IsNullOrWhiteSpace(item.RunSubKey));
            if (item.Kind == StartupItemKind.StartupFolder) Assert.False(string.IsNullOrWhiteSpace(item.FilePath));
            if (item.Kind == StartupItemKind.PackagedTask)
            {
                Assert.False(string.IsNullOrWhiteSpace(item.PackageFamily));
                Assert.False(string.IsNullOrWhiteSpace(item.TaskId));
                Assert.False(string.IsNullOrWhiteSpace(item.Publisher));
            }
            Assert.DoesNotContain("...", item.Location);
        });
    }

    [Fact]
    public void PdhTelemetry_ExposesPerDeviceArraysWithoutBreakingAggregate()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var pdh = new PdhTelemetry();
        System.Threading.Thread.Sleep(300);
        pdh.Sample();
        for (int i = 0; i < pdh.DiskDeviceCount; i++)
        {
            Assert.True(pdh.TryGetDiskDevice(i, out string name, out double read, out double write, out double active));
            Assert.False(string.IsNullOrWhiteSpace(name));
            Assert.True(read >= 0 && write >= 0);
            Assert.InRange(active, 0, 100);
        }
        for (int i = 0; i < pdh.NetworkDeviceCount; i++)
        {
            Assert.True(pdh.TryGetNetworkDevice(i, out string name, out double recv, out double send));
            Assert.False(string.IsNullOrWhiteSpace(name));
            Assert.True(recv >= 0 && send >= 0);
        }
        Assert.False(pdh.TryGetDiskDevice(-1, out _, out _, out _, out _));
        Assert.False(pdh.TryGetNetworkDevice(9999, out _, out _, out _));
    }

    [Fact]
    public void KernelNetworkSampler_DrainAndDisposeAreSafe()
    {
        if (!OperatingSystem.IsWindows()) return;
        var sampler = new KernelNetworkSampler();
        try
        {
            var drain = new Dictionary<int, (long Sent, long Recv)>();
            sampler.Drain(drain);
            Assert.NotNull(sampler.SessionName);
        }
        finally
        {
            sampler.Dispose();
        }
    }
}
