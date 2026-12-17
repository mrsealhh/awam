using Awam.App;
using Awam.Core;

namespace Awam.Tests;

public class PerformancePageTests
{
    [Fact]
    public void CpuDetail_ShowsSeparateDiskAndNetworkSections()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Performance, light: true, frames: 5);
        Assert.NotNull(session.FindById("perf-disk-read"));
        Assert.NotNull(session.FindById("perf-disk-write"));
        Assert.NotNull(session.FindById("perf-net-recv"));
        Assert.NotNull(session.FindById("perf-net-send"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void RailButtons_SwitchBetweenAllPerfDevices()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Performance, light: true, frames: 5);
        foreach (var (id, device) in new[] { ("perf-device-2", 2), ("perf-device-3", 3), ("perf-device-4", 4), ("perf-device-5", 5), ("perf-device-1", 1) })
        {
            var button = session.FindById(id);
            Assert.NotNull(button);
            session.Click(button!);
            Assert.Equal(device, store.PerformanceDevice.Peek());
        }
        Assert.NotNull(session.FindById("perf-disk-0"));
        Assert.NotNull(session.FindById("perf-disk-1"));
        Assert.NotNull(session.FindById("perf-net-0"));
        Assert.NotNull(session.FindById("perf-net-1"));
        Assert.NotEmpty(store.DeviceHistory.GetSeries("disk:demo-disk-0", 2));
        session.Click(session.FindById("perf-disk-1")!);
        Assert.Equal(3, store.PerformanceDevice.Peek());
        Assert.Equal("demo-disk-1", store.PerformanceSubDevice.Peek());
        session.Click(session.FindById("perf-net-0")!);
        Assert.Equal(4, store.PerformanceDevice.Peek());
        Assert.Equal("demo-net-0", store.PerformanceSubDevice.Peek());
        Assert.Equal(0, session.ErrorCount);
    }
}
