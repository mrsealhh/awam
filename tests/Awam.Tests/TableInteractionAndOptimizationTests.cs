using System;
using System.Linq;
using System.Threading;
using Awam.App;
using Awam.Core;
using AwAUI.UI;

namespace Awam.Tests;

public class TableInteractionAndOptimizationTests
{
    [Fact]
    public void ServicesTable_SupportsDragReorderAndResizeLikeProcessTable()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Services, light: true, frames: 6);
        // Services are enumerated from the OS on a background task; wait for it instead of assuming a fixed
        // number of frames is enough on slow CI runners.
        DataTableLayoutState? state = null;
        for (int i = 0; i < 120 && state is null; i++)
        {
            Thread.Sleep(50);
            session.Settle(2);
            state = store.FindDataTable("services");
        }
        Assert.NotNull(state);
        var layout = state!.Layout.Peek();
        Assert.True(layout.Order.Count >= 6);
        Assert.True(layout.Flexible);
        Assert.Equal("name", layout.Order[0]);
        Assert.NotNull(session.FindById("services-resize-name"));

        var nameHead = session.FindById("services-head-name");
        var displayHead = session.FindById("services-head-display");
        Assert.NotNull(nameHead);
        Assert.NotNull(displayHead);
        session.Drag(nameHead!, displayHead!);
        var reordered = state.Layout.Peek();
        Assert.True(reordered.Order.ToList().IndexOf("name") > reordered.Order.ToList().IndexOf("display"));

        double before = state.Layout.Peek().Width("display");
        var displayResizer = session.FindById("services-resize-display");
        Assert.NotNull(displayResizer);
        session.DragBy(displayResizer!, 52, 0);
        double after = state.Layout.Peek().Width("display");
        Assert.True(after >= before + 36, $"expected display width {before} to grow by ~52, got {after}");
        Assert.False(state.Layout.Peek().Flexible);
        Assert.Contains(session.Descendants(), e => (e.GetAttribute("class") ?? "").Contains("table-viewport"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void OtherTables_ExposeInteractiveHeadersAndResizeHandles()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Connections, light: true, frames: 6);
        // Connections are sampled on a background task; wait for the first populated table on slow runners.
        Element? protocolHead = null;
        for (int i = 0; i < 120 && protocolHead is null; i++)
        {
            Thread.Sleep(50);
            session.Settle(2);
            protocolHead = session.FindById("connections-head-protocol");
        }
        Assert.NotNull(protocolHead);
        Assert.NotNull(session.FindById("connections-resize-remote"));
        Assert.NotNull(store.FindDataTable("connections"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void HistoryStore_UsesCompactStorage_AndQueryAllocatesOnlyOutputArrays()
    {
        var store = new HistoryStore();
        Assert.Equal(2_592_000, store.Capacity);
        Assert.True(store.FullyGrownEstimatedBytes < 60 * 1024 * 1024,
            $"30-day in-memory history should stay under 60 MB, got {store.FullyGrownEstimatedBytes}");

        var ring = new HistoryStore(capacity: 5000, topCapacity: 4);
        for (int i = 0; i < 5000; i++)
            ring.Append(new HistorySample(i * 1000L, i % 100, (i * 2) % 100, i % 30, i % 20, i % 10, 1.25f, 0.75f));
        var samples = ring.ToArray();
        Assert.Equal(5000, samples.Length);
        Assert.Equal(0, samples[0].TimestampMs);
        Assert.Equal(4999_000, samples[^1].TimestampMs);
        Assert.Equal(1.25f, samples[^1].NetRecv, 2);
        var wrapped = new HistoryStore(capacity: 5000);
        for (int i = 0; i < 5003; i++)
            wrapped.Append(new HistorySample(i * 1000L, 1f, 2f, 3f, 4f, 5f, 6f, 7f));
        Assert.Equal(5000, wrapped.Count);
        var tail = wrapped.ToArray();
        Assert.Equal(3000, tail[0].TimestampMs);
        Assert.Equal(5002_000, tail[^1].TimestampMs);

        var query = new HistoryStore(capacity: 2000);
        long baseMs = 10_000_000;
        for (int i = 0; i < 1000; i++)
            query.Append(new HistorySample(baseMs + i * 1000L, 20 + i % 30, 40, 1, 2, 3, 0.5f, 0.25f));
        query.Query(TimeSpan.FromSeconds(60), 180); // warm ArrayPool and JIT
        long before = GC.GetAllocatedBytesForCurrentThread();
        var frame = query.Query(TimeSpan.FromSeconds(60), 180);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(180, frame.BucketCount);
        long budget = 180 * 7 * sizeof(float) + 2048; // 7 output arrays + frame object; counts are pooled
        Assert.True(allocated <= budget, $"expected <= {budget} B per query, got {allocated} B");
    }

    [Fact]
    public void ChartScroll_FractionSlidesSmoothlyAndClampsToSampleInterval()
    {
        long end = 100_000;
        var scroll = new ChartScroll(end, 60_000, 1_000, true);
        Assert.Equal(0f, scroll.Fraction(end - 1));
        Assert.Equal(0.01f, scroll.Fraction(end + 600), 4);
        Assert.Equal(1_000f / 60_000f, scroll.Fraction(end + 5_000), 5);
        Assert.Equal(0f, new ChartScroll(end, 60_000, 1_000, false).Fraction(end + 500));
    }
}
