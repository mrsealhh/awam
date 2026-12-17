using System;
using Awam.Core;

namespace Awam.Tests;

public class HistoryStoreTests
{
    [Fact]
    public void Append_WrapsAndKeepsNewestSamples()
    {
        var store = new HistoryStore(capacity: 10, topCapacity: 4);
        for (int i = 0; i < 25; i++)
            store.Append(new HistorySample(i * 1000L, i, i, i, i, i, i, i));

        Assert.Equal(10, store.Count);
        Assert.Equal(25, store.TotalAppended);
        var all = store.ToArray();
        Assert.Equal(10, all.Length);
        Assert.Equal(15, all[0].TimestampMs / 1000);
        Assert.Equal(24, all[^1].TimestampMs / 1000);
        Assert.Equal(24f, all[^1].Cpu);
    }

    [Fact]
    public void Query_DownsamplesAndAveragesClampedLastBucket()
    {
        var store = new HistoryStore(capacity: 1000);
        for (int i = 0; i < 14; i++)
            store.Append(new HistorySample(i * 5000L, i, i * 2, i * 3, i * 4, i * 5, i * 6, i * 7));

        // newest = 65_000, start = 5_000, 12 buckets of 5_000 ms. Samples 2..13 are in range.
        var frame = store.Query(TimeSpan.FromSeconds(60), 12);
        Assert.Equal(12, frame.BucketCount);
        Assert.Equal(12, frame.SamplesInRange);
        Assert.True(float.IsNaN(frame.Cpu[0])); // (5_000, 10_000] maps sample@10_000 to bucket 1
        Assert.Equal(2f, frame.Cpu[1], 3);
        Assert.Equal(12f, frame.NetRecv[1], 3);
        Assert.Equal(14f, frame.NetSend[1], 3);
        Assert.Equal(11f, frame.Cpu[10], 3);
        Assert.Equal(12.5f, frame.Cpu[11], 3);
    }

    [Fact]
    public void Query_CarriesPreviousAcrossEmptyBuckets()
    {
        var store = new HistoryStore(capacity: 100);
        store.Append(new HistorySample(0, 10, 20, 30, 40, 50, 60, 70));
        store.Append(new HistorySample(10_000, 11, 21, 31, 41, 51, 61, 71));

        // newest = 10_000, start = -50_000, 60 buckets of 1_000 ms.
        var frame = store.Query(TimeSpan.FromSeconds(60), 60);
        Assert.Equal(2, frame.SamplesInRange);
        Assert.True(float.IsNaN(frame.Cpu[0]));
        Assert.True(float.IsNaN(frame.Cpu[49]));
        Assert.Equal(10f, frame.Cpu[50], 3);
        Assert.Equal(10f, frame.Cpu[51], 3);
        Assert.Equal(10f, frame.Cpu[58], 3);
        Assert.Equal(11f, frame.Cpu[59], 3);
        Assert.Equal(71f, frame.NetSend[59], 3);
    }

    [Fact]
    public void Query_PreservesLeadingNanForPartialLiveData()
    {
        var store = new HistoryStore(capacity: 100);
        store.Append(new HistorySample(55_000, 42, 10, 1, 2, 3, 2, 0));
        store.Append(new HistorySample(59_000, 44, 11, 2, 3, 4, 2, 1));

        var frame = store.Query(TimeSpan.FromSeconds(60), 12);
        Assert.Equal(2, frame.SamplesInRange);
        Assert.True(float.IsNaN(frame.Cpu[0]));
        Assert.False(float.IsNaN(frame.Cpu[11]));
        Assert.Equal(43f, frame.Cpu[11], 3);
    }

    [Fact]
    public void TopProcesses_RingKeepsNearestWithinTolerance()
    {
        var store = new HistoryStore(capacity: 100, topCapacity: 3);
        for (int i = 0; i < 5; i++)
            store.AppendTop(new TopProcessSet(i * 1000L, [new TopProcessEntry(i, i, i, "p" + i)]));

        var near = store.FindNearestTopProcesses(3300, 1000);
        Assert.NotNull(near);
        Assert.Equal(3000, near!.TimestampMs);
        Assert.Equal(3, near.Entries[0].Pid);
        Assert.Null(store.FindNearestTopProcesses(9000, 500));
    }

    [Fact]
    public void TimeRange_And_Clear_Work()
    {
        var store = new HistoryStore(capacity: 5);
        Assert.False(store.TryGetTimeRange(out _, out _));
        for (int i = 0; i < 7; i++) store.Append(new HistorySample(i * 100L, 0, 0, 0, 0, 0));
        Assert.True(store.TryGetTimeRange(out long oldest, out long newest));
        Assert.Equal(200, oldest);
        Assert.Equal(600, newest);
        store.Clear();
        Assert.True(store.IsEmpty);
        Assert.False(store.TryGetTimeRange(out _, out _));
    }

