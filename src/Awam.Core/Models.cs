using System;
using System.Collections.Generic;

namespace Awam.Core;

public enum AwamPage
{
    Processes,
    Performance,
    Services,
    Startup,
    Connections,
    History,
    Files,
    Settings,
    About,
    Favorites,
    Plugins,
}

public enum ProcessViewMode
{
    Applications,
    Tree,
    List,
}

public enum ProcessCategory
{
    Application,
    Background,
    System,
}

public enum ProcessSortColumn
{
    Name,
    Pid,
    Cpu,
    Memory,
    Commit,
    DiskRead,
    DiskWrite,
    Threads,
    Gpu,
    Priority,
    Handles,
    Io,
    Net,
}

/// <summary>Cached presentation metadata for an executable name. Built once per distinct image name.</summary>
public sealed class ProcessMetadata
{
    public ProcessMetadata(string exeName, string friendlyName, string description, int badgeIndex)
    {
        ExeName = exeName;
        FriendlyName = friendlyName;
        Description = description;
        BadgeIndex = badgeIndex;
        Initial = string.IsNullOrEmpty(friendlyName) ? "?" : friendlyName[..1].ToUpperInvariant();
    }

    public string ExeName { get; }
    public string FriendlyName { get; }
    public string Description { get; }
    public string Initial { get; }
    public int BadgeIndex { get; }
}

/// <summary>
/// A single process sample. Immutable value type; snapshots own an array of these.
/// Memory semantics:
/// <list type="bullet">
/// <item><see cref="WorkingSetBytes"/> — full working set, including pages shared with other processes
/// (summing it across processes double-counts shared memory).</item>
/// <item><see cref="CommitBytes"/> — private committed memory (Pagefile/Private bytes), the "提交内存"
/// shown by Task Manager; includes pages paged out to disk.</item>
/// <item><see cref="PrivateWorkingSetBytes"/> — private working set, i.e. the part of the commit that is
/// resident and private to this process; this is the primary per-process memory column value because it
/// can be summed across a process tree without double-counting shared pages.</item>
/// </list>
/// </summary>
public readonly record struct ProcessInfo(
    int Pid,
    int ParentPid,
    int SessionId,
    string Name,
    ProcessMetadata Meta,
    ProcessCategory Category,
    double CpuPercent,
    long WorkingSetBytes,
    long CommitBytes,
    double DiskReadBytesPerSec,
    double DiskWriteBytesPerSec,
    int Threads,
    int Handles,
    int PriorityClass,
    long CreateTime100ns,
    double GpuPercent = 0,
    long PrivateWorkingSetBytes = -1,
    double DiskOtherBytesPerSec = 0,
    double NetRecvBytesPerSec = 0,
    double NetSendBytesPerSec = 0)
{
    public string FriendlyName => Meta.FriendlyName;
    public bool IsProtected => Pid <= 4;

    /// <summary>Combined process I/O rate (read + write + other), matching Task Manager/Argus I/O semantics.</summary>
    public double IoBytesPerSec => DiskReadBytesPerSec + DiskWriteBytesPerSec + DiskOtherBytesPerSec;

    /// <summary>Combined process network rate (receive + send).</summary>
    public double NetBytesPerSec => NetRecvBytesPerSec + NetSendBytesPerSec;

    /// <summary>Private working set used for the process/app memory column, with a safe fallback for older test fixtures.</summary>
    public long EffectivePrivateWorkingSetBytes =>
        PrivateWorkingSetBytes >= 0 ? PrivateWorkingSetBytes : Math.Min(Math.Max(0, WorkingSetBytes), Math.Max(0, CommitBytes));

    /// <summary>Backward-compatible alias for private commit bytes.</summary>
    public long PrivateBytes => CommitBytes;
}

/// <summary>One immutable monitoring frame. Published atomically to the UI.</summary>
public sealed record MonitorSnapshot
{
    public DateTimeOffset Timestamp { get; init; }
    public long Sequence { get; internal set; }
    public bool IsDemo { get; init; }
    public bool IsEmpty { get; init; } = true;

    public double CpuPercent { get; init; }
    public float[] CpuPerCore { get; init; } = [];
    public double CpuFrequencyMHz { get; init; }
    /// <summary>CPU/ACPI package temperature in degrees Celsius when the platform exposes a thermal zone.</summary>
    public double? CpuTemperatureC { get; init; }

    public long MemoryUsedBytes { get; init; }
    public long MemoryTotalBytes { get; init; }
    public double MemoryPercent { get; init; }
    public long CommitUsedBytes { get; init; }
    public long CommitLimitBytes { get; init; }
    public long SystemCacheBytes { get; init; }

    public double DiskReadBytesPerSec { get; init; }
    public double DiskWriteBytesPerSec { get; init; }
    public double DiskActivePercent { get; init; }
    public double DiskTotalBytesPerSec => DiskReadBytesPerSec + DiskWriteBytesPerSec;

    public double NetRecvBytesPerSec { get; init; }
    public double NetSendBytesPerSec { get; init; }
    public double NetTotalBytesPerSec => NetRecvBytesPerSec + NetSendBytesPerSec;

    public double GpuPercent { get; init; }
    public long GpuDedicatedBytes { get; init; }
    public long GpuSharedBytes { get; init; }
    public bool GpuAvailable { get; init; }
    /// <summary>Primary discrete GPU temperature in degrees Celsius when the vendor driver exposes it.</summary>
    public double? GpuTemperatureC { get; init; }
    /// <summary>Primary discrete GPU board power draw in watts when the vendor driver exposes it.</summary>
    public double? GpuPowerWatts { get; init; }

