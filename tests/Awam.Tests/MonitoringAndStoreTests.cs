using System;
using System.IO;
using System.Linq;
using System.Threading;
using Awam.App;
using Awam.Core;

namespace Awam.Tests;

public class MonitoringTests
{
    static readonly DateTimeOffset T0 = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void DemoSnapshot_IsDeterministic_AndCoherent()
    {
        var a = DemoSnapshotFactory.Create(42, T0, seed: 7);
        var b = DemoSnapshotFactory.Create(42, T0, seed: 7);
        var c = DemoSnapshotFactory.Create(43, T0, seed: 7);

        Assert.Equal(a.CpuPercent, b.CpuPercent);
        Assert.Equal(a.MemoryUsedBytes, b.MemoryUsedBytes);
        Assert.Equal(a.Processes.Length, b.Processes.Length);
        Assert.NotEqual(a.CpuPercent, c.CpuPercent);
        Assert.False(a.IsEmpty);
        Assert.True(a.IsDemo);
        Assert.Equal(20, a.CpuPerCore.Length);
        Assert.True(a.CpuPercent is >= 0 and <= 100);
        Assert.True(a.MemoryPercent is > 0 and < 100);
        Assert.True(a.GpuAvailable);
        Assert.True(a.GpuPercent is >= 0 and <= 100);
        Assert.All(a.Processes, p =>
        {
            Assert.True(double.IsFinite(p.CpuPercent) && p.CpuPercent >= 0);
            Assert.False(string.IsNullOrEmpty(p.Name));
            Assert.NotNull(p.Meta);
            Assert.True(p.WorkingSetBytes >= 0);
        });
        Assert.DoesNotContain(a.Processes, p => p.Pid == 0);
        Assert.Equal(a.Processes.Length, a.Processes.Select(p => p.Pid).Distinct().Count());
        Assert.Contains(a.Processes, p => p.GpuPercent > 0);
        Assert.All(a.Processes, p => Assert.InRange(p.GpuPercent, 0, 100));
    }

    [Fact]
    public void DemoEngine_SampleOnce_AppendsHistoryCoreSeriesAndTopSet()
    {
        var sampler = new DemoSystemSampler(T0, initialTick: 0);
        var engine = new MonitorEngine(sampler, new HistoryStore(capacity: 1000, topCapacity: 100));
        var s1 = engine.SampleOnce();
        var s2 = engine.SampleOnce();

        Assert.Equal(1, s1.Sequence);
        Assert.Equal(2, s2.Sequence);
        Assert.Equal(2, engine.History.Count);
        Assert.Equal(2, engine.CoreHistory.Count);
        Assert.Equal(20, engine.CoreHistory.CoreCount);
        Assert.Equal(2, engine.CoreHistory.GetSeries(0).Length);
        Assert.Equal(2, sampler.Tick);

        var top = engine.History.FindNearestTopProcesses(s2.Timestamp.ToUnixTimeMilliseconds(), 50);
        Assert.NotNull(top);
        Assert.True(top!.Entries.Length <= 5 && top.Entries.Length > 0);
        for (int i = 1; i < top.Entries.Length; i++)
            Assert.True(top.Entries[i - 1].CpuPercent >= top.Entries[i].CpuPercent);

        var frame = engine.History.Query(TimeSpan.FromSeconds(10), 5);
        Assert.True(frame.SamplesInRange >= 1);
    }

