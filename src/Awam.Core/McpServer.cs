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
    readonly string _version;
    IMonitorSampler? _sampler;
    MonitorSnapshot? _lastSnapshot;

    public McpServer(string version) => _version = string.IsNullOrWhiteSpace(version) ? "0.0.0" : version;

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
                return ErrorEnvelope(id, -32603, "Internal error: " + ex.Message);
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
            w.WriteString("instructions", "Awam local read-only inspection tools. Start explicitly with --mcp; no tool can modify processes, services, startup items or files.");
            w.WriteEndObject();
        });
    }

    void WriteToolsList(Utf8JsonWriter w)
    {
        w.WriteStartObject();
        w.WritePropertyName("tools");
        w.WriteStartArray();
        WriteTool(w, "list_processes", "List processes from a live system sample with CPU, memory, thread, handle and GPU metrics.",
            schema =>
            {
                Prop(schema, "filter", "string", "Case-insensitive substring of image or friendly name (or PID).");
                Prop(schema, "limit", "integer", "Maximum rows (1-500, default 50).");
                Prop(schema, "sort", "string", "Sort order: cpu (default), memory, name or pid.");
            });
        WriteTool(w, "get_process", "Get current metrics and executable path for one PID.",
            schema => Prop(schema, "pid", "integer", "Process ID."), required: ["pid"]);
        WriteTool(w, "system_summary", "Get one live system summary: CPU, memory, disk, network, GPU and device arrays.",
            _ => { });
        WriteTool(w, "get_hardware", "Get local hardware inventory: CPU, memory, GPUs, disks and network adapters.",
            _ => { });
        WriteTool(w, "list_services", "List Windows services (read-only) with state, start type, PID and recovery preset.",
            schema =>
            {
                Prop(schema, "filter", "string", "Case-insensitive substring of service name, display name or description.");
                Prop(schema, "state", "string", "Filter: all (default), running or stopped.");
            });
        WriteTool(w, "list_startup", "List startup items: Run keys, startup folders, packaged tasks and non-system Scheduled Tasks (read-only).",
            schema => Prop(schema, "filter", "string", "Case-insensitive substring of name, command or location."));
        WriteTool(w, "list_connections", "List visible TCP/UDP endpoints (read-only).",
            schema =>
            {
                Prop(schema, "filter", "string", "Case-insensitive substring of protocol, address, port, state or process name.");
                Prop(schema, "pid", "integer", "Only endpoints owned by this PID.");
                Prop(schema, "limit", "integer", "Maximum rows (1-1000, default 200).");
            });
        WriteTool(w, "find_file_holders", "Find processes holding a file or folder using Restart Manager plus handle scan (read-only).",
            schema => Prop(schema, "path", "string", "Full file or folder path."), required: ["path"]);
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
            "get_hardware" => GetHardware(),
            "list_services" => ListServices(args),
            "list_startup" => ListStartup(args),
            "list_connections" => ListConnections(args),
            "find_file_holders" => FindFileHolders(args),
            _ => (true, ErrorPayload("Unknown tool: " + (string.IsNullOrEmpty(name) ? "(empty)" : name))),
        };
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
        try
        {
            _sampler ??= SystemSamplerFactory.Create(false);
            _sampler.Sample(DateTimeOffset.UtcNow);
            Thread.Sleep(220);
            var snapshot = _sampler.Sample(DateTimeOffset.UtcNow);
            if (snapshot.IsDemo)
            {
                error = "Live system sampling is unavailable on this platform.";
                return null;
            }
            _lastSnapshot = snapshot;
            return snapshot;
        }
        catch (Exception ex)
        {
            error = "System sampling failed: " + ex.Message;
            return null;
        }
    }

    (bool, string) ListProcesses(JsonElement args)
    {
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
        if (!TryIntArg(args, "pid", out int pid) || pid <= 0)
            return (true, ErrorPayload("pid must be a positive integer."));
        var snapshot = SampleSnapshot(out string? error);
        if (snapshot is null) return (true, ErrorPayload(error ?? "Sampling failed."));
        var process = snapshot.FindProcess(pid);
        string? path = ProcessActions.TryGetPath(pid);
        string payload;
        if (process is null)
        {
            payload = BuildJson(w =>
            {
                w.WriteStartObject();
                w.WriteBoolean("found", false);
                w.WriteNumber("pid", pid);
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

    (bool, string) GetHardware()
    {
        var hw = SystemSamplerFactory.CollectHardware();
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
            w.WriteString("machineName", hw.MachineName);
            w.WriteString("userName", hw.UserName);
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
            w.WriteEndObject();
        });
        return (false, payload);
    }

    (bool, string) ListServices(JsonElement args)
    {
        var services = ServiceCatalog.Load(out string? error);
        string? filter = StringArg(args, "filter");
        string state = (StringArg(args, "state") ?? "all").Trim().ToLowerInvariant();
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            if (!string.IsNullOrEmpty(error)) w.WriteString("error", error);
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
                w.WriteString("binaryPath", s.BinaryPath);
                w.WriteString("description", s.Description);
                w.WriteEndObject();
                emitted++;
            }
            w.WriteEndArray();
            w.WriteEndObject();
        });
        return (false, payload);
    }

    (bool, string) ListStartup(JsonElement args)
    {
        var items = StartupCatalog.Load(out string? error);
        string? filter = StringArg(args, "filter");
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            if (!string.IsNullOrEmpty(error)) w.WriteString("error", error);
            w.WritePropertyName("items");
            w.WriteStartArray();
            int emitted = 0;
            for (int i = 0; i < items.Length && emitted < 2000; i++)
            {
                var item = items[i];
                if (!string.IsNullOrWhiteSpace(filter) &&
                    item.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    item.Command.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    item.Location.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                w.WriteStartObject();
                w.WriteString("name", item.Name);
                w.WriteString("command", item.Command);
                w.WriteString("location", item.Location);
                w.WriteString("scope", item.Scope);
                w.WriteBoolean("enabled", item.Enabled);
                w.WriteString("kind", item.Kind.ToString());
                w.WriteString("targetPath", item.TargetPath);
                w.WriteString("publisher", item.Publisher);
                w.WriteString("description", item.Description);
                w.WriteString("entryName", item.EntryName);
                w.WriteBoolean("userConfigurable", item.UserConfigurable);
                w.WriteEndObject();
                emitted++;
            }
            w.WriteEndArray();
            w.WriteEndObject();
        });
        return (false, payload);
    }

    (bool, string) ListConnections(JsonElement args)
    {
        var connections = ConnectionCatalog.Load(_lastSnapshot, out string? error);
        string? filter = StringArg(args, "filter");
        bool hasPid = TryIntArg(args, "pid", out int pid);
        int limit = ClampLimit(args, 200, 1, 1000);
        string payload = BuildJson(w =>
        {
            w.WriteStartObject();
            if (!string.IsNullOrEmpty(error)) w.WriteString("error", error);
            w.WritePropertyName("connections");
            w.WriteStartArray();
            int emitted = 0;
            for (int i = 0; i < connections.Length && emitted < limit; i++)
            {
                var c = connections[i];
                if (hasPid && c.Pid != pid) continue;
                if (!string.IsNullOrWhiteSpace(filter) &&
                    c.Protocol.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.LocalEndpoint.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.RemoteEndpoint.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.State.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.FriendlyName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.ProcessName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.LocalPort.ToString(CultureInfo.InvariantCulture) != filter.Trim())
                    continue;
                w.WriteStartObject();
                w.WriteString("protocol", c.Protocol);
                w.WriteString("localAddress", c.LocalAddress);
                w.WriteNumber("localPort", c.LocalPort);
                w.WriteString("remoteAddress", c.RemoteAddress);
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
            w.WriteEndObject();
        });
        return (false, payload);
    }

    (bool, string) FindFileHolders(JsonElement args)
    {
        string? path = StringArg(args, "path");
        if (string.IsNullOrWhiteSpace(path)) return (true, ErrorPayload("path is required."));
        var result = FileLockService.FindHolderProcesses(path);
        if (!result.Success)
            return (false, BuildJson(w =>
            {
                w.WriteStartObject();
                w.WriteBoolean("success", false);
                w.WriteString("error", result.Error ?? "Analysis failed.");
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
                w.WriteString("applicationPath", h.ApplicationPath);
                w.WriteString("source", h.Source);
                w.WriteEndObject();
            }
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
