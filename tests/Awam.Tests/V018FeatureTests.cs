using System;
using System.IO;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI.Platform;
using Xunit;

namespace Awam.Tests;

public class V018FeatureTests
{
    [Fact]
    public void HardwarePanel_ShowsCoresMemorySpeedSlotsStorageModelAndPrimaryGpu()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var hw = store.Hardware;
        Assert.Equal(14, hw.PhysicalCores);
        Assert.Equal(20, hw.LogicalCores);
        Assert.Equal("DDR5", hw.MemoryTypeName);
        Assert.Equal(5600, hw.MemorySpeedMTs);
        Assert.Equal(2, hw.MemorySlotsUsed);
        Assert.Equal(2, hw.MemorySlotsTotal);
        Assert.NotEmpty(hw.Gpus);
        Assert.True(hw.Gpus[0].IsDiscrete);
        Assert.Contains("RTX", hw.Gpus[0].Name);
        Assert.Contains("SSD", HardwareFormat.StorageTypeLabel(hw.Disks[0]));
        Assert.Contains("NVMe", HardwareFormat.StorageTypeLabel(hw.Disks[0]));

        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        var panel = session.FindById("hardware-panel");
        Assert.NotNull(panel);
        string text = panel!.TextContent;
        Assert.Contains("14 核心 · 20 线程", text);
        Assert.Contains("DDR5", text);
        Assert.Contains("5600 MT/s", text);
        Assert.Contains("2/2 插槽", text);
        Assert.Contains("Samsung SSD 990 PRO 2TB", text);
        Assert.Contains("SSD (NVMe)", text);
        Assert.Contains("NVIDIA GeForce RTX 4060", text);
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void HardwareCollector_LiveWindows_ReportsConsistentCoresSlotsAndDisks()
    {
        if (!OperatingSystem.IsWindows()) return;
        var hw = SystemSamplerFactory.CollectHardware();
        Assert.False(string.IsNullOrWhiteSpace(hw.CpuName));
        Assert.True(hw.LogicalCores > 0);
        Assert.True(hw.PhysicalCores > 0);
        Assert.True(hw.PhysicalCores <= hw.LogicalCores);
        Assert.True(hw.MemoryTotalBytes > 0);
        Assert.True(hw.MemorySlotsUsed >= 0);
        Assert.True(hw.MemorySlotsTotal >= hw.MemorySlotsUsed);
        if (hw.MemorySpeedMTs > 0) Assert.InRange(hw.MemorySpeedMTs, 400, 20000);
        Assert.NotEmpty(hw.Disks);
        foreach (var disk in hw.Disks)
        {
            Assert.False(string.IsNullOrWhiteSpace(disk.Name));
            if (disk.PhysicalDiskIndex >= 0 && disk.Model.Length > 0) Assert.False(string.IsNullOrWhiteSpace(disk.Model));
        }
        foreach (var gpu in hw.Gpus) Assert.False(string.IsNullOrWhiteSpace(gpu.Name));
    }

