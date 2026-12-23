using System;
using System.IO;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI;
using AwAUI.UI;
using Xunit;

namespace Awam.Tests;

public class V0250MainTests
{
    static string TempDir(string tag)
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-" + tag + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    static bool HasClass(Element element, string cls) =>
        (element.GetAttribute("class") ?? "").Split(' ').Contains(cls);

    static string TextOf(Element element) => element.TextContent ?? "";

    [Fact]
    public void ChartAreaPaint_IsSolidTint_IgnoringBottomAlpha()
    {
        var geometry = new ChartPaintCache(1 << 20).Series(0);
        var plot = new Rect(0, 0, 120, 80);
        var color = Color.Parse("#6a4ce2");
        var first = geometry.AreaPaint(plot, color, 0.17f, 0f);
        var second = geometry.AreaPaint(plot, color, 0.17f, 0.9f);
        Assert.Equal(first, second);
    }

    [Fact]
    public void DeviceHistoryStore_StoresTimestampsEnginesAndGpuMemoryChannels()
    {
        var history = new DeviceHistoryStore();
        long t0 = 1_700_000_000_000;
        for (int i = 0; i < 5; i++)
        {
            var engines = new GpuEngineValues(i, i + 1, i + 2, i + 3, i + 4, i + 5, i + 6, i + 7);
            var gpu = new GpuDeviceSample("demo-gpu-0", "GPU 0", "Test GPU", i, i * 1048576L, (i % 3) * 1048576L,
                null, null, engines, 8192L * 1048576L, 16384L * 1048576L);
            var snap = MonitorSnapshot.Empty with
            {
                Timestamp = DateTimeOffset.FromUnixTimeMilliseconds(t0 + i * 1000),
                IsEmpty = false,
                GpuDevices = [gpu],
            };
            history.Append(snap);
        }

        float[] threeD = history.GetGpuEngineSeries("gpu:demo-gpu-0", 0, 2500, out long[] times);
        Assert.Equal([2f, 3f, 4f], threeD);
        Assert.Equal([t0 + 2000, t0 + 3000, t0 + 4000], times);

        float[] dedicated = history.GetSeries("gpu:demo-gpu-0", 3, 2500, out long[] dedTimes);
        Assert.Equal([2f, 3f, 4f], dedicated);
        Assert.Equal(times, dedTimes);
        float[] shared = history.GetSeries("gpu:demo-gpu-0", 4, 2500, out _);
        Assert.Equal([2f, 0f, 1f], shared);
        float[] total = history.GetSeries("gpu:demo-gpu-0", 5, 2500, out _);
        Assert.Equal([4f, 3f, 5f], total);
    }

    [Fact]
    public void GpuDetail_ShowsMemoryMaxAndHardwareAttributes_AndEngineSelectorChangesChart()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.PerformanceDevice.Value = 5;
        using var session = HeadlessSession.Start(store, AwamPage.Performance, light: true, frames: 6);
        Assert.NotNull(session.FindById("perf-gpu-engine-toggle"));
        var labels = session.Descendants().Where(e => HasClass(e, "gpu-stat-label")).Select(TextOf).ToHashSet();
        Assert.Contains(Loc.T("驱动版本"), labels);
        Assert.Contains(Loc.T("驱动日期"), labels);
        Assert.Contains(Loc.T("DirectX 版本"), labels);
        Assert.Contains(Loc.T("物理位置"), labels);
        Assert.Contains(Loc.T("为硬件保留的内存"), labels);
        Assert.Contains(Loc.T("专用 GPU 内存"), labels);
        Assert.Contains(Loc.T("共享 GPU 内存"), labels);
        var values = session.Descendants().Where(e => HasClass(e, "gpu-stat-value")).Select(TextOf).ToArray();
        Assert.Contains(values, v => v.Contains("8.0 GB", StringComparison.Ordinal) && v.Contains('/', StringComparison.Ordinal));
        Assert.Contains(values, v => v.Contains("16.0 GB", StringComparison.Ordinal) && v.Contains('/', StringComparison.Ordinal));
        Assert.Contains(values, v => v.Contains("552.22", StringComparison.Ordinal));
        Assert.Contains(values, v => v.Contains("12 (FL 12.1)", StringComparison.Ordinal));
        Assert.Contains(values, v => v.Contains("PCI 总线 1", StringComparison.Ordinal));
        Assert.Contains(values, v => v.Contains("32.0 MB", StringComparison.Ordinal));

        session.Click(session.FindById("perf-gpu-engine-toggle")!);
        Assert.NotNull(session.FindById("perf-gpu-engine-0"));
        Assert.NotNull(session.FindById("perf-gpu-engine-8"));
        session.Click(session.FindById("perf-gpu-engine-3")!);
        Assert.Null(session.FindById("perf-gpu-engine-0"));
        Assert.Contains(Loc.T("视频解码"), TextOf(session.FindById("perf-gpu-engine-toggle")!));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ClassicPerformance_RendersEngineGridAndMemoryChart_AndTogglesBack()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.PerformanceDevice.Value = 5;
        store.PerformanceClassic.Value = true;
        using var session = HeadlessSession.Start(store, AwamPage.Performance, light: true, frames: 6);
        var page = session.Descendants().First(e => HasClass(e, "perf-page"));
        Assert.True(HasClass(page, "perf-classic"));
        Assert.NotNull(session.FindById("perf-style-modern"));
        Assert.Equal(4, session.Descendants().Count(e => HasClass(e, "classic-engine-cell")));
        Assert.Contains(session.Descendants(), e => HasClass(e, "classic-memory-chart"));
        Assert.Contains(session.Descendants(), e => HasClass(e, "classic-gpu-stats"));
        session.Click(session.FindById("perf-style-modern")!);
        session.Settle(3);
        Assert.False(store.PerformanceClassic.Peek());
        Assert.DoesNotContain(session.Descendants(), e => HasClass(e, "perf-classic"));
        Assert.DoesNotContain(session.Descendants(), e => HasClass(e, "classic-engine-cell"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void PerformanceClassic_RoundTripsInPreferences()
    {
        string dir = TempDir("perf-classic");
        try
        {
            string path = Path.Combine(dir, "preferences.txt");
            var prefs = UserPreferences.Load(path);
            Assert.False(prefs.PerformanceClassic);
            prefs.PerformanceClassic = true;
            prefs.Save();
            Assert.True(UserPreferences.Load(path).PerformanceClassic);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            store.AttachPreferences(UserPreferences.Load(path));
            Assert.True(store.PerformanceClassic.Peek());
            store.SetPerformanceClassic(false);
            Assert.False(UserPreferences.Load(path).PerformanceClassic);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