    [Fact]
    public void DemoHistorySeeder_FillsFullDayPlusDenseTail()
    {
        var now = T0;
        const int initialTick = 17331;
        var sampler = new DemoSystemSampler(now, initialTick: initialTick);
        var engine = new MonitorEngine(sampler, new HistoryStore(capacity: 100_000, topCapacity: 100_000));
        DemoHistorySeeder.Seed(engine, now.AddSeconds(-64), TimeSpan.FromHours(24).Subtract(TimeSpan.FromSeconds(64)), TimeSpan.FromSeconds(5), initialTick: 0);
        DemoHistorySeeder.Seed(engine, now, TimeSpan.FromSeconds(64), TimeSpan.FromSeconds(1), initialTick: initialTick - 64);

        Assert.Equal(initialTick, engine.History.Count);
        Assert.True(engine.History.TryGetTimeRange(out long oldest, out long newest));
        Assert.Equal(now.AddSeconds(-1).ToUnixTimeMilliseconds(), newest);
        Assert.Equal(now.AddHours(-24).ToUnixTimeMilliseconds(), oldest);

        var last60 = engine.History.Query(TimeSpan.FromSeconds(60), 56);
        Assert.Equal(56, last60.BucketCount);
        Assert.Equal(60, last60.SamplesInRange);
        Assert.All(last60.Cpu, v => Assert.False(float.IsNaN(v)));
    }
}

public class NativeIntegrationTests
{
    [Fact]
    public void PlatformSampler_ProducesCoherentLiveSnapshot()
    {
        using var sampler = SystemSamplerFactory.Create(false);
        var hardware = SystemSamplerFactory.GetHardware(false, sampler);
        _ = sampler.Sample(DateTimeOffset.Now);
        Thread.Sleep(350);
        var snap = sampler.Sample(DateTimeOffset.Now);

        Assert.False(snap.IsEmpty);
        Assert.False(snap.IsDemo);
        Assert.True(snap.Processes.Length > 5);
        Assert.Equal(snap.Processes.Length, snap.TotalProcesses);
        Assert.Equal(snap.Processes.Length, snap.Processes.Select(p => p.Pid).Distinct().Count());
        Assert.DoesNotContain(snap.Processes, p => p.Pid == 0);
        Assert.Contains(snap.Processes, p => p.Pid == Environment.ProcessId);
        Assert.True(snap.CpuPerCore.Length > 0);
        Assert.True(snap.MemoryTotalBytes > 0);
        Assert.True(snap.MemoryUsedBytes > 0 && snap.MemoryUsedBytes <= snap.MemoryTotalBytes);
        var self = snap.FindProcess(Environment.ProcessId);
        Assert.NotNull(self);
        Assert.True(self!.Value.CommitBytes > 0);
        Assert.True(self.Value.EffectivePrivateWorkingSetBytes > 0);
        if (OperatingSystem.IsWindows()) Assert.True(self.Value.EffectivePrivateWorkingSetBytes <= self.Value.WorkingSetBytes);
        else Assert.True(self.Value.WorkingSetBytes > 0);
        Assert.True(self.Value.CommitBytes >= self.Value.EffectivePrivateWorkingSetBytes);
        Assert.True(snap.TotalThreads > 0);
        Assert.True(snap.TotalHandles > 0);
        Assert.InRange(snap.CpuPercent, 0, 100);
        Assert.All(snap.CpuPerCore, v => Assert.InRange(v, 0, 100));
        Assert.All(snap.Processes, p => Assert.InRange(p.CpuPercent, 0, 100 * Math.Max(1, snap.CpuPerCore.Length)));
        Assert.All(snap.Processes, p => Assert.InRange(p.GpuPercent, 0, 100));
        Assert.True(double.IsFinite(snap.DiskReadBytesPerSec) && snap.DiskReadBytesPerSec >= 0);
        Assert.True(double.IsFinite(snap.NetRecvBytesPerSec) && snap.NetRecvBytesPerSec >= 0);
        Assert.InRange(snap.SampleDurationMs, 0, 10_000);
        Assert.False(string.IsNullOrWhiteSpace(hardware.CpuName));
        Assert.True(hardware.LogicalCores > 0);
        Assert.True(File.Exists(Environment.ProcessPath!));
    }

