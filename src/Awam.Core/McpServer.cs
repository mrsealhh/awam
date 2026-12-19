using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;

namespace Awam.Core;

/// <summary>
/// Local read-only MCP (Model Context Protocol) server over newline-delimited JSON-RPC on stdio.
/// It is only started by the explicit `--mcp` command-line flag: no listening socket, no persistence,
/// and only read-only inspection tools are exposed.
/// </summary>
public sealed class McpServer
{
    const double DefaultSnapshotTtlMs = 1500;

    readonly string _version;
    readonly McpHistoryReader _history;
    readonly TimeSpan _snapshotTtl;
    readonly Func<IMonitorSampler>? _samplerFactory;
    readonly Func<long> _tickProvider;
    readonly object _sampleGate = new();
    readonly object _hardwareGate = new();
    IMonitorSampler? _sampler;
    MonitorSnapshot? _lastSnapshot;
    long _lastSnapshotTick;
    HardwareInfo? _hardware;

    public McpServer(string version) : this(version, null, null, null, null) { }

    public McpServer(string version, string? historyDirectory) : this(version, null, null, historyDirectory, null) { }

    internal McpServer(string version, Func<IMonitorSampler>? samplerFactory, TimeSpan? snapshotTtl,
        string? historyDirectory = null, Func<long>? tickProvider = null)
    {
        _version = string.IsNullOrWhiteSpace(version) ? "0.0.0" : version;
        _samplerFactory = samplerFactory;
        double ttlMs = snapshotTtl?.TotalMilliseconds ?? DefaultSnapshotTtlMs;
        if (!(ttlMs >= 0)) ttlMs = DefaultSnapshotTtlMs;
        _snapshotTtl = TimeSpan.FromMilliseconds(ttlMs);
        _tickProvider = tickProvider ?? (() => Environment.TickCount64);
        _history = new McpHistoryReader(historyDirectory);
    }

