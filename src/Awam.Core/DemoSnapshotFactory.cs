using System;
using System.Collections.Generic;

namespace Awam.Core;

/// <summary>
/// Deterministic synthetic telemetry used by the built-in demo mode, headless previews, and UI tests. It mirrors the
/// shape of a real Windows sample (including parent/child application clusters) without touching the operating system.
/// </summary>
public static class DemoSnapshotFactory
{
    public const long TotalMemoryBytes = 32L * 1024 * 1024 * 1024;
    static readonly int[] s_totalProcessCounts = [156, 158, 161, 159];
    const double CpuFrequencyMHz = 2500.0;
    const int LogicalCores = 20;

    sealed record Spec(
        string Name, int Pid, int ParentPid, ProcessCategory Category,
        double CpuWeight, double MemoryMB, int Threads, int Handles, int Priority, double StartHoursAgo, double Period, double Phase, double MemWave = 0.0);

    static readonly Spec[] s_specs =
    [
        // Applications (visible top-level windows)
        new("explorer", 4920, 0, ProcessCategory.Application, 0.8, 186.4, 84, 1420, 0x20, 30.2, 31, 0.4),
        new("msedge", 11020, 0, ProcessCategory.Application, 33.0, 2640.0, 118, 3120, 0x20, 40.1, 23, 1.1, 0.025),
        new("msedge", 12040, 11020, ProcessCategory.Application, 6.0, 184.0, 16, 420, 0x20, 40.0, 17, 2.2),
        new("msedge", 13480, 11020, ProcessCategory.Application, 3.5, 262.0, 22, 610, 0x20, 40.0, 19, 0.9),
        new("msedge", 15120, 11020, ProcessCategory.Application, 2.0, 118.0, 9, 280, 0x20, 39.9, 29, 2.6),
        new("chrome", 12120, 0, ProcessCategory.Application, 11.0, 980.0, 46, 1840, 0x20, 18.4, 27, 0.3, 0.02),
        new("chrome", 15040, 12120, ProcessCategory.Application, 3.0, 168.0, 14, 360, 0x20, 18.3, 15, 1.8),
        new("Code", 9020, 0, ProcessCategory.Application, 13.0, 1620.0, 78, 1940, 0x20, 52.6, 29, 0.9, 0.015),
        new("Code", 9180, 9020, ProcessCategory.Application, 4.0, 310.0, 24, 520, 0x20, 52.5, 21, 2.0),
        new("Code", 9460, 9020, ProcessCategory.Application, 1.5, 188.0, 12, 260, 0x20, 52.5, 17, 1.3),
        new("Teams", 15420, 0, ProcessCategory.Application, 4.2, 720.0, 62, 1280, 0x20, 12.8, 31, 1.7),
        new("WeChat", 16720, 0, ProcessCategory.Application, 0.9, 468.0, 44, 880, 0x20, 26.3, 37, 2.4),
        new("Spotify", 7120, 0, ProcessCategory.Application, 1.3, 348.0, 38, 660, 0x20, 21.0, 41, 0.2),
        new("WindowsTerminal", 8340, 0, ProcessCategory.Application, 0.6, 212.0, 28, 480, 0x20, 44.5, 33, 1.4),
        new("pwsh", 8360, 8340, ProcessCategory.Application, 0.5, 268.0, 22, 520, 0x20, 44.4, 25, 2.2),
        new("node", 8712, 8360, ProcessCategory.Application, 2.1, 152.0, 18, 360, 0x20, 44.4, 23, 0.7),
        new("mspaint", 21040, 0, ProcessCategory.Application, 0.4, 134.2, 12, 260, 0x20, 3.1, 29, 1.1),
        // Background processes
        new("Steam", 6320, 0, ProcessCategory.Background, 0.5, 418.0, 52, 1020, 0x4000, 66.0, 43, 0.5),
        new("com.docker.backend", 14940, 0, ProcessCategory.Background, 1.8, 612.0, 54, 980, 0x20, 16.2, 31, 1.9),
        new("Docker Desktop", 14820, 0, ProcessCategory.Background, 0.6, 286.0, 34, 560, 0x20, 16.3, 33, 2.3),
        new("dotnet", 19020, 0, ProcessCategory.Background, 1.1, 372.0, 28, 620, 0x20, 9.7, 27, 0.8),
        new("Everything", 18076, 0, ProcessCategory.Background, 0.1, 190.0, 10, 320, 0x20, 73.5, 53, 2.8),
        new("updater", 21124, 0, ProcessCategory.Background, 0.2, 48.0, 6, 140, 0x4000, 2.6, 47, 1.2),
        // Windows system processes
        new("System", 4, 0, ProcessCategory.System, 2.6, 148.0, 238, 2860, 0x20, 120.0, 35, 0.4),
        new("Secure System", 132, 4, ProcessCategory.System, 0.2, 76.0, 6, 0, 0x20, 120.0, 59, 1.3),
        new("Registry", 148, 4, ProcessCategory.System, 0.1, 42.0, 4, 0, 0x20, 120.0, 55, 2.1),
        new("MemCompression", 312, 4, ProcessCategory.System, 0.6, 286.0, 52, 0, 0x20, 120.0, 39, 0.9),
        new("smss", 436, 4, ProcessCategory.System, 0.1, 12.0, 3, 42, 0x20, 120.0, 63, 1.5),
        new("csrss", 528, 436, ProcessCategory.System, 0.4, 8.0, 14, 680, 0x80, 120.0, 49, 2.2),
        new("wininit", 672, 436, ProcessCategory.System, 0.0, 7.0, 2, 168, 0x80, 120.0, 67, 0.1),
        new("services", 812, 672, ProcessCategory.System, 0.3, 18.0, 14, 520, 0x20, 120.0, 51, 1.0),
        new("lsass", 824, 672, ProcessCategory.System, 0.2, 26.0, 18, 940, 0x20, 120.0, 47, 2.6),
        new("winlogon", 820, 672, ProcessCategory.System, 0.1, 16.0, 6, 220, 0x20, 120.0, 57, 1.8),
        new("dwm", 1448, 812, ProcessCategory.System, 0.9, 132.0, 24, 640, 0x20, 120.0, 31, 0.6),
        new("fontdrvhost", 2220, 1448, ProcessCategory.System, 0.1, 14.0, 4, 80, 0x20, 120.0, 53, 2.0),
        new("svchost", 1008, 812, ProcessCategory.System, 0.3, 36.0, 16, 320, 0x20, 120.0, 41, 0.2),
        new("svchost", 1032, 812, ProcessCategory.System, 0.2, 28.0, 12, 280, 0x20, 120.0, 43, 1.6),
        new("svchost", 1120, 812, ProcessCategory.System, 0.4, 44.0, 22, 440, 0x20, 120.0, 37, 2.7),
        new("SearchHost", 3320, 812, ProcessCategory.System, 0.5, 118.0, 32, 620, 0x20, 120.0, 45, 1.3),
        new("RuntimeBroker", 5560, 812, ProcessCategory.System, 0.2, 42.0, 18, 320, 0x20, 120.0, 35, 2.4),
        new("ShellExperienceHost", 6020, 812, ProcessCategory.System, 0.3, 156.0, 36, 780, 0x20, 120.0, 33, 0.5),
    ];

