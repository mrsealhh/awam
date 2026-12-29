using System;
using System.IO;
using Awam.App;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V026MemoryOptimizationTests
{
    static string NewTempDir(string tag)
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-v026-mem-" + tag + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    static void Cleanup(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
    }

    [Fact]
    public void Journal_LoadWithMemoryWindow_KeepsRecentSamples_WhileDiskQuerySeesFullArchive()
    {
        string dir = NewTempDir("journal-window");
        try
        {
            var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
            long nowMs = now.ToUnixTimeMilliseconds();
            long oldMs = now.AddDays(-5).ToUnixTimeMilliseconds();
            long midMs = now.AddDays(-2).ToUnixTimeMilliseconds();
            long recentMs = now.AddHours(-1).ToUnixTimeMilliseconds();
            var options = new HistoryJournalOptions { DirectoryPath = dir, Retention = TimeSpan.FromDays(30), FlushBatchSize = 1 };
            using (var seed = new HistoryJournal(options))
            {
                seed.Enqueue(new HistorySample(oldMs, 90f, 10f, 1f, 2f, 3f, 0.5f, 0.25f));
                seed.Enqueue(new HistorySample(midMs, 40f, 20f, 2f, 3f, 4f, 0.6f, 0.35f));
                seed.Enqueue(new HistorySample(recentMs, 20f, 30f, 3f, 4f, 5f, 0.7f, 0.45f));
            }

            var store = new HistoryStore(capacity: 1000);
            using (var loader = new HistoryJournal(options))
            {
                int loaded = loader.Load(store, now, HistoryJournal.DefaultMemoryWindow);
                Assert.Equal(1, loaded);
                Assert.Equal(1, store.Count);
                var recent = store.ToArray()[0];
                Assert.Equal(recentMs, recent.TimestampMs);
                Assert.Equal(20f, recent.Cpu, 1);
            }
            Assert.False(store.CoversSince(now.AddDays(-7).ToUnixTimeMilliseconds()));
            Assert.False(store.CoversSince(now.AddHours(-2).ToUnixTimeMilliseconds()));
            Assert.True(store.CoversSince(now.AddMinutes(-30).ToUnixTimeMilliseconds()));

            using var reader = new HistoryJournal(options);
            var frame = reader.QueryFromDisk(nowMs - (long)TimeSpan.FromDays(7).TotalMilliseconds, nowMs, 7);
            Assert.Equal(3, frame.SamplesInRange);
            Assert.Equal(7, frame.BucketCount);
            Assert.Equal(7, frame.Cpu.Length);
            Assert.Equal(90f, frame.Cpu[2], 1);
            Assert.Equal(90f, frame.Cpu[3], 1); // carried forward across sparse days
            Assert.Equal(40f, frame.Cpu[5], 1);
            Assert.Equal(20f, frame.Cpu[6], 1);
            Assert.Equal(30f, frame.Memory[6], 1);
            Assert.Equal(0.45f, frame.NetSend[6], 3);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public void RenderCacheBudgets_StayTightForVisibleSteadyState()
    {
        Assert.Equal(8L << 20, Program.RenderGpuResourceBudgetBytes);
        Assert.Equal(4L << 20, Program.RenderRasterImageBudgetBytes);
        Assert.Equal(2L << 20, Program.RenderGlyphBudgetBytes);
        Assert.Equal(2L << 20, Program.ImageRetainedDecodedBudgetBytes);
        Assert.True(Program.RenderRasterImageBudgetBytes + Program.RenderGlyphBudgetBytes + Program.ImageRetainedDecodedBudgetBytes <= 8L << 20);
    }

    [Fact]
    public void ProcessCatalog_CacheIsBounded()
    {
        ProcessCatalog.ResetCache();
        try
        {
            for (int i = 0; i < ProcessCatalog.MaxCacheEntries * 2; i++)
                ProcessCatalog.Get("awam-memory-test-" + i + ".exe");
            Assert.InRange(ProcessCatalog.CachedCount, 1, ProcessCatalog.MaxCacheEntries);
        }
        finally
        {
            ProcessCatalog.ResetCache();
        }
    }

    [Fact]
    public void DefaultMemoryCapacity_BoundsResidentHistoryToOneDay()
    {
        Assert.Equal(86_400, HistoryStore.DefaultMemoryCapacity);
        var resident = new HistoryStore(capacity: HistoryStore.DefaultMemoryCapacity);
        Assert.True(resident.FullyGrownEstimatedBytes < 2 * 1024 * 1024,
            $"24h resident history should stay under 2 MB, got {resident.FullyGrownEstimatedBytes}");
    }

    [Fact]
    public void Journal_DiskQuery_EmptyRangeReturnsEmptyFrameWithoutThrowing()
    {
        string dir = NewTempDir("journal-empty");
        try
        {
            using var journal = new HistoryJournal(new HistoryJournalOptions { DirectoryPath = dir });
            var frame = journal.QueryFromDisk(1000, 2000, 8);
            Assert.Equal(0, frame.SamplesInRange);
            Assert.Empty(frame.Cpu);
            Assert.Equal(8, frame.BucketCount);

            var missing = journal.QueryFromDisk(1000, 2000, 8);
            Assert.Equal(0, missing.SamplesInRange);
        }
        finally
        {
            Cleanup(dir);
        }
    }
}
