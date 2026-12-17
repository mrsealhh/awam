using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace Awam.PerfProbe;

internal sealed class Options
{
    readonly Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> _flags = new(StringComparer.OrdinalIgnoreCase);
    public static Options Parse(string[] args)
    {
        var result = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) continue;
            int equals = args[i].IndexOf('=');
            if (equals > 2)
            {
                result._values[args[i][..equals]] = args[i][(equals + 1)..];
                continue;
            }
            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) result._values[args[i]] = args[++i];
            else result._flags.Add(args[i]);
        }
        return result;
    }
    public bool Flag(string name) => _flags.Contains(name);
    public string Get(string name, string fallback) => _values.TryGetValue(name, out var value) ? value! : fallback;
    public string Required(string name) => _values.TryGetValue(name, out var value) ? value! : throw new ArgumentException($"Required option {name} is missing.");
    public double Number(string name, double fallback, double min, double max)
    {
        if (!_values.TryGetValue(name, out string? value)) return fallback;
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) || parsed < min || parsed > max) throw new ArgumentOutOfRangeException(name);
        return parsed;
    }
}

internal sealed class RunResult
{
    public string Label { get; set; } = "";
    public string Executable { get; set; } = "";
    public string ExecutableSha256 { get; set; } = "";
    public int ProcessId { get; set; }
    public int? Pair { get; set; }
    public string? Side { get; set; }
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset EndedAtUtc { get; set; }
    public double StartupMs { get; set; }
    public bool Demo { get; set; }
    public bool GpuRequested { get; set; }
    public int IntervalMs { get; set; }
    public double DurationSeconds { get; set; }
    public int WarmupSeconds { get; set; }
    public List<Sample> Samples { get; set; } = [];
    public List<SystemSample> SystemSamples { get; set; } = [];
    public ProcessMetric[] Metrics { get; set; } = [];
    public int? ExitCode { get; set; }
    public string StandardOutput { get; set; } = "";
    public string StandardError { get; set; } = "";
    public int PipeSnapshots { get; set; }
    public string[] PipeEvents { get; set; } = [];
    public int StressCommandsSent { get; set; }
    public int StressAcks { get; set; }
    public int StressIntervalAcks { get; set; }
    public int StressAppIntervalMs { get; set; }
    public bool VisibleRequested { get; set; }
    public bool External { get; set; }
    public string WindowTitleAtStart { get; set; } = "";
    public bool GpuCountersAvailable { get; set; }
    public string GpuCountersReason { get; set; } = "";
    public List<FrameSample> Frames { get; set; } = [];
    public List<NavigationAck> NavigationAcks { get; set; } = [];
    public bool WgcAvailable { get; set; }
    public bool WgcDiffAvailable { get; set; }
    public string WgcDiffError { get; set; } = "";
    public string WgcReason { get; set; } = "";
    public double WgcFirstFrameMs { get; set; }
    public List<WgcFrameSample> WgcFrames { get; set; } = [];
}

internal sealed class WgcFrameSample
{
    public DateTimeOffset TimestampUtc { get; set; }
    public double RelativeMs { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool DiffAvailable { get; set; }
    public bool Changed { get; set; }
    public long ContentHash { get; set; }
    public int NonZeroPixels { get; set; }
}

internal sealed class Sample
{
    public int Number { get; set; }
    public DateTimeOffset TimestampUtc { get; set; }
    public long Sequence { get; set; }
    public int ProcessCount { get; set; }
    public int ThreadCount { get; set; }
    public double CpuPercent { get; set; }
    public long MemoryUsedBytes { get; set; }
    public long MemoryTotalBytes { get; set; }
    public double DiskReadBytesPerSec { get; set; }
    public double DiskWriteBytesPerSec { get; set; }
    public double NetRecvBytesPerSec { get; set; }
    public double NetSendBytesPerSec { get; set; }
    public double? GpuPercent { get; set; }
    public double SampleDurationMs { get; set; }
    public bool IsEmpty { get; set; }
}

internal sealed class ProcessMetric
{
    public int ProcessId { get; set; }
    public string Name { get; set; } = "";
    public double CpuTotalMs { get; set; }
    public double CpuPercent { get; set; }
    public double GpuPercent { get; set; }
    public long PrivateBytes { get; set; }
    public long WorkingSetBytes { get; set; }
    public long PeakWorkingSetBytes { get; set; }
    public int ThreadCount { get; set; }
    public int HandleCount { get; set; }
}

internal sealed class SystemSample
{
    public DateTimeOffset TimestampUtc { get; set; }
    public int ProcessCount { get; set; }
    public int ThreadCount { get; set; }
    public int HandleCount { get; set; }
    public double BusyPercent { get; set; }
    public long AvailableMemoryBytes { get; set; }
    public long TotalMemoryBytes { get; set; }
    public bool WindowVisible { get; set; }
    public bool WindowForeground { get; set; }
    public bool WindowMinimized { get; set; }
    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }
    public long WindowHandle { get; set; }
    public string WindowTitle { get; set; } = "";
    public ProcessMetric[] ProcessTree { get; set; } = [];
}

internal sealed class FrameSample
{
    public DateTimeOffset TimestampUtc { get; set; }
    public long Number { get; set; }
    public bool Visible { get; set; }
    public bool Rendered { get; set; }
    public double BuildMs { get; set; }
    public double PaintMs { get; set; }
    public double LayoutMs { get; set; }
    public double StyleMs { get; set; }
    public double RasterMs { get; set; }
    public double TotalMs { get; set; }
    public long DroppedFrames { get; set; }
}

internal sealed class NavigationAck
{
    public long Id { get; set; }
    public string Page { get; set; } = "";
    public DateTimeOffset TimestampUtc { get; set; }
    public double DispatchMs { get; set; }
    public double RenderMs { get; set; }
    public double TotalMs { get; set; }
    public bool Rendered { get; set; }
    public bool TimedOut { get; set; }
}

internal sealed class MissingMetric
{
    public bool Available { get; set; }
    public string Reason { get; set; } = "";
}

internal sealed class AggregateReport
{
    public string ProbeVersion { get; set; } = "0.2.0";
    public string Mode { get; set; } = "";
    public DateTimeOffset GeneratedAtUtc { get; set; }
    public string Machine { get; set; } = "";
    public string OperatingSystem { get; set; } = "";
    public string OsArchitecture { get; set; } = "";
    public int ProcessorCount { get; set; }
    public List<RunResult> Runs { get; set; } = [];
    public MissingMetric Wgc { get; set; } = new();
    public MissingMetric GpuCounters { get; set; } = new();
    public MissingMetric GpuFrameCost { get; set; } = new();
}

internal static class JsonOptions
{
    public static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    public static readonly JsonSerializerOptions Compact = new();
}
