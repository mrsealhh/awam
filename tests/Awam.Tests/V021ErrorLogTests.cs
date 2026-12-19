using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Awam.App;
using Awam.Core;

namespace Awam.Tests;

public class V021ErrorLogTests
{
    [Fact]
    public void ErrorLog_RecordsSnapshotFormatsNewestFirst_AndWritesLocalFile()
    {
        using var scope = new ErrorLogScope();
        ErrorLog.Record("app", "first\r\nsecond\tthird");
        ErrorLog.Record("sample", "boom happened", new InvalidOperationException("bad\r\nstate"));

        var snapshot = ErrorLog.Snapshot();
        Assert.Equal(2, snapshot.Count);
        Assert.Equal(TimeSpan.Zero, snapshot[0].TimestampUtc.Offset);
        Assert.Equal("sample", snapshot[0].Category);
        Assert.Equal("boom happened", snapshot[0].Message);
        Assert.NotNull(snapshot[0].Exception);
        Assert.Contains("InvalidOperationException", snapshot[0].Exception);
        Assert.Contains("bad state", snapshot[0].Exception);
        Assert.DoesNotContain("\n", snapshot[0].Exception);
        Assert.DoesNotContain("\r", snapshot[0].Exception);
        Assert.Equal("app", snapshot[1].Category);
        Assert.Equal("first second third", snapshot[1].Message);
        Assert.Null(snapshot[1].Exception);

        string file = ErrorLog.LogFilePath;
        Assert.Equal(Path.Combine(scope.TempRoot, "errors.log"), file);
        Assert.True(File.Exists(file));
        string[] lines = File.ReadAllLines(file);
        Assert.Equal(2, lines.Length);
        Assert.Contains("[app]", lines[0]);
        Assert.Contains("first second third", lines[0]);
        Assert.Contains("[sample]", lines[1]);
        Assert.Contains("InvalidOperationException", lines[1]);

        string recent = ErrorLog.FormatRecent(20);
        Assert.Contains("[sample]", recent);
        Assert.Contains("InvalidOperationException", recent);
        Assert.True(recent.IndexOf("boom happened", StringComparison.Ordinal) < recent.IndexOf("first second third", StringComparison.Ordinal));
        string onlyLatest = ErrorLog.FormatRecent(1);
        Assert.Contains("boom happened", onlyLatest);
        Assert.DoesNotContain("first second third", onlyLatest);
    }

    [Fact]
    public void ErrorLog_RingAndFileStayBounded_KeepingNewestEntries()
    {
        using var scope = new ErrorLogScope();
        for (int i = 0; i < 150; i++) ErrorLog.Record("app", "message-" + i);

        var snapshot = ErrorLog.Snapshot();
        Assert.Equal(ErrorLog.Capacity, snapshot.Count);
        Assert.Equal("message-149", snapshot[0].Message);
        Assert.Equal("message-50", snapshot[^1].Message);
        Assert.Equal(150, File.ReadAllLines(ErrorLog.LogFilePath).Length);

        for (int i = 150; i < 330; i++) ErrorLog.Record("app", "message-" + i);

        snapshot = ErrorLog.Snapshot();
        Assert.Equal(ErrorLog.Capacity, snapshot.Count);
        Assert.Equal("message-329", snapshot[0].Message);
        string[] lines = File.ReadAllLines(ErrorLog.LogFilePath);
        Assert.InRange(lines.Length, 1, ErrorLog.MaxFileLines);
        Assert.Contains("message-329", lines[^1]);
        Assert.DoesNotContain(lines, line => line.EndsWith("message-0", StringComparison.Ordinal));
    }

    [Fact]
    public void ErrorLog_Clear_RemovesMemoryAndFile()
    {
        using var scope = new ErrorLogScope();
        ErrorLog.Record("app", "to clear");
        Assert.Single(ErrorLog.Snapshot());
        Assert.True(File.Exists(ErrorLog.LogFilePath));

        ErrorLog.Clear();

        Assert.Empty(ErrorLog.Snapshot());
        Assert.Equal(string.Empty, ErrorLog.FormatRecent());
        Assert.False(File.Exists(ErrorLog.LogFilePath));
    }

