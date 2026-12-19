using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V021McpTests
{
    static (bool IsError, string Payload, string Raw) CallTool(McpServer server, string tool, string arguments = "{}")
    {
        string request = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":" +
            JsonSerializer.Serialize(tool) + ",\"arguments\":" + arguments + "}}";
        string? raw = server.HandleLine(request);
        Assert.NotNull(raw);
        using var doc = JsonDocument.Parse(raw!);
        var root = doc.RootElement;
        Assert.Equal("2.0", root.GetProperty("jsonrpc").GetString());
        var result = root.GetProperty("result");
        bool isError = result.TryGetProperty("isError", out var error) && error.GetBoolean();
        string payload = result.GetProperty("content")[0].GetProperty("text").GetString() ?? "";
        return (isError, payload, raw!);
    }

    static HistorySample Sample(long timestampMs, float cpu, float memory = 30f, float disk = 0f,
        float net = 0f, float gpu = 0f, float netRecv = 0f, float netSend = 0f) =>
        new(timestampMs, cpu, memory, disk, net, gpu, netRecv, netSend);

    static long FixedBaseMs() =>
        new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    static string WriteJournal(string directory, IReadOnlyList<HistorySample> samples, bool appendCorruptTail = false)
    {
        Directory.CreateDirectory(directory);
        var groups = new SortedDictionary<DateOnly, List<HistorySample>>();
        foreach (var sample in samples)
        {
            var day = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(sample.TimestampMs).UtcDateTime);
            if (!groups.TryGetValue(day, out var list))
            {
                list = new List<HistorySample>();
                groups[day] = list;
            }
            list.Add(sample);
        }
        string lastFile = "";
        byte[] header = [(byte)'A', (byte)'W', (byte)'A', (byte)'M', (byte)'H', (byte)'1', 0, 0];
        byte[] record = new byte[HistoryJournal.RecordSize];
        foreach (var pair in groups)
        {
            string file = Path.Combine(directory, $"history-{pair.Key:yyyyMMdd}.bin");
            lastFile = file;
            using var stream = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.Read);
            stream.Write(header, 0, header.Length);
            foreach (var sample in pair.Value)
            {
                BinaryPrimitives.WriteInt64LittleEndian(record.AsSpan(0, 8), sample.TimestampMs);
                BinaryPrimitives.WriteSingleLittleEndian(record.AsSpan(8, 4), sample.Cpu);
                BinaryPrimitives.WriteSingleLittleEndian(record.AsSpan(12, 4), sample.Memory);
                BinaryPrimitives.WriteSingleLittleEndian(record.AsSpan(16, 4), sample.Disk);
                BinaryPrimitives.WriteSingleLittleEndian(record.AsSpan(20, 4), sample.Net);
                BinaryPrimitives.WriteSingleLittleEndian(record.AsSpan(24, 4), sample.Gpu);
                BinaryPrimitives.WriteSingleLittleEndian(record.AsSpan(28, 4), sample.NetRecv);
                BinaryPrimitives.WriteSingleLittleEndian(record.AsSpan(32, 4), sample.NetSend);
                stream.Write(record, 0, record.Length);
            }
        }
        if (appendCorruptTail && lastFile.Length > 0)
        {
            using var tail = new FileStream(lastFile, FileMode.Append, FileAccess.Write, FileShare.Read);
            tail.Write(new byte[] { 1, 2, 3, 4, 5 }, 0, 5);
        }
        return lastFile;
    }

    sealed class TempHistoryDir : IDisposable
    {
        public TempHistoryDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "awam-v021-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try { if (Directory.Exists(Path)) Directory.Delete(Path, true); } catch { }
        }
    }

    sealed class CountingSampler : IMonitorSampler
    {
        public int SampleCalls { get; private set; }
        public string Name => "counting";
        public bool IsDemo => false;

        public MonitorSnapshot Sample(DateTimeOffset timestamp)
        {
            SampleCalls++;
            var process = new ProcessInfo(
                Pid: 4242,
                ParentPid: 1,
                SessionId: 0,
                Name: "fake.exe",
                Meta: new ProcessMetadata("fake.exe", "Fake App", "fake process", 0),
                Category: ProcessCategory.Application,
                CpuPercent: 1.5,
                WorkingSetBytes: 100,
                CommitBytes: 200,
                DiskReadBytesPerSec: 0,
                DiskWriteBytesPerSec: 0,
                Threads: 1,
                Handles: 1,
                PriorityClass: 0,
                CreateTime100ns: 0,
                PrivateWorkingSetBytes: 100);
            return new MonitorSnapshot
            {
                Timestamp = timestamp,
                IsDemo = false,
                IsEmpty = false,
                Processes = [process],
                TotalProcesses = 1,
                TotalThreads = 1,
                TotalHandles = 1,
                CpuPercent = 10,
                CpuPerCore = [1f],
                MemoryTotalBytes = 1024,
                MemoryUsedBytes = 512,
                MemoryPercent = 50,
                SampleDurationMs = 1,
            };
        }

        public void Dispose() { }
    }

    [Fact]
    public void ToolsList_IncludesHistoryTools_AndRemainsReadOnly()
    {
        using var temp = new TempHistoryDir();
        var server = new McpServer("test", temp.Path);
        string? raw = server.HandleLine("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\",\"params\":{}}");
        Assert.NotNull(raw);
        using var doc = JsonDocument.Parse(raw!);
        var tools = doc.RootElement.GetProperty("result").GetProperty("tools");
        var byName = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var tool in tools.EnumerateArray())
            byName[tool.GetProperty("name").GetString()!] = tool;

        string[] original =
        [
            "list_processes", "get_process", "system_summary", "get_hardware",
            "list_services", "list_startup", "list_connections", "find_file_holders",
        ];
        string[] history =
        [
            "list_history_metrics", "get_history_series", "find_history_events",
            "get_history_moment", "get_history_processes",
        ];
        foreach (string name in original.Concat(history)) Assert.True(byName.ContainsKey(name), name);
        Assert.True(tools.GetArrayLength() >= original.Length + history.Length);
        foreach (string name in byName.Keys)
        {
            Assert.DoesNotContain("kill", name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("delete", name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("set_", name, StringComparison.OrdinalIgnoreCase);
        }
        foreach (var tool in tools.EnumerateArray())
        {
            var schema = tool.GetProperty("inputSchema");
            Assert.Equal("object", schema.GetProperty("type").GetString());
            Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
        }

        string[] privacyTools =
        [
            "list_processes", "get_process", "get_hardware", "list_services",
            "list_startup", "list_connections", "find_file_holders",
        ];
        foreach (string name in privacyTools)
        {
            var property = byName[name].GetProperty("inputSchema").GetProperty("properties").GetProperty("includeSensitive");
            Assert.Equal("boolean", property.GetProperty("type").GetString());
        }

        var seriesProps = byName["get_history_series"].GetProperty("inputSchema").GetProperty("properties");
        Assert.True(seriesProps.TryGetProperty("metric", out _));
        Assert.True(seriesProps.TryGetProperty("from", out _));
        Assert.True(seriesProps.TryGetProperty("to", out _));
        Assert.True(seriesProps.TryGetProperty("points", out _));
        var eventsProps = byName["find_history_events"].GetProperty("inputSchema").GetProperty("properties");
        Assert.True(eventsProps.TryGetProperty("thresholds", out var thresholds));
        Assert.False(thresholds.GetProperty("additionalProperties").GetBoolean());
        var momentSchema = byName["get_history_moment"].GetProperty("inputSchema");
        var required = momentSchema.GetProperty("required").EnumerateArray().Select(e => e.GetString() ?? "").ToArray();
        Assert.Contains("time", required);

        var unknown = CallTool(server, "kill_process", "{\"pid\":1}");
        Assert.True(unknown.IsError);
        Assert.Contains("Unknown tool", unknown.Payload, StringComparison.OrdinalIgnoreCase);

        var badMetric = CallTool(server, "get_history_series", "{\"metric\":\"bogus\"}");
        Assert.True(badMetric.IsError);
        var badPoints = CallTool(server, "get_history_series", "{\"points\":201}");
        Assert.True(badPoints.IsError);
        var missingTime = CallTool(server, "get_history_moment", "{}");
        Assert.True(missingTime.IsError);
    }

    [Fact]
    public void PrivacyHelpers_RedactUserProfileCommandsAndRemoteAddresses()
    {
        const string home = @"C:\Users\Alice";
        Assert.Equal(@"%USERPROFILE%\AppData\Local\app.exe", McpPrivacy.RedactPath(@"C:\Users\Alice\AppData\Local\app.exe", home));
        Assert.Equal(@"%USERPROFILE%\file.txt", McpPrivacy.RedactPath(@"c:\users\alice\file.txt", home));
        Assert.Equal(@"%USERPROFILE%/file.txt", McpPrivacy.RedactPath("C:/Users/Alice/file.txt", home));
        Assert.Equal(@"C:\Users\Alice2\file.txt", McpPrivacy.RedactPath(@"C:\Users\Alice2\file.txt", home));
        Assert.Equal(@"D:\data\x", McpPrivacy.RedactPath(@"D:\data\x", home));
        Assert.Equal("", McpPrivacy.RedactPath("", home));
        Assert.Null(McpPrivacy.RedactPath(null, home));

        Assert.Equal("\"%USERPROFILE%\\App.exe\" <args>",
            McpPrivacy.RedactCommand("\"C:\\Users\\Alice\\App.exe\" --token secret-arg", home));
        Assert.Equal(@"C:\Program Files\App\app.exe <args>",
            McpPrivacy.RedactCommand(@"C:\Program Files\App\app.exe --no-window secret", home));
        Assert.Equal(@"C:\Program Files\App\app.exe",
            McpPrivacy.RedactCommand(@"C:\Program Files\App\app.exe", home));
        Assert.Equal("foo.exe <args>", McpPrivacy.RedactCommand("foo.exe -a", home));
        Assert.Equal("%USERPROFILE%\\run.exe <args>",
            McpPrivacy.RedactCommand(@"C:\Users\Alice\run.exe --secret", home));

        Assert.Equal("<remote>", McpPrivacy.RedactRemoteAddress("203.0.113.5"));
        Assert.Equal("<remote>", McpPrivacy.RedactRemoteAddress("2001:db8::1"));
        Assert.Equal("", McpPrivacy.RedactRemoteAddress(""));
        Assert.Equal("", McpPrivacy.RedactRemoteAddress(null));
    }

    [Fact]
    public void McpTools_RedactSensitiveValuesByDefault_AndRestoreWithOptIn()
    {
        using var temp = new TempHistoryDir();
        var server = new McpServer("test", temp.Path);

        var hw = CallTool(server, "get_hardware");
        Assert.False(hw.IsError, hw.Payload);
        using (var doc = JsonDocument.Parse(hw.Payload))
        {
            Assert.Equal("<redacted>", doc.RootElement.GetProperty("machineName").GetString());
            Assert.Equal("<redacted>", doc.RootElement.GetProperty("userName").GetString());
            Assert.Equal("redacted", doc.RootElement.GetProperty("privacy").GetString());
        }

        var hwRaw = CallTool(server, "get_hardware", "{\"includeSensitive\":true}");
        Assert.False(hwRaw.IsError, hwRaw.Payload);
        using (var doc = JsonDocument.Parse(hwRaw.Payload))
        {
            Assert.NotEqual("<redacted>", doc.RootElement.GetProperty("machineName").GetString());
            Assert.NotEqual("<redacted>", doc.RootElement.GetProperty("userName").GetString());
            Assert.Equal("sensitive", doc.RootElement.GetProperty("privacy").GetString());
        }

        var badFlag = CallTool(server, "get_hardware", "{\"includeSensitive\":\"secret-value-xyz\"}");
        Assert.True(badFlag.IsError);
        Assert.DoesNotContain("secret-value-xyz", badFlag.Payload);

        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var startup = CallTool(server, "list_startup");
        Assert.False(startup.IsError, startup.Payload);
        using (var doc = JsonDocument.Parse(startup.Payload))
        {
            Assert.Equal("redacted", doc.RootElement.GetProperty("privacy").GetString());
            foreach (var item in doc.RootElement.GetProperty("items").EnumerateArray())
            {
                string location = item.GetProperty("location").GetString() ?? "";
                string targetPath = item.GetProperty("targetPath").GetString() ?? "";
                if (!string.IsNullOrEmpty(profile))
                {
                    Assert.DoesNotContain(profile, location, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain(profile, targetPath, StringComparison.OrdinalIgnoreCase);
                }
            }
        }
        var startupRaw = CallTool(server, "list_startup", "{\"includeSensitive\":true}");
        Assert.False(startupRaw.IsError, startupRaw.Payload);
        using (var doc = JsonDocument.Parse(startupRaw.Payload))
            Assert.Equal("sensitive", doc.RootElement.GetProperty("privacy").GetString());

        var services = CallTool(server, "list_services");
        Assert.False(services.IsError, services.Payload);
        using (var doc = JsonDocument.Parse(services.Payload))
        {
            Assert.Equal("redacted", doc.RootElement.GetProperty("privacy").GetString());
            foreach (var service in doc.RootElement.GetProperty("services").EnumerateArray())
            {
                string binaryPath = service.GetProperty("binaryPath").GetString() ?? "";
                if (!string.IsNullOrEmpty(profile))
                    Assert.DoesNotContain(profile, binaryPath, StringComparison.OrdinalIgnoreCase);
            }
        }

        var connections = CallTool(server, "list_connections", "{\"limit\":1000}");
        Assert.False(connections.IsError, connections.Payload);
        using (var doc = JsonDocument.Parse(connections.Payload))
        {
            Assert.Equal("redacted", doc.RootElement.GetProperty("privacy").GetString());
            foreach (var connection in doc.RootElement.GetProperty("connections").EnumerateArray())
            {
                string remote = connection.GetProperty("remoteAddress").GetString() ?? "";
                Assert.True(remote.Length == 0 || remote == "<remote>", remote);
            }
        }
        var connectionsRaw = CallTool(server, "list_connections", "{\"limit\":1000,\"includeSensitive\":true}");
        Assert.False(connectionsRaw.IsError, connectionsRaw.Payload);
        using (var doc = JsonDocument.Parse(connectionsRaw.Payload))
            Assert.Equal("sensitive", doc.RootElement.GetProperty("privacy").GetString());

        if (OperatingSystem.IsWindows())
        {
            var process = CallTool(server, "get_process", "{\"pid\":" + Environment.ProcessId + "}");
            Assert.False(process.IsError, process.Payload);
            using (var doc = JsonDocument.Parse(process.Payload))
            {
                Assert.True(doc.RootElement.GetProperty("found").GetBoolean());
                Assert.Equal("redacted", doc.RootElement.GetProperty("privacy").GetString());
                if (doc.RootElement.TryGetProperty("path", out var path))
                {
                    string value = path.GetString() ?? "";
                    if (!string.IsNullOrEmpty(profile) && value.Contains(profile, StringComparison.OrdinalIgnoreCase))
                        Assert.Fail("default get_process path leaked the user profile: " + value);
                    if (value.StartsWith("%USERPROFILE%", StringComparison.OrdinalIgnoreCase))
                        Assert.DoesNotContain(profile, value, StringComparison.OrdinalIgnoreCase);
                }
            }
            var processRaw = CallTool(server, "get_process", "{\"pid\":" + Environment.ProcessId + ",\"includeSensitive\":true}");
            Assert.False(processRaw.IsError, processRaw.Payload);
            using (var doc = JsonDocument.Parse(processRaw.Payload))
                Assert.Equal("sensitive", doc.RootElement.GetProperty("privacy").GetString());
        }
    }

    [Fact]
    public void McpErrors_DoNotLeakUserProfileOrRawArguments()
    {
        using var temp = new TempHistoryDir();
        var server = new McpServer("test", temp.Path);
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(profile))
        {
            string missing = Path.Combine(profile, "awam-missing-" + Guid.NewGuid().ToString("N") + ".txt");
            var holder = CallTool(server, "find_file_holders", "{\"path\":" + JsonSerializer.Serialize(missing) + "}");
            Assert.False(holder.IsError, holder.Payload);
            Assert.DoesNotContain(profile, holder.Payload, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(profile, holder.Raw, StringComparison.OrdinalIgnoreCase);
            using var doc = JsonDocument.Parse(holder.Payload);
            Assert.False(doc.RootElement.GetProperty("success").GetBoolean());
            string error = doc.RootElement.GetProperty("error").GetString() ?? "";
            Assert.DoesNotContain(profile, error, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("%USERPROFILE%", error, StringComparison.OrdinalIgnoreCase);
        }

        var badTime = CallTool(server, "get_history_series", "{\"from\":\"secret-token-abc\"}");
        Assert.True(badTime.IsError);
        Assert.DoesNotContain("secret-token-abc", badTime.Payload);

        var missingPath = CallTool(server, "find_file_holders", "{}");
        Assert.True(missingPath.IsError);
    }

    [Fact]
    public void HistoryMetrics_ReportsRangeCountAndToleratesCorruptShards()
    {
        using var temp = new TempHistoryDir();
        long t0 = FixedBaseMs();
        var samples = new List<HistorySample>
        {
            Sample(t0, 10, 20, 1, 0.5f, 0),
            Sample(t0 + 1000, 85, 90, 2, 1, 5),
            Sample(t0 + 2000, 40, 50, 0.5f, 0.2f, 0),
            Sample(t0 + 86_400_000, 30, 40, 1, 1, 1),
        };
        WriteJournal(temp.Path, samples, appendCorruptTail: true);
        byte[] header = [(byte)'A', (byte)'W', (byte)'A', (byte)'M', (byte)'H', (byte)'1', 0, 0];
        File.WriteAllBytes(Path.Combine(temp.Path, "history-20261214.bin"), header); // header only, no records
        File.WriteAllBytes(Path.Combine(temp.Path, "history-20261213.bin"), new byte[] { 9, 9, 9, 9, 9, 9, 9, 9 }); // bad magic
        File.WriteAllBytes(Path.Combine(temp.Path, "history-20261212.bin"), new byte[] { 1, 2, 3 }); // too short

        var server = new McpServer("test", temp.Path);
        var result = CallTool(server, "list_history_metrics");
        Assert.False(result.IsError, result.Payload);
        using (var doc = JsonDocument.Parse(result.Payload))
        {
            var root = doc.RootElement;
            Assert.True(root.GetProperty("available").GetBoolean());
            Assert.Equal("ok", root.GetProperty("status").GetString());
            Assert.Equal(4, root.GetProperty("sampleCount").GetInt64());
            Assert.Equal(t0, root.GetProperty("earliestTimestampMs").GetInt64());
            Assert.Equal(t0 + 86_400_000, root.GetProperty("latestTimestampMs").GetInt64());
            Assert.False(string.IsNullOrEmpty(root.GetProperty("earliestTimestampIso").GetString()));
            Assert.False(string.IsNullOrEmpty(root.GetProperty("latestTimestampIso").GetString()));
            var metrics = root.GetProperty("metrics").EnumerateArray().Select(e => e.GetString()).ToArray();
            foreach (string metric in new[] { "cpu", "memory", "disk", "net", "gpu", "netRecv", "netSend" })
                Assert.Contains(metric, metrics);
            Assert.Equal("percent", root.GetProperty("metricUnits").GetProperty("cpu").GetString());
            Assert.Equal("MiB/s", root.GetProperty("metricUnits").GetProperty("disk").GetString());
            var source = root.GetProperty("dataSource");
            Assert.Equal("AWAMH1", source.GetProperty("format").GetString());
            Assert.Equal(36, source.GetProperty("recordSizeBytes").GetInt32());
            Assert.False(string.IsNullOrEmpty(source.GetProperty("directory").GetString()));
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(profile))
                Assert.DoesNotContain(profile, source.GetProperty("directory").GetString() ?? "", StringComparison.OrdinalIgnoreCase);
        }

        using var empty = new TempHistoryDir();
        var emptyServer = new McpServer("test", empty.Path);
        var emptyResult = CallTool(emptyServer, "list_history_metrics");
        Assert.False(emptyResult.IsError, emptyResult.Payload);
        using (var doc = JsonDocument.Parse(emptyResult.Payload))
        {
            Assert.False(doc.RootElement.GetProperty("available").GetBoolean());
            Assert.Equal(0, doc.RootElement.GetProperty("sampleCount").GetInt64());
            Assert.Equal("empty", doc.RootElement.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("earliestTimestampMs").ValueKind);
        }

        string missingDir = Path.Combine(Path.GetTempPath(), "awam-v021-missing-" + Guid.NewGuid().ToString("N"));
        var missingServer = new McpServer("test", missingDir);
        var missingResult = CallTool(missingServer, "list_history_metrics");
        Assert.False(missingResult.IsError, missingResult.Payload);
        using (var doc = JsonDocument.Parse(missingResult.Payload))
        {
            Assert.False(doc.RootElement.GetProperty("available").GetBoolean());
            Assert.Equal("missing", doc.RootElement.GetProperty("status").GetString());
        }

        using var corrupt = new TempHistoryDir();
        File.WriteAllBytes(Path.Combine(corrupt.Path, "history-20261215.bin"), new byte[] { 9, 9, 9, 9, 9, 9, 9, 9, 9 });
        var corruptServer = new McpServer("test", corrupt.Path);
        var corruptResult = CallTool(corruptServer, "list_history_metrics");
        Assert.False(corruptResult.IsError, corruptResult.Payload);
        using (var doc = JsonDocument.Parse(corruptResult.Payload))
        {
            Assert.False(doc.RootElement.GetProperty("available").GetBoolean());
            Assert.Equal(0, doc.RootElement.GetProperty("sampleCount").GetInt64());
            Assert.Equal("empty", doc.RootElement.GetProperty("status").GetString());
        }
    }

    [Fact]
    public void HistorySeries_AggregatesPointsAndValidatesArguments()
    {
        using var temp = new TempHistoryDir();
        long t0 = FixedBaseMs();
        var samples = new List<HistorySample>
        {
            Sample(t0, 10, 30, 1, 2, 0, 1, 1),
            Sample(t0 + 1000, 20, 40, 2, 3, 0, 1.5f, 1.5f),
            Sample(t0 + 2000, 30, 50, 3, 4, 0, 2, 2),
            Sample(t0 + 3000, 40, 60, 4, 5, 0, 2.5f, 2.5f),
        };
        WriteJournal(temp.Path, samples);
        var server = new McpServer("test", temp.Path);

        var result = CallTool(server, "get_history_series",
            "{\"metric\":\"cpu\",\"from\":" + t0 + ",\"to\":" + (t0 + 3000) + ",\"points\":2}");
        Assert.False(result.IsError, result.Payload);
        using (var doc = JsonDocument.Parse(result.Payload))
        {
            var root = doc.RootElement;
            Assert.True(root.GetProperty("available").GetBoolean());
            Assert.Equal("cpu", root.GetProperty("metric").GetString());
            Assert.Equal("percent", root.GetProperty("unit").GetString());
            Assert.Equal(4, root.GetProperty("sampleCount").GetInt64());
            Assert.False(string.IsNullOrEmpty(root.GetProperty("fromTimestampIso").GetString()));
            Assert.False(string.IsNullOrEmpty(root.GetProperty("toTimestampIso").GetString()));
            var aggregate = root.GetProperty("aggregate");
            Assert.Equal(4, aggregate.GetProperty("count").GetInt64());
            Assert.Equal(25, aggregate.GetProperty("avg").GetDouble(), 3);
            Assert.Equal(40, aggregate.GetProperty("max").GetDouble(), 3);
            Assert.Equal(10, aggregate.GetProperty("min").GetDouble(), 3);
            var points = root.GetProperty("points");
            Assert.Equal(2, points.GetArrayLength());
            Assert.Equal(2, points[0].GetProperty("count").GetInt32());
            Assert.Equal(15, points[0].GetProperty("avg").GetDouble(), 3);
            Assert.Equal(20, points[0].GetProperty("max").GetDouble(), 3);
            Assert.Equal(10, points[0].GetProperty("min").GetDouble(), 3);
            Assert.Equal(2, points[1].GetProperty("count").GetInt32());
            Assert.Equal(35, points[1].GetProperty("avg").GetDouble(), 3);
            Assert.Equal(40, points[1].GetProperty("max").GetDouble(), 3);
            Assert.Equal(30, points[1].GetProperty("min").GetDouble(), 3);
            Assert.False(string.IsNullOrEmpty(points[0].GetProperty("startIso").GetString()));
        }

        string isoFrom = DateTimeOffset.FromUnixTimeMilliseconds(t0).UtcDateTime.ToString("O");
        var isoResult = CallTool(server, "get_history_series",
            "{\"metric\":\"CPU\",\"from\":" + JsonSerializer.Serialize(isoFrom) + ",\"to\":" + (t0 + 3000) + ",\"points\":4}");
        Assert.False(isoResult.IsError, isoResult.Payload);
        using (var doc = JsonDocument.Parse(isoResult.Payload))
        {
            Assert.Equal(4, doc.RootElement.GetProperty("sampleCount").GetInt64());
            Assert.Equal(4, doc.RootElement.GetProperty("points").GetArrayLength());
            Assert.Equal(10, doc.RootElement.GetProperty("points")[0].GetProperty("avg").GetDouble(), 3);
            Assert.Equal(40, doc.RootElement.GetProperty("points")[3].GetProperty("avg").GetDouble(), 3);
        }

        var netRecv = CallTool(server, "get_history_series",
            "{\"metric\":\"NETRECV\",\"from\":" + t0 + ",\"to\":" + (t0 + 3000) + ",\"points\":1}");
        Assert.False(netRecv.IsError, netRecv.Payload);
        using (var doc = JsonDocument.Parse(netRecv.Payload))
        {
            Assert.Equal("netRecv", doc.RootElement.GetProperty("metric").GetString());
            Assert.Equal("MiB/s", doc.RootElement.GetProperty("unit").GetString());
            Assert.Equal(1.75, doc.RootElement.GetProperty("aggregate").GetProperty("avg").GetDouble(), 3);
            Assert.Equal(2.5, doc.RootElement.GetProperty("aggregate").GetProperty("max").GetDouble(), 3);
            Assert.Equal(1, doc.RootElement.GetProperty("aggregate").GetProperty("min").GetDouble(), 3);
        }

        var badPointsLow = CallTool(server, "get_history_series", "{\"points\":0}");
        Assert.True(badPointsLow.IsError);
        var badPointsHigh = CallTool(server, "get_history_series", "{\"points\":201}");
        Assert.True(badPointsHigh.IsError);
        var badMetric = CallTool(server, "get_history_series", "{\"metric\":\"temperature\"}");
        Assert.True(badMetric.IsError);
        var reversed = CallTool(server, "get_history_series", "{\"from\":" + (t0 + 1000) + ",\"to\":" + t0 + "}");
        Assert.True(reversed.IsError);
        var badFrom = CallTool(server, "get_history_series", "{\"from\":\"secret-token-xyz\"}");
        Assert.True(badFrom.IsError);
        Assert.DoesNotContain("secret-token-xyz", badFrom.Payload);
        var tooLong = CallTool(server, "get_history_series",
            "{\"from\":" + t0 + ",\"to\":" + (t0 + 91L * 86_400_000) + "}");
        Assert.True(tooLong.IsError);

        using var empty = new TempHistoryDir();
        var emptyServer = new McpServer("test", empty.Path);
        var emptySeries = CallTool(emptyServer, "get_history_series", "{\"metric\":\"cpu\",\"points\":5}");
        Assert.False(emptySeries.IsError, emptySeries.Payload);
        using (var doc = JsonDocument.Parse(emptySeries.Payload))
        {
            Assert.False(doc.RootElement.GetProperty("available").GetBoolean());
            Assert.Equal(0, doc.RootElement.GetProperty("sampleCount").GetInt64());
            Assert.Equal(0, doc.RootElement.GetProperty("points").GetArrayLength());
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("aggregate").GetProperty("avg").ValueKind);
        }
    }

    [Fact]
    public void HistoryEvents_FindsPeaksThresholdsAndLimits()
    {
        using var temp = new TempHistoryDir();
        long t0 = FixedBaseMs();
        float[] cpu = [50, 85, 90, 82, 20, 88, 70, 86];
        float[] memory = [30, 91, 92, 93, 30, 40, 30, 30];
        var samples = new List<HistorySample>();
        for (int i = 0; i < cpu.Length; i++) samples.Add(Sample(t0 + i * 1000L, cpu[i], memory[i]));
        WriteJournal(temp.Path, samples);
        var server = new McpServer("test", temp.Path);

        var result = CallTool(server, "find_history_events",
            "{\"from\":" + t0 + ",\"to\":" + (t0 + 7000) + "}");
        Assert.False(result.IsError, result.Payload);
        using (var doc = JsonDocument.Parse(result.Payload))
        {
            var root = doc.RootElement;
            Assert.True(root.GetProperty("available").GetBoolean());
            Assert.Equal(80, root.GetProperty("thresholds").GetProperty("cpu").GetDouble());
            Assert.Equal(85, root.GetProperty("thresholds").GetProperty("memory").GetDouble());
            Assert.Equal(80, root.GetProperty("thresholds").GetProperty("gpu").GetDouble());
            Assert.Equal(50, root.GetProperty("thresholds").GetProperty("disk").GetDouble());
            Assert.Equal(50, root.GetProperty("thresholds").GetProperty("net").GetDouble());
            var events = root.GetProperty("events").EnumerateArray().ToList();
            var cpuEvents = events.Where(e => e.GetProperty("metric").GetString() == "cpu").ToList();
            var memoryEvents = events.Where(e => e.GetProperty("metric").GetString() == "memory").ToList();
            Assert.Equal(3, cpuEvents.Count);
            Assert.Single(memoryEvents);
            Assert.Equal(4, root.GetProperty("totalEvents").GetInt64());

            var firstCpu = cpuEvents[0];
            Assert.Equal(t0 + 1000, firstCpu.GetProperty("startMs").GetInt64());
            Assert.Equal(t0 + 3000, firstCpu.GetProperty("endMs").GetInt64());
            Assert.Equal(2000, firstCpu.GetProperty("durationMs").GetInt64());
            Assert.Equal(90, firstCpu.GetProperty("peak").GetDouble(), 3);
            Assert.Equal(t0 + 2000, firstCpu.GetProperty("peakTimestampMs").GetInt64());
            Assert.Equal(3, firstCpu.GetProperty("samples").GetInt32());
            Assert.Equal(80, firstCpu.GetProperty("threshold").GetDouble());
            Assert.False(string.IsNullOrEmpty(firstCpu.GetProperty("startIso").GetString()));
            Assert.False(string.IsNullOrEmpty(firstCpu.GetProperty("endIso").GetString()));
            Assert.False(string.IsNullOrEmpty(firstCpu.GetProperty("peakTimestampIso").GetString()));

            var memoryEvent = memoryEvents[0];
            Assert.Equal(t0 + 1000, memoryEvent.GetProperty("startMs").GetInt64());
            Assert.Equal(t0 + 3000, memoryEvent.GetProperty("endMs").GetInt64());
            Assert.Equal(93, memoryEvent.GetProperty("peak").GetDouble(), 3);
            Assert.Equal(3, memoryEvent.GetProperty("samples").GetInt32());
        }

        var custom = CallTool(server, "find_history_events",
            "{\"from\":" + t0 + ",\"to\":" + (t0 + 7000) + ",\"thresholds\":{\"cpu\":89}}");
        Assert.False(custom.IsError, custom.Payload);
        using (var doc = JsonDocument.Parse(custom.Payload))
        {
            var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
            Assert.Single(events);
            Assert.Equal("cpu", events[0].GetProperty("metric").GetString());
            Assert.Equal(t0 + 2000, events[0].GetProperty("startMs").GetInt64());
            Assert.Equal(t0 + 2000, events[0].GetProperty("endMs").GetInt64());
            Assert.Equal(0, events[0].GetProperty("durationMs").GetInt64());
            Assert.Equal(1, events[0].GetProperty("samples").GetInt32());
            Assert.Equal(90, events[0].GetProperty("peak").GetDouble(), 3);
            Assert.Equal(89, events[0].GetProperty("threshold").GetDouble());
        }

        var topOne = CallTool(server, "find_history_events",
            "{\"from\":" + t0 + ",\"to\":" + (t0 + 7000) + ",\"limit\":1}");
        Assert.False(topOne.IsError, topOne.Payload);
        using (var doc = JsonDocument.Parse(topOne.Payload))
        {
            var events = doc.RootElement.GetProperty("events").EnumerateArray().ToList();
            Assert.Single(events);
            Assert.Equal("memory", events[0].GetProperty("metric").GetString());
            Assert.Equal(93, events[0].GetProperty("peak").GetDouble(), 3);
            Assert.Equal(4, doc.RootElement.GetProperty("totalEvents").GetInt64());
        }

        var badLimitLow = CallTool(server, "find_history_events", "{\"limit\":0}");
        Assert.True(badLimitLow.IsError);
        var badLimitHigh = CallTool(server, "find_history_events", "{\"limit\":101}");
        Assert.True(badLimitHigh.IsError);
        var badThresholdNegative = CallTool(server, "find_history_events", "{\"thresholds\":{\"cpu\":-1}}");
        Assert.True(badThresholdNegative.IsError);
        var badThresholdPercent = CallTool(server, "find_history_events", "{\"thresholds\":{\"cpu\":101}}");
        Assert.True(badThresholdPercent.IsError);
        var badThresholdMetric = CallTool(server, "find_history_events", "{\"thresholds\":{\"bogus\":50}}");
        Assert.True(badThresholdMetric.IsError);
        var emptyThresholds = CallTool(server, "find_history_events", "{\"thresholds\":{}}");
        Assert.True(emptyThresholds.IsError);
        var arrayThresholds = CallTool(server, "find_history_events", "{\"thresholds\":[]}");
        Assert.True(arrayThresholds.IsError);

        using var empty = new TempHistoryDir();
        var emptyServer = new McpServer("test", empty.Path);
        var emptyEvents = CallTool(emptyServer, "find_history_events", "{\"thresholds\":{\"cpu\":80}}");
        Assert.False(emptyEvents.IsError, emptyEvents.Payload);
        using (var doc = JsonDocument.Parse(emptyEvents.Payload))
        {
            Assert.False(doc.RootElement.GetProperty("available").GetBoolean());
            Assert.Equal(0, doc.RootElement.GetProperty("events").GetArrayLength());
        }
    }

    [Fact]
    public void HistoryMoment_ReturnsNearestMetricsAndToleranceFallback()
    {
        using var temp = new TempHistoryDir();
        long t0 = FixedBaseMs();
        var samples = new List<HistorySample>
        {
            Sample(t0, 11.5f, 22.5f, 3, 4, 5, 6, 7),
            Sample(t0 + 2000, 12.5f, 23.5f, 3.5f, 4.5f, 5.5f, 6.5f, 7.5f),
            Sample(t0 + 10_000, 99, 99, 99, 99, 99, 99, 99),
        };
        WriteJournal(temp.Path, samples);
        var server = new McpServer("test", temp.Path);

        var result = CallTool(server, "get_history_moment", "{\"time\":" + (t0 + 3200) + "}");
        Assert.False(result.IsError, result.Payload);
        using (var doc = JsonDocument.Parse(result.Payload))
        {
            var root = doc.RootElement;
            Assert.True(root.GetProperty("found").GetBoolean());
            Assert.Equal(t0 + 2000, root.GetProperty("timestampMs").GetInt64());
            Assert.Equal(-1200, root.GetProperty("deltaMs").GetInt64());
            Assert.Equal(5000, root.GetProperty("toleranceMs").GetInt64());
            Assert.Equal(12.5, root.GetProperty("cpu").GetDouble(), 3);
            Assert.Equal(23.5, root.GetProperty("memory").GetDouble(), 3);
            Assert.Equal(3.5, root.GetProperty("disk").GetDouble(), 3);
            Assert.Equal(4.5, root.GetProperty("net").GetDouble(), 3);
            Assert.Equal(5.5, root.GetProperty("gpu").GetDouble(), 3);
            Assert.Equal(6.5, root.GetProperty("netRecv").GetDouble(), 3);
            Assert.Equal(7.5, root.GetProperty("netSend").GetDouble(), 3);
            Assert.False(string.IsNullOrEmpty(root.GetProperty("timestampIso").GetString()));
            Assert.Equal(t0 + 3200, root.GetProperty("requestedTimestampMs").GetInt64());
        }

        string iso = DateTimeOffset.FromUnixTimeMilliseconds(t0 + 2000).UtcDateTime.ToString("O");
        var exact = CallTool(server, "get_history_moment",
            "{\"time\":" + JsonSerializer.Serialize(iso) + ",\"toleranceMs\":0}");
        Assert.False(exact.IsError, exact.Payload);
        using (var doc = JsonDocument.Parse(exact.Payload))
        {
            Assert.True(doc.RootElement.GetProperty("found").GetBoolean());
            Assert.Equal(t0 + 2000, doc.RootElement.GetProperty("timestampMs").GetInt64());
            Assert.Equal(0, doc.RootElement.GetProperty("deltaMs").GetInt64());
            Assert.Equal(0, doc.RootElement.GetProperty("toleranceMs").GetInt64());
        }

        var tooFar = CallTool(server, "get_history_moment", "{\"time\":" + (t0 + 30_000) + "}");
        Assert.False(tooFar.IsError, tooFar.Payload);
        using (var doc = JsonDocument.Parse(tooFar.Payload))
        {
            Assert.False(doc.RootElement.GetProperty("found").GetBoolean());
            Assert.False(doc.RootElement.TryGetProperty("timestampMs", out _));
            Assert.False(string.IsNullOrEmpty(doc.RootElement.GetProperty("reason").GetString()));
        }

        Assert.True(CallTool(server, "get_history_moment", "{}").IsError);
        Assert.True(CallTool(server, "get_history_moment", "{\"time\":" + t0 + ",\"toleranceMs\":-1}").IsError);
        Assert.True(CallTool(server, "get_history_moment", "{\"time\":" + t0 + ",\"toleranceMs\":3600001}").IsError);
        Assert.True(CallTool(server, "get_history_moment", "{\"time\":\"not-a-time\"}").IsError);
        Assert.True(CallTool(server, "get_history_moment", "{\"time\":\"12:00\"}").IsError);

        using var empty = new TempHistoryDir();
        var emptyServer = new McpServer("test", empty.Path);
        var emptyMoment = CallTool(emptyServer, "get_history_moment", "{\"time\":" + t0 + "}");
        Assert.False(emptyMoment.IsError, emptyMoment.Payload);
        using (var doc = JsonDocument.Parse(emptyMoment.Payload))
            Assert.False(doc.RootElement.GetProperty("found").GetBoolean());
    }

    [Fact]
    public void HistoryProcesses_ReportsUnavailableWithoutFabricating()
    {
        using var temp = new TempHistoryDir();
        var server = new McpServer("test", temp.Path);
        var result = CallTool(server, "get_history_processes");
        Assert.False(result.IsError, result.Payload);
        using var doc = JsonDocument.Parse(result.Payload);
        Assert.False(doc.RootElement.GetProperty("available").GetBoolean());
        Assert.Contains("not persisted", doc.RootElement.GetProperty("reason").GetString() ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.False(doc.RootElement.TryGetProperty("processes", out _));
        Assert.False(doc.RootElement.TryGetProperty("events", out _));
    }

    [Fact]
    public void HistoryDirectory_CanBeOverriddenByEnvironmentVariable()
    {
        string directory = Path.Combine(Path.GetTempPath(), "awam-v021-env-" + Guid.NewGuid().ToString("N"));
        string? previous = Environment.GetEnvironmentVariable(McpHistoryReader.DirectoryEnvVariable);
        try
        {
            Environment.SetEnvironmentVariable(McpHistoryReader.DirectoryEnvVariable, directory);
            Assert.Equal(Path.GetFullPath(directory), McpHistoryReader.ResolveDirectory());
            var reader = new McpHistoryReader();
            Assert.Equal(Path.GetFullPath(directory), reader.DirectoryPath);
            var server = new McpServer("test");
            var result = CallTool(server, "list_history_metrics");
            Assert.False(result.IsError, result.Payload);
            using var doc = JsonDocument.Parse(result.Payload);
            Assert.False(doc.RootElement.GetProperty("available").GetBoolean());
            Assert.Equal("missing", doc.RootElement.GetProperty("status").GetString());
        }
        finally
        {
            Environment.SetEnvironmentVariable(McpHistoryReader.DirectoryEnvVariable, previous);
        }
    }

    [Fact]
    public void McpServer_ReusesSnapshotWithinTtl_AndResamplesAfterExpiry()
    {
        using var temp = new TempHistoryDir();
        var sampler = new CountingSampler();
        long tick = 0;
        var server = new McpServer("test", () => sampler, TimeSpan.FromMilliseconds(1500), temp.Path, () => tick);

        string payloadOf(string? response)
        {
            Assert.NotNull(response);
            using var doc = JsonDocument.Parse(response!);
            var result = doc.RootElement.GetProperty("result");
            Assert.False(result.TryGetProperty("isError", out var isError) && isError.GetBoolean(), response);
            return result.GetProperty("content")[0].GetProperty("text").GetString() ?? "";
        }

        string first = payloadOf(server.HandleLine("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"list_processes\",\"arguments\":{\"limit\":1}}}"));
        Assert.Equal(2, sampler.SampleCalls);
        string second = payloadOf(server.HandleLine("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/call\",\"params\":{\"name\":\"list_processes\",\"arguments\":{\"limit\":1}}}"));
        Assert.Equal(2, sampler.SampleCalls);
        string summary = payloadOf(server.HandleLine("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"system_summary\",\"arguments\":{}}}"));
        Assert.Equal(2, sampler.SampleCalls);
        string process = payloadOf(server.HandleLine("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"get_process\",\"arguments\":{\"pid\":4242}}}"));
        Assert.Equal(2, sampler.SampleCalls);

        string Timestamp(string payload)
        {
            using var doc = JsonDocument.Parse(payload);
            return doc.RootElement.GetProperty("timestampUtc").GetString() ?? "";
        }
        Assert.Equal(Timestamp(first), Timestamp(second));
        Assert.Equal(Timestamp(first), Timestamp(summary));
        using (var doc = JsonDocument.Parse(process))
            Assert.True(doc.RootElement.GetProperty("found").GetBoolean());

        tick = 2000;
        payloadOf(server.HandleLine("{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"tools/call\",\"params\":{\"name\":\"system_summary\",\"arguments\":{}}}"));
        Assert.Equal(4, sampler.SampleCalls);
    }

    [Fact]
    public void McpServer_LiveSamplingUnavailable_ReturnsStructuredToolError()
    {
        using var temp = new TempHistoryDir();
        var demo = new DemoSystemSampler(DateTimeOffset.UtcNow);
        var server = new McpServer("test", () => demo, TimeSpan.FromSeconds(5), temp.Path);
        var result = CallTool(server, "list_processes");
        Assert.True(result.IsError);
        using var doc = JsonDocument.Parse(result.Payload);
        Assert.Contains("unavailable", doc.RootElement.GetProperty("error").GetString() ?? "", StringComparison.OrdinalIgnoreCase);
    }
}
