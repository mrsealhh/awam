using System;
using System.Linq;
using Awam.App;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V0239MainTests
{
    [Theory]
    [InlineData("luid_0x00000000_0x00012a3e_phys_0", 0u, 0x00012a3eu)]
    [InlineData("luid_0x00000002_0xABCDEF01_phys_0", 2u, 0xABCDEF01u)]
    [InlineData("pid_39740_luid_0x00000000_0x000D4E76_phys_0_eng_0_engtype_3D", 0u, 0x000D4E76u)]
    public void PdhTelemetry_ParsesGpuAdapterMemoryAndEngineInstanceLuids(string instance, uint first, uint second)
    {
        Assert.True(PdhTelemetry.TryParseGpuLuid(instance, out uint actualFirst, out uint actualSecond));
        Assert.Equal(first, actualFirst);
        Assert.Equal(second, actualSecond);
    }

    [Theory]
    [InlineData("")]
    [InlineData("luid_")]
    [InlineData("pid_1234_phys_0_eng_0_engtype_3D")]
    [InlineData("GPU Adapter Memory")]
    public void PdhTelemetry_RejectsGpuInstanceNamesWithoutLuid(string instance)
    {
        Assert.False(PdhTelemetry.TryParseGpuLuid(instance, out _, out _));
    }

    [Fact]
    public void PdhTelemetry_PerDeviceGpuMemoryMatchesAggregateWhenAvailable()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var pdh = new PdhTelemetry();
        pdh.Sample(true);
        long dedicated = 0, shared = 0;
        for (int i = 0; i < pdh.GpuDeviceCount; i++)
        {
            Assert.True(pdh.TryGetGpuDevice(i, out _, out _, out double percent, out long deviceDedicated, out long deviceShared));
            Assert.InRange(percent, 0, 100);
            dedicated += deviceDedicated;
            shared += deviceShared;
        }
        if (pdh.GpuDedicatedBytes > 0) Assert.True(dedicated > 0);
        if (pdh.GpuSharedBytes > 0) Assert.True(shared > 0);
        Assert.True(pdh.GpuDedicatedBytes >= 0);
        Assert.True(pdh.GpuSharedBytes >= 0);
    }

    [Fact]
    public void CpuCoresView_BoundsGridCanvasAndKeepsBasicInfoBelow()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.PerformanceDevice.Value = 1;
        store.PerformanceShowCores.Value = true;
        var cores = new float[32];
        for (int i = 0; i < cores.Length; i++) cores[i] = (i * 7) % 100;
        store.CoreHistory.Clear();
        long end = store.History.LiveMinute().EndMs;
        for (int i = 64; i >= 0; i--) store.CoreHistory.Append(cores, end - i * 1000L);
        store.Snapshot.Value = store.Snapshot.Peek() with { CpuPerCore = cores };
        using var session = HeadlessSession.Start(store, AwamPage.Performance, light: true, frames: 6);
        Assert.Equal(32, session.Descendants().Count(e => e.Id is { } id && id.StartsWith("perf-core-", StringComparison.Ordinal)));
        var viewportEl = session.Descendants().First(e => (e.GetAttribute("class") ?? "").Split(' ').Contains("cores-viewport"));
        var gridEl = session.Descendants().First(e => (e.GetAttribute("class") ?? "").Split(' ').Contains("cores-grid"));
        var statsEl = session.Descendants().First(e => (e.GetAttribute("class") ?? "").Split(' ').Contains("perf-stats-block"));
        var viewport = viewportEl.GetBoundingClientRect();
        var grid = gridEl.GetBoundingClientRect();
        var stats = statsEl.GetBoundingClientRect();
        Assert.InRange(viewport.Height, 1, 310);
        Assert.True(grid.Width > 0);
        var tile = session.FindById("perf-core-0")!.GetBoundingClientRect();
        Assert.True(tile.Width < 130, $"tile width {tile.Width}");
        Assert.True(stats.Top >= viewport.Bottom - 1);
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void GpuMemoryProbe_RejectsMissingAdapterLuid()
    {
        Assert.False(GpuMemoryProbe.TryRead(0, out long dedicated, out long shared));
        Assert.Equal(0, dedicated);
        Assert.Equal(0, shared);
    }

    [Fact]
    public void GpuMemoryProbe_LiveAdaptersReturnNonNegativeResidency()
    {
        if (!OperatingSystem.IsWindows()) return;
        foreach (var gpu in HardwareInfoCollector.EnumerateGpuAdapters())
        {
            if (!GpuMemoryProbe.TryRead(gpu.Luid, out long dedicated, out long shared)) continue;
            Assert.True(dedicated >= 0);
            Assert.True(shared >= 0);
        }
    }
}
