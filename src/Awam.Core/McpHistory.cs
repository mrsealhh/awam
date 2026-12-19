using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Awam.Core;

/// <summary>Privacy helpers shared by the read-only MCP tools. Redaction is on by default unless the caller opts in.</summary>
public static class McpPrivacy
{
    public const string Redacted = "<redacted>";
    public const string ArgsPlaceholder = "<args>";
    public const string RemotePlaceholder = "<remote>";
    public const string UserProfileToken = "%USERPROFILE%";

    static readonly string[] s_commandExtensions =
    [
        ".exe", ".com", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".lnk", ".msi", ".scr",
    ];

    /// <summary>Replaces occurrences of the current user profile directory with <c>%USERPROFILE%</c>.</summary>
    public static string? RedactPath(string? value) =>
        RedactPath(value, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>Replaces occurrences of <paramref name="userProfile"/> (and its forward-slash form) with <c>%USERPROFILE%</c>.</summary>
    public static string? RedactPath(string? value, string? userProfile)
    {
        if (string.IsNullOrEmpty(value)) return value;
        string home = NormalizeHome(userProfile);
        if (home.Length == 0) return value;
        string result = ReplacePathToken(value, home, UserProfileToken);
        string slash = home.Replace('\\', '/');
        if (!string.Equals(slash, home, StringComparison.Ordinal))
            result = ReplacePathToken(result, slash, UserProfileToken);
        string backslash = home.Replace('/', '\\');
        if (!string.Equals(backslash, home, StringComparison.Ordinal) &&
            !string.Equals(backslash, slash, StringComparison.Ordinal))
            result = ReplacePathToken(result, backslash, UserProfileToken);
        return result;
    }

    /// <summary>
    /// Keeps the executable (first token or quoted path) and replaces trailing arguments with <c>&lt;args&gt;</c>,
    /// also redacting the user profile from the executable path.
    /// </summary>
    public static string? RedactCommand(string? command) =>
        RedactCommand(command, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    public static string? RedactCommand(string? command, string? userProfile)
    {
        if (string.IsNullOrEmpty(command)) return command;
        int end = FindCommandEnd(command);
        if (end <= 0) return RedactPath(command, userProfile);
        string executable = command[..end];
        string rest = command[end..];
        string redactedExecutable = RedactPath(executable, userProfile) ?? "";
        if (string.IsNullOrWhiteSpace(rest)) return redactedExecutable;
        return redactedExecutable.TrimEnd() + " " + ArgsPlaceholder;
    }

    /// <summary>Masks a non-empty remote peer address; empty addresses stay empty.</summary>
    public static string RedactRemoteAddress(string? address) =>
        string.IsNullOrEmpty(address) ? "" : RemotePlaceholder;

    /// <summary>Error messages must never expose the raw user profile path.</summary>
    public static string RedactError(string? message) => RedactPath(message) ?? "";

    static string NormalizeHome(string? userProfile)
    {
        if (string.IsNullOrWhiteSpace(userProfile)) return "";
        string home = userProfile.Trim();
        while (home.Length > 1 && (home[^1] == '\\' || home[^1] == '/'))
            home = home[..^1];
        // Never replace a drive root ("C:") or a bare separator.
        if (home.Length <= 2) return "";
        return home;
    }

    static string ReplacePathToken(string text, string token, string replacement)
    {
        var builder = new StringBuilder(text.Length);
        int search = 0;
        while (search < text.Length)
        {
            int index = text.IndexOf(token, search, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                builder.Append(text, search, text.Length - search);
                break;
            }
            int after = index + token.Length;
            bool startBoundary = index == 0 || !IsPathNameChar(text[index - 1]);
            bool endBoundary = after >= text.Length || !IsPathNameChar(text[after]);
            builder.Append(text, search, index - search);
            if (startBoundary && endBoundary)
            {
                builder.Append(replacement);
            }
            else
            {
                builder.Append(text, index, token.Length);
            }
            search = after;
        }
        return builder.ToString();
    }

    static bool IsPathNameChar(char c) => char.IsLetterOrDigit(c) || c is '-' or '_' or '.';

    static int FindCommandEnd(string command)
    {
        int start = 0;
        while (start < command.Length && char.IsWhiteSpace(command[start])) start++;
        if (start >= command.Length) return 0;
        if (command[start] == '"')
        {
            int close = command.IndexOf('"', start + 1);
            return close < 0 ? command.Length : close + 1;
        }
        int whitespace = start;
        while (whitespace < command.Length && !char.IsWhiteSpace(command[whitespace])) whitespace++;
        if (whitespace >= command.Length) return command.Length;
        string firstToken = command[start..whitespace];
        foreach (string extension in s_commandExtensions)
        {
            if (firstToken.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return whitespace;
        }
        // Unquoted executable paths with spaces: stop at a known executable extension followed by whitespace/end.
        for (int i = start; i < command.Length; i++)
        {
            if (i > start && command[i] == '"') break;
            if (command[i] != '.') continue;
            foreach (string extension in s_commandExtensions)
            {
                if (i + extension.Length <= command.Length &&
                    string.Compare(command, i, extension, 0, extension.Length, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    int end = i + extension.Length;
                    if (end >= command.Length || char.IsWhiteSpace(command[end]))
                        return end;
                }
            }
        }
        return whitespace;
    }
}

public sealed class HistoryMetricsInfo
{
    public bool Available { get; init; }
    public long SampleCount { get; init; }
    public long? EarliestTimestampMs { get; init; }
    public long? LatestTimestampMs { get; init; }
    public string DirectoryPath { get; init; } = "";
    public int ShardCount { get; init; }
    public int ValidShardCount { get; init; }
    public int IgnoredFileCount { get; init; }
    public string Status { get; init; } = "empty";
    public string? Error { get; init; }
    public bool Truncated { get; init; }
}

public sealed record HistorySeriesPoint(long StartMs, long EndMs, double Avg, double Max, double Min, int Count);

public sealed class HistorySeriesResult
{
    public string Metric { get; init; } = "cpu";
    public string Unit { get; init; } = "percent";
    public long FromMs { get; init; }
    public long ToMs { get; init; }
    public int Buckets { get; init; }
    public double BucketMs { get; init; }
    public long SampleCount { get; init; }
    public double? Avg { get; init; }
    public double? Max { get; init; }
    public double? Min { get; init; }
    public List<HistorySeriesPoint> Points { get; init; } = [];
    public bool Truncated { get; init; }
    public bool Available => SampleCount > 0;
}

public sealed record HistoryEventInfo(
    string Metric,
    long StartMs,
    long EndMs,
    long DurationMs,
    double Peak,
    long PeakTimestampMs,
    int Samples,
    double Threshold);

public sealed class HistoryEventsResult
{
    public long FromMs { get; init; }
    public long ToMs { get; init; }
    public Dictionary<string, double> Thresholds { get; init; } = new(StringComparer.Ordinal);
    public int Limit { get; init; }
    public long TotalEvents { get; init; }
    public long SampleCount { get; init; }
    public bool Truncated { get; init; }
    public bool Available => SampleCount > 0;
    public List<HistoryEventInfo> Events { get; init; } = [];
}

public sealed class HistoryMomentResult
{
    public bool Found { get; init; }
    public long RequestedTimestampMs { get; init; }
    public long ToleranceMs { get; init; }
    public long? SampleTimestampMs { get; init; }
    public long? DeltaMs { get; init; }
    public HistorySample? Sample { get; init; }
}

/// <summary>
/// Read-only reader for the AWAMH1 day-sharded history journal. It never writes, never takes a write lock
/// (opens shards with FileShare.ReadWrite|Delete) and tolerates missing directories, empty files and truncated tails.
/// </summary>
public sealed class McpHistoryReader
{
    public const string DirectoryEnvVariable = "AWAM_HISTORY_DIR";
    public const int MaxRangeDays = 90;
    public const int MaxSeriesPoints = 200;
    public const int DefaultSeriesPoints = 60;
    public const int MaxEventLimit = 100;
    public const int DefaultEventLimit = 20;
    public const int MaxCandidateEvents = 1000;
    public const int MaxScannedRecords = 4_000_000;
    public const int MaxShardFiles = 400;
    public const int DefaultToleranceMs = 5000;
    public const int MaxToleranceMs = 3_600_000;
    public const long MaxTimestampMs = 253402300799999; // 9999-12-31T23:59:59.999Z
    const long DayMs = 86_400_000;
    const long MaxEventGapMs = 60_000;

    static readonly byte[] s_magic = [(byte)'A', (byte)'W', (byte)'A', (byte)'M', (byte)'H', (byte)'1', 0, 0];

    public static IReadOnlyList<string> Metrics { get; } = ["cpu", "memory", "disk", "net", "gpu", "netRecv", "netSend"];

    public static IReadOnlyList<KeyValuePair<string, double>> DefaultEventThresholds { get; } =
    [
        new("cpu", 80),
        new("memory", 85),
        new("gpu", 80),
        new("disk", 50),
        new("net", 50),
    ];

    public McpHistoryReader(string? directory = null)
    {
        DirectoryPath = ResolveDirectory(directory);
    }

    public string DirectoryPath { get; }

    public static string ResolveDirectory(string? overrideDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(overrideDirectory)) return Path.GetFullPath(overrideDirectory.Trim());
        string? environment = Environment.GetEnvironmentVariable(DirectoryEnvVariable);
        if (!string.IsNullOrWhiteSpace(environment)) return Path.GetFullPath(environment.Trim());
        return HistoryJournal.DefaultDirectory;
    }

    public static string FormatTimestampIso(long timestampMs) =>
        DateTimeOffset.FromUnixTimeMilliseconds(timestampMs).UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

    public static string MetricUnit(string metric) => metric switch
    {
        "cpu" or "memory" or "gpu" => "percent",
        _ => "MiB/s",
    };

    public static double ReadMetric(in HistorySample sample, string metric) => metric switch
    {
        "cpu" => sample.Cpu,
        "memory" => sample.Memory,
        "disk" => sample.Disk,
        "net" => sample.Net,
        "gpu" => sample.Gpu,
        "netRecv" => sample.NetRecv,
        "netSend" => sample.NetSend,
        _ => 0,
    };

    public static bool TryNormalizeMetric(string? input, out string metric, out string? error)
    {
        error = null;
        string raw = string.IsNullOrWhiteSpace(input) ? "" : input.Trim().ToLowerInvariant();
        switch (raw)
        {
            case "cpu": metric = "cpu"; return true;
            case "memory": metric = "memory"; return true;
            case "disk": metric = "disk"; return true;
            case "net": metric = "net"; return true;
            case "gpu": metric = "gpu"; return true;
            case "netrecv": metric = "netRecv"; return true;
            case "netsend": metric = "netSend"; return true;
            default:
                metric = "cpu";
                error = "Unknown metric. Valid metrics: cpu, memory, disk, net, gpu, netRecv, netSend.";
                return false;
        }
    }

    public static bool TryParseTimeArg(JsonElement args, string name, out long? value, out string? error)
    {
        value = null;
        error = null;
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
            return true;
        if (element.ValueKind == JsonValueKind.Number)
        {
            if (!element.TryGetInt64(out long ms) || ms < 0 || ms > MaxTimestampMs)
            {
                error = name + " must be Unix milliseconds (integer) between 0 and " + MaxTimestampMs.ToString(CultureInfo.InvariantCulture) + ", or an ISO 8601 timestamp string.";
                return false;
            }
            value = ms;
            return true;
        }
        if (element.ValueKind == JsonValueKind.String)
        {
            string? text = element.GetString();
            if (string.IsNullOrWhiteSpace(text) || (!text.Contains('-') && !text.Contains('T') && !text.Contains('t')) ||
                !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal | DateTimeStyles.AllowWhiteSpaces, out var parsed))
            {
                error = name + " must be an ISO 8601 timestamp string or Unix milliseconds integer.";
                return false;
            }
            long ms = parsed.ToUnixTimeMilliseconds();
            if (ms < 0 || ms > MaxTimestampMs)
            {
                error = name + " is outside the supported timestamp range.";
                return false;
            }
            value = ms;
            return true;
        }
        error = name + " must be an ISO 8601 timestamp string or Unix milliseconds integer.";
        return false;
    }

    public static bool TryParseOptionalIntArg(JsonElement args, string name, int defaultValue, int min, int max, out int value, out string? error)
    {
        value = defaultValue;
        error = null;
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
            return true;
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out value) || value < min || value > max)
        {
            value = defaultValue;
            error = name + " must be an integer between " + min.ToString(CultureInfo.InvariantCulture) + " and " + max.ToString(CultureInfo.InvariantCulture) + ".";
            return false;
        }
        return true;
    }

