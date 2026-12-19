using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V0209FileLockTests
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CreateHardLinkW(string fileName, string existingFileName, nint securityAttributes);

    [Fact]
    public void HandleScan_MatchesHardLinkAliasByFileId()
    {
        if (!OperatingSystem.IsWindows()) return;
        string dir = Path.Combine(Path.GetTempPath(), "awam-hardlink-scan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string aliasA = Path.Combine(dir, "original.txt");
        string aliasB = Path.Combine(dir, "hardlink.txt");
        File.WriteAllText(aliasA, "hardlink");
        try
        {
            Assert.True(CreateHardLinkW(aliasB, aliasA, 0), new Win32Exception(Marshal.GetLastWin32Error()).Message);
            using (var stream = new FileStream(aliasA, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                var holders = new List<FileHolder>();
                var seen = new HashSet<int>();
                _ = WindowsFileHandleScanner.ScanInto(aliasB, [aliasB], false, holders, seen);
                var self = holders.FirstOrDefault(h => h.Pid == Environment.ProcessId);
                Assert.NotNull(self);
                Assert.Equal("句柄扫描", self!.Source);
                Assert.False(string.IsNullOrWhiteSpace(self.ApplicationPath));
            }

            using (var stream = new FileStream(aliasA, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                var result = FileLockService.FindHolderProcesses(aliasB);
                Assert.True(result.Success, result.Error);
                Assert.Contains(result.Holders, h => h.Pid == Environment.ProcessId);
                Assert.True(result.UncheckedFiles >= 0);
                Assert.True(result.HandleScanSkipped >= 0);
                Assert.True(result.HandleScanDenied >= 0);
            }
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void RestartManagerBatchIsolation_SplitsFailedRangeAndCountsUnchecked()
    {
        var files = Enumerable.Range(0, 70).Select(i => i == 37 ? "bad-path" : $"file-{i}").ToList();
        var holders = new List<FileHolder>();
        var seen = new HashSet<int>();
        var outcome = FileLockService.ScanWindowsBatchIsolated(files, 0, files.Count, holders, seen,
            (list, offset, count, found, seenPids) =>
            {
                for (int i = offset; i < offset + count; i++)
                {
                    if (list[i] == "bad-path") return new FileLockService.RmBatchAttempt(null, "register failed");
                }
                for (int i = offset; i < offset + count; i++)
                {
                    int pid = i + 1000;
                    if (seenPids.Add(pid))
                        found.Add(new FileHolder(pid, "Friendly", "app.exe", "C:\\app.exe", "Restart Manager"));
                }
                return default;
            });

        Assert.Null(outcome.Error);
        Assert.Equal(1, outcome.UncheckedFiles);
        Assert.Equal(69, holders.Count);
        Assert.DoesNotContain(holders, h => h.Pid == 1037);
        Assert.Contains(holders, h => h.Pid == 1000);
        Assert.Contains(holders, h => h.Pid == 1069);
    }

    [Fact]
    public void RestartManagerBatchIsolation_PropagatesSessionFailure()
    {
        var files = new List<string> { "a", "b", "c" };
        var holders = new List<FileHolder>();
        var seen = new HashSet<int>();
        var outcome = FileLockService.ScanWindowsBatchIsolated(files, 0, files.Count, holders, seen,
            (_, _, _, _, _) => new FileLockService.RmBatchAttempt("session failed", null));

        Assert.Equal("session failed", outcome.Error);
        Assert.Equal(0, outcome.UncheckedFiles);
        Assert.Empty(holders);
    }

    [Fact]
    public void Mcp_FindFileHolders_IncludesScanCounters()
    {
        if (!OperatingSystem.IsWindows()) return;
        string file = Path.Combine(Path.GetTempPath(), "awam-mcp-holders-v0209-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            File.WriteAllText(file, "mcp");
            var server = new McpServer("test");
            string request = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"find_file_holders\",\"arguments\":{\"path\":" + JsonSerializer.Serialize(file) + "}}}";
            string? response = server.HandleLine(request);
            Assert.NotNull(response);
            using var doc = JsonDocument.Parse(response!);
            var result = doc.RootElement.GetProperty("result");
            Assert.False(result.TryGetProperty("isError", out var err) && err.GetBoolean(), response);
            string payload = result.GetProperty("content")[0].GetProperty("text").GetString() ?? "";
            using var data = JsonDocument.Parse(payload);
            var root = data.RootElement;
            Assert.True(root.GetProperty("success").GetBoolean());
            Assert.True(root.TryGetProperty("scannedFiles", out _));
            Assert.True(root.TryGetProperty("recursive", out _));
            Assert.True(root.TryGetProperty("truncated", out _));
            Assert.True(root.TryGetProperty("handleScanTruncated", out _));
            Assert.True(root.GetProperty("uncheckedFiles").GetInt32() >= 0);
            Assert.True(root.GetProperty("handleScanSkipped").GetInt32() >= 0);
            Assert.True(root.GetProperty("handleScanDenied").GetInt32() >= 0);
            Assert.Equal(JsonValueKind.Array, root.GetProperty("holders").ValueKind);
        }
        finally
        {
            try { if (File.Exists(file)) File.Delete(file); } catch { }
        }
    }
}