    [Fact]
    public void Services_Load_ReadsPlatformServices()
    {
        var services = ServiceCatalog.Load(out string? error);
        Assert.Null(error);
        Assert.NotEmpty(services);
        Assert.Contains(services, s => s.Name.Length > 0 && s.DisplayName.Length > 0);
        if (OperatingSystem.IsWindows()) Assert.Contains(services, s => s.StartType is >= 0 and <= 4);
        else Assert.All(services, s => Assert.False(s.CanStart || s.CanStop));
    }

    [Fact]
    public void Startup_Load_DoesNotThrow()
    {
        var items = StartupCatalog.Load(out _);
        Assert.NotNull(items);
    }

    [Fact]
    public void Connections_Load_ReturnsEndpoints()
    {
        var connections = ConnectionCatalog.Load(null, out string? error);
        Assert.Null(error);
        Assert.NotEmpty(connections);
        Assert.Contains(connections, c => c.Protocol == "TCP");
        Assert.All(connections, c =>
        {
            Assert.True(c.LocalPort is >= 0 and <= 65535);
            Assert.True(c.RemotePort is >= 0 and <= 65535);
            Assert.False(string.IsNullOrEmpty(c.LocalAddress));
            Assert.True(c.Pid >= 0);
        });
        Assert.All(connections.Where(c => c.IsUdp), c => Assert.Equal("UDP", c.State));
    }

    [Fact]
    public void FileLockService_FindsCurrentProcessHoldingAFile()
    {
        string file = Path.Combine(Path.GetTempPath(), "awam-test-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(file, "lock");
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
            {
                var result = FileLockService.FindHolderProcesses(file);
                Assert.True(result.Success, result.Error);
                Assert.Contains(result.Holders, h => h.Pid == Environment.ProcessId);
            }
            Assert.False(FileLockService.FindHolderProcesses(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".missing")).Success);
            Assert.False(FileLockService.FindHolderProcesses("").Success);
        }
        finally
        {
            try { File.Delete(file); } catch { }
        }
    }

    [Fact]
    public void ProcessActions_ProtectCurrentProcess_AndReadOwnPath()
    {
        string? path = ProcessActions.TryGetPath(Environment.ProcessId);
        Assert.NotNull(path);
        Assert.True(File.Exists(path));
        Assert.NotNull(ProcessActions.Kill(Environment.ProcessId, false));
        Assert.NotNull(ProcessActions.SetPriority(Environment.ProcessId, 0x20));
        Assert.NotNull(ProcessActions.Kill(4, false));
        Assert.Null(ProcessActions.TryGetPath(0));
        // Efficiency mode: query is allowed to report "unsupported" on Windows 10, but must never throw; protected
        // processes are always rejected by the setter.
        _ = ProcessActions.GetEfficiencyMode(Environment.ProcessId, out bool _);
        Assert.NotNull(ProcessActions.SetEfficiencyMode(Environment.ProcessId, true));
        Assert.NotNull(ProcessActions.SetEfficiencyMode(4, false));
    }

    [Fact]
    public void PdhTelemetry_ReturnsSaneCounters()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var pdh = new PdhTelemetry();
        Thread.Sleep(300);
        pdh.Sample();
        Assert.True(pdh.DiskReadBytesPerSec >= 0);
        Assert.True(pdh.DiskWriteBytesPerSec >= 0);
        Assert.InRange(pdh.DiskActivePercent, 0, 100);
        Assert.True(pdh.NetRecvBytesPerSec >= 0);
        Assert.True(pdh.NetSendBytesPerSec >= 0);
        if (pdh.HasGpu) Assert.InRange(pdh.GpuPercent, 0, 100);
        Assert.True(pdh.GpuProcessCount >= 0);
        pdh.Sample(includeGpu: false);
        Assert.InRange(pdh.DiskActivePercent, 0, 100);
    }
}