    /// <summary>Per-physical-disk telemetry when PDH exposes individual disk instances.</summary>
    public DiskDeviceSample[] DiskDevices { get; init; } = [];
    /// <summary>Per-adapter telemetry from PDH network interface instances.</summary>
    public NetworkDeviceSample[] NetworkDevices { get; init; } = [];
    /// <summary>Per-adapter GPU telemetry (primary discrete GPU first).</summary>
    public GpuDeviceSample[] GpuDevices { get; init; } = [];

    public ProcessInfo[] Processes { get; init; } = [];
    public int TotalProcesses { get; init; }
    public int TotalThreads { get; init; }
    public int TotalHandles { get; init; }
    public double SampleDurationMs { get; init; }
    public string? Warning { get; init; }

    public static MonitorSnapshot Empty { get; } = new();

    public ProcessInfo? FindProcess(int pid)
    {
        for (int i = 0; i < Processes.Length; i++)
            if (Processes[i].Pid == pid)
                return Processes[i];
        return null;
    }
}

public sealed record DiskHardwareInfo(
    string Name,
    string Label,
    string FileSystem,
    long TotalBytes,
    string DriveLetter,
    string Model = "",
    string MediaKind = "",
    string BusKind = "",
    int PhysicalDiskIndex = -1,
    StorageHealthInfo? Health = null);

public sealed record NetworkAdapterInfo(string Name, string Description, long LinkSpeedBps, string Addresses);

/// <summary>Detected display adapter metadata. Luid is the canonical DXGI LUID (high &lt;&lt; 32 | low) when available.</summary>
public sealed record GpuHardwareInfo(
    string Name,
    long MemoryBytes,
    bool IsDiscrete,
    ulong Luid = 0,
    uint VendorId = 0,
    uint DeviceId = 0,
    long SharedMemoryBytes = 0,
    string DriverVersion = "",
    string DriverDate = "",
    string DirectXVersion = "",
    bool HasPciLocation = false,
    uint BusNumber = 0,
    uint DeviceNumber = 0,
    uint FunctionNumber = 0,
    long HardwareReservedBytes = 0);

/// <summary>Per-engine GPU utilization percentages from the PDH GPU Engine counter, in canonical engine slots.</summary>
public readonly record struct GpuEngineValues(
    float ThreeD,
    float Copy,
    float VideoDecode,
    float VideoEncode,
    float VideoProcessing,
    float Compute,
    float LegacyOverlay,
    float Other)
{
    public const int Count = 8;

    public float this[int index] => index switch
    {
        0 => ThreeD,
        1 => Copy,
        2 => VideoDecode,
        3 => VideoEncode,
        4 => VideoProcessing,
        5 => Compute,
        6 => LegacyOverlay,
        _ => Other,
    };
}

/// <summary>Optional read-only drive health details from NVMe SMART/Health log or ATA SMART data.</summary>
public sealed record StorageHealthInfo(
    double? HealthPercent,
    double? TemperatureC,
    long? PowerOnHours,
    long? DataWrittenBytes,
    bool Warning,
    string Source);

/// <summary>One physical disk sample. Id is stable for a running session; Name/Detail are display-ready.</summary>
public readonly record struct DiskDeviceSample(
    string Id, string Name, string Detail,
    double ReadBytesPerSec, double WriteBytesPerSec, double ActivePercent);

/// <summary>One network adapter sample. Id is stable for a running session; Name/Detail are display-ready.</summary>
public readonly record struct NetworkDeviceSample(
    string Id, string Name, string Detail,
    double RecvBytesPerSec, double SendBytesPerSec);

/// <summary>One GPU adapter sample. Name is the display slot (GPU 0), Detail is the adapter model.</summary>
public readonly record struct GpuDeviceSample(
    string Id,
    string Name,
    string Detail,
    double UtilizationPercent,
    long DedicatedBytes,
    long SharedBytes,
    double? TemperatureC,
    double? PowerWatts,
    GpuEngineValues Engines = default,
    long DedicatedTotalBytes = 0,
    long SharedTotalBytes = 0,
    double? MemoryClockMHz = null,
    double? FanRpm = null);

public sealed record HardwareInfo
{
    public string CpuName { get; init; } = "未知处理器";
    public double CpuBaseMHz { get; init; }
    public int PhysicalCores { get; init; }
    public int LogicalCores { get; init; }
    public string Architecture { get; init; } = "x64";
    public long MemoryTotalBytes { get; init; }
    public string MemoryType { get; init; } = "物理内存";
    public string MemoryTypeName { get; init; } = "";
    public int MemorySpeedMTs { get; init; }
    public string MemoryFormFactor { get; init; } = "";
    public int MemorySlotsUsed { get; init; }
    public int MemorySlotsTotal { get; init; }
    public string OsName { get; init; } = "Windows";
    public string OsVersion { get; init; } = "";
    public string MachineName { get; init; } = "";
    public string UserName { get; init; } = "";
    public string GpuName { get; init; } = "未检测到 GPU";
    public long GpuMemoryBytes { get; init; }
    public GpuHardwareInfo[] Gpus { get; init; } = [];
    public DiskHardwareInfo[] Disks { get; init; } = [];
    public NetworkAdapterInfo[] Adapters { get; init; } = [];
    public bool IsAdministrator { get; init; }
}
