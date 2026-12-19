using System;
using System.Diagnostics;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V0209StorageHealthTests
{
    static void SetNvmeTemperature(byte[] log, int kelvin)
    {
        log[1] = (byte)(kelvin & 0xFF);
        log[2] = (byte)((kelvin >> 8) & 0xFF);
    }

    [Fact]
    public void Nvme_ZeroOrInvalidKelvin_ReportsNullTemperature()
    {
        byte[] zero = new byte[512];
        var z = StorageHealthProbe.ParseNvmeHealth(zero);
        Assert.NotNull(z);
        Assert.Null(z!.TemperatureC);
        Assert.False(z.Warning);
        Assert.Equal(100, z.HealthPercent);

        byte[] low = new byte[512];
        SetNvmeTemperature(low, 272);
        var l = StorageHealthProbe.ParseNvmeHealth(low);
        Assert.NotNull(l);
        Assert.Null(l!.TemperatureC);
        Assert.False(l.Warning);

        byte[] high = new byte[512];
        SetNvmeTemperature(high, 424);
        var h = StorageHealthProbe.ParseNvmeHealth(high);
        Assert.NotNull(h);
        Assert.Null(h!.TemperatureC);
        Assert.False(h.Warning);

        // Valid Kelvin reading still converts to Celsius (350 K ~ 76.85 C, below the 80 C warning line).
        byte[] valid = new byte[512];
        SetNvmeTemperature(valid, 350);
        var v = StorageHealthProbe.ParseNvmeHealth(valid);
        Assert.NotNull(v);
        Assert.InRange(v!.TemperatureC ?? double.NaN, 76.5, 77.2);
        Assert.False(v.Warning);
    }

    [Fact]
    public void Nvme_CriticalWarningAndPercentageUsed_AreClampedAndWarn()
    {
        byte[] critical = new byte[512];
        critical[0] = 0x04;
        var c = StorageHealthProbe.ParseNvmeHealth(critical);
        Assert.NotNull(c);
        Assert.True(c!.Warning);
        Assert.Equal(100, c.HealthPercent);

        byte[] wornOut = new byte[512];
        wornOut[5] = 255; // damaged log value beyond 100
        var w = StorageHealthProbe.ParseNvmeHealth(wornOut);
        Assert.NotNull(w);
        Assert.Equal(0, w!.HealthPercent);
        Assert.True(w.Warning);

        byte[] nearEnd = new byte[512];
        nearEnd[5] = 90;
        var n = StorageHealthProbe.ParseNvmeHealth(nearEnd);
        Assert.NotNull(n);
        Assert.Equal(10, n!.HealthPercent);
        Assert.True(n.Warning);

        byte[] healthy = new byte[512];
        healthy[5] = 80;
        var ok = StorageHealthProbe.ParseNvmeHealth(healthy);
        Assert.NotNull(ok);
        Assert.Equal(20, ok!.HealthPercent);
        Assert.False(ok.Warning);
    }

    [Fact]
    public void Nvme_TemperatureWarningBoundary_TriggersAt80C()
    {
        byte[] cool = new byte[512];
        SetNvmeTemperature(cool, 353); // ~79.85 C
        var c = StorageHealthProbe.ParseNvmeHealth(cool);
        Assert.NotNull(c);
        Assert.False(c!.Warning);

        byte[] hot = new byte[512];
        SetNvmeTemperature(hot, 354); // ~80.85 C
        var h = StorageHealthProbe.ParseNvmeHealth(hot);
        Assert.NotNull(h);
        Assert.True(h!.Warning);
    }

    [Fact]
    public void Nvme_DataUnitsAndHours_HandleZeroAndOverflow()
    {
        byte[] zero = new byte[512];
        var z = StorageHealthProbe.ParseNvmeHealth(zero);
        Assert.NotNull(z);
        Assert.Null(z!.PowerOnHours);
        Assert.Null(z.DataWrittenBytes);

        byte[] maxed = new byte[512];
        for (int i = 0; i < 8; i++)
        {
            maxed[48 + i] = 0xFF;  // Data Units Written
            maxed[128 + i] = 0xFF; // Power On Hours
        }
        var m = StorageHealthProbe.ParseNvmeHealth(maxed);
        Assert.NotNull(m);
        Assert.Equal(long.MaxValue, m!.DataWrittenBytes);
        Assert.Equal(long.MaxValue, m.PowerOnHours);

        byte[] one = new byte[512];
        BitConverter.GetBytes(1UL).CopyTo(one, 48);
        BitConverter.GetBytes(1UL).CopyTo(one, 128);
        var o = StorageHealthProbe.ParseNvmeHealth(one);
        Assert.NotNull(o);
        Assert.Equal(512_000L, o!.DataWrittenBytes);
        Assert.Equal(1L, o.PowerOnHours);
    }

    static void SetAtaAttr(byte[] ata, int slot, byte id, byte value, ulong raw)
    {
        int offset = 2 + slot * 12;
        ata[offset] = id;
        ata[offset + 3] = value;
        for (int b = 0; b < 6; b++) ata[offset + 5 + b] = (byte)(raw >> (8 * b));
    }

    [Fact]
    public void Ata_TruncatedOrBlankPayloads_AreRejectedOrParsedSafely()
    {
        Assert.Null(StorageHealthProbe.ParseAtaSmart(ReadOnlySpan<byte>.Empty));
        Assert.Null(StorageHealthProbe.ParseAtaSmart(new byte[1]));
        Assert.Null(StorageHealthProbe.ParseAtaSmart(new byte[2])); // valid-ish header only, no attributes
        Assert.Null(StorageHealthProbe.ParseAtaSmart(new byte[100]));
        Assert.Null(StorageHealthProbe.ParseAtaSmart(new byte[512]));

        // Header + one complete attribute entry (14 bytes): parse available data without reading past the span.
        byte[] truncated = new byte[14];
        truncated[1] = 1;
        truncated[2] = 231;
        truncated[5] = 95;
        var t = StorageHealthProbe.ParseAtaSmart(truncated);
        Assert.NotNull(t);
        Assert.Equal(95, t!.HealthPercent);
        Assert.Equal("ATA SMART", t.Source);

        // Header + one complete attribute + a partial second one: partial entry is ignored, no exception.
        byte[] partial = new byte[2 + 12 + 5];
        partial[1] = 1;
        SetAtaAttr(partial, 0, 231, 90, 0);
        partial[2 + 12] = 194;
        partial[2 + 12 + 3] = 0xFF; // incomplete entry's value byte, must not be read
        var p = StorageHealthProbe.ParseAtaSmart(partial);
        Assert.NotNull(p);
        Assert.Equal(90, p!.HealthPercent);
        Assert.Null(p.TemperatureC);
    }

    [Fact]
    public void Ata_HealthRangeAndRawBoundaries_AreClamped()
    {
        byte[] ata = new byte[512];
        ata[1] = 1;
        SetAtaAttr(ata, 0, 231, 255, 0);
        SetAtaAttr(ata, 1, 194, 0, 38);
        SetAtaAttr(ata, 2, 9, 0, 100);
        SetAtaAttr(ata, 3, 241, 0, 10);
        var a = StorageHealthProbe.ParseAtaSmart(ata);
        Assert.NotNull(a);
        Assert.Equal(100, a!.HealthPercent);
        Assert.Equal(38, a.TemperatureC);
        Assert.Equal(100, a.PowerOnHours);
        Assert.Equal(5120L, a.DataWrittenBytes);
        Assert.False(a.Warning);

        // Percent Lifetime Used 255 -> 100 - 255 clamps to 0% health.
        byte[] used = new byte[512];
        used[1] = 1;
        SetAtaAttr(used, 0, 202, 255, 0);
        var u = StorageHealthProbe.ParseAtaSmart(used);
        Assert.NotNull(u);
        Assert.Equal(0, u!.HealthPercent);

        // Raw SMART attributes are 48-bit; maxing them must stay exact and not overflow scaling.
        byte[] maxed = new byte[512];
        maxed[1] = 1;
        SetAtaAttr(maxed, 0, 231, 100, 0);
        SetAtaAttr(maxed, 1, 9, 0, ulong.MaxValue);
        SetAtaAttr(maxed, 2, 241, 0, ulong.MaxValue);
        SetAtaAttr(maxed, 3, 194, 0, 0xFFFF);
        var m = StorageHealthProbe.ParseAtaSmart(maxed);
        Assert.NotNull(m);
        // The six raw bytes hold a 48-bit counter; maxing them must not overflow hour/byte scaling.
        const long Raw48Max = 0xFFFF_FFFF_FFFF;
        Assert.Equal(Raw48Max, m!.PowerOnHours);
        Assert.Equal(Raw48Max * 512, m.DataWrittenBytes);
        Assert.Null(m.TemperatureC); // 0xFFFF is out of range, low byte 0xFF also invalid

        // Temperature fallback to the low byte for packed raw values whose upper word is out of range.
        byte[] packed = new byte[512];
        packed[1] = 1;
        SetAtaAttr(packed, 0, 231, 100, 0);
        SetAtaAttr(packed, 1, 194, 0, 0x0105); // 261 -> fallback low byte 5 C
        var k = StorageHealthProbe.ParseAtaSmart(packed);
        Assert.NotNull(k);
        Assert.Equal(5, k!.TemperatureC);

        // SSD life left at the warning boundary: value <= 10 warns, > 10 does not.
        byte[] warn = new byte[512];
        warn[1] = 1;
        SetAtaAttr(warn, 0, 231, 10, 0);
        Assert.True(StorageHealthProbe.ParseAtaSmart(warn)!.Warning);
        SetAtaAttr(warn, 0, 231, 11, 0);
        Assert.False(StorageHealthProbe.ParseAtaSmart(warn)!.Warning);
    }

    [Fact]
    public void TryProbeDisk_InvalidDiskIndex_ReturnsNullQuickly()
    {
        var sw = Stopwatch.StartNew();
        Assert.Null(StorageHealthProbe.TryProbeDisk(-1, false));
        Assert.Null(StorageHealthProbe.TryProbeDisk(-1, true));
        Assert.Null(StorageHealthProbe.TryProbeDisk(64, false));
        Assert.Null(StorageHealthProbe.TryProbeDisk(64, true));
        sw.Stop();
        // Invalid indices are rejected before creating any thread or waiting for the probe timeout.
        Assert.True(sw.ElapsedMilliseconds < 1000, $"Invalid-index probe took {sw.ElapsedMilliseconds}ms");
    }
}