    static DemoSnapshotFactory()
    {
        ProcessCatalog.Warm();
    }

    static double Hash(long tick, int channel, int seed)
    {
        unchecked
        {
            ulong x = (ulong)tick * 0x9E3779B97F4A7C15UL ^ (ulong)(channel + 1) * 0xBF58476D1CE4E5B9UL ^ (ulong)(uint)seed * 0x94D049BB133111EBUL;
            x ^= x >> 29;
            x *= 0xBF58476D1CE4E5B9UL;
            x ^= x >> 32;
            return ((x & 0xFFFFFF) / (double)0xFFFFFF) * 2.0 - 1.0;
        }
    }

    static double Smooth(long tick, int channel, int seed, double scale)
    {
        return 0.55 * Hash(tick, channel, seed) * scale + 0.45 * Hash(tick / 3, channel + 17, seed) * scale;
    }

    public static MonitorSnapshot Create(long tick, DateTimeOffset timestamp, int seed = 20261215, bool isDemo = true)
    {
        double t = tick;
        var coreUsage = new float[LogicalCores];
        double cpuSum = 0;
        for (int c = 0; c < LogicalCores; c++)
        {
            double baseLoad = 37 + Math.Sin(t * 0.05 + c * 0.7) * 11 + Math.Sin(t * 0.021 + c * 0.31) * 9;
            if (c < 6) baseLoad += 8; // performance cores
            if ((tick / 24 + c) % 11 == 0) baseLoad += 16; // periodic short burst
            double value = Math.Clamp(baseLoad + Smooth(tick, c, seed, 14), 2, 99.5);
            coreUsage[c] = (float)value;
            cpuSum += value;
        }
        double cpuPercent = cpuSum / LogicalCores;
        double speed = 2400 + 1250 * Math.Clamp((cpuPercent - 20) / 60.0, 0, 1) + 60 * Hash(tick / 2, 77, seed);

        double memoryPercent = Math.Clamp(38.2 + 2.4 * Math.Sin(t * 0.018) + 1.6 * Math.Sin(t * 0.11 + 1.4) + Smooth(tick, 30, seed, 0.7), 20, 92);
        long memUsed = (long)(TotalMemoryBytes * memoryPercent / 100.0);
        long commitUsed = (long)(TotalMemoryBytes * 0.49 + memUsed * 0.33);
        long commitLimit = (long)(TotalMemoryBytes * 2.10);

        bool burst = (tick % 37) is >= 4 and <= 10;
        double diskRead = 4.2 * 1024 * 1024 + 1.8 * 1024 * 1024 * Math.Sin(t * 0.09) + (burst ? 58.0 * 1024 * 1024 : 0) + Smooth(tick, 40, seed, 4.5 * 1024 * 1024);
        double diskWrite = 2.4 * 1024 * 1024 + 1.2 * 1024 * 1024 * Math.Sin(t * 0.07 + 1.1) + (burst ? 26.0 * 1024 * 1024 : 0) + Smooth(tick, 41, seed, 2.8 * 1024 * 1024);
        diskRead = Math.Max(0.2 * 1024 * 1024, diskRead);
        diskWrite = Math.Max(0.1 * 1024 * 1024, diskWrite);
        double diskActive = Math.Clamp(3.5 + diskRead / (120.0 * 1024 * 1024) * 32 + 7 * Math.Sin(t * 0.16), 0, 100);

        double netRecv = 11.4 * 1024 * 1024 + 4.5 * 1024 * 1024 * Math.Sin(t * 0.06 + 0.8) + Smooth(tick, 50, seed, 3.4 * 1024 * 1024);
        double netSend = 2.8 * 1024 * 1024 + 1.3 * 1024 * 1024 * Math.Sin(t * 0.08 + 2.0) + Smooth(tick, 51, seed, 1.4 * 1024 * 1024);
        netRecv = Math.Max(0.3 * 1024 * 1024, netRecv);
        netSend = Math.Max(0.1 * 1024 * 1024, netSend);

        double gpu = Math.Clamp(34 + 17 * Math.Sin(t * 0.075 + 0.5) + 9 * Math.Sin(t * 0.19) + Smooth(tick, 60, seed, 11), 1, 98);
        long gpuDedicated = (long)((2300 + 420 * Math.Sin(t * 0.04) + gpu * 21) * 1024.0 * 1024.0);
        long gpuShared = (long)((196 + 26 * Math.Sin(t * 0.05)) * 1024.0 * 1024.0);
        double gpuTemp = Math.Round(52 + gpu * 0.24 + 2.2 * Math.Sin(t * 0.031), 0);
        double gpuPower = Math.Round(18 + gpu * 0.52 + 2.5 * Math.Sin(t * 0.047), 0);
        double gpu2 = Math.Clamp(1.8 + 1.1 * Math.Sin(t * 0.06 + 1.1), 0, 6);
        var gpuEngines0 = new GpuEngineValues(
            (float)Math.Clamp(gpu * 0.78, 0, 100),
            (float)Math.Clamp(gpu * 0.14 + 2 * Math.Sin(t * 0.07), 0, 100),
            (float)Math.Clamp(6 + 2 * Math.Sin(t * 0.08), 0, 100),
            0,
            (float)Math.Clamp(3 + 2 * Math.Sin(t * 0.06 + 1), 0, 100),
            0, 0, 0);
        var gpuEngines1 = new GpuEngineValues(
            (float)Math.Clamp(gpu2, 0, 100),
            (float)Math.Clamp(0.8 + 0.4 * Math.Sin(t * 0.09), 0, 100),
            (float)Math.Clamp(1.4 + Math.Sin(t * 0.07 + 2), 0, 100),
            0,
            (float)Math.Clamp(1.2 + 0.8 * Math.Sin(t * 0.05), 0, 100),
            0, 0, 0);

        // Distribute process CPU so the visible app rows sum to the host utilization.
        Span<double> raw = stackalloc double[s_specs.Length];
        double rawSum = 0;
        for (int i = 0; i < s_specs.Length; i++)
        {
            var s = s_specs[i];
            double wave = 1.0 + 0.42 * Math.Sin(t * (2 * Math.PI / s.Period) + s.Phase) + 0.25 * Math.Sin(t * 0.37 + s.Phase * 2.3);
            if (s.Pid == 12120 && (tick % 29) is >= 21 and <= 27) wave += 2.6; // Chrome burst
            if (s.Pid == 9020 && (tick % 43) is >= 10 and <= 15) wave += 1.8; // VS Code indexing
            double variant = 1.0 + 0.16 * Hash(i, 7, seed);
            raw[i] = Math.Max(0, s.CpuWeight * wave * variant);
            rawSum += raw[i];
        }

        var processes = new ProcessInfo[s_specs.Length];
        long totalThreads = 0, totalHandles = 0;
        double cpuScale = rawSum > 0 ? cpuPercent / rawSum : 0;
        double diskWeightSum = 0;
        Span<double> diskWeights = stackalloc double[s_specs.Length];
        for (int i = 0; i < s_specs.Length; i++)
        {
            var s = s_specs[i];
            double w = DiskWeight(s);
            diskWeights[i] = w;
            diskWeightSum += w;
        }

        Span<double> gpuWeights = stackalloc double[s_specs.Length];
        double gpuWeightSum = 0;
        for (int i = 0; i < s_specs.Length; i++)
        {
            double w = GpuWeight(s_specs[i]);
            gpuWeights[i] = w;
            gpuWeightSum += w;
        }

        Span<double> netWeights = stackalloc double[s_specs.Length];
        double netWeightSum = 0;
        for (int i = 0; i < s_specs.Length; i++)
        {
            var s = s_specs[i];
            double w = DiskWeight(s) * 0.85 + (s.Pid == 11020 ? 1.4 : s.Pid == 9020 ? 0.5 : 0.03);
            netWeights[i] = w;
            netWeightSum += w;
        }

        for (int i = 0; i < s_specs.Length; i++)
        {
            var s = s_specs[i];
            var meta = ProcessCatalog.Get(s.Name);
            double cpu = s.Pid == 0 ? 0 : raw[i] * cpuScale;
            double memMb = s.MemoryMB;
            if (memMb > 0)
                memMb *= 1.36 + 0.035 * Math.Sin(t * 2 * Math.PI / Math.Max(11, s.Period) + s.Phase) + 0.015 * Hash(i, 9, seed);
            long workingSet = (long)(memMb * 1024.0 * 1024.0);
            // Deterministic synthetic memory model with three distinct, realistic metrics:
            // full working set (includes shareable pages), private commit ("提交内存") and private working set
            // (the summable value shown in the process table). Keeping private WS < commit < full WS also makes
            // the UI memory explanations and grouping sums testable in demo mode.
            long commit = (long)(workingSet * 0.92);
            long privateWorkingSet = (long)(workingSet * 0.76);
            double diskReadShare = diskWeightSum > 0 ? diskRead * diskWeights[i] / diskWeightSum : 0;
            double diskWriteShare = diskWeightSum > 0 ? diskWrite * diskWeights[i] / diskWeightSum : 0;
            long createTime = timestamp.AddHours(-s.StartHoursAgo).ToFileTime();
            double processGpu = gpuWeightSum > 0 ? gpu * gpuWeights[i] / gpuWeightSum * (1.0 + 0.22 * Hash(i, 15, seed)) : 0;
            double netRecvShare = netWeightSum > 0 ? netRecv * netWeights[i] / netWeightSum : 0;
            double netSendShare = netWeightSum > 0 ? netSend * netWeights[i] / netWeightSum : 0;
            processes[i] = new ProcessInfo(
                s.Pid, s.ParentPid, 1, s.Name, meta, s.Category,
                Math.Round(cpu, 3), workingSet, commit,
                diskReadShare, diskWriteShare,
                s.Threads, Math.Max(0, (int)(s.Handles * (0.97 + 0.06 * Hash(i, 11, seed)))), s.Priority, createTime,
                Math.Round(Math.Clamp(processGpu, 0, 100), 3), privateWorkingSet,
                DiskOtherBytesPerSec: 0,
                NetRecvBytesPerSec: netRecvShare,
                NetSendBytesPerSec: netSendShare);
            totalThreads += s.Threads;
            totalHandles += processes[i].Handles;
        }

        int totalProcesses = s_totalProcessCounts[(int)(((tick % 4) + 4) % 4)];
        totalThreads += 1240;
        totalHandles += 2760;

        return new MonitorSnapshot
        {
            Timestamp = timestamp,
            Sequence = tick + 1,
            IsDemo = isDemo,
            IsEmpty = false,
            CpuPercent = cpuPercent,
            CpuPerCore = coreUsage,
            CpuFrequencyMHz = Math.Round(speed, 0),
            CpuTemperatureC = Math.Round(Math.Clamp(42.0 + cpuPercent * 0.35 + 2.0 * Math.Sin(t * 0.05), 30.0, 95.0), 0),
            MemoryUsedBytes = memUsed,
            MemoryTotalBytes = TotalMemoryBytes,
            MemoryPercent = memUsed * 100.0 / TotalMemoryBytes,
            CommitUsedBytes = commitUsed,
            CommitLimitBytes = commitLimit,
            SystemCacheBytes = (long)(4850.0 * 1024 * 1024 + 160.0 * 1024 * 1024 * Math.Sin(t * 0.03)),
            DiskReadBytesPerSec = diskRead,
            DiskWriteBytesPerSec = diskWrite,
            DiskActivePercent = diskActive,
            NetRecvBytesPerSec = netRecv,
            NetSendBytesPerSec = netSend,
            GpuPercent = gpu,
            GpuDedicatedBytes = gpuDedicated,
            GpuSharedBytes = gpuShared,
            GpuAvailable = true,
            GpuTemperatureC = gpuTemp,
            GpuPowerWatts = gpuPower,
            GpuDevices =
            [
                new("demo-gpu-0", "GPU 0", DemoHardware.Gpus[0].Name, gpu, gpuDedicated, gpuShared, gpuTemp, gpuPower,
                    gpuEngines0, DemoHardware.Gpus[0].MemoryBytes, DemoHardware.Gpus[0].SharedMemoryBytes, 8000, 1800),
                new("demo-gpu-1", "GPU 1", DemoHardware.Gpus[1].Name, gpu2, (long)(128.0 * 1024 * 1024), (long)(44.0 * 1024 * 1024), 48, 12,
                    gpuEngines1, DemoHardware.Gpus[1].MemoryBytes, DemoHardware.Gpus[1].SharedMemoryBytes, null, null),
            ],
            DiskDevices =
            [
                new("demo-disk-0", DemoHardware.Disks[0].Name, "系统盘 · C:", diskRead * 0.66, diskWrite * 0.72, Math.Clamp(diskActive * 1.15, 0, 100)),
                new("demo-disk-1", DemoHardware.Disks[1].Name, "数据盘 · D:", diskRead * 0.34, diskWrite * 0.28, Math.Clamp(diskActive * 0.72, 0, 100)),
            ],
            NetworkDevices =
            [
                new("demo-net-0", DemoHardware.Adapters[0].Name, DemoHardware.Adapters[0].Description, netRecv * 0.86, netSend * 0.74),
                new("demo-net-1", DemoHardware.Adapters[1].Name, DemoHardware.Adapters[1].Description, netRecv * 0.14, netSend * 0.26),
            ],
            Processes = processes,
            TotalProcesses = totalProcesses,
            TotalThreads = (int)totalThreads,
            TotalHandles = (int)totalHandles,
            SampleDurationMs = Math.Round(0.28 + 0.09 * Math.Abs(Hash(tick, 81, seed)), 2),
            Warning = null,
        };
    }