    static readonly JsonWriterOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Indented = false,
        SkipValidation = true,
    };

    public static int RunStandardIo(string version)
    {
        try
        {
            using var input = Console.OpenStandardInput();
            using var output = Console.OpenStandardOutput();
            using var reader = new StreamReader(input, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false, bufferSize: 8192, leaveOpen: true);
            using var writer = new StreamWriter(output, new UTF8Encoding(false), 8192, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
            new McpServer(version).Serve(reader, writer);
            return 0;
        }
        catch (Exception ex)
        {
            try { Console.Error.WriteLine("[awam mcp] " + ex.Message); } catch { }
            return 1;
        }
    }

    public void Serve(TextReader reader, TextWriter writer)
    {
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            string? response = HandleLine(line);
            if (response is null) continue;
            writer.WriteLine(response);
            writer.Flush();
        }
    }

    /// <summary>Handles one JSON-RPC line. Returns null for notifications.</summary>
    public string? HandleLine(string line)
    {
        JsonDocument document;
        try { document = JsonDocument.Parse(line); }
        catch
        {
            return ErrorEnvelope(null, -32700, "Parse error");
        }
        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return ErrorEnvelope(null, -32600, "Invalid Request");
            bool hasId = root.TryGetProperty("id", out var id);
            if (!root.TryGetProperty("method", out var methodElement) || methodElement.ValueKind != JsonValueKind.String)
                return hasId ? ErrorEnvelope(id, -32600, "Invalid Request") : null;
            string method = methodElement.GetString() ?? "";
            bool hasParams = root.TryGetProperty("params", out var parameters) && parameters.ValueKind == JsonValueKind.Object;
            if (!hasId)
            {
                // Notifications (including notifications/initialized) never receive a response.
                return null;
            }
            try
            {
                return method switch
                {
                    "initialize" => InitializeResult(id, hasParams ? parameters : default),
                    "ping" => ResultEnvelope(id, w => { w.WriteStartObject(); w.WriteEndObject(); }),
                    "tools/list" => ResultEnvelope(id, WriteToolsList),
                    "tools/call" => CallToolEnvelope(id, hasParams ? parameters : default),
                    "resources/list" => ResultEnvelope(id, w =>
                    {
                        w.WriteStartObject();
                        w.WritePropertyName("resources");
                        w.WriteStartArray();
                        w.WriteEndArray();
                        w.WriteEndObject();
                    }),
                    "prompts/list" => ResultEnvelope(id, w =>
                    {
                        w.WriteStartObject();
                        w.WritePropertyName("prompts");
                        w.WriteStartArray();
                        w.WriteEndArray();
                        w.WriteEndObject();
                    }),
                    _ => ErrorEnvelope(id, -32601, "Method not found: " + method),
                };
            }
            catch (Exception ex)
            {
                return ErrorEnvelope(id, -32603, "Internal error: " + McpPrivacy.RedactError(ex.Message));
            }
        }
    }

    string InitializeResult(JsonElement id, JsonElement parameters)
    {
        string protocol = "2024-11-05";
        if (parameters.ValueKind == JsonValueKind.Object &&
            parameters.TryGetProperty("protocolVersion", out var requested) && requested.ValueKind == JsonValueKind.String)
        {
            string value = requested.GetString() ?? "";
            if (value is "2024-11-05" or "2025-03-26" or "2025-06-18") protocol = value;
        }
        return ResultEnvelope(id, w =>
        {
            w.WriteStartObject();
            w.WriteString("protocolVersion", protocol);
            w.WritePropertyName("capabilities");
            w.WriteStartObject();
            w.WritePropertyName("tools");
            w.WriteStartObject();
            w.WriteBoolean("listChanged", false);
            w.WriteEndObject();
            w.WriteEndObject();
            w.WritePropertyName("serverInfo");
            w.WriteStartObject();
            w.WriteString("name", "awam");
            w.WriteString("version", _version);
            w.WriteEndObject();
            w.WriteString("instructions", "Awam local read-only inspection tools (live system, services, startup, connections, files and persisted system history). Start explicitly with --mcp; no tool can modify processes, services, startup items or files. Sensitive values are redacted by default; pass includeSensitive:true for raw values.");
            w.WriteEndObject();
        });
    }

    void WriteToolsList(Utf8JsonWriter w)
    {
        w.WriteStartObject();
        w.WritePropertyName("tools");
        w.WriteStartArray();
        WriteTool(w, "list_processes", "List processes from a live system sample with CPU, memory, thread, handle and GPU metrics. Sensitive values are redacted by default; pass includeSensitive:true for raw output.",
            schema =>
            {
                Prop(schema, "filter", "string", "Case-insensitive substring of image or friendly name (or PID).");
                Prop(schema, "limit", "integer", "Maximum rows (1-500, default 50).");
                Prop(schema, "sort", "string", "Sort order: cpu (default), memory, name or pid.");
                PropBool(schema, "includeSensitive", "Return raw sensitive values instead of redacted values (default false).");
            });
        WriteTool(w, "get_process", "Get current metrics and executable path for one PID. The path is redacted (%USERPROFILE%) by default; pass includeSensitive:true for the raw path.",
            schema =>
            {
                Prop(schema, "pid", "integer", "Process ID.");
                PropBool(schema, "includeSensitive", "Return the raw executable path instead of redacting the user profile (default false).");
            }, required: ["pid"]);
        WriteTool(w, "system_summary", "Get one live system summary: CPU, memory, disk, network, GPU and device arrays.",
            _ => { });
        WriteTool(w, "get_hardware", "Get local hardware inventory: CPU, memory, GPUs, disks and network adapters. machineName and userName are redacted by default; pass includeSensitive:true for raw values.",
            schema => PropBool(schema, "includeSensitive", "Return raw machineName/userName instead of <redacted> (default false)."));
        WriteTool(w, "list_services", "List Windows services (read-only) with state, start type, PID and recovery preset. User profile paths in binaryPath are redacted by default.",
            schema =>
            {
                Prop(schema, "filter", "string", "Case-insensitive substring of service name, display name or description.");
                Prop(schema, "state", "string", "Filter: all (default), running or stopped.");
                PropBool(schema, "includeSensitive", "Return raw binaryPath values instead of redacting the user profile (default false).");
            });
        WriteTool(w, "list_startup", "List startup items: Run keys, startup folders, packaged tasks and non-system Scheduled Tasks (read-only). By default command arguments are replaced with <args>, and user profile paths in location, command and targetPath are replaced with %USERPROFILE%.",
            schema =>
            {
                Prop(schema, "filter", "string", "Case-insensitive substring of name, command or location.");
                PropBool(schema, "includeSensitive", "Return raw commands and locations instead of redacted values (default false).");
            });
        WriteTool(w, "list_connections", "List visible TCP/UDP endpoints (read-only). Remote peer addresses are replaced with <remote> by default; local addresses, ports, state and process names are preserved. Pass includeSensitive:true for raw remote addresses.",
            schema =>
            {
                Prop(schema, "filter", "string", "Case-insensitive substring of protocol, address, port, state or process name.");
                Prop(schema, "pid", "integer", "Only endpoints owned by this PID.");
                Prop(schema, "limit", "integer", "Maximum rows (1-1000, default 200).");
                PropBool(schema, "includeSensitive", "Return raw remoteAddress values instead of <remote> (default false).");
            });
        WriteTool(w, "find_file_holders", "Find processes holding a file or folder using Restart Manager plus handle scan (read-only). User profile paths in applicationPath are redacted by default.",
            schema =>
            {
                Prop(schema, "path", "string", "Full file or folder path.");
                PropBool(schema, "includeSensitive", "Return raw applicationPath values instead of redacting the user profile (default false).");
            }, required: ["path"]);
        WriteTool(w, "list_history_metrics", "List persisted history metrics, earliest/latest UTC timestamps, sample count and AWAMH1 journal data-source status (read-only).",
            _ => { });
        WriteTool(w, "get_history_series", "Query aggregated persisted system history for one metric. cpu/memory/gpu are percent; disk/net/netRecv/netSend are MiB/s. from/to accept ISO 8601 or Unix milliseconds; the default range is the last 24h ending at the latest available sample.",
            schema =>
            {
                Prop(schema, "metric", "string", "Metric name: cpu, memory, disk, net, gpu, netRecv or netSend (default cpu).");
                PropTime(schema, "from", "Start time (inclusive) as an ISO 8601 string or Unix milliseconds integer.");
                PropTime(schema, "to", "End time (inclusive) as an ISO 8601 string or Unix milliseconds integer.");
                Prop(schema, "points", "integer", "Maximum aggregated points/buckets (1-200, default 60).");
            });
        WriteTool(w, "find_history_events", "Find high-load periods in persisted history at or above per-metric thresholds. Default thresholds when omitted: cpu>=80%, memory>=85%, gpu>=80%, disk>=50 MiB/s, net>=50 MiB/s. When thresholds is provided, only the listed metrics are checked. Default range is the last 24h ending at the latest available sample.",
            schema =>
            {
                PropTime(schema, "from", "Start time (inclusive) as an ISO 8601 string or Unix milliseconds integer.");
                PropTime(schema, "to", "End time (inclusive) as an ISO 8601 string or Unix milliseconds integer.");
                PropThresholds(schema, "thresholds", "Optional object mapping metric names (cpu, memory, disk, net, gpu, netRecv, netSend) to numeric thresholds.");
                Prop(schema, "limit", "integer", "Maximum events returned (1-100, default 20), selected by highest peak then returned chronologically.");
            });
        WriteTool(w, "get_history_moment", "Get the persisted system metrics sample closest to a timestamp within tolerance (default +/-5s).",
            schema =>
            {
                PropTime(schema, "time", "Target time as an ISO 8601 string or Unix milliseconds integer.");
                Prop(schema, "toleranceMs", "integer", "Maximum distance from time in milliseconds (0-3600000, default 5000).");
            }, required: ["time"]);
        WriteTool(w, "get_history_processes", "Report per-process history availability. Awam persists only system-level history and never fabricates per-process history.",
            _ => { });
        w.WriteEndArray();
        w.WriteEndObject();
    }

    static void WriteTool(Utf8JsonWriter w, string name, string description, Action<Utf8JsonWriter> properties, string[]? required = null)
    {
        w.WriteStartObject();
        w.WriteString("name", name);
        w.WriteString("description", description);
        w.WritePropertyName("inputSchema");
        w.WriteStartObject();
        w.WriteString("type", "object");
        w.WritePropertyName("properties");
        w.WriteStartObject();
        properties(w);
        w.WriteEndObject();
        if (required is { Length: > 0 })
        {
            w.WritePropertyName("required");
            w.WriteStartArray();
            foreach (string key in required) w.WriteStringValue(key);
            w.WriteEndArray();
        }
        w.WriteBoolean("additionalProperties", false);
        w.WriteEndObject();
        w.WriteEndObject();
    }

    static void Prop(Utf8JsonWriter w, string name, string type, string description)
    {
        w.WritePropertyName(name);
        w.WriteStartObject();
        w.WriteString("type", type);
        w.WriteString("description", description);
        w.WriteEndObject();
    }

    static void PropBool(Utf8JsonWriter w, string name, string description) => Prop(w, name, "boolean", description);

    static void PropTime(Utf8JsonWriter w, string name, string description)
    {
        w.WritePropertyName(name);
        w.WriteStartObject();
        w.WritePropertyName("type");
        w.WriteStartArray();
        w.WriteStringValue("string");
        w.WriteStringValue("integer");
        w.WriteEndArray();
        w.WriteString("description", description);
        w.WriteEndObject();
    }

    static void PropThresholds(Utf8JsonWriter w, string name, string description)
    {
        w.WritePropertyName(name);
        w.WriteStartObject();
        w.WriteString("type", "object");
        w.WriteString("description", description);
        w.WritePropertyName("properties");
        w.WriteStartObject();
        foreach (string metric in McpHistoryReader.Metrics)
        {
            w.WritePropertyName(metric);
            w.WriteStartObject();
            w.WriteString("type", "number");
            w.WriteEndObject();
        }
        w.WriteEndObject();
        w.WriteBoolean("additionalProperties", false);
        w.WriteEndObject();
    }

    string CallToolEnvelope(JsonElement id, JsonElement parameters)
    {
        string name = parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String
            ? n.GetString() ?? ""
            : "";
        JsonElement args = parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty("arguments", out var a)
            ? a
            : default;
        var (isError, payload) = InvokeTool(name, args);
        return ResultEnvelope(id, w =>
        {
            w.WriteStartObject();
            w.WritePropertyName("content");
            w.WriteStartArray();
            w.WriteStartObject();
            w.WriteString("type", "text");
            w.WriteString("text", payload);
            w.WriteEndObject();
            w.WriteEndArray();
            if (isError) w.WriteBoolean("isError", true);
            w.WriteEndObject();
        });
    }

    (bool IsError, string Payload) InvokeTool(string name, JsonElement args)
    {
        if (args.ValueKind == JsonValueKind.Undefined) args = default;
        return name switch
        {
            "list_processes" => ListProcesses(args),
            "get_process" => GetProcess(args),
            "system_summary" => SystemSummary(),
            "get_hardware" => GetHardware(args),
            "list_services" => ListServices(args),
            "list_startup" => ListStartup(args),
            "list_connections" => ListConnections(args),
            "find_file_holders" => FindFileHolders(args),
            "list_history_metrics" => ListHistoryMetrics(),
            "get_history_series" => GetHistorySeries(args),
            "find_history_events" => FindHistoryEvents(args),
            "get_history_moment" => GetHistoryMoment(args),
            "get_history_processes" => GetHistoryProcesses(),
            _ => (true, ErrorPayload("Unknown tool: " + (string.IsNullOrEmpty(name) ? "(empty)" : name))),
        };
    }

    static bool TryIncludeSensitive(JsonElement args, out bool includeSensitive, out string? error)
    {
        includeSensitive = false;
        error = null;
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("includeSensitive", out var element))
            return true;
        if (element.ValueKind == JsonValueKind.True)
        {
            includeSensitive = true;
            return true;
        }
        if (element.ValueKind == JsonValueKind.False || element.ValueKind == JsonValueKind.Null) return true;
        error = "includeSensitive must be a boolean.";
        return false;
    }

    static string ErrorPayload(string message)
    {
        return BuildJson(w =>
        {
            w.WriteStartObject();
            w.WriteString("error", message);
            w.WriteEndObject();
        });
    }

    static string BuildJson(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream(512);
        using (var writer = new Utf8JsonWriter(stream, JsonOptions))
        {
            write(writer);
            writer.Flush();
        }
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    static string? StringArg(JsonElement args, string name)
    {
        if (args.ValueKind != JsonValueKind.Object) return null;
        return args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    static bool TryIntArg(JsonElement args, string name, out int value)
    {
        value = 0;
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(name, out var element)) return false;
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value)) return true;
        return false;
    }

    static int ClampLimit(JsonElement args, int defaultValue, int min, int max)
    {
        if (!TryIntArg(args, "limit", out int value)) return defaultValue;
        return Math.Clamp(value, min, max);
    }

    MonitorSnapshot? SampleSnapshot(out string? error)
    {
        error = null;
        lock (_sampleGate)
        {
            long now = _tickProvider();
            if (_lastSnapshot is { IsDemo: false } cached &&
                now >= _lastSnapshotTick &&
                now - _lastSnapshotTick < _snapshotTtl.TotalMilliseconds)
                return cached;
            try
            {
                _sampler ??= _samplerFactory?.Invoke() ?? SystemSamplerFactory.Create(false);
                _sampler.Sample(DateTimeOffset.UtcNow);
                Thread.Sleep(220);
                var snapshot = _sampler.Sample(DateTimeOffset.UtcNow);
                if (snapshot.IsDemo)
                {
                    error = "Live system sampling is unavailable on this platform.";
                    return null;
                }
                _lastSnapshot = snapshot;
                _lastSnapshotTick = _tickProvider();
                return snapshot;
            }
            catch (Exception ex)
            {
                error = "System sampling failed: " + McpPrivacy.RedactError(ex.Message);
                return null;
            }
        }
    }

    (bool, string) ListProcesses(JsonElement args)
    {
        if (!TryIncludeSensitive(args, out bool includeSensitive, out string? argError))
            return (true, ErrorPayload(argError!));
        var snapshot = SampleSnapshot(out string? error);
        if (snapshot is null) return (true, ErrorPayload(error ?? "Sampling failed."));
        string? filter = StringArg(args, "filter");
        int limit = ClampLimit(args, 50, 1, 500);
        string sort = (StringArg(args, "sort") ?? "cpu").Trim().ToLowerInvariant();
        var list = new List<ProcessInfo>(snapshot.Processes.Length);
        for (int i = 0; i < snapshot.Processes.Length; i++)
        {
            var p = snapshot.Processes[i];
            if (!string.IsNullOrWhiteSpace(filter) &&
                p.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                p.FriendlyName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                p.Pid.ToString(CultureInfo.InvariantCulture) != filter.Trim())
                continue;
            list.Add(p);
        }
        list.Sort((a, b) => sort switch
        {
            "memory" => b.CommitBytes.CompareTo(a.CommitBytes),
            "name" => string.Compare(a.FriendlyName, b.FriendlyName, StringComparison.OrdinalIgnoreCase),
            "pid" => a.Pid.CompareTo(b.Pid),
            _ => b.CpuPercent.CompareTo(a.CpuPercent),
        });
        int count = Math.Min(limit, list.Count);
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            w.WriteString("timestampUtc", snapshot.Timestamp.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
            w.WriteNumber("totalProcesses", snapshot.TotalProcesses);
            w.WriteNumber("returned", count);
            w.WritePropertyName("processes");
            w.WriteStartArray();
            for (int i = 0; i < count; i++) WriteProcess(w, list[i]);
            w.WriteEndArray();
            w.WriteString("privacy", includeSensitive ? "sensitive" : "redacted");
            w.WriteEndObject();
        });
        return (false, payload);
    }

    static void WriteProcess(Utf8JsonWriter w, ProcessInfo p)
    {
        w.WriteStartObject();
        w.WriteNumber("pid", p.Pid);
        w.WriteNumber("parentPid", p.ParentPid);
        w.WriteString("name", p.Meta.ExeName);
        w.WriteString("friendlyName", p.FriendlyName);
        w.WriteString("category", p.Category.ToString());
        w.WriteNumber("cpuPercent", Math.Round(p.CpuPercent, 2));
        w.WriteNumber("memoryBytes", p.EffectivePrivateWorkingSetBytes);
        w.WriteNumber("workingSetBytes", p.WorkingSetBytes);
        w.WriteNumber("commitBytes", p.CommitBytes);
        w.WriteNumber("diskReadBytesPerSec", Math.Round(p.DiskReadBytesPerSec, 1));
        w.WriteNumber("diskWriteBytesPerSec", Math.Round(p.DiskWriteBytesPerSec, 1));
        w.WriteNumber("netRecvBytesPerSec", Math.Round(p.NetRecvBytesPerSec, 1));
        w.WriteNumber("netSendBytesPerSec", Math.Round(p.NetSendBytesPerSec, 1));
        w.WriteNumber("threads", p.Threads);
        w.WriteNumber("handles", p.Handles);
        w.WriteNumber("priorityClass", p.PriorityClass);
        w.WriteNumber("gpuPercent", Math.Round(p.GpuPercent, 2));
        w.WriteNumber("sessionId", p.SessionId);
        w.WriteEndObject();
    }

    (bool, string) GetProcess(JsonElement args)
    {
        if (!TryIncludeSensitive(args, out bool includeSensitive, out string? argError))
            return (true, ErrorPayload(argError!));
        if (!TryIntArg(args, "pid", out int pid) || pid <= 0)
            return (true, ErrorPayload("pid must be a positive integer."));
        var snapshot = SampleSnapshot(out string? error);
        if (snapshot is null) return (true, ErrorPayload(error ?? "Sampling failed."));
        var process = snapshot.FindProcess(pid);
        string? path = ProcessActions.TryGetPath(pid);
        if (!includeSensitive) path = McpPrivacy.RedactPath(path);
        string payload;
        if (process is null)
        {
            payload = BuildJson(w =>
            {
                w.WriteStartObject();
                w.WriteBoolean("found", false);
                w.WriteNumber("pid", pid);
                w.WriteString("privacy", includeSensitive ? "sensitive" : "redacted");
                w.WriteEndObject();
            });
        }
        else
        {
            payload = BuildJson(w =>
            {
                w.WriteStartObject();
                w.WriteBoolean("found", true);
                w.WritePropertyName("process");
                WriteProcess(w, process.Value);
                if (!string.IsNullOrEmpty(path)) w.WriteString("path", path);
                w.WriteString("privacy", includeSensitive ? "sensitive" : "redacted");
                w.WriteEndObject();
            });
        }
        return (false, payload);
    }

    (bool, string) SystemSummary()
    {
        var snapshot = SampleSnapshot(out string? error);
        if (snapshot is null) return (true, ErrorPayload(error ?? "Sampling failed."));
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            w.WriteString("timestampUtc", snapshot.Timestamp.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
            w.WriteNumber("cpuPercent", Math.Round(snapshot.CpuPercent, 2));
            w.WritePropertyName("cpuPerCore");
            w.WriteStartArray();
            for (int i = 0; i < snapshot.CpuPerCore.Length; i++) w.WriteNumberValue(Math.Round(snapshot.CpuPerCore[i], 2));
            w.WriteEndArray();
            w.WriteNumber("cpuFrequencyMHz", Math.Round(snapshot.CpuFrequencyMHz, 0));
            if (snapshot.CpuTemperatureC is { } cpuTemp) w.WriteNumber("cpuTemperatureC", Math.Round(cpuTemp, 1));
            w.WriteNumber("memoryUsedBytes", snapshot.MemoryUsedBytes);
            w.WriteNumber("memoryTotalBytes", snapshot.MemoryTotalBytes);
            w.WriteNumber("memoryPercent", Math.Round(snapshot.MemoryPercent, 2));
            w.WriteNumber("commitUsedBytes", snapshot.CommitUsedBytes);
            w.WriteNumber("commitLimitBytes", snapshot.CommitLimitBytes);
            w.WriteNumber("systemCacheBytes", snapshot.SystemCacheBytes);
            w.WriteNumber("diskReadBytesPerSec", Math.Round(snapshot.DiskReadBytesPerSec, 1));
            w.WriteNumber("diskWriteBytesPerSec", Math.Round(snapshot.DiskWriteBytesPerSec, 1));
            w.WriteNumber("diskActivePercent", Math.Round(snapshot.DiskActivePercent, 1));
            w.WriteNumber("netRecvBytesPerSec", Math.Round(snapshot.NetRecvBytesPerSec, 1));
            w.WriteNumber("netSendBytesPerSec", Math.Round(snapshot.NetSendBytesPerSec, 1));
            w.WriteBoolean("gpuAvailable", snapshot.GpuAvailable);
            w.WriteNumber("gpuPercent", Math.Round(snapshot.GpuPercent, 2));
            w.WriteNumber("gpuDedicatedBytes", snapshot.GpuDedicatedBytes);
            if (snapshot.GpuTemperatureC is { } gpuTemp) w.WriteNumber("gpuTemperatureC", Math.Round(gpuTemp, 1));
            if (snapshot.GpuPowerWatts is { } gpuPower) w.WriteNumber("gpuPowerWatts", Math.Round(gpuPower, 1));
            w.WriteNumber("totalProcesses", snapshot.TotalProcesses);
            w.WriteNumber("totalThreads", snapshot.TotalThreads);
            w.WriteNumber("totalHandles", snapshot.TotalHandles);
            w.WriteNumber("sampleDurationMs", Math.Round(snapshot.SampleDurationMs, 2));
            w.WritePropertyName("gpuDevices");
            w.WriteStartArray();
            for (int i = 0; i < snapshot.GpuDevices.Length; i++)
            {
                var g = snapshot.GpuDevices[i];
                w.WriteStartObject();
                w.WriteString("name", g.Name);
                w.WriteString("detail", g.Detail);
                w.WriteNumber("utilizationPercent", Math.Round(g.UtilizationPercent, 2));
                w.WriteNumber("dedicatedBytes", g.DedicatedBytes);
                w.WriteNumber("sharedBytes", g.SharedBytes);
                if (g.TemperatureC is { } t) w.WriteNumber("temperatureC", Math.Round(t, 1));
                if (g.PowerWatts is { } p) w.WriteNumber("powerWatts", Math.Round(p, 1));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WritePropertyName("diskDevices");
            w.WriteStartArray();
            for (int i = 0; i < snapshot.DiskDevices.Length; i++)
            {
                var d = snapshot.DiskDevices[i];
                w.WriteStartObject();
                w.WriteString("name", d.Name);
                w.WriteString("detail", d.Detail);
                w.WriteNumber("readBytesPerSec", Math.Round(d.ReadBytesPerSec, 1));
                w.WriteNumber("writeBytesPerSec", Math.Round(d.WriteBytesPerSec, 1));
                w.WriteNumber("activePercent", Math.Round(d.ActivePercent, 1));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WritePropertyName("networkDevices");
            w.WriteStartArray();
            for (int i = 0; i < snapshot.NetworkDevices.Length; i++)
            {
                var n = snapshot.NetworkDevices[i];
                w.WriteStartObject();
                w.WriteString("name", n.Name);
                w.WriteString("detail", n.Detail);
                w.WriteNumber("recvBytesPerSec", Math.Round(n.RecvBytesPerSec, 1));
                w.WriteNumber("sendBytesPerSec", Math.Round(n.SendBytesPerSec, 1));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        });
        return (false, payload);
    }

    (bool, string) GetHardware(JsonElement args)
    {
        if (!TryIncludeSensitive(args, out bool includeSensitive, out string? argError))
            return (true, ErrorPayload(argError!));
        HardwareInfo hw;
        lock (_hardwareGate)
        {
            _hardware ??= SystemSamplerFactory.CollectHardware();
            hw = _hardware!;
        }
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            w.WriteString("cpuName", hw.CpuName);
            w.WriteNumber("cpuBaseMHz", hw.CpuBaseMHz);
            w.WriteNumber("physicalCores", hw.PhysicalCores);
            w.WriteNumber("logicalCores", hw.LogicalCores);
            w.WriteString("architecture", hw.Architecture);
            w.WriteNumber("memoryTotalBytes", hw.MemoryTotalBytes);
            w.WriteString("memoryTypeName", hw.MemoryTypeName);
            w.WriteNumber("memorySpeedMTs", hw.MemorySpeedMTs);
            w.WriteString("memoryFormFactor", hw.MemoryFormFactor);
            w.WriteNumber("memorySlotsUsed", hw.MemorySlotsUsed);
            w.WriteNumber("memorySlotsTotal", hw.MemorySlotsTotal);
            w.WriteString("osName", hw.OsName);
            w.WriteString("osVersion", hw.OsVersion);
            w.WriteString("machineName", includeSensitive ? hw.MachineName : McpPrivacy.Redacted);
            w.WriteString("userName", includeSensitive ? hw.UserName : McpPrivacy.Redacted);
            w.WriteBoolean("isAdministrator", hw.IsAdministrator);
            w.WritePropertyName("gpus");
            w.WriteStartArray();
            for (int i = 0; i < hw.Gpus.Length; i++)
            {
                var g = hw.Gpus[i];
                w.WriteStartObject();
                w.WriteString("name", g.Name);
                w.WriteNumber("memoryBytes", g.MemoryBytes);
                w.WriteBoolean("discrete", g.IsDiscrete);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WritePropertyName("disks");
            w.WriteStartArray();
            for (int i = 0; i < hw.Disks.Length; i++)
            {
                var d = hw.Disks[i];
                w.WriteStartObject();
                w.WriteString("name", d.Name);
                w.WriteString("label", d.Label);
                w.WriteString("fileSystem", d.FileSystem);
                w.WriteNumber("totalBytes", d.TotalBytes);
                w.WriteString("driveLetter", d.DriveLetter);
                w.WriteString("model", d.Model);
                w.WriteString("mediaKind", d.MediaKind);
                w.WriteString("busKind", d.BusKind);
                if (d.Health is { } h)
                {
                    w.WritePropertyName("health");
                    w.WriteStartObject();
                    if (h.HealthPercent is { } hp) w.WriteNumber("healthPercent", Math.Round(hp, 0));
                    if (h.TemperatureC is { } hc) w.WriteNumber("temperatureC", Math.Round(hc, 1));
                    if (h.PowerOnHours is { } ph) w.WriteNumber("powerOnHours", ph);
                    if (h.DataWrittenBytes is { } dw) w.WriteNumber("dataWrittenBytes", dw);
                    w.WriteBoolean("warning", h.Warning);
                    w.WriteString("source", h.Source);
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WritePropertyName("adapters");
            w.WriteStartArray();
            for (int i = 0; i < hw.Adapters.Length; i++)
            {
                var a = hw.Adapters[i];
                w.WriteStartObject();
                w.WriteString("name", a.Name);
                w.WriteString("description", a.Description);
                w.WriteNumber("linkSpeedBps", a.LinkSpeedBps);
                w.WriteString("addresses", a.Addresses);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteString("privacy", includeSensitive ? "sensitive" : "redacted");
            w.WriteEndObject();
        });
        return (false, payload);
    }

    (bool, string) ListServices(JsonElement args)
    {
        if (!TryIncludeSensitive(args, out bool includeSensitive, out string? argError))
            return (true, ErrorPayload(argError!));
        var services = ServiceCatalog.Load(out string? error);
        string? filter = StringArg(args, "filter");
        string state = (StringArg(args, "state") ?? "all").Trim().ToLowerInvariant();
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            if (!string.IsNullOrEmpty(error)) w.WriteString("error", McpPrivacy.RedactError(error));
            w.WritePropertyName("services");
            w.WriteStartArray();
            int emitted = 0;
            for (int i = 0; i < services.Length && emitted < 2000; i++)
            {
                var s = services[i];
                bool running = s.State == ServiceState.Running;
                if (state == "running" && !running) continue;
                if (state == "stopped" && running) continue;
                if (!string.IsNullOrWhiteSpace(filter) &&
                    s.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    s.DisplayName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    s.Description.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                w.WriteStartObject();
                w.WriteString("name", s.Name);
                w.WriteString("displayName", s.DisplayName);
                w.WriteString("state", s.State switch
                {
                    ServiceState.Running => "running",
                    ServiceState.Stopped => "stopped",
                    ServiceState.StartPending => "startPending",
                    ServiceState.StopPending => "stopPending",
                    ServiceState.Paused => "paused",
                    ServiceState.PausePending => "pausePending",
                    ServiceState.ContinuePending => "continuePending",
                    _ => "unknown",
                });
                w.WriteNumber("startType", s.StartType);
                w.WriteBoolean("delayedAutoStart", s.DelayedAutoStart);
                w.WriteNumber("pid", s.ProcessId);
                w.WriteString("recoveryPreset", s.RecoveryPreset.ToString());
                w.WriteString("binaryPath", includeSensitive ? s.BinaryPath : (McpPrivacy.RedactPath(s.BinaryPath) ?? ""));
                w.WriteString("description", s.Description);
                w.WriteEndObject();
                emitted++;
            }
            w.WriteEndArray();
            w.WriteString("privacy", includeSensitive ? "sensitive" : "redacted");
            w.WriteEndObject();
        });
        return (false, payload);
    }

    (bool, string) ListStartup(JsonElement args)
    {
        if (!TryIncludeSensitive(args, out bool includeSensitive, out string? argError))
            return (true, ErrorPayload(argError!));
        var items = StartupCatalog.Load(out string? error);
        string? filter = StringArg(args, "filter");
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            if (!string.IsNullOrEmpty(error)) w.WriteString("error", McpPrivacy.RedactError(error));
            w.WritePropertyName("items");
            w.WriteStartArray();
            int emitted = 0;
            for (int i = 0; i < items.Length && emitted < 2000; i++)
            {
                var item = items[i];
                string rawCommand = item.Command ?? "";
                string command = includeSensitive ? rawCommand : (McpPrivacy.RedactCommand(rawCommand) ?? "");
                string location = includeSensitive ? (item.Location ?? "") : (McpPrivacy.RedactPath(item.Location) ?? "");
                string targetPath = includeSensitive ? (item.TargetPath ?? "") : (McpPrivacy.RedactPath(item.TargetPath) ?? "");
                if (!string.IsNullOrWhiteSpace(filter) &&
                    item.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    command.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    location.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                w.WriteStartObject();
                w.WriteString("name", item.Name);
                w.WriteString("command", command);
                w.WriteString("location", location);
                w.WriteString("scope", item.Scope);
                w.WriteBoolean("enabled", item.Enabled);
                w.WriteString("kind", item.Kind.ToString());
                w.WriteString("targetPath", targetPath);
                w.WriteString("publisher", item.Publisher);
                w.WriteString("description", item.Description);
                w.WriteString("entryName", item.EntryName);
                w.WriteBoolean("userConfigurable", item.UserConfigurable);
                w.WriteEndObject();
                emitted++;
            }
            w.WriteEndArray();
            w.WriteString("privacy", includeSensitive ? "sensitive" : "redacted");
            w.WriteEndObject();
        });
        return (false, payload);
    }

    (bool, string) ListConnections(JsonElement args)
    {
        if (!TryIncludeSensitive(args, out bool includeSensitive, out string? argError))
            return (true, ErrorPayload(argError!));
        var connections = ConnectionCatalog.Load(_lastSnapshot, out string? error);
        string? filter = StringArg(args, "filter");
        bool hasPid = TryIntArg(args, "pid", out int pid);
        int limit = ClampLimit(args, 200, 1, 1000);
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            if (!string.IsNullOrEmpty(error)) w.WriteString("error", McpPrivacy.RedactError(error));
            w.WritePropertyName("connections");
            w.WriteStartArray();
            int emitted = 0;
            for (int i = 0; i < connections.Length && emitted < limit; i++)
            {
                var c = connections[i];
                if (hasPid && c.Pid != pid) continue;
                string remoteAddress = includeSensitive ? c.RemoteAddress : McpPrivacy.RedactRemoteAddress(c.RemoteAddress);
                string remoteEndpoint = string.IsNullOrEmpty(remoteAddress) || (c.RemotePort == 0 && c.IsUdp)
                    ? "—"
                    : c.IsIpv6 ? $"[{remoteAddress}]:{c.RemotePort}" : $"{remoteAddress}:{c.RemotePort}";
                if (!string.IsNullOrWhiteSpace(filter) &&
                    c.Protocol.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.LocalEndpoint.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    remoteAddress.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    remoteEndpoint.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.RemotePort.ToString(CultureInfo.InvariantCulture) != filter.Trim() &&
                    c.State.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.FriendlyName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.ProcessName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.LocalPort.ToString(CultureInfo.InvariantCulture) != filter.Trim())
                    continue;
                w.WriteStartObject();
                w.WriteString("protocol", c.Protocol);
                w.WriteString("localAddress", c.LocalAddress);
                w.WriteNumber("localPort", c.LocalPort);
                w.WriteString("remoteAddress", remoteAddress);
                w.WriteNumber("remotePort", c.RemotePort);
                w.WriteString("state", c.State);
                w.WriteNumber("pid", c.Pid);
                w.WriteString("processName", c.ProcessName);
                w.WriteString("friendlyName", c.FriendlyName);
                w.WriteBoolean("isUdp", c.IsUdp);
                w.WriteBoolean("isIpv6", c.IsIpv6);
                w.WriteEndObject();
                emitted++;
            }
            w.WriteEndArray();
            w.WriteString("privacy", includeSensitive ? "sensitive" : "redacted");
            w.WriteEndObject();
        });
        return (false, payload);
    }

    (bool, string) FindFileHolders(JsonElement args)
    {
        if (!TryIncludeSensitive(args, out bool includeSensitive, out string? argError))
            return (true, ErrorPayload(argError!));
        string? path = StringArg(args, "path");
        if (string.IsNullOrWhiteSpace(path)) return (true, ErrorPayload("path is required."));
        var result = FileLockService.FindHolderProcesses(path);
        if (!result.Success)
            return (false, BuildJson(w =>
            {
                w.WriteStartObject();
                w.WriteBoolean("success", false);
                w.WriteString("error", McpPrivacy.RedactError(result.Error ?? "Analysis failed."));
                w.WriteString("privacy", includeSensitive ? "sensitive" : "redacted");
                w.WriteEndObject();
            }));
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            w.WriteBoolean("success", true);
            w.WriteNumber("scannedFiles", result.ScannedFiles);
            w.WriteBoolean("recursive", result.Recursive);
            w.WriteBoolean("truncated", result.Truncated);
            w.WriteBoolean("handleScanTruncated", result.HandleScanTruncated);
            w.WriteNumber("uncheckedFiles", result.UncheckedFiles);
            w.WriteNumber("handleScanSkipped", result.HandleScanSkipped);
            w.WriteNumber("handleScanDenied", result.HandleScanDenied);
            w.WritePropertyName("holders");
            w.WriteStartArray();
            for (int i = 0; i < result.Holders.Length; i++)
            {
                var h = result.Holders[i];
                w.WriteStartObject();
                w.WriteNumber("pid", h.Pid);
                w.WriteString("friendlyName", h.FriendlyName);
                w.WriteString("imageName", h.ImageName);
                w.WriteString("applicationPath", includeSensitive ? h.ApplicationPath : (McpPrivacy.RedactPath(h.ApplicationPath) ?? ""));
                w.WriteString("source", h.Source);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteString("privacy", includeSensitive ? "sensitive" : "redacted");
            w.WriteEndObject();
        });
        return (false, payload);
    }

    (bool, string) ListHistoryMetrics()
    {
        var info = _history.GetMetrics();
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            w.WriteBoolean("available", info.Available);
            w.WriteString("status", info.Status);
            w.WriteNumber("sampleCount", info.SampleCount);
            if (info.EarliestTimestampMs is { } earliest)
            {
                w.WriteNumber("earliestTimestampMs", earliest);
                w.WriteString("earliestTimestampIso", McpHistoryReader.FormatTimestampIso(earliest));
            }
            else
            {
                w.WriteNull("earliestTimestampMs");
                w.WriteNull("earliestTimestampIso");
            }
            if (info.LatestTimestampMs is { } latest)
            {
                w.WriteNumber("latestTimestampMs", latest);
                w.WriteString("latestTimestampIso", McpHistoryReader.FormatTimestampIso(latest));
            }
            else
            {
                w.WriteNull("latestTimestampMs");
                w.WriteNull("latestTimestampIso");
            }
            w.WritePropertyName("metrics");
            w.WriteStartArray();
            foreach (string metric in McpHistoryReader.Metrics) w.WriteStringValue(metric);
            w.WriteEndArray();
            w.WritePropertyName("metricUnits");
            w.WriteStartObject();
            foreach (string metric in McpHistoryReader.Metrics)
                w.WriteString(metric, McpHistoryReader.MetricUnit(metric));
            w.WriteEndObject();
            w.WritePropertyName("dataSource");
            w.WriteStartObject();
            w.WriteString("type", "history-journal");
            w.WriteString("format", "AWAMH1");
            w.WriteNumber("recordSizeBytes", HistoryJournal.RecordSize);
            w.WriteString("directory", McpPrivacy.RedactPath(info.DirectoryPath) ?? "");
            w.WriteNumber("shardCount", info.ShardCount);
            w.WriteNumber("validShardCount", info.ValidShardCount);
            w.WriteNumber("ignoredFileCount", info.IgnoredFileCount);
            w.WriteString("status", info.Status);
            w.WriteEndObject();
            w.WriteBoolean("truncated", info.Truncated);
            if (!string.IsNullOrEmpty(info.Error)) w.WriteString("error", McpPrivacy.RedactError(info.Error));
            w.WriteEndObject();
        });
        return (false, payload);
    }

    (bool, string) GetHistorySeries(JsonElement args)
    {
        if (!McpHistoryReader.TryParseStringArg(args, "metric", out string? metricArg, out string? error))
            return (true, ErrorPayload(error!));
        if (!McpHistoryReader.TryNormalizeMetric(metricArg ?? "cpu", out string metric, out error))
            return (true, ErrorPayload(error!));
        if (!McpHistoryReader.TryParseTimeArg(args, "from", out long? fromMs, out error))
            return (true, ErrorPayload(error!));
        if (!McpHistoryReader.TryParseTimeArg(args, "to", out long? toMs, out error))
            return (true, ErrorPayload(error!));
        if (!McpHistoryReader.TryParseOptionalIntArg(args, "points", McpHistoryReader.DefaultSeriesPoints, 1, McpHistoryReader.MaxSeriesPoints, out int points, out error))
            return (true, ErrorPayload(error!));
        if (!_history.TryGetSeries(metric, fromMs, toMs, points, out var series, out error) || series is null)
            return (true, ErrorPayload(error ?? "History query failed."));
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            w.WriteString("metric", series.Metric);
            w.WriteString("unit", series.Unit);
            w.WriteBoolean("available", series.Available);
            w.WriteNumber("fromTimestampMs", series.FromMs);
            w.WriteString("fromTimestampIso", McpHistoryReader.FormatTimestampIso(series.FromMs));
            w.WriteNumber("toTimestampMs", series.ToMs);
            w.WriteString("toTimestampIso", McpHistoryReader.FormatTimestampIso(series.ToMs));
            w.WriteNumber("buckets", series.Buckets);
            w.WriteNumber("bucketMs", Math.Round(series.BucketMs, 3));
            w.WriteNumber("sampleCount", series.SampleCount);
            w.WritePropertyName("aggregate");
            w.WriteStartObject();
            w.WriteNumber("count", series.SampleCount);
            if (series.Avg is { } avg) w.WriteNumber("avg", avg); else w.WriteNull("avg");
            if (series.Max is { } max) w.WriteNumber("max", max); else w.WriteNull("max");
            if (series.Min is { } min) w.WriteNumber("min", min); else w.WriteNull("min");
            w.WriteEndObject();
            w.WritePropertyName("points");
            w.WriteStartArray();
            foreach (var point in series.Points)
            {
                w.WriteStartObject();
                w.WriteNumber("startMs", point.StartMs);
                w.WriteString("startIso", McpHistoryReader.FormatTimestampIso(point.StartMs));
                w.WriteNumber("endMs", point.EndMs);
                w.WriteString("endIso", McpHistoryReader.FormatTimestampIso(point.EndMs));
                w.WriteNumber("avg", point.Avg);
                w.WriteNumber("max", point.Max);
                w.WriteNumber("min", point.Min);
                w.WriteNumber("count", point.Count);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteBoolean("truncated", series.Truncated);
            w.WriteEndObject();
        });
        return (false, payload);
    }

    (bool, string) FindHistoryEvents(JsonElement args)
    {
        if (!McpHistoryReader.TryParseTimeArg(args, "from", out long? fromMs, out string? error))
            return (true, ErrorPayload(error!));
        if (!McpHistoryReader.TryParseTimeArg(args, "to", out long? toMs, out error))
            return (true, ErrorPayload(error!));
        if (!McpHistoryReader.TryParseThresholds(args, out var thresholds, out error))
            return (true, ErrorPayload(error!));
        if (!McpHistoryReader.TryParseOptionalIntArg(args, "limit", McpHistoryReader.DefaultEventLimit, 1, McpHistoryReader.MaxEventLimit, out int limit, out error))
            return (true, ErrorPayload(error!));
        if (!_history.TryFindEvents(fromMs, toMs, thresholds, limit, out var result, out error) || result is null)
            return (true, ErrorPayload(error ?? "History event query failed."));
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            w.WriteBoolean("available", result.Available);
            w.WriteNumber("fromTimestampMs", result.FromMs);
            w.WriteString("fromTimestampIso", McpHistoryReader.FormatTimestampIso(result.FromMs));
            w.WriteNumber("toTimestampMs", result.ToMs);
            w.WriteString("toTimestampIso", McpHistoryReader.FormatTimestampIso(result.ToMs));
            w.WriteNumber("sampleCount", result.SampleCount);
            w.WriteNumber("limit", result.Limit);
            w.WriteNumber("totalEvents", result.TotalEvents);
            w.WriteBoolean("truncated", result.Truncated);
            w.WritePropertyName("thresholds");
            w.WriteStartObject();
            foreach (string metric in McpHistoryReader.Metrics)
                if (result.Thresholds.TryGetValue(metric, out double threshold)) w.WriteNumber(metric, threshold);
            w.WriteEndObject();
            w.WritePropertyName("events");
            w.WriteStartArray();
            foreach (var item in result.Events)
            {
                w.WriteStartObject();
                w.WriteString("metric", item.Metric);
                w.WriteNumber("startMs", item.StartMs);
                w.WriteString("startIso", McpHistoryReader.FormatTimestampIso(item.StartMs));
                w.WriteNumber("endMs", item.EndMs);
                w.WriteString("endIso", McpHistoryReader.FormatTimestampIso(item.EndMs));
                w.WriteNumber("durationMs", item.DurationMs);
                w.WriteNumber("peak", Math.Round(item.Peak, 3, MidpointRounding.AwayFromZero));
                w.WriteNumber("peakTimestampMs", item.PeakTimestampMs);
                w.WriteString("peakTimestampIso", McpHistoryReader.FormatTimestampIso(item.PeakTimestampMs));
                w.WriteNumber("samples", item.Samples);
                w.WriteNumber("threshold", item.Threshold);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        });
        return (false, payload);
    }

    (bool, string) GetHistoryMoment(JsonElement args)
    {
        if (!McpHistoryReader.TryParseTimeArg(args, "time", out long? timeMs, out string? error))
            return (true, ErrorPayload(error!));
        if (timeMs is null)
        {
            if (!McpHistoryReader.TryParseTimeArg(args, "timestamp", out timeMs, out error))
                return (true, ErrorPayload(error!));
        }
        if (timeMs is null)
            return (true, ErrorPayload("time is required (ISO 8601 string or Unix milliseconds integer)."));
        string toleranceName = args.ValueKind == JsonValueKind.Object &&
            !args.TryGetProperty("toleranceMs", out _) &&
            args.TryGetProperty("tolerance", out _) ? "tolerance" : "toleranceMs";
        if (!McpHistoryReader.TryParseOptionalIntArg(args, toleranceName, McpHistoryReader.DefaultToleranceMs, 0, McpHistoryReader.MaxToleranceMs, out int toleranceMs, out error))
            return (true, ErrorPayload(error!));
        var moment = _history.GetMoment(timeMs.Value, toleranceMs);
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            w.WriteBoolean("found", moment.Found);
            w.WriteNumber("requestedTimestampMs", moment.RequestedTimestampMs);
            w.WriteString("requestedTimestampIso", McpHistoryReader.FormatTimestampIso(moment.RequestedTimestampMs));
            w.WriteNumber("toleranceMs", moment.ToleranceMs);
            if (moment.Found && moment.Sample is { } sample)
            {
                long timestamp = sample.TimestampMs;
                w.WriteNumber("timestampMs", timestamp);
                w.WriteString("timestampIso", McpHistoryReader.FormatTimestampIso(timestamp));
                w.WriteNumber("deltaMs", moment.DeltaMs ?? 0);
                w.WriteNumber("cpu", McpHistoryReader.Round3(sample.Cpu));
                w.WriteNumber("memory", McpHistoryReader.Round3(sample.Memory));
                w.WriteNumber("disk", McpHistoryReader.Round3(sample.Disk));
                w.WriteNumber("net", McpHistoryReader.Round3(sample.Net));
                w.WriteNumber("gpu", McpHistoryReader.Round3(sample.Gpu));
                w.WriteNumber("netRecv", McpHistoryReader.Round3(sample.NetRecv));
                w.WriteNumber("netSend", McpHistoryReader.Round3(sample.NetSend));
            }
            else
            {
                w.WriteString("reason", "No persisted sample within tolerance.");
            }
            w.WriteEndObject();
        });
        return (false, payload);
    }

    (bool, string) GetHistoryProcesses()
    {
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            w.WriteBoolean("available", false);
            w.WriteString("reason", "Per-process history is not persisted. The AWAMH1 history journal stores only system-level samples (36 bytes per sample) with no per-process entries.");
            w.WritePropertyName("supportedAlternatives");
            w.WriteStartArray();
            w.WriteStringValue("list_processes");
            w.WriteStringValue("get_process");
            w.WriteStringValue("get_history_moment");
            w.WriteEndArray();
            w.WriteEndObject();
        });
        return (false, payload);
    }

    static string ResultEnvelope(JsonElement id, Action<Utf8JsonWriter> writeResult)
    {
        using var stream = new MemoryStream(512);
        using (var writer = new Utf8JsonWriter(stream, JsonOptions))
        {
            writer.WriteStartObject();
            writer.WriteString("jsonrpc", "2.0");
            writer.WritePropertyName("id");
            id.WriteTo(writer);
            writer.WritePropertyName("result");
            writeResult(writer);
            writer.WriteEndObject();
            writer.Flush();
        }
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    static string ErrorEnvelope(JsonElement? id, int code, string message)
    {
        using var stream = new MemoryStream(256);
        using (var writer = new Utf8JsonWriter(stream, JsonOptions))
        {
            writer.WriteStartObject();
            writer.WriteString("jsonrpc", "2.0");
            writer.WritePropertyName("id");
            if (id is { } value) value.WriteTo(writer); else writer.WriteNullValue();
            writer.WritePropertyName("error");
            writer.WriteStartObject();
            writer.WriteNumber("code", code);
            writer.WriteString("message", message);
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.Flush();
        }
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }
}
