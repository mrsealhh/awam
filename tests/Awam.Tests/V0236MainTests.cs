using System;
using System.Diagnostics;
using System.Threading;
using Awam.App;
using Awam.Core;
using AwAUI.Threading;
using AwAUI.UI;
using Xunit;

namespace Awam.Tests;

public class V0236MainTests
{
    [Fact]
    public void ProcessActions_IsProcessGone_DetectsMissingAndReplacedInstances()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.True(ProcessActions.IsProcessGone(int.MaxValue));
        long started = Process.GetCurrentProcess().StartTime.ToUniversalTime().ToFileTime();
        Assert.False(ProcessActions.IsProcessGone(Environment.ProcessId, started));
        Assert.True(ProcessActions.IsProcessGone(Environment.ProcessId, started - TimeSpan.TicksPerMinute * 10));
        Assert.True(ProcessActions.IsGoneError(Localizer.T("进程已经退出。")));
        Assert.True(ProcessActions.IsGoneError(Localizer.T("目标进程已退出或被另一个实例替换，请刷新后重试。")));
        Assert.False(ProcessActions.IsGoneError(Localizer.T("拒绝访问：结束此进程可能需要管理员权限。")));
    }

    [Fact]
    public void ProcessActions_Kill_WaitsForTermination()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var child = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 20 127.0.0.1 >nul")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        });
        Assert.NotNull(child);
        long started = child!.StartTime.ToUniversalTime().ToFileTime();
        string? error = ProcessActions.Kill(child.Id, false, started);
        Assert.Null(error);
        Assert.True(child.HasExited);
    }

    [Fact]
    public void RequestKill_GoneProcess_ShowsInfoRemovesStaleRow_AndRetriesRefresh()
    {
        if (!OperatingSystem.IsWindows()) return;
        const int fakePid = 999_999;
        var stale = MakeProcess(fakePid);
        using var store = NewLiveStore(stale, extraPresentSamples: 2);
        Assert.NotNull(store.Snapshot.Peek().FindProcess(fakePid));

        store.RequestKill(stale, false);
        Assert.Null(store.Pending.Peek());
        Assert.Equal(NoticeKind.Info, store.NoticeKindState.Peek());
        Assert.Contains("已从列表移除", store.NoticeText.Peek() ?? "");

        // RefreshAfterAction retries while a lagging snapshot still contains the dead PID, then removes it.
        Assert.True(SpinWait.SpinUntil(() => store.Snapshot.Peek().FindProcess(fakePid) is null, 4000),
            "stale process row was not removed from the published snapshot");
    }

    [Fact]
    public void RequestKillPid_IsRemovedFromNextSnapshot()
    {
        if (!OperatingSystem.IsWindows()) return;
        const int fakePid = 999_998;
        var stale = MakeProcess(fakePid);
        using var store = NewLiveStore(stale, extraPresentSamples: 1);
        Assert.NotNull(store.Snapshot.Peek().FindProcess(fakePid));
        int completed = 0;
        store.RequestKillPid(fakePid, stale.FriendlyName, () => Interlocked.Increment(ref completed));
        Assert.NotNull(store.Pending.Peek());
        store.ConfirmPending();
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref completed) == 1, 2000),
            "RequestKillPid did not invoke completion callback for already exited process");
        Assert.Equal(NoticeKind.Info, store.NoticeKindState.Peek());
        Assert.True(SpinWait.SpinUntil(() => store.Snapshot.Peek().FindProcess(fakePid) is null, 4000),
            "stale process row was not removed after RequestKillPid");
    }

    static ProcessInfo MakeProcess(int pid) => new(
        pid, 0, 1, "fake.exe", ProcessCatalog.Get("notepad.exe"), ProcessCategory.Application,
        0, 1_000_000, 1_000_000, 0, 0, 1, 10, 0x20, DateTime.UtcNow.ToFileTimeUtc(), 0, 1_000_000);

    static AwamStore NewLiveStore(ProcessInfo initial, int extraPresentSamples)
    {
        var sampler = new LaggingLiveSampler(initial, extraPresentSamples);
        var engine = new MonitorEngine(sampler, new HistoryStore(capacity: 64, topCapacity: 8));
        // Isolate from other parallel UI tests that install a headless Reactive.DefaultDispatcher.
        var previousDispatcher = Reactive.CurrentThreadDispatcher;
        Reactive.CurrentThreadDispatcher = InlineDispatcher.Instance;
        try
        {
            return new AwamStore(engine, DemoSnapshotFactory.DemoHardware, primeSnapshot: true);
        }
        finally
        {
            Reactive.CurrentThreadDispatcher = previousDispatcher;
        }
    }

    sealed class InlineDispatcher : IDispatcher
    {
        public static readonly InlineDispatcher Instance = new();
        public bool CheckAccess() => true;
        public void Post(Action action) => action();
    }

    sealed class LaggingLiveSampler : IMonitorSampler
    {
        readonly ProcessInfo _initial;
        int _remainingPresent;

        public LaggingLiveSampler(ProcessInfo initial, int extraPresentSamples)
        {
            _initial = initial;
            _remainingPresent = extraPresentSamples;
        }

        public string Name => "test-live";
        public bool IsDemo => false;

        public MonitorSnapshot Sample(DateTimeOffset timestamp)
        {
            ProcessInfo[] processes;
            if (_remainingPresent > 0)
            {
                _remainingPresent--;
                processes = [_initial];
            }
            else
            {
                processes = [];
            }
            return new MonitorSnapshot
            {
                Timestamp = timestamp,
                IsEmpty = false,
                MemoryUsedBytes = 1L << 30,
                MemoryTotalBytes = 16L << 30,
                MemoryPercent = 6.25,
                Processes = processes,
                TotalProcesses = processes.Length,
                TotalThreads = processes.Length,
                TotalHandles = processes.Length,
            };
        }

        public void Dispose() { }
    }
}