    [Fact]
    public void Query_CrossesChunkBoundaryAndCapacityWrap_MatchesReference()
    {
        // Capacity is intentionally not a multiple of ChunkSize (4096) and total exceeds capacity (ring wrapped).
        const int capacity = 5000;
        const int total = 9000;
        var store = new HistoryStore(capacity: capacity);
        for (int i = 0; i < total; i++)
            store.Append(new HistorySample(i * 1000L, i % 100, i % 50, i % 20, i % 10, i % 5, i % 7, i % 3));
        var all = store.ToArray();
        Assert.Equal(capacity, all.Length);

        const int buckets = 50;
        var window = TimeSpan.FromSeconds(5000);
        var frame = store.Query(window, buckets);
        long newestTs = all[^1].TimestampMs;
        long windowMs = (long)window.TotalMilliseconds;
        long startMs = newestTs - windowMs;
        double bucketMs = (double)windowMs / buckets;
        var expectedCpu = new double[buckets];
        var counts = new int[buckets];
        int expectedSamples = 0;
        foreach (var s in all)
        {
            if (s.TimestampMs < startMs + 1) continue;
            if (s.TimestampMs > newestTs) break;
            int b = (int)((s.TimestampMs - startMs) / bucketMs);
            if (b < 0) b = 0; else if (b >= buckets) b = buckets - 1;
            expectedCpu[b] += s.Cpu;
            counts[b]++;
            expectedSamples++;
        }
        Assert.Equal(expectedSamples, frame.SamplesInRange);
        Assert.Equal(capacity, expectedSamples);
        for (int b = 0; b < buckets; b++)
        {
            if (counts[b] == 0) Assert.True(float.IsNaN(frame.Cpu[b]));
            else Assert.Equal(expectedCpu[b] / counts[b], frame.Cpu[b], 2);
        }
    }

    [Fact]
    public void Query_StopsAtTimestampBeyondNewest_ConsistentWithSnapshotOrder()
    {
        // Guard the loop-break boundary when manually injected history is not time-ordered.
        var store = new HistoryStore(capacity: 10);
        store.Append(new HistorySample(0, 10, 10, 10, 10, 10));
        store.Append(new HistorySample(100_000, 20, 20, 20, 20, 20));
        store.Append(new HistorySample(50_000, 30, 30, 30, 30, 30));
        var frame = store.Query(TimeSpan.FromSeconds(60), 6);
        Assert.Equal(1, frame.SamplesInRange);
        Assert.True(float.IsNaN(frame.Cpu[0]));
        Assert.Equal(10f, frame.Cpu[1], 3);
        Assert.Equal(10f, frame.Cpu[5], 3); // carried forward from the only included sample
    }

    [Fact]
    public void DefaultCapacity_CoversThirtyDaysAtOneSecond_AndAllocatesLazily()
    {
        var store = new HistoryStore();
        Assert.Equal(2_592_000, store.Capacity);
        Assert.True(store.EstimatedBytes < 2 * 1024 * 1024);
        store.Append(new HistorySample(1, 1, 1, 1, 1, 1));
        Assert.True(store.EstimatedBytes < 4 * 1024 * 1024);
    }
}

public class FormattingTests
{
    [Theory]
    [InlineData(0.03, "0%")]
    [InlineData(0.06, "0.1%")]
    [InlineData(41.26, "41.3%")]
    public void Percent_FormatsCompact(double input, string expected) => Assert.Equal(expected, Formatting.Percent(input));

    [Fact]
    public void BytesAndRates_UseBinaryUnits()
    {
        Assert.Equal("1.2 GB", Formatting.Bytes(1324457984));
        Assert.Equal("7.1 MB/s", Formatting.Rate(7.1 * 1048576));
        Assert.Equal("0 KB/s", Formatting.Rate(0));
        Assert.Equal("1.0 Gbps", Formatting.BitRate(1_000_000_000));
        Assert.Equal("读 7.6 · 写 2.3 MB/s", Formatting.RatePair("读", 7.6 * 1048576, "写", 2.3 * 1048576));
        Assert.Equal("收 128.0 · 发 64.0 KB/s", Formatting.RatePair("收", 128 * 1024, "发", 64 * 1024));
    }

    [Fact]
    public void PriorityLabels_AreStable()
    {
        Assert.Equal("普通", Formatting.Priority(0x20));
        Assert.Equal("低", Formatting.Priority(0x40));
        Assert.Equal("高", Formatting.Priority(0x80));
        Assert.Equal("实时", Formatting.Priority(0x100));
    }
}
