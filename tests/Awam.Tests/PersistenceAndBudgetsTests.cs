using System;
using System.IO;
using System.Linq;
using System.Threading;
using Awam.App;
using Awam.Core;

namespace Awam.Tests;

public class HistoryJournalTests
{
    static string NewTempDir() => Path.Combine(Path.GetTempPath(), "awam-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Journal_RoundTripsRealSamples_ToleratesTruncatedTail_AndPrunesExpiredShards()
    {
        string dir = NewTempDir();
        try
        {
            var now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "history-20200101.bin"), "expired");

            var options = new HistoryJournalOptions { DirectoryPath = dir, Retention = TimeSpan.FromDays(30), FlushBatchSize = 2 };
            using (var journal = new HistoryJournal(options))
            {
                journal.Enqueue(new HistorySample(now.AddMinutes(-2).ToUnixTimeMilliseconds(), 12.5f, 34f, 5f, 1f, 3f, 0.7f, 0.3f));
                Assert.Equal(1, journal.PendingCount);
                journal.Enqueue(new HistorySample(now.AddSeconds(-1).ToUnixTimeMilliseconds(), 13.5f, 35f, 6f, 1.5f, 4f, 0.8f, 0.4f));
                Assert.Equal(0, journal.PendingCount); // batch size 2 reached -> flushed
                Assert.Null(journal.LastError);
            }

            string shard = Path.Combine(dir, "history-20261215.bin");
            Assert.True(File.Exists(shard));
            long lengthAfterFlush = new FileInfo(shard).Length;
            Assert.Equal(8 + 2 * HistoryJournal.RecordSize, lengthAfterFlush);
            using (var fs = new FileStream(shard, FileMode.Append, FileAccess.Write, FileShare.Read))
                fs.Write(new byte[] { 1, 2, 3, 4, 5 }); // simulate a crash truncating a trailing record

            var store = new HistoryStore(capacity: 1000);
            using var loader = new HistoryJournal(options);
            int loaded = loader.Load(store, now);
            Assert.Null(loader.LastError);
            Assert.Equal(2, loaded);
            Assert.Equal(2, store.Count);
            Assert.Equal(2, loader.LoadedCount);
            var samples = store.ToArray();
            Assert.Equal(12.5f, samples[0].Cpu);
            Assert.Equal(34f, samples[0].Memory);
            Assert.Equal(0.3f, samples[0].NetSend, 3);
            Assert.Equal(0.4f, samples[1].NetSend, 3);
            Assert.Equal(now.AddSeconds(-1).ToUnixTimeMilliseconds(), samples[1].TimestampMs);
            Assert.False(File.Exists(Path.Combine(dir, "history-20200101.bin"))); // expired shard pruned
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void Journal_DemoSnapshots_AreNeverPersisted()
    {
        string dir = NewTempDir();
        try
        {
            var now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
            using var journal = new HistoryJournal(new HistoryJournalOptions { DirectoryPath = dir, FlushBatchSize = 1 });
            var demo = DemoSnapshotFactory.Create(3, now);
            Assert.True(demo.IsDemo);
            journal.Enqueue(demo);
            journal.Flush();
            Assert.Equal(0, journal.PendingCount);
            Assert.False(Directory.Exists(dir));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void Journal_Load_IsInvokedByStoreForLiveEngine_AndNotForDemoEngine()
    {
        string dir = NewTempDir();
        try
        {
            var now = DateTimeOffset.UtcNow;
            var options = new HistoryJournalOptions { DirectoryPath = dir, FlushBatchSize = 1 };
            using (var seed = new HistoryJournal(options))
            {
                seed.Enqueue(new HistorySample(now.AddSeconds(-3).ToUnixTimeMilliseconds(), 22f, 44f, 5f, 1f, 10f, 0.6f, 0.4f));
                seed.Enqueue(new HistorySample(now.AddSeconds(-2).ToUnixTimeMilliseconds(), 23f, 45f, 6f, 2f, 11f, 0.7f, 0.5f));
            }

            using var liveEngine = new MonitorEngine(new FakeLiveSampler(), new HistoryStore(capacity: 1000));
            using var liveStore = new AwamStore(liveEngine, DemoSnapshotFactory.DemoHardware, primeSnapshot: false, journal: new HistoryJournal(options));
            Assert.Equal(2, liveStore.History.Count);
            Assert.True(liveStore.HistoryPersistenceEnabled);
            Assert.False(liveStore.Snapshot.Peek().IsDemo);
            Assert.Equal(2, liveStore.Journal!.LoadedCount);

            using var demoEngine = new MonitorEngine(new DemoSystemSampler(now, initialTick: 0), new HistoryStore(capacity: 1000));
            using var demoStore = new AwamStore(demoEngine, DemoSnapshotFactory.DemoHardware, primeSnapshot: false, journal: new HistoryJournal(options));
            Assert.Equal(0, demoStore.History.Count);
            Assert.False(demoStore.HistoryPersistenceEnabled);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    sealed class FakeLiveSampler : IMonitorSampler
    {
        long _tick;
        public string Name => "test-live sampler";
        public bool IsDemo => false;
        public MonitorSnapshot Sample(DateTimeOffset timestamp) => DemoSnapshotFactory.Create(_tick++, timestamp) with { IsDemo = false };
        public void Dispose() { }
    }
}

public class HistoryCsvTests
{
    [Fact]
    public void Build_EmitsHeaderAndInvariantRows_ForFiniteBuckets()
    {
        var store = new HistoryStore(capacity: 1000);
        for (int i = 0; i < 14; i++)
            store.Append(new HistorySample(i * 5000L, i, i * 2, i * 3, i * 4, i * 5, i * 6, i * 7));
        var frame = store.Query(TimeSpan.FromSeconds(60), 12);
        string csv = HistoryCsv.Build(frame);
        string[] lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(HistoryCsv.Header, lines[0]);
        Assert.Equal("timestamp_utc,unix_ms,cpu_percent,memory_percent,disk_mb_s,network_total_mb_s,network_recv_mb_s,network_send_mb_s,gpu_percent", lines[0]);
        Assert.Equal(1 + 11, lines.Length); // bucket 0 is before the first retained sample; 11 populated buckets remain
        string[] cols = lines[1].Split(',');
        Assert.Equal(9, cols.Length);
        Assert.EndsWith("Z", cols[0]);
        Assert.True(double.TryParse(cols[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _));
        Assert.True(long.TryParse(cols[1], out _));
    }

    [Fact]
    public void Build_SkipsLeadingEmptyBuckets()
    {
        var store = new HistoryStore(capacity: 100);
        store.Append(new HistorySample(1000, 42, 10, 1, 2, 3, 2, 1));
        var frame = store.Query(TimeSpan.FromSeconds(60), 12); // single sample falls in the last bucket
        string[] lines = HistoryCsv.Build(frame).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.EndsWith("42,10,1,2,2,1,3", lines[1], StringComparison.Ordinal);
    }
}

public class DiagnosticsAndBudgetTests
{
    [Fact]
    public void DiagnosticsReport_ContainsKeySections()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        string report = DiagnosticsReport.Build(store);
        Assert.Contains("Awam (Awa Task Manager) diagnostics", report);
        Assert.Contains("version=" + AwamStore.AppVersion, report);
        Assert.Contains("data_source=demo", report);
        Assert.Contains("[hardware]", report);
        Assert.Contains("[last_snapshot]", report);
        Assert.Contains("[history]", report);
        Assert.Contains("points_in_memory=", report);
        Assert.Contains("cpu=", report);
    }

    [Fact]
    public void PdhSample_AllocationBudget_IsNearZeroAfterWarmup()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var pdh = new PdhTelemetry();
        Thread.Sleep(150);
        for (int i = 0; i < 20; i++) pdh.Sample(i % 2 == 0);
        long before = GC.GetAllocatedBytesForCurrentThread();
        const int rounds = 6;
        for (int i = 0; i < rounds; i++) pdh.Sample(i % 2 == 0);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        double perSample = allocated / (double)rounds;
        Assert.True(perSample <= 512, $"PDH allocation budget exceeded: {perSample:0} B/sample (budget 512 B/sample, baseline before optimization was 965 B/sample).");
    }

    [Fact]
    public void NativeSampler_AllocationPerProcess_IsUnderStableBaselineBudget()
    {
        using var sampler = SystemSamplerFactory.Create(false);
        Assert.False(sampler.IsDemo);
        Thread.Sleep(200);
        var warm = sampler.Sample(DateTimeOffset.Now); // warm name caches, metadata and dictionaries
        long before = GC.GetAllocatedBytesForCurrentThread();
        long totalProcesses = 0;
        const int rounds = 3;
        for (int i = 0; i < rounds; i++)
        {
            Thread.Sleep(150);
            var snap = sampler.Sample(DateTimeOffset.Now);
            totalProcesses += snap.Processes.Length;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(totalProcesses >= 10 * rounds);
        double perProcess = allocated / (double)totalProcesses;
        Assert.True(perProcess <= 200, $"Native sampler allocation budget exceeded: {perProcess:0} B/process (budget 200 B/process; unoptimized baseline was ~350 B/process).");
    }
}
