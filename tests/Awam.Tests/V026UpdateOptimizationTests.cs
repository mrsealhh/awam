using System;
using System.Diagnostics;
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
    public void ParseLatestRelease_PrefersInstaller_AndFallsBackToLegacyPortableExe()
    {
        const string both = """
        [
          {
            "tag_name": "v0.26.0",
            "name": "Awam 0.26.0",
            "body": "notes",
            "html_url": "https://example.test/releases/v0.26.0",
            "published_at": "2026-12-29T00:00:00Z",
            "prerelease": false,
            "draft": false,
            "assets": [
              { "name": "Awam.exe", "browser_download_url": "https://example.test/Awam.exe", "size": 100, "digest": "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" },
              { "name": "Awam-Setup.exe", "browser_download_url": "https://example.test/Awam-Setup.exe", "size": 200, "digest": "sha256:bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb" }
            ]
          }
        ]
        """;
        var installer = UpdateService.ParseLatestRelease(both, allowPrerelease: true);
        Assert.NotNull(installer);
        Assert.Equal("Awam-Setup.exe", installer!.AssetName);
        Assert.Equal("https://example.test/Awam-Setup.exe", installer.AssetUrl);
        Assert.Equal(200, installer.AssetSize);
        Assert.True(UpdateInstaller.UsesInstaller(installer));
        Assert.Equal("Awam-Setup-v0.26.0.exe", UpdateService.PackageFileName(installer));

        const string installFirst = """
        [
          {
            "tag_name": "v0.26.0",
            "name": "Awam 0.26.0",
            "body": "notes",
            "html_url": "https://example.test/releases/v0.26.0",
            "published_at": "2026-12-29T00:00:00Z",
            "prerelease": false,
            "draft": false,
            "assets": [
              { "name": "Awam-Setup.exe", "browser_download_url": "https://example.test/Awam-Setup.exe", "size": 200 },
              { "name": "Awam.exe", "browser_download_url": "https://example.test/Awam.exe", "size": 100 }
            ]
          }
        ]
        """;
        Assert.Equal("Awam-Setup.exe", UpdateService.ParseLatestRelease(installFirst, allowPrerelease: true)!.AssetName);

        const string legacy = """
        [
          {
            "tag_name": "v0.25.2",
            "name": "Awam 0.25.2",
            "body": "notes",
            "html_url": "https://example.test/releases/v0.25.2",
            "published_at": "2026-12-25T00:00:00Z",
            "prerelease": false,
            "draft": false,
            "assets": [
              { "name": "Awam.exe", "browser_download_url": "https://example.test/Awam.exe", "size": 100 }
            ]
          }
        ]
        """;
        var portable = UpdateService.ParseLatestRelease(legacy, allowPrerelease: true);
        Assert.NotNull(portable);
        Assert.Equal("Awam.exe", portable!.AssetName);
        Assert.False(UpdateInstaller.UsesInstaller(portable));
        Assert.Equal("Awam-v0.25.2.exe", UpdateService.PackageFileName(portable));

        const string atom = """
        <feed xmlns="http://www.w3.org/2005/Atom">
          <entry>
            <updated>2026-12-29T00:00:00Z</updated>
            <link rel="alternate" type="text/html" href="https://github.com/mrsealhh/awam/releases/tag/v0.26.0"/>
            <title>Awam v0.26.0</title>
            <content type="html">Notes</content>
          </entry>
        </feed>
        """;
        var atomRelease = UpdateService.ParseLatestRelease(atom, allowPrerelease: true)!;
        Assert.Equal("Awam-Setup.exe", atomRelease.AssetName);
        Assert.EndsWith("/v0.26.0/Awam-Setup.exe", atomRelease.AssetUrl);
    }

    [Fact]
    public void UpdateInstaller_BuildSetupApplyScript_RunsSilentInstallerAndPreservesRollback()
    {
        string script = UpdateInstaller.BuildSetupApplyScript(
            @"C:\Users\O'Brien\AppData\Local\Awam\updates\Awam-Setup-v0.26.0.exe",
            @"C:\Users\O'Brien\Downloads\Awam.exe",
            @"C:\Users\O'Brien\AppData\Local\Programs\Awam",
            4321, "zh-tw", "sha256:" + new string('A', 64), 12345,
            @"C:\logs\update-error.log", @"C:\updates\update-status.txt");
        Assert.Contains("$source = 'C:\\Users\\O''Brien\\AppData\\Local\\Awam\\updates\\Awam-Setup-v0.26.0.exe'", script);
        Assert.Contains("$installDir = 'C:\\Users\\O''Brien\\AppData\\Local\\Programs\\Awam'", script);
        Assert.Contains("$target = $installDir + '\\Awam.exe'", script);
        Assert.Contains("/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /FORCECLOSEAPPLICATIONS /DIR=", script);
        Assert.Contains("Start-Process -FilePath $source -ArgumentList $installerArgs -PassThru -Wait", script);
        Assert.Contains("$setupProc.ExitCode", script);
        Assert.Contains("Get-FileHash -LiteralPath $source -Algorithm SHA256", script);
        Assert.Contains(".update-backup", script);
        Assert.Contains("已恢复旧版本", script);
        Assert.Contains("Start-Process -FilePath $target -ArgumentList $argLine -PassThru", script);
        Assert.Contains("$waitPid = 4321", script);
        Assert.Contains("$lang = 'zh-tw'", script);
        Assert.Contains("$expectedSha256 = '" + new string('a', 64) + "'", script);
        Assert.Contains("Remove-Item -LiteralPath $source -Force", script);
    }

    [Fact]
    public void UpdateInstaller_SetupApplyScript_ParsesAsValidPowerShell()
    {
        if (!OperatingSystem.IsWindows()) return;
        string script = UpdateInstaller.BuildSetupApplyScript(
            @"C:\download\Awam-Setup.exe", @"C:\download\Awam.exe",
            @"C:\Users\Test\AppData\Local\Programs\Awam",
            1234, "en", null, 0,
            @"C:\logs\update-error.log", @"C:\updates\update-status.txt");
        string dir = Path.Combine(Path.GetTempPath(), "awam-ps-parse-setup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "apply-setup.ps1");
        try
        {
            File.WriteAllText(path, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            string command = "$t=$null;$e=$null;[void][System.Management.Automation.Language.Parser]::ParseFile('" +
                path.Replace("'", "''") + "',[ref]$t,[ref]$e); if ($e.Count -gt 0) { $e | ForEach-Object { Write-Error $_.Message }; exit 1 }; exit 0";
            using var process = Process.Start(new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -Command \"" + command + "\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            string stderr = process.StandardError.ReadToEnd();
            Assert.True(process.WaitForExit(15000), "powershell parser timed out");
            Assert.True(process.ExitCode == 0, "generated setup update script has PowerShell syntax errors: " + stderr);
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
        }
    }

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
    public void ParseLatestRelease_PrefersInstallerAsset_AndFallsBackToLegacyExe()
    {
        const string both = """
        [
          {
            "tag_name": "v0.26.0", "name": "Awam 0.26.0", "body": "notes",
            "html_url": "https://example.test/releases/v0.26.0", "published_at": "2026-12-29T00:00:00Z",
            "draft": false, "prerelease": false,
            "assets": [
              { "name": "Awam.exe", "browser_download_url": "https://example.test/Awam.exe", "size": 100, "digest": "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" },
              { "name": "Awam-Setup.exe", "browser_download_url": "https://example.test/Awam-Setup.exe", "size": 50, "digest": "sha256:bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb" }
            ]
          }
        ]
        """;
        var preferred = UpdateService.ParseLatestRelease(both, allowPrerelease: false);
        Assert.NotNull(preferred);
        Assert.Equal("Awam-Setup.exe", preferred!.AssetName);
        Assert.Equal("https://example.test/Awam-Setup.exe", preferred.AssetUrl);
        Assert.Equal(50, preferred.AssetSize);
        Assert.Equal("Awam-Setup-v0.26.0.exe", UpdateService.PackageFileName(preferred));
        Assert.True(UpdateInstaller.UsesInstaller(preferred));

        const string legacyOnly = """
        [
          {
            "tag_name": "v0.26.0", "name": "Awam 0.26.0", "body": "notes",
            "html_url": "https://example.test/releases/v0.26.0", "published_at": "2026-12-29T00:00:00Z",
            "draft": false, "prerelease": false,
            "assets": [
              { "name": "Awam.exe", "browser_download_url": "https://example.test/Awam.exe", "size": 100, "digest": "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" }
            ]
          }
        ]
        """;
        var legacy = UpdateService.ParseLatestRelease(legacyOnly, allowPrerelease: false);
        Assert.NotNull(legacy);
        Assert.Equal("Awam.exe", legacy!.AssetName);
        Assert.Equal("Awam-v0.26.0.exe", UpdateService.PackageFileName(legacy));
        Assert.False(UpdateInstaller.UsesInstaller(legacy));

        var atom = UpdateService.ParseLatestRelease("""
        <feed xmlns="http://www.w3.org/2005/Atom"><entry>
          <updated>2026-12-29T00:00:00Z</updated>
          <link rel="alternate" type="text/html" href="https://github.com/mrsealhh/awam/releases/tag/v0.26.0"/>
          <title>Awam v0.26.0</title><content type="html">Notes</content>
        </entry></feed>
        """, allowPrerelease: false);
        Assert.NotNull(atom);
        Assert.Equal("Awam-Setup.exe", atom!.AssetName);
        Assert.Equal("https://github.com/mrsealhh/awam/releases/download/v0.26.0/Awam-Setup.exe", atom.AssetUrl);
    }

    [Fact]
    public void UpdateInstaller_BuildSetupApplyScript_VerifiesSilentlyInstallsAndRestarts()
    {
        string hash = Sha256Hex(Encoding.UTF8.GetBytes("setup payload"));
        string script = UpdateInstaller.BuildSetupApplyScript(
            @"C:\Users\O'Brien\AppData\Local\Awam\updates\Awam-Setup-v0.26.0.exe",
            @"C:\Users\O'Brien\AppData\Local\Programs\Awam\Awam.exe",
            @"C:\Users\O'Brien\AppData\Local\Programs\Awam",
            1234, "zh", "sha256:" + hash.ToUpperInvariant(), 4321,
            @"C:\Users\O'Brien\AppData\Local\Awam\logs\update-error.log",
            @"C:\Users\O'Brien\AppData\Local\Awam\updates\update-status.txt");
        Assert.Contains("$source = 'C:\\Users\\O''Brien\\AppData\\Local\\Awam\\updates\\Awam-Setup-v0.26.0.exe'", script);
        Assert.Contains("$installDir = 'C:\\Users\\O''Brien\\AppData\\Local\\Programs\\Awam'", script);
        Assert.Contains("$target = $installDir + '\\Awam.exe'", script);
        Assert.Contains("Copy-Item -LiteralPath $target -Destination $backup -Force", script);
        Assert.Contains("Get-FileHash -LiteralPath $source -Algorithm SHA256", script);
        Assert.Contains("/VERYSILENT", script);
        Assert.Contains("/SUPPRESSMSGBOXES", script);
        Assert.Contains("/NORESTART", script);
        Assert.Contains("/DIR=\"' + $installDir + '\"'", script);
        Assert.Contains("Start-Process -FilePath $source -ArgumentList $installerArgs -PassThru -Wait", script);
        Assert.Contains("[System.IO.File]::Move($backup, $target)", script);
        Assert.Contains("新版本启动后立即退出", script);
        Assert.Contains("Remove-Item -LiteralPath $source -Force", script);
        Assert.Contains("$expectedSize = 4321", script);
        Assert.Contains("$expectedSha256 = '" + hash + "'", script);
        Assert.Contains("$waitPid = 1234", script);
        Assert.Contains("$lang = 'zh'", script);

        if (!OperatingSystem.IsWindows()) return;
        string dir = Path.Combine(Path.GetTempPath(), "awam-v026-ps-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "setup.ps1");
        try
        {
            File.WriteAllText(path, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            string command = "$t=$null;$e=$null;[void][System.Management.Automation.Language.Parser]::ParseFile('" +
                path.Replace("'", "''") + "',[ref]$t,[ref]$e); if ($e.Count -gt 0) { $e | ForEach-Object { Write-Error $_.Message }; exit 1 }; exit 0";
            using var process = Process.Start(new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -Command \"" + command + "\"")
            {
                CreateNoWindow = true, UseShellExecute = false,
                RedirectStandardOutput = true, RedirectStandardError = true,
            })!;
            string stderr = process.StandardError.ReadToEnd();
            Assert.True(process.WaitForExit(15000), "powershell parser timed out");
            Assert.True(process.ExitCode == 0, "generated setup script has PowerShell syntax errors: " + stderr);
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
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