    static double GpuWeight(Spec s) => s.Pid switch
    {
        11020 => 12.0, // Edge browser
        12040 => 1.6,
        13480 => 1.1,
        15120 => 0.5,
        12120 => 4.6,  // Chrome
        15040 => 1.0,
        9020 => 1.8,   // VS Code
        9180 => 0.7,
        15420 => 1.4,  // Teams (video composition)
        7120 => 0.8,   // Spotify
        1448 => 2.2,   // Desktop Window Manager
        4 => 0.9,      // System compositor/KMD
        8340 => 0.6,
        _ => 0.0,
    };

    static double DiskWeight(Spec s) => s.Pid switch
    {
        4 => 2.4,
        12120 or 15040 => 1.6,
        9020 or 9180 => 0.9,
        14940 or 19020 => 1.2,
        11020 => 0.8,
        16720 => 0.3,
        4920 => 9.5,
        15420 => 0.2,
        _ => s.Category == ProcessCategory.System ? 0.04 : 0.01,
    };

    public static HardwareInfo DemoHardware { get; } = new()
    {
        CpuName = "Intel Core i5-13500HX",
        CpuBaseMHz = 2500,
        PhysicalCores = 14,
        LogicalCores = LogicalCores,
        Architecture = "x64",
        MemoryTotalBytes = TotalMemoryBytes,
        MemoryType = "DDR5 5600 MT/s · 双通道",
        MemoryTypeName = "DDR5",
        MemorySpeedMTs = 5600,
        MemoryFormFactor = "DIMM",
        MemorySlotsUsed = 2,
        MemorySlotsTotal = 2,
        OsName = "Windows 11 专业版",
        OsVersion = "演示环境",
        MachineName = "AWAM-DEMO",
        UserName = "演示用户",
        GpuName = "NVIDIA GeForce RTX 4060 Laptop GPU",
        GpuMemoryBytes = 8L * 1024 * 1024 * 1024,
        Gpus =
        [
            new GpuHardwareInfo("NVIDIA GeForce RTX 4060 Laptop GPU", 8L * 1024 * 1024 * 1024, true, 0x000000010000D4E2UL, 0x10DE, 0x28E0,
                16L * 1024 * 1024 * 1024, "552.22", "04-10-2024", "12 (FL 12.1)", true, 1, 0, 0, 32L * 1024 * 1024),
            new GpuHardwareInfo("Intel(R) UHD Graphics", 128L * 1024 * 1024, false, 0x000000010000D4E1UL, 0x8086, 0x46A8,
                16L * 1024 * 1024 * 1024, "32.0.101.6129", "10-18-2024", "12 (FL 12.1)", true, 0, 2, 0, 0),
        ],
        Disks =
        [
            new DiskHardwareInfo("Samsung SSD 990 PRO 2TB", "系统盘", "NTFS", 2L * 1024 * 1024 * 1024 * 1024, "C:", "Samsung SSD 990 PRO 2TB", "SSD", "NVMe", 0),
            new DiskHardwareInfo("WD Blue SN580 1TB", "数据盘", "NTFS", 1L * 1024 * 1024 * 1024 * 1024, "D:", "WD Blue SN580 1TB", "SSD", "NVMe", 1),
        ],
        Adapters =
        [
            new NetworkAdapterInfo("Wi-Fi", "Intel(R) Wi-Fi 6E AX211 160MHz", 2_400_000_000, "192.168.31.86 · WLAN"),
            new NetworkAdapterInfo("以太网", "Realtek PCIe 2.5GbE Family Controller", 2_500_000_000, "未连接"),
        ],
        IsAdministrator = false,
    };
}
