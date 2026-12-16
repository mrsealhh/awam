using System;
using System.Globalization;

namespace Awam.Core;

public static class Formatting
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly string[] ByteUnits = ["B", "KB", "MB", "GB", "TB", "PB"];

    public static string Percent(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return "0%";
        if (Math.Abs(value) < 0.05) return "0%";
        return string.Create(Inv, $"{value:0.0}%");
    }

    public static string PercentWhole(double value) =>
        string.Create(Inv, $"{Math.Clamp(value, 0, 999):0}%");

    public static string Bytes(long bytes)
    {
        if (bytes <= 0) return "0 B";
        return Scale(bytes, 1024.0, ByteUnits, "0.0");
    }

    public static string Rate(double bytesPerSecond)
    {
        if (double.IsNaN(bytesPerSecond) || bytesPerSecond <= 0) return "0 KB/s";
        if (bytesPerSecond < 1024) return "0 KB/s";
        return Scale(bytesPerSecond, 1024.0, ByteUnits, "0.0") + "/s";
    }

    public static string RateCompact(double bytesPerSecond)
    {
        if (double.IsNaN(bytesPerSecond) || bytesPerSecond <= 0) return "0";
        if (bytesPerSecond < 1024) return "0";
        string full = Rate(bytesPerSecond);
        return full[..^2];
    }

    /// <summary>Two rates sharing one unit, e.g. "读 7.6 · 写 2.3 MB/s" — compact enough for overview cards.</summary>
    public static string RatePair(string labelA, double a, string labelB, double b)
    {
        if (double.IsNaN(a) || a < 0) a = 0;
        if (double.IsNaN(b) || b < 0) b = 0;
        bool useMb = Math.Max(a, b) >= 1048576.0;
        double scale = useMb ? 1048576.0 : 1024.0;
        string unit = useMb ? "MB/s" : "KB/s";
        return string.Create(Inv, $"{labelA} {a / scale:0.0} · {labelB} {b / scale:0.0} {unit}");
    }

    public static string StatPercent(double value) => string.Create(Inv, $"{Math.Clamp(value, 0, 999):0}");

    public static (string Value, string Unit) StatRate(double bytesPerSecond)
    {
        if (double.IsNaN(bytesPerSecond) || bytesPerSecond < 1024) return ("0", "KB/s");
        string full = Rate(bytesPerSecond); // "12.3 MB/s"
        int space = full.IndexOf(' ');
        int slash = full.LastIndexOf('/');
        if (space < 0 || slash < 0) return ("0", "KB/s");
        return (full[..space], full[(space + 1)..(slash - 1)] + "/s");
    }

    public static (string Value, string Unit) StatBytes(long bytes)
    {
        if (bytes <= 0) return ("0", "B");
        string full = Bytes(bytes);
        int space = full.IndexOf(' ');
        return space < 0 ? (full, "B") : (full[..space], full[(space + 1)..]);
    }

    static string Scale(double value, double divisor, string[] units, string format)
    {
        int unit = 0;
        while (value >= divisor && unit < units.Length - 1)
        {
            value /= divisor;
            unit++;
        }
        return value.ToString(format, Inv) + " " + units[unit];
    }

    public static string Count(long value) => value.ToString("N0", Inv);

    public static string BitRate(long bitsPerSecond)
    {
        if (bitsPerSecond <= 0) return Localizer.T("速率未知");
        if (bitsPerSecond >= 1_000_000_000) return string.Create(Inv, $"{bitsPerSecond / 1_000_000_000.0:0.0} Gbps");
        if (bitsPerSecond >= 1_000_000) return string.Create(Inv, $"{bitsPerSecond / 1_000_000.0:0} Mbps");
        if (bitsPerSecond >= 1_000) return string.Create(Inv, $"{bitsPerSecond / 1_000.0:0} Kbps");
        return string.Create(Inv, $"{bitsPerSecond} bps");
    }

    public static string Priority(int priorityClass) => priorityClass switch
    {
        0x40 => Localizer.T("低"),
        0x4000 => Localizer.T("低于正常"),
        0x20 => Localizer.T("普通"),
        0x8000 => Localizer.T("高于正常"),
        0x80 => Localizer.T("高"),
        0x100 => Localizer.T("实时"),
        _ => Localizer.T("普通"),
    };

    public static int PriorityRank(int priorityClass) => priorityClass switch
    {
        0x40 => 0,
        0x4000 => 1,
        0x20 => 2,
        0x8000 => 3,
        0x80 => 4,
        0x100 => 5,
        _ => 2,
    };

    public static string Uptime(TimeSpan span)
    {
        if (span.TotalDays >= 1) return Localizer.F("{0} 天 {1} 小时 {2} 分", (int)span.TotalDays, span.Hours, span.Minutes);
        if (span.TotalHours >= 1) return Localizer.F("{0} 小时 {1} 分", span.Hours, span.Minutes);
        return Localizer.F("{0} 分 {1} 秒", span.Minutes, span.Seconds);
    }

    public static string DurationShort(TimeSpan span)
    {
        if (span.TotalDays >= 1) return Localizer.F("{0} 天 {1} 小时", (int)span.TotalDays, span.Hours);
        if (span.TotalHours >= 1) return Localizer.F("{0} 小时 {1} 分", span.Hours, span.Minutes);
        if (span.TotalMinutes >= 1) return Localizer.F("{0} 分钟", span.Minutes);
        return Localizer.F("{0} 秒", span.Seconds);
    }

    public static string Clock(long unixMs)
    {
        var time = DateTimeOffset.FromUnixTimeMilliseconds(unixMs).ToLocalTime();
        return time.ToString("HH:mm:ss", Inv);
    }

    public static string DateTimeShort(long unixMs)
    {
        var time = DateTimeOffset.FromUnixTimeMilliseconds(unixMs).ToLocalTime();
        return time.ToString("MM-dd HH:mm:ss", Inv);
    }

    public static string TimeRange(long unixMs)
    {
        var time = DateTimeOffset.FromUnixTimeMilliseconds(unixMs).ToLocalTime();
        return time.ToString("MM-dd HH:mm", Inv);
    }

    public static string StartedAt(long createTime100ns)
    {
        if (createTime100ns <= 0) return Localizer.T("未知");
        try
        {
            var time = DateTimeOffset.FromFileTime(createTime100ns).ToLocalTime();
            return time.ToString("yyyy-MM-dd HH:mm:ss", Inv);
        }
        catch
        {
            return Localizer.T("未知");
        }
    }

    public static string ExeLabel(string name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        if (OperatingSystem.IsMacOS()) return name;
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name : name + ".exe";
    }
}