    [Fact]
    public void ErrorLog_ConcurrentRecords_KeepAllEntriesUnderCapacity()
    {
        using var scope = new ErrorLogScope();
        Parallel.For(0, 8, worker =>
        {
            for (int i = 0; i < 10; i++) ErrorLog.Record("concurrent", $"worker-{worker}-{i}");
        });

        var snapshot = ErrorLog.Snapshot();
        Assert.Equal(80, snapshot.Count);
        Assert.Equal(80, snapshot.Select(e => e.Message).Distinct().Count());
        Assert.Equal(80, File.ReadAllLines(ErrorLog.LogFilePath).Length);
    }

    [Fact]
    public void ErrorLog_UnwritableStorage_StillRecordsInMemoryWithoutThrowing()
    {
        using var scope = new ErrorLogScope();
        string blocker = Path.Combine(scope.TempRoot, "not-a-directory");
        File.WriteAllText(blocker, "block");
        scope.RedirectTo(Path.Combine(blocker, "logs"));

        ErrorLog.Record("app", "must not throw");

        var snapshot = ErrorLog.Snapshot();
        Assert.Single(snapshot);
        Assert.Equal("must not throw", snapshot[0].Message);
        Assert.False(File.Exists(Path.Combine(blocker, "logs", "errors.log")));
    }

    [Fact]
    public void MonitorEngine_SampleFailure_RecordsSampleErrorAndKeepsSemantics()
    {
        using var scope = new ErrorLogScope();
        using var engine = new MonitorEngine(new ThrowingSampler());

        var snapshot = engine.SampleOnce();

        Assert.Equal(1, snapshot.Sequence);
        Assert.True(snapshot.IsEmpty);
        Assert.Equal("sampler boom", engine.LastError);
        Assert.Contains("sampler boom", snapshot.Warning);
        var entries = ErrorLog.Snapshot().Where(e => e.Category == "sample").ToArray();
        var entry = Assert.Single(entries);
        Assert.Contains("sampler boom", entry.Message);
        Assert.Contains("InvalidOperationException", entry.Exception);
    }

    [Fact]
    public void HistoryJournal_WriteFailure_RecordsJournalErrorAndKeepsLastError()
    {
        using var scope = new ErrorLogScope();
        string blocker = Path.Combine(scope.TempRoot, "journal-blocker");
        File.WriteAllText(blocker, "block");
        using var journal = new HistoryJournal(new HistoryJournalOptions
        {
            DirectoryPath = Path.Combine(blocker, "history"),
            FlushBatchSize = 1,
        });

        journal.Enqueue(new HistorySample(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), 1, 2, 3, 4, 5, 6, 7));
        journal.Flush();

