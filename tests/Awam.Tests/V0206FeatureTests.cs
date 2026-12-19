using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Awam.App;
using Awam.Core;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.UI;
using Xunit;

namespace Awam.Tests;

public class V0206FeatureTests
{
    [Fact]
    public void HandleScan_FindsSharedOpenOutsideRestartManager()
    {
        if (!OperatingSystem.IsWindows()) return;
        string dir = Path.Combine(Path.GetTempPath(), "awam-handle-scan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "shared.txt");
        File.WriteAllText(file, "shared");
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            var holders = new List<FileHolder>();
            var seen = new HashSet<int>();
            _ = WindowsFileHandleScanner.ScanInto(file, [file], false, holders, seen);
            var self = holders.FirstOrDefault(h => h.Pid == Environment.ProcessId);
            Assert.NotNull(self);
            Assert.Equal("句柄扫描", self!.Source);
            Assert.False(string.IsNullOrWhiteSpace(self.ApplicationPath));

            var result = FileLockService.FindHolderProcesses(file);
            Assert.True(result.Success, result.Error);
            Assert.Contains(result.Holders, h => h.Pid == Environment.ProcessId);
            Assert.All(result.Holders, h => Assert.False(string.IsNullOrWhiteSpace(h.Source)));

            // Folder scan matches directory descendants and reports handle-scan holders for shared opens.
            var folder = FileLockService.FindHolderProcesses(dir);
            Assert.True(folder.Success, folder.Error);
            Assert.True(folder.Recursive);
            Assert.Contains(folder.Holders, h => h.Pid == Environment.ProcessId);
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void McpServer_InitializeListNotificationsAndErrors()
    {
        string input = string.Join('\n', new[]
        {
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2024-11-05\",\"clientInfo\":{\"name\":\"test\",\"version\":\"1\"}}}",
            "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}",
            "{\"jsonrpc\":\"2.0\",\"id\":\"list-1\",\"method\":\"tools/list\",\"params\":{}}",
            "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"ping\"}",
            "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"unknown/method\"}",
            "not json",
        }) + "\n";
        var writer = new StringWriter();
        new McpServer("9.9.9-test").Serve(new StringReader(input), writer);
        string[] lines = writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(5, lines.Length);

        using (var init = JsonDocument.Parse(lines[0]))
        {
            var root = init.RootElement;
            Assert.Equal("2.0", root.GetProperty("jsonrpc").GetString());
            var result = root.GetProperty("result");
            Assert.Equal("2024-11-05", result.GetProperty("protocolVersion").GetString());
            Assert.Equal("awam", result.GetProperty("serverInfo").GetProperty("name").GetString());
            Assert.Equal("9.9.9-test", result.GetProperty("serverInfo").GetProperty("version").GetString());
            Assert.False(result.GetProperty("capabilities").GetProperty("tools").GetProperty("listChanged").GetBoolean());
        }

        using (var list = JsonDocument.Parse(lines[1]))
        {
            Assert.Equal("list-1", list.RootElement.GetProperty("id").GetString());
            var tools = list.RootElement.GetProperty("result").GetProperty("tools");
            var names = tools.EnumerateArray().Select(t => t.GetProperty("name").GetString() ?? "").ToArray<string>();
            Assert.Equal(
                ["list_processes", "get_process", "system_summary", "get_hardware", "list_services", "list_startup", "list_connections", "find_file_holders",
                 "list_history_metrics", "get_history_series", "find_history_events", "get_history_moment", "get_history_processes"],
                names);
            Assert.All(names, n => Assert.DoesNotContain("kill", n, StringComparison.OrdinalIgnoreCase));
            Assert.All(names, n => Assert.DoesNotContain("delete", n, StringComparison.OrdinalIgnoreCase));
            Assert.All(names, n => Assert.DoesNotContain("set_", n, StringComparison.OrdinalIgnoreCase));
        }

        using (var ping = JsonDocument.Parse(lines[2]))
            Assert.Equal(2, ping.RootElement.GetProperty("id").GetInt32());
        using (var unknown = JsonDocument.Parse(lines[3]))
            Assert.Equal(-32601, unknown.RootElement.GetProperty("error").GetProperty("code").GetInt32());
        using (var parse = JsonDocument.Parse(lines[4]))
        {
            Assert.True(parse.RootElement.GetProperty("id").ValueKind == JsonValueKind.Null);
            Assert.Equal(-32700, parse.RootElement.GetProperty("error").GetProperty("code").GetInt32());
        }
    }

    [Fact]
    public void McpServer_ToolCallsReturnReadOnlyLiveData()
    {
        if (!OperatingSystem.IsWindows()) return;
        var server = new McpServer("test");
        string Call(string tool, string args = "{}")
        {
            string request = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"" + tool + "\",\"arguments\":" + args + "}}";
            string? response = server.HandleLine(request);
            Assert.NotNull(response);
            using var doc = JsonDocument.Parse(response!);
            var result = doc.RootElement.GetProperty("result");
            Assert.False(result.TryGetProperty("isError", out var err) && err.GetBoolean(), response);
            return result.GetProperty("content")[0].GetProperty("text").GetString() ?? "";
        }

        using (var summary = JsonDocument.Parse(Call("system_summary")))
        {
            var root = summary.RootElement;
            Assert.True(root.GetProperty("memoryTotalBytes").GetInt64() > 0);
            Assert.True(root.GetProperty("totalProcesses").GetInt32() > 0);
            Assert.True(root.GetProperty("cpuPerCore").GetArrayLength() > 0);
            Assert.True(root.GetProperty("diskDevices").GetArrayLength() > 0);
        }

        using (var list = JsonDocument.Parse(Call("list_processes", "{\"limit\":3,\"sort\":\"id\"}")))
        {
            Assert.True(list.RootElement.GetProperty("totalProcesses").GetInt32() > 0);
            var processes = list.RootElement.GetProperty("processes");
            Assert.InRange(processes.GetArrayLength(), 1, 3);
            foreach (var p in processes.EnumerateArray())
            {
                Assert.True(p.GetProperty("pid").GetInt32() > 0);
                Assert.False(string.IsNullOrWhiteSpace(p.GetProperty("name").GetString()));
                Assert.True(p.GetProperty("commitBytes").GetInt64() >= 0);
            }
        }

        using (var current = JsonDocument.Parse(Call("get_process", "{\"pid\":" + Environment.ProcessId + "}")))
        {
            Assert.True(current.RootElement.GetProperty("found").GetBoolean());
            Assert.Equal(Environment.ProcessId, current.RootElement.GetProperty("process").GetProperty("pid").GetInt32());
            Assert.False(string.IsNullOrWhiteSpace(current.RootElement.GetProperty("path").GetString()));
        }

        using (var hw = JsonDocument.Parse(Call("get_hardware")))
        {
            Assert.False(string.IsNullOrWhiteSpace(hw.RootElement.GetProperty("cpuName").GetString()));
            Assert.True(hw.RootElement.GetProperty("logicalCores").GetInt32() > 0);
            Assert.True(hw.RootElement.GetProperty("memoryTotalBytes").GetInt64() > 0);
        }

        using (var services = JsonDocument.Parse(Call("list_services", "{\"state\":\"running\"}")))
            Assert.True(services.RootElement.GetProperty("services").GetArrayLength() > 0);

        using (var startup = JsonDocument.Parse(Call("list_startup")))
            Assert.True(startup.RootElement.GetProperty("items").GetArrayLength() > 0);

        using (var connections = JsonDocument.Parse(Call("list_connections", "{\"limit\":10}")))
            Assert.Equal(JsonValueKind.Array, connections.RootElement.GetProperty("connections").ValueKind);

        string file = Path.Combine(Path.GetTempPath(), "awam-mcp-holders-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            File.WriteAllText(file, "mcp");
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            using (var holders = JsonDocument.Parse(Call("find_file_holders", "{\"path\":" + JsonSerializer.Serialize(file) + "}")))
            {
                Assert.True(holders.RootElement.GetProperty("success").GetBoolean());
                var arr = holders.RootElement.GetProperty("holders");
                Assert.Contains(arr.EnumerateArray(), h => h.GetProperty("pid").GetInt32() == Environment.ProcessId);
            }
        }
        finally
        {
            try { if (File.Exists(file)) File.Delete(file); } catch { }
        }

        string unknown = server.HandleLine("{\"jsonrpc\":\"2.0\",\"id\":9,\"method\":\"tools/call\",\"params\":{\"name\":\"kill_process\",\"arguments\":{\"pid\":4}}}")!;
        using (var doc = JsonDocument.Parse(unknown))
            Assert.True(doc.RootElement.GetProperty("result").GetProperty("isError").GetBoolean());

        // Missing required arguments and bad values are reported as tool errors, not process/crash.
        string invalid = server.HandleLine("{\"jsonrpc\":\"2.0\",\"id\":10,\"method\":\"tools/call\",\"params\":{\"name\":\"get_process\",\"arguments\":{\"pid\":\"abc\"}}}")!;
        using (var doc = JsonDocument.Parse(invalid))
            Assert.True(doc.RootElement.GetProperty("result").GetProperty("isError").GetBoolean());
    }

    [Fact]
    public void StorageHealth_ParsesNvmeAndAtaSmartPayloads()
    {
        byte[] nvme = new byte[512];
        int kelvin = 315; // ~42 C
        nvme[1] = (byte)(kelvin & 0xFF);
        nvme[2] = (byte)(kelvin >> 8);
        nvme[5] = 7; // percentage used
        BitConverter.GetBytes(1000UL).CopyTo(nvme, 48);
        BitConverter.GetBytes(1234UL).CopyTo(nvme, 128);
        var n = StorageHealthProbe.ParseNvmeHealth(nvme);
        Assert.NotNull(n);
        Assert.Equal(93, n!.HealthPercent);
        Assert.InRange(n.TemperatureC ?? 0, 41.5, 42.5);
        Assert.Equal(1234, n.PowerOnHours);
        Assert.Equal(1000L * 512_000, n.DataWrittenBytes);
        Assert.False(n.Warning);
        Assert.Equal("NVMe SMART", n.Source);
        nvme[0] = 0x02;
        Assert.True(StorageHealthProbe.ParseNvmeHealth(nvme)!.Warning);

        byte[] ata = new byte[512];
        ata[0] = 0x00;
        ata[1] = 0x01;
        void Attr(int slot, byte id, byte value, ulong raw)
        {
            int offset = 2 + slot * 12;
            ata[offset] = id;
            ata[offset + 3] = value;
            for (int b = 0; b < 6; b++) ata[offset + 5 + b] = (byte)(raw >> (8 * b));
        }
        Attr(0, 231, 95, 0);
        Attr(1, 194, 0, 38);
        Attr(2, 9, 0, 500);
        Attr(3, 241, 0, 2048);
        var a = StorageHealthProbe.ParseAtaSmart(ata);
        Assert.NotNull(a);
        Assert.Equal(95, a!.HealthPercent);
        Assert.Equal(38, a.TemperatureC);
        Assert.Equal(500, a.PowerOnHours);
        Assert.Equal(2048L * 512, a.DataWrittenBytes);
        Assert.False(a.Warning);
        Assert.Equal("ATA SMART", a.Source);
        Attr(4, 5, 100, 2);
        Assert.True(StorageHealthProbe.ParseAtaSmart(ata)!.Warning);

        byte[] wear = new byte[512];
        wear[1] = 1;
        wear[2] = 202; // Percent Lifetime Used, normalized value 12 -> 88% health
        wear[5] = 12;
        var w = StorageHealthProbe.ParseAtaSmart(wear);
        Assert.NotNull(w);
        Assert.Equal(88, w!.HealthPercent);
        Assert.Null(StorageHealthProbe.ParseAtaSmart(new byte[512]));
        Assert.Null(StorageHealthProbe.ParseNvmeHealth(new byte[32]));
    }

    [Fact]
    public void Ui_SettingsExposesMcpInfoCard()
    {
        var previous = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 6, height: 3200);
            var card = session.FindById("settings-mcp-card");
            Assert.NotNull(card);
            Assert.Contains("--mcp", card!.TextContent);
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(previous);
        }
    }
}
