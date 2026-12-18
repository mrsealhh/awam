using System;
using System.IO;
using System.Linq;
using System.Threading;
using Awam.App;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V0191FeatureTests
{
    [Fact]
    public void CpuFrequency_RecoversFromTinyPerformancePercent()
    {
        Assert.Equal(4050.0, WindowsSystemSampler.ComputeCpuFrequency(2500, 162, 2500, 2500), 3);
        // A 1% PDH sample must not surface as 0.03 GHz; fall back to PM native current MHz.
        Assert.Equal(2500.0, WindowsSystemSampler.ComputeCpuFrequency(2500, 1, 2500, 2500), 3);
        Assert.Equal(4000.0, WindowsSystemSampler.ComputeCpuFrequency(0, 0, 4000, 4000), 3);
        Assert.Equal(30.0, WindowsSystemSampler.ComputeCpuFrequency(30, 1, 30, 30), 3);
    }

    [Fact]
    public void ThermalZoneTemperature_ConvertsKelvinAndDeciKelvin()
    {
        Assert.Equal(27.85, PdhTelemetry.ThermalZoneToCelsius(301.0)!.Value, 2);
        Assert.Equal(27.85, PdhTelemetry.ThermalZoneToCelsius(3010.0)!.Value, 2);
        Assert.Null(PdhTelemetry.ThermalZoneToCelsius(0));
        Assert.Null(PdhTelemetry.ThermalZoneToCelsius(100));
        Assert.Null(PdhTelemetry.ThermalZoneToCelsius(500));
        Assert.Equal(125.0, PdhTelemetry.ThermalZoneToCelsius(400)!.Value, 2);
    }

    [Fact]
    public void Overview_ShowsCpuTemperatureAlongsideFrequency()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var snap = store.Snapshot.Peek();
        Assert.NotNull(snap.CpuTemperatureC);
        Assert.InRange(snap.CpuTemperatureC!.Value, 20, 110);
    }

    [Fact]
    public void LiveWindowsSampler_ReportsRealisticCpuClockAndOptionalThermals()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var sampler = new WindowsSystemSampler();
        _ = sampler.Sample(DateTimeOffset.Now);
        Thread.Sleep(1100);
        var snapshot = sampler.Sample(DateTimeOffset.Now);
        Assert.False(snapshot.IsEmpty);
        Assert.True(snapshot.CpuFrequencyMHz >= 200 && snapshot.CpuFrequencyMHz <= 20_000,
            $"unexpected CPU frequency {snapshot.CpuFrequencyMHz} MHz");
        if (snapshot.CpuTemperatureC is { } cpuTemp)
            Assert.InRange(cpuTemp, 0, 125);
        foreach (var gpu in snapshot.GpuDevices)
        {
            if (gpu.TemperatureC is { } t) Assert.InRange(t, -20, 150);
            if (gpu.PowerWatts is { } p) Assert.InRange(p, 0, 2000);
        }
    }

    [Fact]
    public void IntegratedGraphicsRailsAndIgclProcessorGraphicsAreRecognized()
    {
        Assert.True(PdhTelemetry.IsGraphicsRail("RAPL_Package0_PP1"));
        Assert.True(PdhTelemetry.IsGraphicsRail("PP1"));
        Assert.False(PdhTelemetry.IsGraphicsRail("RAPL_Package0_PP0"));
        Assert.False(PdhTelemetry.IsGraphicsRail("_Total"));
        Assert.True(IgclTelemetry.IsProcessorGraphics(0, 2, 0));
        Assert.False(IgclTelemetry.IsProcessorGraphics(0, 2, 1));
        Assert.False(IgclTelemetry.IsProcessorGraphics(1, 0, 0));
    }

    [Fact]
    public void GpuThermalFormatting_ShowsTemperatureAndPowerWhenAvailable()
    {
        Assert.Equal("55\u00b0C \u00b7 47 W", Awam.App.HardwareFormat.GpuThermalPower(55, 47));
        Assert.Equal("47 W", Awam.App.HardwareFormat.GpuThermalPower(null, 47));
        Assert.Equal("55\u00b0C", Awam.App.HardwareFormat.GpuThermalPower(55, null));
        Assert.Equal("", Awam.App.HardwareFormat.GpuThermalPower(null, null));
    }
}