        Assert.NotNull(journal.LastError);
        Assert.Equal(0, journal.PendingCount);
        var entries = ErrorLog.Snapshot().Where(e => e.Category == "journal").ToArray();
        var entry = Assert.Single(entries);
        Assert.Contains("Journal write failed", entry.Message);
        Assert.NotNull(entry.Exception);
    }

    [Fact]
    public void DiagnosticsReport_IncludesUpdateAndRecentErrors_WithoutApiKey()
    {
        using var scope = new ErrorLogScope();
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        string downloadPath = Path.Combine(scope.TempRoot, "Awam-v9.9.9.exe");
        File.WriteAllText(downloadPath, "fake");
        var fileInfo = new FileInfo(downloadPath) { IsReadOnly = true };
        try
        {
            store.PluginAiApiKey.Value = "sk-v021-secret-key-should-not-leak";
            store.AvailableUpdate.Value = new UpdateRelease(
                "v9.9.9", "Awam v9.9.9", "Release notes", "https://example.test/releases/v9.9.9",
                "2026-12-16T00:00:00Z", null, null, 0);
            store.UpdateStatus.Value = "status: update ready";
            store.UpdateError.Value = "update error text";
            store.UpdateSecurityNote.Value = "security note text";
            store.UpdateDownloadPath.Value = downloadPath;
            ErrorLog.Record("app", "injected diagnostic error text 42");

            string report = DiagnosticsReport.Build(store);

            Assert.Contains("[update]", report);
            Assert.Contains("available=true", report);
            Assert.Contains("available_tag=v9.9.9", report);
            Assert.Contains("status=status: update ready", report);
            Assert.Contains("error=update error text", report);
            Assert.Contains("security_note=security note text", report);
            Assert.Contains("download_path_exists=true", report);
            Assert.Contains("download_path_readonly=true", report);
            Assert.Contains("[recent_errors]", report);
            Assert.Contains("injected diagnostic error text 42", report);
            Assert.Contains("[app]", report);
            Assert.DoesNotContain("sk-v021-secret-key-should-not-leak", report);
            Assert.DoesNotContain("plugin_ai_api_key", report, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            try
            {
                fileInfo.IsReadOnly = false;
                File.Delete(downloadPath);
            }
            catch
            {
            }
        }
    }

    [Fact]
    public void DiagnosticsReport_RecentErrors_ShowsNoneWhenEmpty()
    {
        using var scope = new ErrorLogScope();
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        ErrorLog.Clear();

        string report = DiagnosticsReport.Build(store);
        string[] lines = report.Replace("\r\n", "\n").Split('\n');
        int index = Array.IndexOf(lines, "[recent_errors]");
        Assert.True(index >= 0);
        Assert.Equal("none", lines[index + 1]);
    }

    [Fact]
    public void HealthStatusView_ShowsWarningBanner_WhenSnapshotWarningSet()
    {
        using var scope = new ErrorLogScope();
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: false, frames: 5);
        Assert.Equal(0, session.ErrorCount);
        Assert.Null(session.FindById("sampling-warning"));

        store.Snapshot.Value = store.Snapshot.Value with { Warning = "采样失败：测试警告" };
        session.Settle(2);

        Assert.Equal(0, session.ErrorCount);
        Assert.NotNull(session.FindById("sampling-warning"));
        Assert.NotNull(session.FindById("sampling-warning-text"));
        Assert.NotNull(session.FindById("sampling-warning-export"));
    }

    [Fact]
    public void HealthStatusView_RendersNothingVisible_WhenNoWarning()
    {
        using var scope = new ErrorLogScope();
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: false, frames: 5);

        Assert.Equal(0, session.ErrorCount);
        Assert.Null(session.FindById("sampling-warning"));
        Assert.Null(session.FindById("sampling-warning-text"));
        Assert.Null(session.FindById("sampling-warning-export"));
    }

    sealed class ThrowingSampler : IMonitorSampler
    {
        public string Name => "throwing";
        public bool IsDemo => true;
        public MonitorSnapshot Sample(DateTimeOffset timestamp) => throw new InvalidOperationException("sampler boom");
        public void Dispose()
        {
        }
    }

    sealed class ErrorLogScope : IDisposable
    {
        readonly string? _previousOverride;

        public ErrorLogScope()
        {
            _previousOverride = ErrorLog.StorageDirectoryOverride;
            TempRoot = Path.Combine(Path.GetTempPath(), "awam-errorlog-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(TempRoot);
            ErrorLog.SetStorageDirectoryForTests(TempRoot);
            ErrorLog.Clear();
        }

        public string TempRoot { get; }

        public void RedirectTo(string directory)
        {
            ErrorLog.Clear();
            ErrorLog.SetStorageDirectoryForTests(directory);
        }

        public void Dispose()
        {
            ErrorLog.Clear();
            ErrorLog.SetStorageDirectoryForTests(_previousOverride);
            try
            {
                if (Directory.Exists(TempRoot)) Directory.Delete(TempRoot, recursive: true);
            }
            catch
            {
            }
        }
    }
}
