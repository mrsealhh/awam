using System;
using System.Collections.Generic;
using Awam.Core;

namespace Awam.App;

/// <summary>Shared compact hardware/telemetry formatting used by the hardware pane, overview strip and performance page.</summary>
public static class HardwareFormat
{
    public static string MemoryTypeLabel(HardwareInfo hw)
    {
        var parts = new List<string>(2);
        string type = hw.MemoryTypeName;
        if (!string.IsNullOrWhiteSpace(type)) parts.Add(type);
        if (hw.MemorySpeedMTs > 0) parts.Add(hw.MemorySpeedMTs + " MT/s");
        if (parts.Count == 0 && !string.IsNullOrWhiteSpace(hw.MemoryType))
        {
            string fallback = Loc.T(hw.MemoryType);
            if (!string.IsNullOrWhiteSpace(fallback)) parts.Add(fallback);
        }
        return string.Join(" · ", parts);
    }

    public static string MemorySpec(HardwareInfo hw)
    {
        string size = Formatting.Bytes(hw.MemoryTotalBytes);
        string type = hw.MemoryTypeName;
        if (!string.IsNullOrWhiteSpace(type)) return $"{size} {type}";
        string label = MemoryTypeLabel(hw);
        return string.IsNullOrWhiteSpace(label) ? size : $"{size} {label}";
    }

    public static string MemoryDetail(HardwareInfo hw, double usedPercent)
    {
        var parts = new List<string>(4)
        {
            Loc.F("已用 {0:0.0}%", usedPercent),
        };
        if (hw.MemorySpeedMTs > 0) parts.Add(hw.MemorySpeedMTs + " MT/s");
        if (hw.MemorySlotsTotal > 0) parts.Add(Loc.F("{0}/{1} 插槽", hw.MemorySlotsUsed, hw.MemorySlotsTotal));
        if (!string.IsNullOrWhiteSpace(hw.MemoryFormFactor)) parts.Add(hw.MemoryFormFactor);
        return string.Join(" · ", parts);
    }

    public static string StorageTypeLabel(DiskHardwareInfo disk)
    {
        string media = disk.MediaKind;
        string bus = disk.BusKind;
        if (media.Length == 0 && bus.Length == 0) return "";
        if (media.Length == 0) return bus;
        if (bus.Length == 0) return media;
        return $"{media} ({bus})";
    }

    /// <summary>Short badge shown in the hardware panel tile: SSD/HDD must follow the detected media kind, not a constant.</summary>
    public static string DiskBadge(DiskHardwareInfo disk) =>
        disk.MediaKind is "SSD" or "HDD" ? disk.MediaKind : Loc.T("磁盘");

    public static string DiskDetail(DiskHardwareInfo disk)
    {
        var parts = new List<string>(7);
        if (!string.IsNullOrWhiteSpace(disk.Label)) parts.Add(disk.Label);
        if (!string.IsNullOrWhiteSpace(disk.FileSystem)) parts.Add(disk.FileSystem);
        string storage = StorageTypeLabel(disk);
        if (storage.Length > 0) parts.Add(storage);
        if (disk.Health is { } health)
        {
            if (health.HealthPercent is { } percent)
                parts.Add(Loc.F("健康 {0:0}%", percent));
            else if (health.Warning)
                parts.Add(Loc.T("健康警告"));
            if (health.TemperatureC is { } temp)
                parts.Add(temp.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "°C");
        }
        return string.Join(" · ", parts);
    }

    public static string DiskHealthHint(DiskHardwareInfo disk)
    {
        if (disk.Health is not { } health) return "";
        var parts = new List<string>(5);
        if (health.HealthPercent is { } percent) parts.Add(Loc.F("健康度 {0:0}%", percent));
        if (health.TemperatureC is { } temp) parts.Add(temp.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "°C");
        if (health.PowerOnHours is { } hours) parts.Add(Loc.F("通电 {0} 小时", hours));
        if (health.DataWrittenBytes is { } written) parts.Add(Loc.F("累计写入 {0}", Formatting.Bytes(written)));
        parts.Add(Loc.F("来源：{0}", health.Source));
        return string.Join(" · ", parts);
    }

    public static string GpuMemoryLabel(GpuHardwareInfo gpu)
    {
        string memory = gpu.MemoryBytes > 0 ? Loc.F("{0} 显存", Formatting.Bytes(gpu.MemoryBytes)) : "";
        string role = gpu.IsDiscrete ? Loc.T("独立显卡") : Loc.T("集成显卡");
        return memory.Length > 0 ? memory + " · " + role : role;
    }

    public static string GpuThermalPower(double? temperatureC, double? powerWatts)
    {
        var parts = new List<string>(2);
        if (temperatureC is { } temp && double.IsFinite(temp)) parts.Add(temp.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "°C");
        if (powerWatts is { } power && double.IsFinite(power)) parts.Add(power.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " W");
        return string.Join(" · ", parts);
    }

    public static string GpuSnapshotDetail(MonitorSnapshot snapshot)
    {
        string thermal = GpuThermalPower(snapshot.GpuTemperatureC, snapshot.GpuPowerWatts);
        if (thermal.Length > 0) return thermal;
        if (snapshot.GpuDedicatedBytes > 0) return Loc.F("专用显存 {0}", Formatting.Bytes(snapshot.GpuDedicatedBytes));
        return "";
    }

    public static string GpuDeviceStatus(GpuDeviceSample gpu)
    {
        string percent = Formatting.PercentWhole(gpu.UtilizationPercent);
        string thermal = GpuThermalPower(gpu.TemperatureC, gpu.PowerWatts);
        return thermal.Length > 0 ? $"{percent} · {thermal}" : percent;
    }
}