    public static bool TryParseStringArg(JsonElement args, string name, out string? value, out string? error)
    {
        value = null;
        error = null;
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
            return true;
        if (element.ValueKind != JsonValueKind.String)
        {
            error = name + " must be a string.";
            return false;
        }
        value = element.GetString();
        return true;
    }

    public static bool TryParseThresholds(JsonElement args, out Dictionary<string, double> thresholds, out string? error)
    {
        thresholds = new Dictionary<string, double>(StringComparer.Ordinal);
        error = null;
        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("thresholds", out var element) && element.ValueKind != JsonValueKind.Null)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                error = "thresholds must be an object mapping metric names to numeric thresholds.";
                return false;
            }
            foreach (var property in element.EnumerateObject())
            {
                if (!TryNormalizeMetric(property.Name, out string metric, out _))
                {
                    error = "Unknown metric in thresholds. Valid metrics: cpu, memory, disk, net, gpu, netRecv, netSend.";
                    return false;
                }
                if (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetDouble(out double threshold) ||
                    !double.IsFinite(threshold) || threshold < 0)
                {
                    error = "Threshold values must be finite non-negative numbers.";
                    return false;
                }
                if (metric is "cpu" or "memory" or "gpu" && threshold > 100)
                {
                    error = "Percent thresholds for cpu, memory and gpu must be between 0 and 100.";
                    return false;
                }
                if (thresholds.ContainsKey(metric))
                {
                    error = "Duplicate metric in thresholds.";
                    return false;
                }
                thresholds[metric] = threshold;
            }
            if (thresholds.Count == 0)
            {
                error = "thresholds must contain at least one metric.";
                return false;
            }
        }
        else
        {
            foreach (var pair in DefaultEventThresholds)
                thresholds[pair.Key] = pair.Value;
        }
        return true;
    }

    public bool TryResolveRange(long? fromArg, long? toArg, out long fromMs, out long toMs, out string? error)
    {
        fromMs = 0;
        toMs = 0;
        error = null;
        if (fromArg is null && toArg is null)
        {
            if (TryGetLatestTimestamp(out long latest))
            {
                toMs = latest;
                fromMs = Math.Max(0, latest - DayMs);
            }
            else
            {
                toMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                fromMs = Math.Max(0, toMs - DayMs);
            }
        }
        else if (fromArg is null)
        {
            toMs = toArg!.Value;
            fromMs = Math.Max(0, toMs - DayMs);
        }
        else if (toArg is null)
        {
            fromMs = fromArg.Value;
            toMs = TryGetLatestTimestamp(out long latest) && latest >= fromMs ? latest : fromMs;
        }
        else
        {
            fromMs = fromArg.Value;
            toMs = toArg.Value;
        }
        if (toMs < fromMs)
        {
            error = "from must be less than or equal to to.";
            return false;
        }
        if (toMs - fromMs > MaxRangeDays * DayMs)
        {
            error = "Time range exceeds the maximum of " + MaxRangeDays.ToString(CultureInfo.InvariantCulture) + " days.";
            return false;
        }
        return true;
    }

    public bool TryGetLatestTimestamp(out long timestampMs)
    {
        timestampMs = 0;
        var shards = LoadShards(out _, out _, out _);
        if (shards.Count == 0) return false;
        int scanned = 0;
        long best = 0;
        bool found = false;
        for (int i = shards.Count - 1; i >= 0; i--)
        {
            bool anyInShard = false;
            ScanShards(new[] { shards[i] }, long.MinValue, long.MaxValue, sample =>
            {
                anyInShard = true;
                if (!found || sample.TimestampMs > best)
                {
                    best = sample.TimestampMs;
                    found = true;
                }
            }, ref scanned, out bool truncated, out _, out _, out _);
            if (anyInShard)
            {
                timestampMs = best;
                return true;
            }
            if (truncated) break;
        }
        return found;
    }

    public HistoryMetricsInfo GetMetrics()
    {
        var shards = LoadShards(out int ignoredDateFiles, out bool directoryExists, out string? directoryError);
        if (directoryError is not null)
        {
            return new HistoryMetricsInfo
            {
                Available = false,
                SampleCount = 0,
                DirectoryPath = DirectoryPath,
                ShardCount = shards.Count,
                IgnoredFileCount = ignoredDateFiles,
                Status = "unreadable",
                Error = directoryError,
            };
        }
        int scanned = 0;
        int validShards;
        int invalidShards;
        int readErrors;
        long count = 0;
        long earliest = long.MaxValue;
        long latest = long.MinValue;
        ScanShards(shards, long.MinValue, long.MaxValue, sample =>
        {
            count++;
            if (sample.TimestampMs < earliest) earliest = sample.TimestampMs;
            if (sample.TimestampMs > latest) latest = sample.TimestampMs;
        }, ref scanned, out bool truncated, out validShards, out invalidShards, out readErrors);
        bool available = count > 0;
        string status = available ? "ok" : (!directoryExists ? "missing" : (readErrors > 0 && validShards == 0 ? "unreadable" : "empty"));
        return new HistoryMetricsInfo
        {
            Available = available,
            SampleCount = count,
            EarliestTimestampMs = available ? earliest : null,
            LatestTimestampMs = available ? latest : null,
            DirectoryPath = DirectoryPath,
            ShardCount = shards.Count,
            ValidShardCount = validShards,
            IgnoredFileCount = ignoredDateFiles + invalidShards,
            Status = status,
            Error = readErrors > 0 ? "One or more history shards could not be read." : null,
            Truncated = truncated,
        };
    }

    public bool TryGetSeries(string metric, long? fromArg, long? toArg, int points,
        out HistorySeriesResult? result, out string? error)
    {
        result = null;
        error = null;
        if (points < 1 || points > MaxSeriesPoints)
        {
            error = "points must be an integer between 1 and " + MaxSeriesPoints.ToString(CultureInfo.InvariantCulture) + ".";
            return false;
        }
        if (!TryResolveRange(fromArg, toArg, out long fromMs, out long toMs, out error)) return false;
        long rangeMs = toMs - fromMs;
        double bucketMs = rangeMs <= 0 ? 0 : (double)rangeMs / points;
        int[] counts = new int[points];
        double[] sums = new double[points];
        double[] maxes = new double[points];
        double[] mins = new double[points];
        Array.Fill(maxes, double.NegativeInfinity);
        Array.Fill(mins, double.PositiveInfinity);
        long totalCount = 0;
        double totalSum = 0;
        double totalMax = double.NegativeInfinity;
        double totalMin = double.PositiveInfinity;
        var shards = SelectShards(fromMs, toMs);
        int scanned = 0;
        ScanShards(shards, fromMs, toMs, sample =>
        {
            double value = ReadMetric(sample, metric);
            int bucket = rangeMs <= 0 ? 0 : (int)((sample.TimestampMs - fromMs) * points / rangeMs);
            if (bucket < 0) bucket = 0;
            else if (bucket >= points) bucket = points - 1;
            counts[bucket]++;
            sums[bucket] += value;
            if (value > maxes[bucket]) maxes[bucket] = value;
            if (value < mins[bucket]) mins[bucket] = value;
            totalCount++;
            totalSum += value;
            if (value > totalMax) totalMax = value;
            if (value < totalMin) totalMin = value;
        }, ref scanned, out bool truncated, out _, out _, out _);
        var series = new List<HistorySeriesPoint>(points);
        for (int b = 0; b < points; b++)
        {
            if (counts[b] == 0) continue;
            long start = fromMs + rangeMs * b / points;
            long end = b == points - 1 ? toMs : fromMs + rangeMs * (b + 1) / points;
            if (end < start) end = start;
            series.Add(new HistorySeriesPoint(
                start,
                end,
                Round3(sums[b] / counts[b]),
                Round3(maxes[b]),
                Round3(mins[b]),
                counts[b]));
        }
        result = new HistorySeriesResult
        {
            Metric = metric,
            Unit = MetricUnit(metric),
            FromMs = fromMs,
            ToMs = toMs,
            Buckets = points,
            BucketMs = bucketMs,
            SampleCount = totalCount,
            Avg = totalCount > 0 ? Round3(totalSum / totalCount) : null,
            Max = totalCount > 0 ? Round3(totalMax) : null,
            Min = totalCount > 0 ? Round3(totalMin) : null,
            Points = series,
            Truncated = truncated,
        };
        return true;
    }

    public bool TryFindEvents(long? fromArg, long? toArg, IReadOnlyDictionary<string, double> thresholds, int limit,
        out HistoryEventsResult? result, out string? error)
    {
        result = null;
        error = null;
        if (limit < 1 || limit > MaxEventLimit)
        {
            error = "limit must be an integer between 1 and " + MaxEventLimit.ToString(CultureInfo.InvariantCulture) + ".";
            return false;
        }
        if (thresholds is null || thresholds.Count == 0)
        {
            error = "thresholds must contain at least one metric.";
            return false;
        }
        if (!TryResolveRange(fromArg, toArg, out long fromMs, out long toMs, out error)) return false;
        var active = new Dictionary<string, EventRun>(StringComparer.Ordinal);
        var candidates = new List<HistoryEventInfo>();
        long detectedEvents = 0;
        long sampleCount = 0;
        bool candidateTruncated = false;

        void Finish(EventRun run)
        {
            detectedEvents++;
            if (candidates.Count < MaxCandidateEvents) candidates.Add(run.ToEvent());
            else candidateTruncated = true;
        }

        var shards = SelectShards(fromMs, toMs);
        int scanned = 0;
        ScanShards(shards, fromMs, toMs, sample =>
        {
            sampleCount++;
            foreach (var pair in thresholds)
            {
                string metric = pair.Key;
                double threshold = pair.Value;
                double value = ReadMetric(sample, metric);
                if (value >= threshold)
                {
                    if (!active.TryGetValue(metric, out var run) || sample.TimestampMs - run.EndMs > MaxEventGapMs)
                    {
                        if (run is not null) Finish(run);
                        run = new EventRun(metric, threshold, sample.TimestampMs, value);
                        active[metric] = run;
                    }
                    else
                    {
                        run.Add(sample.TimestampMs, value);
                    }
                }
                else if (active.TryGetValue(metric, out var open))
                {
                    active.Remove(metric);
                    Finish(open);
                }
            }
        }, ref scanned, out bool scanTruncated, out _, out _, out _);
        foreach (var run in active.Values) Finish(run);

        var selected = new List<HistoryEventInfo>(candidates);
        selected.Sort((a, b) =>
        {
            int compare = b.Peak.CompareTo(a.Peak);
            if (compare != 0) return compare;
            compare = a.StartMs.CompareTo(b.StartMs);
            return compare != 0 ? compare : string.CompareOrdinal(a.Metric, b.Metric);
        });
        if (selected.Count > limit) selected.RemoveRange(limit, selected.Count - limit);
        selected.Sort((a, b) =>
        {
            int compare = a.StartMs.CompareTo(b.StartMs);
            return compare != 0 ? compare : string.CompareOrdinal(a.Metric, b.Metric);
        });

        var thresholdCopy = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var pair in thresholds) thresholdCopy[pair.Key] = pair.Value;
        result = new HistoryEventsResult
        {
            FromMs = fromMs,
            ToMs = toMs,
            Thresholds = thresholdCopy,
            Limit = limit,
            TotalEvents = detectedEvents,
            SampleCount = sampleCount,
            Truncated = scanTruncated || candidateTruncated,
            Events = selected,
        };
        return true;
    }

    public HistoryMomentResult GetMoment(long timestampMs, long toleranceMs)
    {
        long safeTolerance = Math.Clamp(toleranceMs, 0, MaxToleranceMs);
        long fromMs = Math.Max(0, timestampMs - safeTolerance);
        long toMs = Math.Min(MaxTimestampMs, timestampMs + safeTolerance);
        var shards = SelectShards(fromMs, toMs);
        HistorySample? best = null;
        long bestDelta = long.MaxValue;
        int scanned = 0;
        ScanShards(shards, fromMs, toMs, sample =>
        {
            long delta = Math.Abs(sample.TimestampMs - timestampMs);
            if (delta > safeTolerance) return;
            if (!best.HasValue || delta < bestDelta ||
                (delta == bestDelta && sample.TimestampMs < best.Value.TimestampMs))
            {
                best = sample;
                bestDelta = delta;
            }
        }, ref scanned, out _, out _, out _, out _);
        if (best is not { } found)
        {
            return new HistoryMomentResult
            {
                Found = false,
                RequestedTimestampMs = timestampMs,
                ToleranceMs = safeTolerance,
            };
        }
        return new HistoryMomentResult
        {
            Found = true,
            RequestedTimestampMs = timestampMs,
            ToleranceMs = safeTolerance,
            SampleTimestampMs = found.TimestampMs,
            DeltaMs = found.TimestampMs - timestampMs,
            Sample = found,
        };
    }

    List<ShardInfo> SelectShards(long fromMs, long toMs)
    {
        var all = LoadShards(out _, out _, out _);
        DateOnly fromDay = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(Math.Clamp(fromMs, 0, MaxTimestampMs)).UtcDateTime);
        DateOnly toDay = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(Math.Clamp(toMs, 0, MaxTimestampMs)).UtcDateTime);
        var selected = new List<ShardInfo>(all.Count);
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Day >= fromDay && all[i].Day <= toDay) selected.Add(all[i]);
        }
        return selected;
    }

    List<ShardInfo> LoadShards(out int ignoredFiles, out bool directoryExists, out string? error)
    {
        ignoredFiles = 0;
        directoryExists = false;
        error = null;
        var shards = new List<ShardInfo>();
        try
        {
            if (!Directory.Exists(DirectoryPath)) return shards;
            directoryExists = true;
            string[] files = Directory.GetFiles(DirectoryPath, "history-*.bin");
            foreach (string file in files)
            {
                if (!TryParseShardDay(Path.GetFileNameWithoutExtension(file), out var day))
                {
                    ignoredFiles++;
                    continue;
                }
                shards.Add(new ShardInfo(file, day));
            }
            shards.Sort(static (a, b) =>
            {
                int compare = a.Day.CompareTo(b.Day);
                return compare != 0 ? compare : string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
            });
            if (shards.Count > MaxShardFiles)
            {
                ignoredFiles += shards.Count - MaxShardFiles;
                shards.RemoveRange(0, shards.Count - MaxShardFiles);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            error = "Unable to read history directory (" + ex.GetType().Name + ").";
            shards.Clear();
        }
        return shards;
    }

    void ScanShards(IReadOnlyList<ShardInfo> shards, long fromMs, long toMs, Action<HistorySample> visitor,
        ref int scanned, out bool truncated, out int validShardCount, out int invalidShardCount, out int readErrorCount)
    {
        truncated = false;
        validShardCount = 0;
        invalidShardCount = 0;
        readErrorCount = 0;
        byte[] header = new byte[8];
        byte[] buffer = new byte[HistoryJournal.RecordSize * 1024];
        for (int s = 0; s < shards.Count && !truncated; s++)
        {
            try
            {
                using var stream = new FileStream(shards[s].Path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.SequentialScan);
                long limit = stream.Length;
                if (limit < header.Length)
                {
                    invalidShardCount++;
                    continue;
                }
                int headerRead = 0;
                while (headerRead < header.Length)
                {
                    int n = stream.Read(header, headerRead, header.Length - headerRead);
                    if (n <= 0) break;
                    headerRead += n;
                }
                if (headerRead < header.Length || !header.AsSpan().SequenceEqual(s_magic))
                {
                    invalidShardCount++;
                    continue;
                }
                validShardCount++;
                long remaining = limit - header.Length;
                int leftover = 0;
                while (remaining > 0 && !truncated)
                {
                    int want = (int)Math.Min(buffer.Length - leftover, remaining);
                    if (want <= 0) break;
                    int read = stream.Read(buffer, leftover, want);
                    if (read <= 0) break;
                    remaining -= read;
                    int total = leftover + read;
                    int records = total / HistoryJournal.RecordSize;
                    for (int r = 0; r < records; r++)
                    {
                        scanned++;
                        if (scanned > MaxScannedRecords)
                        {
                            truncated = true;
                            break;
                        }
                        int offset = r * HistoryJournal.RecordSize;
                        long timestamp = BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(offset, 8));
                        if (timestamp < fromMs || timestamp > toMs) continue;
                        if (!TryDecode(buffer.AsSpan(offset, HistoryJournal.RecordSize), out var sample)) continue;
                        visitor(sample);
                    }
                    if (truncated) break;
                    int consumed = records * HistoryJournal.RecordSize;
                    leftover = total - consumed;
                    if (leftover > 0) Buffer.BlockCopy(buffer, consumed, buffer, 0, leftover);
                }
            }
            catch (FileNotFoundException)
            {
                invalidShardCount++;
            }
            catch (DirectoryNotFoundException)
            {
                invalidShardCount++;
            }
            catch (IOException)
            {
                readErrorCount++;
            }
            catch (UnauthorizedAccessException)
            {
                readErrorCount++;
            }
        }
    }

    static bool TryDecode(ReadOnlySpan<byte> source, out HistorySample sample)
    {
        long timestamp = BinaryPrimitives.ReadInt64LittleEndian(source[..8]);
        float cpu = BinaryPrimitives.ReadSingleLittleEndian(source.Slice(8, 4));
        float memory = BinaryPrimitives.ReadSingleLittleEndian(source.Slice(12, 4));
        float disk = BinaryPrimitives.ReadSingleLittleEndian(source.Slice(16, 4));
        float net = BinaryPrimitives.ReadSingleLittleEndian(source.Slice(20, 4));
        float gpu = BinaryPrimitives.ReadSingleLittleEndian(source.Slice(24, 4));
        float netRecv = BinaryPrimitives.ReadSingleLittleEndian(source.Slice(28, 4));
        float netSend = BinaryPrimitives.ReadSingleLittleEndian(source.Slice(32, 4));
        if (timestamp < 0 || timestamp > MaxTimestampMs ||
            !float.IsFinite(cpu) || !float.IsFinite(memory) || !float.IsFinite(disk) ||
            !float.IsFinite(net) || !float.IsFinite(gpu) || !float.IsFinite(netRecv) || !float.IsFinite(netSend))
        {
            sample = default;
            return false;
        }
        sample = new HistorySample(timestamp, cpu, memory, disk, net, gpu, netRecv, netSend);
        return true;
    }

    static bool TryParseShardDay(string stem, out DateOnly day)
    {
        day = default;
        const string prefix = "history-";
        if (!stem.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        string date = stem[prefix.Length..];
        if (date.Length != 8) return false;
        if (!DateTime.TryParseExact(date, "yyyyMMdd", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
            return false;
        day = DateOnly.FromDateTime(parsed);
        return true;
    }

    public static double Round3(double value) => Math.Round(value, 3, MidpointRounding.AwayFromZero);

    readonly record struct ShardInfo(string Path, DateOnly Day);

    sealed class EventRun
    {
        public EventRun(string metric, double threshold, long startMs, double value)
        {
            Metric = metric;
            Threshold = threshold;
            StartMs = startMs;
            EndMs = startMs;
            PeakTimestampMs = startMs;
            Peak = value;
            Samples = 1;
        }

        public string Metric { get; }
        public double Threshold { get; }
        public long StartMs { get; }
        public long EndMs { get; private set; }
        public long PeakTimestampMs { get; private set; }
        public double Peak { get; private set; }
        public int Samples { get; private set; }

        public void Add(long timestampMs, double value)
        {
            EndMs = timestampMs;
            Samples++;
            if (value > Peak)
            {
                Peak = value;
                PeakTimestampMs = timestampMs;
            }
        }

        public HistoryEventInfo ToEvent() =>
            new(Metric, StartMs, EndMs, EndMs - StartMs, Peak, PeakTimestampMs, Samples, Threshold);
    }
}