    [Fact]
    public void WindowsSampler_LiveSample_ReportsFrequencyAndPerGpuDevices()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var sampler = new WindowsSystemSampler();
        _ = sampler.Sample(DateTimeOffset.Now);
        var snapshot = sampler.Sample(DateTimeOffset.Now.AddSeconds(1));
        Assert.False(snapshot.IsEmpty);
        Assert.True(snapshot.CpuFrequencyMHz > 0);
        Assert.True(snapshot.CpuFrequencyMHz < 20_000);
        if (snapshot.GpuAvailable)
        {
            Assert.NotEmpty(snapshot.GpuDevices);
            foreach (var gpu in snapshot.GpuDevices)
            {
                Assert.False(string.IsNullOrWhiteSpace(gpu.Name));
                Assert.InRange(gpu.UtilizationPercent, 0, 100);
            }
        }
    }

    [Fact]
    public void OverviewAndPerformance_ShowDynamicCpuGpuThermalsAndPerGpuRail()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var snap = store.Snapshot.Peek();
        Assert.NotNull(snap.GpuTemperatureC);
        Assert.NotNull(snap.GpuPowerWatts);
        Assert.Equal(2, snap.GpuDevices.Length);
        Assert.Contains("RTX", snap.GpuDevices[0].Detail);
        Assert.Equal("demo-gpu-0", snap.GpuDevices[0].Id);

        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        var overview = session.Descendants().First(e => e.ClassName.Contains("overview", StringComparison.Ordinal));
        string text = overview.TextContent;
        Assert.Contains("GHz", text);
        Assert.Contains("°C", text);
        Assert.Contains("W", text);
        Assert.Contains("/", text);

        session.Click(session.FindById("nav-performance")!);
        session.Settle(4);
        Assert.NotNull(session.FindById("perf-device-5"));
        Assert.NotNull(session.FindById("perf-gpu-1"));
        session.Click(session.FindById("perf-gpu-1")!);
        session.Settle(3);
        Assert.Equal(5, store.PerformanceDevice.Peek());
        Assert.Equal("demo-gpu-1", store.PerformanceSubDevice.Peek());
        var main = session.Descendants().First(e => e.ClassName.Contains("perf-main", StringComparison.Ordinal));
        Assert.Contains("GPU 1", main.TextContent);
        Assert.Contains("温度", main.TextContent);
        Assert.Contains("功率", main.TextContent);
        session.Click(session.FindById("perf-device-5")!);
        session.Settle(3);
        Assert.Null(store.PerformanceSubDevice.Peek());
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ServicesPage_ShowsDescriptionsAndRightClickContextMenu_WithDetailPanel()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Services, light: true, frames: 30);
        var row = session.Descendants().FirstOrDefault(e => e.Id is { } id && id.StartsWith("service-row-", StringComparison.Ordinal));
        Assert.NotNull(row);
        var table = session.Descendants().First(e => e.ClassName.Contains("services-page", StringComparison.Ordinal));
        Assert.Contains("描述", table.TextContent);

        session.RightClick(row!);
        session.Settle(2);
        Assert.NotNull(session.FindById("service-context-menu"));
        Assert.NotNull(session.FindById("svc-menu-detail"));
        Assert.NotNull(session.FindById("svc-menu-copy-name"));
        Assert.NotNull(session.FindById("svc-menu-start"));
        Assert.NotNull(session.FindById("svc-menu-restart"));
        Assert.NotNull(session.FindById("svc-menu-stop"));

        session.Click(session.FindById("svc-menu-detail")!);
        session.Settle(3);
        Assert.NotNull(session.FindById("service-detail"));
        Assert.Null(session.FindById("service-context-menu"));
        session.Click(session.FindById("service-detail-close")!);
        session.Settle(2);
        Assert.Null(session.FindById("service-detail"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void StartupPage_UsesCheckboxes_InsteadOfToggleButtons()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Startup, light: true, frames: 12);
        var check = session.Descendants().FirstOrDefault(e => e.Id is { } id && id.StartsWith("startup-check-", StringComparison.Ordinal));
        Assert.NotNull(check);
        Assert.Null(session.FindById("startup-toggle-Run"));
        Assert.DoesNotContain(session.Descendants(), e => e.Id is { } id && id.StartsWith("startup-toggle-", StringComparison.Ordinal));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void FontScale_RoundTripsInPreferences_AndSettingsUpdatesStore()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-font-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "preferences.txt");
        try
        {
            var prefs = UserPreferences.Load(path);
            Assert.Equal(1.0, prefs.FontScale, 3);
            prefs.FontScale = 1.3;
            prefs.Save();
            var loaded = UserPreferences.Load(path);
            Assert.Equal(1.3, loaded.FontScale, 3);
            Assert.Equal(1.0, UserPreferences.Load(Path.Combine(dir, "missing.txt")).FontScale, 3);

            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            store.AttachPreferences(loaded);
            Assert.Equal(1.3, store.FontScale.Peek(), 3);
            using var session = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 5);
            Assert.NotNull(session.FindById("settings-font-85"));
            Assert.NotNull(session.FindById("settings-font-100"));
            Assert.NotNull(session.FindById("settings-font-115"));
            Assert.NotNull(session.FindById("settings-font-130"));
            session.Click(session.FindById("settings-font-100")!);
            session.Settle(3);
            var heroBefore = session.Descendants().First(e => e.ClassName.Contains("settings-hero-title", StringComparison.Ordinal)).BoundingRect;
            session.Click(session.FindById("settings-font-130")!);
            session.Settle(4);
            Assert.Equal(1.3, store.FontScale.Peek(), 3);
            Assert.Equal(1.3, UserPreferences.Load(path).FontScale, 3);
            var heroAfter = session.Descendants().First(e => e.ClassName.Contains("settings-hero-title", StringComparison.Ordinal)).BoundingRect;
            Assert.True(heroAfter.Height > heroBefore.Height * 1.15f, $"font scale did not change typography: {heroBefore.Height} -> {heroAfter.Height}");

            // The scaled typography sheet differs from the default one and is registered on hosts.
            Assert.NotNull(AppStyles.StyleSheetFor(1.15));
            Assert.NotNull(AppStyles.StyleSheetFor(1.30));
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void NewHardwareServicesFontStrings_HaveEnglishAndKoreanTranslations()
    {
        try
        {
            foreach (var language in new[] { AppLanguage.English, AppLanguage.Korean })
            {
                Loc.Set(language);
                Localizer.ClearMissingKeys();
                using (var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
                using (var session = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 4))
                {
                    Assert.NotNull(session.FindById("settings-font-130"));
                    Assert.Equal(0, session.ErrorCount);
                }
                using (var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
                using (var session = HeadlessSession.Start(store, AwamPage.Performance, light: true, frames: 4))
                {
                    session.Click(session.FindById("perf-gpu-1")!);
                    session.Settle(2);
                    string mainText = session.Descendants().First(e => e.ClassName.Contains("perf-main", StringComparison.Ordinal)).TextContent;
                    Assert.Contains(Loc.T("温度"), mainText);
                    Assert.Contains(Loc.T("功率"), mainText);
                    session.Click(session.FindById("perf-device-5")!);
                    session.Settle(2);
                    Assert.Contains("°C", session.Descendants().First(e => e.ClassName.Contains("perf-main", StringComparison.Ordinal)).TextContent);
                    Assert.Equal(0, session.ErrorCount);
                }
                if (OperatingSystem.IsWindows())
                {
                    using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
                    using var session = HeadlessSession.Start(store, AwamPage.Services, light: true, frames: 30);
                    var row = session.Descendants().First(e => e.Id is { } id && id.StartsWith("service-row-", StringComparison.Ordinal));
                    session.RightClick(row);
                    session.Settle(2);
                    Assert.NotNull(session.FindById("svc-menu-detail"));
                    session.Click(session.FindById("svc-menu-detail")!);
                    session.Settle(2);
                    Assert.NotNull(session.FindById("service-detail"));
                    Assert.Equal(0, session.ErrorCount);
                }
                Assert.Empty(Localizer.MissingKeys);
            }
        }
        finally
        {
            Loc.Set(AppLanguage.ZhHans);
        }
    }

    [Fact]
    public void KeyboardShortcuts_WorkFromFocusedInput_AndAreBlockedBehindModal()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        var search = session.FindById("global-search");
        Assert.NotNull(search);
        session.Click(search!);
        session.PressKey(PhysicalKey.Digit2, KeyModifiers.Control);
        Assert.Equal(AwamPage.Performance, store.Page.Peek());
        session.PressKey(PhysicalKey.Digit8, KeyModifiers.Control);
        Assert.Equal(AwamPage.Favorites, store.Page.Peek());
        session.PressKey(PhysicalKey.Digit9, KeyModifiers.Control);
        Assert.Equal(AwamPage.Settings, store.Page.Peek());
        session.PressKey(PhysicalKey.Tab, KeyModifiers.Control);
        Assert.Equal(AwamPage.Processes, store.Page.Peek());
        session.PressKey(PhysicalKey.Tab, KeyModifiers.Control | KeyModifiers.Shift);
        Assert.Equal(AwamPage.Files, store.Page.Peek());

        session.PressKey(PhysicalKey.KeyF, KeyModifiers.Control);
        session.PressKey(PhysicalKey.KeyL, KeyModifiers.Control);
        Assert.False(store.IsLight.Peek());
        session.PressKey(PhysicalKey.KeyL, KeyModifiers.Control);
        session.PressKey(PhysicalKey.KeyP, KeyModifiers.Control);
        Assert.True(store.Paused.Peek());
        session.PressKey(PhysicalKey.KeyP, KeyModifiers.Control);
        Assert.False(store.Paused.Peek());

        // Delete while typing in search must not request killing the selected process.
        session.Click(session.FindById("nav-processes")!);
        session.Settle(3);
        var row = session.Descendants().First(e => e.GetAttribute("data-process-id") is not null);
        session.Click(row);
        session.Click(session.FindById("global-search")!);
        session.PressKey(PhysicalKey.Delete);
        Assert.Null(store.Pending.Peek());

        store.RequestConfirm("确认", "测试模态框", "确定", false, () => System.Threading.Tasks.Task.CompletedTask);
        session.Settle(2);
        session.PressKey(PhysicalKey.Digit2, KeyModifiers.Control);
        Assert.Equal(AwamPage.Processes, store.Page.Peek());
        session.PressKey(PhysicalKey.Escape);
        Assert.Null(store.Pending.Peek());
        Assert.Equal(0, session.ErrorCount);
    }
}