public class StoreTests
{
    [Fact]
    public void Store_SortSelectionGroupingAndDefaults()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        Assert.False(store.Snapshot.Peek().IsEmpty);
        Assert.True(store.IsDemo.Peek());
        Assert.True(store.IsLight.Peek());
        Assert.Equal(ProcessSortColumn.Name, store.SortColumn.Peek());
        Assert.False(store.SortDescending.Peek());

        store.SetSort(ProcessSortColumn.Cpu);
        Assert.Equal(ProcessSortColumn.Cpu, store.SortColumn.Peek());
        Assert.True(store.SortDescending.Peek());
        store.SetSort(ProcessSortColumn.Cpu);
        Assert.False(store.SortDescending.Peek());

        store.SetViewMode(ProcessViewMode.List);
        Assert.Equal(ProcessViewMode.List, store.ViewMode.Peek());
        Assert.True(store.IsCollapsed("group:sys"));
        store.ToggleGroup("group:sys");
        Assert.False(store.IsCollapsed("group:sys"));

        store.SetQuery("chrome");
        Assert.Equal("chrome", store.Query.Peek());
        store.SelectProcessExplicit(12120);
        Assert.Equal(12120, store.SelectedPid.Peek());
        store.SelectProcess(12120);
        Assert.Equal(0, store.SelectedPid.Peek());

        store.IsLight.Value = false;
        store.SetQuery("x");
        store.ResetUiDefaults();
        Assert.True(store.IsLight.Peek());
        Assert.Equal(string.Empty, store.Query.Peek());
        Assert.Equal(ProcessViewMode.Applications, store.ViewMode.Peek());
        Assert.Equal(ProcessSortColumn.Name, store.SortColumn.Peek());
        Assert.Equal(0, store.SelectedPid.Peek());
    }

    [Fact]
    public void Store_CyclePage_WrapsBothDirections()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.Page.Value = AwamPage.Processes;
        store.CyclePage(-1);
        Assert.Equal(AwamPage.Favorites, store.Page.Peek());
        store.CyclePage(1);
        Assert.Equal(AwamPage.Processes, store.Page.Peek());
        store.CyclePage(2);
        Assert.Equal(AwamPage.Services, store.Page.Peek());
    }

    [Fact]
    public void Store_ConfirmFlow_ExecutesActionAndClearsPending()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        bool executed = false;
        store.RequestConfirm("标题", "消息", "确认", false, () => { executed = true; return System.Threading.Tasks.Task.CompletedTask; });
        Assert.NotNull(store.Pending.Peek());
        store.ConfirmPending();
        Assert.True(executed);
        Assert.Null(store.Pending.Peek());

        store.RequestConfirm("标题", "消息", "取消", false, () => { executed = false; return System.Threading.Tasks.Task.CompletedTask; });
        store.DismissPending();
        Assert.Null(store.Pending.Peek());
        Assert.True(executed);
    }

    [Fact]
    public void Store_ProtectedProcessKill_IsRejectedWithoutPendingDialog()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var self = new ProcessInfo(Environment.ProcessId, 0, 1, "x", ProcessCatalog.Get("x"), ProcessCategory.Background, 0, 0, 0, 0, 0, 1, 1, 0x20, 0);
        store.RequestKill(self, false);
        Assert.Null(store.Pending.Peek());
        Assert.Equal(NoticeKind.Error, store.NoticeKindState.Peek());
        Assert.Contains("受保护", store.NoticeText.Peek() ?? "");

        store.RequestKillPid(4, "系统");
        Assert.Null(store.Pending.Peek());
        Assert.Contains("受保护", store.NoticeText.Peek() ?? "");
    }

    [Fact]
    public void Store_IntervalChange_ValidatesOptions()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.SetInterval(1234);
        Assert.Equal(1000, store.IntervalMs.Peek());
        store.SetInterval(2000);
        Assert.Equal(2000, store.IntervalMs.Peek());
        Assert.Equal(TimeSpan.FromSeconds(2), store.Engine.Interval);
    }
}
