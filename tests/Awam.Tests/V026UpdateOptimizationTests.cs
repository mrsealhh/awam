using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Awam.App;
using Awam.Core;
using AwAUI.Headless;
using Xunit;

namespace Awam.Tests;

public class V026UpdateOptimizationTests
{
    static string NewTempDir(string tag)
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-v026-" + tag + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    static void Cleanup(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
    }

    static string Sha256Hex(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    [Fact]
    public void CachedDownload_IsReusedOnlyWhenMetadataStillMatches()
    {
        string dir = NewTempDir("cache");
        try
        {
            byte[] payload = Encoding.UTF8.GetBytes("cached update package");
            var release = new UpdateRelease(
                "v0.26.0", "Awam 0.26.0", "notes", "https://example.test/releases/v0.26.0",
                "2026-12-29T00:00:00Z", "https://example.test/Awam.exe", "Awam.exe",
                payload.Length, "sha256:" + Sha256Hex(payload));
            string path = UpdateService.PackagePath(release, dir);
            Assert.Equal(Path.Combine(dir, "Awam-v0.26.0.exe"), path);
            File.WriteAllBytes(path, payload);

            Assert.Equal(path, UpdateService.TryReuseVerifiedDownload(release, dir));
            Assert.True(File.Exists(path));

            // A same-named file whose digest no longer matches is discarded and downloaded again.
            var wrongDigest = release with { AssetDigest = "sha256:" + new string('0', 64) };
            Assert.Null(UpdateService.TryReuseVerifiedDownload(wrongDigest, dir));
            Assert.False(File.Exists(path));

            // Without any release metadata there is nothing to verify, so a stray file is never reused.
            var noMetadata = release with { AssetDigest = null, AssetSize = 0 };
            File.WriteAllBytes(path, payload);
            Assert.Null(UpdateService.TryReuseVerifiedDownload(noMetadata, dir));
            Assert.True(File.Exists(path));
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public void CleanupOldDownloads_RemovesStalePackagesAndPartials_KeepingCurrentAndUnrelated()
    {
        string dir = NewTempDir("cleanup");
        try
        {
            string keep = Path.Combine(dir, "Awam-v0.26.0.exe");
            string old = Path.Combine(dir, "Awam-v0.25.9.exe");
            string partial = Path.Combine(dir, "Awam-v0.27.0.exe.download");
            string tmp = Path.Combine(dir, "Awam-v0.27.0.tmp");
            string unrelated = Path.Combine(dir, "notes.txt");
            string unrelatedExe = Path.Combine(dir, "Other.exe");
            foreach (string file in new[] { keep, old, partial, tmp, unrelated, unrelatedExe })
                File.WriteAllBytes(file, [1, 2, 3]);

            int removed = UpdateService.CleanupOldDownloads(dir, Path.GetFileName(keep));

            Assert.Equal(3, removed);
            Assert.True(File.Exists(keep));
            Assert.False(File.Exists(old));
            Assert.False(File.Exists(partial));
            Assert.False(File.Exists(tmp));
            Assert.True(File.Exists(unrelated));
            Assert.True(File.Exists(unrelatedExe));

            Assert.Equal(1, UpdateService.CleanupOldDownloads(dir));
            Assert.False(File.Exists(keep));
            Assert.Equal(0, UpdateService.CleanupOldDownloads(Path.Combine(dir, "missing")));
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public async Task DownloadAsync_RemovesStalePackagesAfterSuccess_AndPartialFilesOnFailure()
    {
        string dir = NewTempDir("download-cleanup");
        try
        {
            byte[] payload = Encoding.UTF8.GetBytes("new verified update");
            var release = new UpdateRelease(
                "v0.26.0", "Awam 0.26.0", "notes", "https://example.test/releases/v0.26.0",
                "2026-12-29T00:00:00Z", "https://example.test/Awam.exe", "Awam.exe",
                payload.Length, "sha256:" + Sha256Hex(payload));
            string stale = Path.Combine(dir, "Awam-v0.25.8.exe");
            File.WriteAllBytes(stale, [9, 9, 9]);

            Task<string> DownloadGood(string url, string path, IProgress<double>? progress, CancellationToken ct)
            {
                File.WriteAllBytes(path, payload);
                return Task.FromResult(path);
            }

            string downloaded = await UpdateService.DownloadAsync(release, dir, downloader: DownloadGood);
            Assert.Equal(UpdateService.PackagePath(release, dir), downloaded);
            Assert.False(File.Exists(stale));
            Assert.Equal(payload, File.ReadAllBytes(downloaded));

            var next = release with { Tag = "v0.26.1" };
            string nextPath = UpdateService.PackagePath(next, dir);
            Task<string> DownloadThenFail(string url, string path, IProgress<double>? progress, CancellationToken ct)
            {
                File.WriteAllBytes(path, [1, 2, 3, 4]);
                File.WriteAllBytes(path + ".download", [5, 6, 7]);
                throw new IOException("simulated network failure");
            }

            await Assert.ThrowsAsync<IOException>(() =>
                UpdateService.DownloadAsync(next, dir, downloader: DownloadThenFail));
            Assert.False(File.Exists(nextPath));
            Assert.False(File.Exists(nextPath + ".download"));
            Assert.True(File.Exists(downloaded));
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public void UpdateHelperStatus_IsConsumedOnce_AndCanBeCleared()
    {
        string dir = NewTempDir("status");
        try
        {
            string status = Path.Combine(dir, "update-status.txt");
            Assert.Null(UpdateInstaller.ConsumeStatus(status));

            File.WriteAllText(status, "error: 目标程序仍被占用", new UTF8Encoding(false));
            Assert.Equal("error: 目标程序仍被占用", UpdateInstaller.ConsumeStatus(status));
            Assert.False(File.Exists(status));
            Assert.Null(UpdateInstaller.ConsumeStatus(status));

            File.WriteAllText(status, "ok C:\\Apps\\Awam.exe", new UTF8Encoding(false));
            UpdateInstaller.ClearStatus(status);
            Assert.False(File.Exists(status));
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public void UpdateDialog_ShowsDownloadPercentAndBytes()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.AvailableUpdate.Value = new UpdateRelease(
            "v9.9.9", "Awam v9.9.9", "- Notes", "https://example.test/releases/v9.9.9",
            "2026-12-29T00:00:00Z", "https://example.test/Awam.exe", "Awam.exe", 4L * 1024 * 1024,
            "sha256:" + new string('1', 64));
        store.OpenUpdateDialog();
        store.UpdateDownloading.Value = true;
        store.UpdateDownloadProgress.Value = 50;
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        if (!OperatingSystem.IsWindows()) return;
        var text = session.FindById("update-progress-text");
        Assert.NotNull(text);
        Assert.Contains("50%", text!.TextContent ?? "");
        Assert.Contains("2.0 MB / 4.0 MB", text.TextContent ?? "");
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void UpdateInstaller_ApplyScript_RemovesDownloadedSourceAfterSuccess()
    {
        string script = UpdateInstaller.BuildApplyScript(
            @"C:\Users\Test\AppData\Local\Awam\updates\Awam-v0.26.0.exe",
            @"C:\Users\Test\AppData\Local\Programs\Awam\Awam.exe",
            1234, "en", null, 0,
            @"C:\logs\update-error.log", @"C:\updates\update-status.txt");
        Assert.Contains("if ($source -ne $target)", script);
        Assert.Contains("Remove-Item -LiteralPath $source -Force", script);
    }
}
