using System;
using System.Buffers.Binary;
using System.IO;
using Awam.App;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V023FootprintTests
{
    static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    static readonly int[] IconFrameSizes = [16, 24, 32, 48, 64, 128, 256];

    static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "src", "Awam.App", "Awam.App.csproj"))) return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Repository root not found from " + AppContext.BaseDirectory);
    }

    static (int Width, int Height, byte BitDepth, byte ColorType) ReadPngHeader(ReadOnlySpan<byte> png)
    {
        Assert.True(png.Length >= 33, "PNG payload is too short.");
        Assert.True(png[..8].SequenceEqual(PngSignature), "PNG signature mismatch.");
        Assert.Equal(13, BinaryPrimitives.ReadInt32BigEndian(png.Slice(8, 4)));
        Assert.Equal((byte)'I', png[12]);
        Assert.Equal((byte)'H', png[13]);
        Assert.Equal((byte)'D', png[14]);
        Assert.Equal((byte)'R', png[15]);
        int width = BinaryPrimitives.ReadInt32BigEndian(png.Slice(16, 4));
        int height = BinaryPrimitives.ReadInt32BigEndian(png.Slice(20, 4));
        byte bitDepth = png[24];
        byte colorType = png[25];
        Assert.Equal(8, bitDepth);
        Assert.Equal(6, colorType); // 8-bit RGBA, keeps the original alpha channel.
        return (width, height, bitDepth, colorType);
    }

    [Fact]
    public void AppAssets_StayWithinSizeBudget_AndPreservePngAndIcoStructure()
    {
        string root = FindRepoRoot();
        string assets = Path.Combine(root, "src", "Awam.App", "Assets");
        string pngPath = Path.Combine(assets, "awam-icon.png");
        string icoPath = Path.Combine(assets, "awam.ico");

        byte[] pngBytes = File.ReadAllBytes(pngPath);
        byte[] icoBytes = File.ReadAllBytes(icoPath);
        Assert.InRange(pngBytes.Length, 1, 26 * 1024);
        Assert.InRange(icoBytes.Length, 1, 120 * 1024);

        // Embedded app icon resource must match the optimized file on disk.
        Assert.Equal(pngBytes, AppIcon.PngBytes);

        var appPng = ReadPngHeader(pngBytes);
        Assert.Equal(128, appPng.Width);
        Assert.Equal(128, appPng.Height);

        Assert.True(icoBytes.Length >= 6 + 16 * IconFrameSizes.Length, "ICO header is too short.");
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(icoBytes.AsSpan(0, 2)));
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(icoBytes.AsSpan(2, 2)));
        int count = BinaryPrimitives.ReadUInt16LittleEndian(icoBytes.AsSpan(4, 2));
        Assert.Equal(IconFrameSizes.Length, count);

        int previousEnd = 6 + 16 * count;
        for (int i = 0; i < count; i++)
        {
            int entry = 6 + i * 16;
            int width = icoBytes[entry] == 0 ? 256 : icoBytes[entry];
            int height = icoBytes[entry + 1] == 0 ? 256 : icoBytes[entry + 1];
            Assert.Equal(0, icoBytes[entry + 2]); // reserved / palette count
            Assert.Equal(0, icoBytes[entry + 3]);
            Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(icoBytes.AsSpan(entry + 4, 2)));
            Assert.Equal(32, BinaryPrimitives.ReadUInt16LittleEndian(icoBytes.AsSpan(entry + 6, 2)));
            int size = BinaryPrimitives.ReadInt32LittleEndian(icoBytes.AsSpan(entry + 8, 4));
            int offset = BinaryPrimitives.ReadInt32LittleEndian(icoBytes.AsSpan(entry + 12, 4));
            Assert.Equal(IconFrameSizes[i], width);
            Assert.Equal(IconFrameSizes[i], height);
            Assert.True(size >= 33, "ICO frame payload is too short.");
            Assert.True(offset >= 6 + 16 * count && offset <= icoBytes.Length - size, "ICO frame lies outside the file.");
            Assert.True(offset >= previousEnd, "ICO frame offsets must not overlap.");
            previousEnd = offset + size;

            // Every frame keeps the original PNG-compressed 32-bit RGBA payload and dimensions.
            var frame = ReadPngHeader(icoBytes.AsSpan(offset, size));
            Assert.Equal(width, frame.Width);
            Assert.Equal(height, frame.Height);
        }
        Assert.Equal(icoBytes.Length, previousEnd);
    }

    [Fact]
    public void ProcessIcons_CacheBounds_AreTightened()
    {
        // 256 cached 32x32 RGBA images bound pixel memory to ~1 MB; 4096 path entries cover several
        // generations of a 500-1000 process list without thrashing the cache.
        Assert.Equal(256, ProcessIcons.MaxImageEntries);
        Assert.Equal(4096, ProcessIcons.MaxPathEntries);

        // Public fallback path must stay shell-free for callers without cached icons.
        var node = ProcessIcons.IconForPath(null, "missing");
        Assert.NotNull(node);
    }

    static MonitorSnapshot Snapshot(
        DiskDeviceSample[]? disks = null,
        NetworkDeviceSample[]? networks = null,
        GpuDeviceSample[]? gpus = null) => new()
    {
        IsEmpty = false,
        DiskDevices = disks ?? [],
        NetworkDevices = networks ?? [],
        GpuDevices = gpus ?? [],
    };

    static DiskDeviceSample Disk(string id) => new(id, "Disk " + id, "Model", 1048576, 2 * 1048576, 25);

    static NetworkDeviceSample Net(string id) => new(id, "NIC " + id, "Desc", 2 * 1048576, 1048576);

    static GpuDeviceSample Gpu(string id) => new(id, "GPU " + id, "Model", 10, 0, 0, null, null);

    [Fact]
    public void DeviceHistoryStore_PrunesMissingSeriesAfterGrace_AndKeepsActiveDevices()
    {
        Assert.Equal(600, DeviceHistoryStore.DefaultGraceAppends);
        var history = new DeviceHistoryStore(graceAppends: 3);
        Assert.Equal(3, history.GraceAppends);

        history.Append(Snapshot(
            disks: [Disk("old-disk"), Disk("keep-disk")],
            networks: [Net("old-net")],
            gpus: [Gpu("old-gpu")]));
        Assert.Equal(4, history.SeriesCount);
        Assert.Equal([1f], history.GetSeries("disk:keep-disk", 0));
        Assert.Equal([1f], history.GetSeries("disk:old-disk", 0));

        // First and second absences are within the grace window: old series stay intact.
        history.Append(Snapshot(disks: [Disk("keep-disk")]));
        history.Append(Snapshot(disks: [Disk("keep-disk")]));
        Assert.Equal(4, history.SeriesCount);
        Assert.NotEmpty(history.GetSeries("disk:old-disk", 0));
        Assert.NotEmpty(history.GetSeries("net:old-net", 0));
        Assert.NotEmpty(history.GetSeries("gpu:old-gpu", 0));

        // Third consecutive absence exceeds the grace: stale series are reclaimed, active disk stays.
        history.Append(Snapshot(disks: [Disk("keep-disk")]));
        Assert.Equal(1, history.SeriesCount);
        Assert.Empty(history.GetSeries("disk:old-disk", 0));
        Assert.Empty(history.GetSeries("net:old-net", 0));
        Assert.Empty(history.GetSeries("gpu:old-gpu", 0));
        Assert.Equal([1f, 1f, 1f, 1f], history.GetSeries("disk:keep-disk", 0));

        // A device that appears again starts a fresh series rather than reviving old samples.
        history.Append(Snapshot(disks: [Disk("old-disk")]));
        Assert.Equal(2, history.SeriesCount);
        Assert.Equal([1f], history.GetSeries("disk:old-disk", 0));
    }

    [Fact]
    public void DeviceHistoryStore_EmptyDeviceArraysCountAsAbsence_ButEmptySnapshotsAreIgnored()
    {
        var history = new DeviceHistoryStore(graceAppends: 2);
        history.Append(Snapshot(disks: [Disk("d0")], networks: [Net("n0")], gpus: [Gpu("g0")]));
        Assert.Equal(3, history.SeriesCount);

        // Paused/unsampled empty snapshots are ignored and must not advance the prune clock.
        for (int i = 0; i < 5; i++)
            history.Append(MonitorSnapshot.Empty);
        Assert.Equal(3, history.SeriesCount);

        // A non-empty snapshot with empty device arrays is one absence.
        history.Append(Snapshot());
        Assert.Equal(3, history.SeriesCount);
        history.Append(Snapshot());
        Assert.Equal(0, history.SeriesCount);
        Assert.Empty(history.GetSeries("disk:d0", 0));
        Assert.Empty(history.GetSeries("net:n0", 0));
        Assert.Empty(history.GetSeries("gpu:g0", 0));
    }

    [Fact]
    public void DeviceHistoryStore_ClearResetsSequence_AndInvalidGraceIsRejected()
    {
        var history = new DeviceHistoryStore(graceAppends: 2);
        history.Append(Snapshot(disks: [Disk("d0")]));
        history.Clear();
        Assert.Equal(0, history.SeriesCount);
        Assert.Empty(history.GetSeries("disk:d0", 0));

        // After Clear the prune clock restarts: a new device gets its full grace window.
        history.Append(Snapshot(disks: [Disk("d1")]));
        history.Append(Snapshot());
        Assert.Equal(1, history.SeriesCount);
        Assert.NotEmpty(history.GetSeries("disk:d1", 0));
        history.PruneMissing();
        Assert.Equal(1, history.SeriesCount);
        history.Append(Snapshot());
        Assert.Equal(0, history.SeriesCount);

        Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceHistoryStore(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceHistoryStore(-1));
    }

    [Fact]
    public void DeviceHistoryStore_DefaultGraceRetainsSeriesFor599Misses_AndPrunesOn600th()
    {
        var history = new DeviceHistoryStore();
        history.Append(Snapshot(disks: [Disk("d0")], networks: [Net("n0")], gpus: [Gpu("g0")]));
        for (int i = 0; i < 599; i++) history.Append(Snapshot());
        Assert.Equal(3, history.SeriesCount);
        Assert.NotEmpty(history.GetSeries("disk:d0", 0));
        Assert.NotEmpty(history.GetSeries("net:n0", 0));
        Assert.NotEmpty(history.GetSeries("gpu:g0", 0));

        history.Append(Snapshot());
        Assert.Equal(0, history.SeriesCount);
        Assert.Empty(history.GetSeries("disk:d0", 0));
        Assert.Empty(history.GetSeries("net:n0", 0));
        Assert.Empty(history.GetSeries("gpu:g0", 0));
    }
}
