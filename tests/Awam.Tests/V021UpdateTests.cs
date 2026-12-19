using System;
using System.Collections.Generic;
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

public class V021UpdateTests
{
    static string Sha256Hex(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    static string NewTempDir(string tag)
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-" + tag + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    static void Cleanup(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
    }

    [Fact]
    public void UpdateIntegrity_VerifiesHashAndSize_WithCaseInsensitiveHexAndEmptySkips()
    {
        string dir = NewTempDir("integrity");
        try
        {
            byte[] payload = Encoding.UTF8.GetBytes("awam update payload");
            string file = Path.Combine(dir, "Awam.exe");
            File.WriteAllBytes(file, payload);
            string hash = Sha256Hex(payload);

            var full = UpdateIntegrity.Verify(file, "sha256:" + hash.ToUpperInvariant(), payload.Length);
            Assert.True(full.Ok);
            Assert.Null(full.Error);
            Assert.Equal(hash, full.ActualSha256);
            Assert.Equal(payload.Length, full.ActualSize);

            // Bare uppercase hex digest, size check skipped.
            Assert.True(UpdateIntegrity.Verify(file, hash.ToUpperInvariant(), 0).Ok);
            // Empty digest skips only the hash check; size still applies.
            Assert.True(UpdateIntegrity.Verify(file, "", payload.Length).Ok);
            Assert.True(UpdateIntegrity.Verify(file, "   ", payload.Length).Ok);
            // Both checks skipped.
            Assert.True(UpdateIntegrity.Verify(file, null, 0).Ok);

            var wrongSize = UpdateIntegrity.Verify(file, hash, payload.Length + 1);
            Assert.False(wrongSize.Ok);
            Assert.Contains("大小", wrongSize.Error);
            Assert.Equal(payload.Length, wrongSize.ActualSize);
            Assert.Equal(hash, wrongSize.ActualSha256);

            var wrongHash = UpdateIntegrity.Verify(file, new string('0', 64), payload.Length);
            Assert.False(wrongHash.Ok);
            Assert.Contains("SHA-256", wrongHash.Error);
            Assert.Equal(hash, wrongHash.ActualSha256);
            Assert.Equal(payload.Length, wrongHash.ActualSize);

            var badAlgorithm = UpdateIntegrity.Verify(file, "md5:" + hash, 0);
            Assert.False(badAlgorithm.Ok);
            Assert.NotNull(badAlgorithm.Error);
            var badHex = UpdateIntegrity.Verify(file, "sha256:" + new string('g', 64), 0);
            Assert.False(badHex.Ok);
            var shortHex = UpdateIntegrity.Verify(file, "sha256:abc", 0);
            Assert.False(shortHex.Ok);

            var missing = UpdateIntegrity.Verify(Path.Combine(dir, "missing.exe"), hash, payload.Length);
            Assert.False(missing.Ok);
            Assert.NotNull(missing.Error);
            Assert.Null(missing.ActualSha256);
            Assert.Equal(0, missing.ActualSize);

            Assert.True(UpdateIntegrity.TryNormalizeDigest(" sha256:ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef0123456789 ", out string? normalized, out _));
            Assert.Equal("abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789", normalized);
            Assert.True(UpdateIntegrity.TryNormalizeDigest(null, out string? empty, out _));
            Assert.Null(empty);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public void ParseLatestRelease_ParsesAssetDigest_AndAtomFeedLeavesItNull()
    {
        const string json = """
        [
          {
            "tag_name": "v0.21.0",
            "name": "Awam 0.21.0",
            "body": "Integrity notes",
            "html_url": "https://github.com/mrsealhh/awam/releases/tag/v0.21.0",
            "published_at": "2026-12-19T00:00:00Z",
            "prerelease": false,
            "draft": false,
            "assets": [
              { "name": "notes.txt", "browser_download_url": "https://example.test/notes.txt", "size": 10, "digest": "sha256:1111111111111111111111111111111111111111111111111111111111111111" },
              { "name": "Awam.exe", "browser_download_url": "https://example.test/Awam.exe", "size": 4321, "digest": "sha256:ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef0123456789" }
            ]
          }
        ]
        """;
        var release = UpdateService.ParseLatestRelease(json, allowPrerelease: true);
        Assert.NotNull(release);
        Assert.Equal("v0.21.0", release!.Tag);
        Assert.Equal("Awam.exe", release.AssetName);
        Assert.Equal("https://example.test/Awam.exe", release.AssetUrl);
        Assert.Equal(4321, release.AssetSize);
        Assert.Equal("sha256:ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef0123456789", release.AssetDigest);

        const string jsonNoDigest = """
        [
          {
            "tag_name": "v0.21.1",
            "name": "Awam 0.21.1",
            "body": "",
            "html_url": "https://github.com/mrsealhh/awam/releases/tag/v0.21.1",
            "published_at": "2026-12-19T00:00:00Z",
            "prerelease": false,
            "draft": false,
            "assets": [
              { "name": "Awam.exe", "browser_download_url": "https://example.test/Awam.exe", "size": 5 }
            ]
          }
        ]
        """;
        Assert.Null(UpdateService.ParseLatestRelease(jsonNoDigest, true)!.AssetDigest);

        const string atom = """
        <?xml version="1.0" encoding="UTF-8"?>
        <feed xmlns="http://www.w3.org/2005/Atom">
          <entry>
            <updated>2026-12-19T00:00:00Z</updated>
            <link rel="alternate" type="text/html" href="https://github.com/mrsealhh/awam/releases/tag/v0.21.0"/>
            <title>Awam v0.21.0</title>
            <content type="html">&lt;p&gt;Notes&lt;/p&gt;</content>
          </entry>
        </feed>
        """;
        var atomRelease = UpdateService.ParseLatestRelease(atom, allowPrerelease: true);
        Assert.NotNull(atomRelease);
        Assert.Equal("v0.21.0", atomRelease!.Tag);
        Assert.Null(atomRelease.AssetDigest);
        Assert.Equal(0, atomRelease.AssetSize);

        var atom8Arg = new UpdateRelease("v1.0.0", "Awam", "", "", "", null, null, 0);
        Assert.Null(atom8Arg.AssetDigest);
    }

    [Fact]
    public async Task DownloadAsync_InjectedDownloader_VerifiesAndCleansUpOnFailure()
    {
        string dir = NewTempDir("download");
        try
        {
            byte[] payload = Encoding.UTF8.GetBytes("verified update payload");
            string hash = Sha256Hex(payload);
            string assetUrl = "https://example.test/Awam.exe";
            var release = new UpdateRelease(
                "v0.21.0", "Awam 0.21.0", "notes", "https://example.test/releases/v0.21.0",
                "2026-12-19T00:00:00Z", assetUrl, "Awam.exe", payload.Length, "sha256:" + hash);
            string target = Path.Combine(dir, "Awam-v0.21.0.exe");

            Task<string> DownloadGood(string url, string path, IProgress<double>? progress, CancellationToken ct)
            {
                Assert.Equal(assetUrl, url);
                File.WriteAllBytes(path, payload);
                return Task.FromResult(path);
            }

            string downloaded = await UpdateService.DownloadAsync(release, dir, downloader: DownloadGood);
            Assert.Equal(target, downloaded);
            Assert.True(File.Exists(downloaded));
            Assert.Equal(payload, File.ReadAllBytes(downloaded));

            Task<string> DownloadWithTemp(string url, string path, IProgress<double>? progress, CancellationToken ct)
            {
                File.WriteAllBytes(path, payload);
                File.WriteAllBytes(path + ".download", [1, 2, 3]);
                return Task.FromResult(path);
            }

            var wrongSize = release with { AssetSize = payload.Length + 1 };
            var sizeError = await Assert.ThrowsAsync<InvalidDataException>(() =>
                UpdateService.DownloadAsync(wrongSize, dir, downloader: DownloadWithTemp));
            Assert.Contains("大小", sizeError.Message);
            Assert.False(File.Exists(target));
            Assert.False(File.Exists(target + ".download"));

            var wrongHash = release with { AssetDigest = "sha256:" + new string('0', 64) };
            var hashError = await Assert.ThrowsAsync<InvalidDataException>(() =>
                UpdateService.DownloadAsync(wrongHash, dir, downloader: DownloadWithTemp));
            Assert.Contains("SHA-256", hashError.Message);
            Assert.False(File.Exists(target));
            Assert.False(File.Exists(target + ".download"));

            Task<string> DownloadNothing(string url, string path, IProgress<double>? progress, CancellationToken ct) =>
                Task.FromResult(path);
            var missingError = await Assert.ThrowsAsync<InvalidDataException>(() =>
                UpdateService.DownloadAsync(release, dir, downloader: DownloadNothing));
            Assert.Contains("不存在", missingError.Message);

            var noMeta = new UpdateRelease(
                "v0.21.1", "Awam 0.21.1", "notes", "https://example.test/releases/v0.21.1",
                "2026-12-19T00:00:00Z", assetUrl, "Awam.exe", 0, null);
            Task<string> DownloadAny(string url, string path, IProgress<double>? progress, CancellationToken ct)
            {
                File.WriteAllBytes(path, [9, 8, 7]);
                return Task.FromResult(path);
            }
            string skipped = await UpdateService.DownloadAsync(noMeta, dir, downloader: DownloadAny);
            Assert.True(File.Exists(skipped));
            Assert.Equal(new byte[] { 9, 8, 7 }, File.ReadAllBytes(skipped));
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public void UpdateInstaller_RestartArguments_PreserveAllSevenLanguages()
    {
        var expected = new Dictionary<AppLanguage, string>
        {
            [AppLanguage.ZhHans] = "zh",
            [AppLanguage.TraditionalChinese] = "zh-tw",
            [AppLanguage.English] = "en",
            [AppLanguage.Korean] = "ko",
            [AppLanguage.Japanese] = "ja",
            [AppLanguage.German] = "de",
            [AppLanguage.Spanish] = "es",
        };
        Assert.Equal(7, expected.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in expected)
        {
            string code = UpdateInstaller.RestartLanguageCode(pair.Key);
            Assert.Equal(pair.Value, code);
            Assert.True(Localizer.TryParseLanguage(code, out var parsed));
            Assert.Equal(pair.Key, parsed);
            Assert.Equal("--lang " + pair.Value, UpdateInstaller.BuildRestartArguments(pair.Key));
            Assert.True(seen.Add(code));
        }
        Assert.Equal(7, seen.Count);
    }

    [Fact]
    public void UpdateInstaller_BuildApplyScript_ContainsAtomicReplaceRestoreAndAllLanguageCodes()
    {
        string hash = Sha256Hex(Encoding.UTF8.GetBytes("payload"));
        string source = @"C:\Users\O'Brien\Downloads\Awam.exe";
        string target = @"C:\Program Files\Awam\Awam.exe";
        string log = @"C:\Users\O'Brien\AppData\Local\Awam\logs\update-error.log";
        string status = @"C:\Users\O'Brien\AppData\Local\Awam\updates\update-status.txt";

        string script = UpdateInstaller.BuildApplyScript(
            source, target, 1234, "zh-tw", "sha256:" + hash.ToUpperInvariant(), 4321, log, status);

        Assert.Contains("$ErrorActionPreference = 'Stop'", script);
        Assert.Contains(".update-new", script);
        Assert.Contains("[Guid]::NewGuid()", script);
        Assert.Contains(".update-backup", script);
        Assert.Contains("Copy-Item -LiteralPath $source -Destination $staged -Force", script);
        Assert.Contains("Get-FileHash -LiteralPath $staged -Algorithm SHA256", script);
        Assert.Contains("$expectedSize = 4321", script);
        Assert.Contains("$expectedSha256 = '" + hash + "'", script);
        Assert.Contains("$expectedSize -gt 0", script);
        Assert.Contains("[System.IO.File]::Move($target, $backup)", script);
        Assert.Contains("[System.IO.File]::Move($staged, $target)", script);
        Assert.Contains("[System.IO.File]::Move($backup, $target)", script);
        Assert.Contains("Remove-Item -LiteralPath $backup -Force", script);
        Assert.Contains("Remove-Item -LiteralPath $staged", script);
        Assert.Contains("Start-Process -FilePath $target -ArgumentList $argLine", script);
        Assert.Contains("'--lang ' + $lang", script);
        Assert.Contains("Write-UpdateError", script);
        Assert.Contains("Add-Content -LiteralPath $logPath", script);
        Assert.Contains("update-error.log", script);
        Assert.Contains("Get-Process -Id $waitPid -ErrorAction SilentlyContinue", script);
        Assert.Contains("AddSeconds(20)", script);
        Assert.Contains("Start-Sleep -Milliseconds 200", script);
        Assert.Contains("try {", script);
        Assert.Contains("} catch {", script);
        Assert.Contains("} finally {", script);
        Assert.Contains("$waitPid = 1234", script);
        Assert.Contains("$lang = 'zh-tw'", script);
        Assert.Contains("$source = 'C:\\Users\\O''Brien\\Downloads\\Awam.exe'", script);
        Assert.Contains("$target = 'C:\\Program Files\\Awam\\Awam.exe'", script);
        Assert.Contains("$logPath = 'C:\\Users\\O''Brien\\AppData\\Local\\Awam\\logs\\update-error.log'", script);

        foreach (AppLanguage lang in Enum.GetValues<AppLanguage>())
        {
            string code = UpdateInstaller.RestartLanguageCode(lang);
            string built = UpdateInstaller.BuildApplyScript(source, target, 99, code, null, 0, log, status);
            Assert.Contains("$lang = '" + code + "'", built);
            Assert.Contains("$expectedSha256 = ''", built);
            Assert.Contains("$expectedSize = 0", built);
        }

        Assert.Throws<ArgumentException>(() =>
            UpdateInstaller.BuildApplyScript(source, target, 1, "en", "md5:abc", 0, log, status));
    }

    [Fact]
    public void UpdateInstaller_ProtectedDirectoryAndWriteFailureGuidance()
    {
        string temp = Path.Combine(Path.GetTempPath(), "awam-protected-" + Guid.NewGuid().ToString("N"));
        Assert.False(UpdateInstaller.IsProtectedInstallDirectory(temp));
        Assert.False(UpdateInstaller.IsProtectedInstallDirectory(""));
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(programs))
        {
            Assert.True(UpdateInstaller.IsProtectedInstallDirectory(Path.Combine(programs, "Awam")));
            Assert.False(UpdateInstaller.IsProtectedInstallDirectory(programs + "-not-protected"));
        }

        var previous = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.English);
            if (!string.IsNullOrWhiteSpace(programs))
            {
                string protectedMessage = UpdateInstaller.DescribeWriteFailure(Path.Combine(programs, "Awam"));
                Assert.Contains("Program Files", protectedMessage);
                Assert.Contains("releases page", protectedMessage, StringComparison.OrdinalIgnoreCase);
            }
            string genericMessage = UpdateInstaller.DescribeWriteFailure(temp);
            Assert.Contains("release", genericMessage, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Loc.Set(previous);
        }
    }

    [Fact]
    public void UpdateInstaller_ApplyAndRestart_RejectsMissingOrMismatchedPackage_BeforeLaunching()
    {
        string dir = NewTempDir("installer-fail");
        var previous = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            string missing = Path.Combine(dir, "missing.exe");
            string? missingError = UpdateInstaller.ApplyAndRestart(missing);
            Assert.False(string.IsNullOrWhiteSpace(missingError));

            string file = Path.Combine(dir, "Awam.exe");
            File.WriteAllBytes(file, Encoding.UTF8.GetBytes("corrupt package"));
            var release = new UpdateRelease(
                "v0.21.0", "Awam 0.21.0", "", "https://example.test/releases/v0.21.0",
                "2026-12-19T00:00:00Z", "https://example.test/Awam.exe", "Awam.exe",
                4, "sha256:" + new string('0', 64));
            string? error = UpdateInstaller.ApplyAndRestart(file, release);
            Assert.NotNull(error);
            Assert.Contains("完整性", error);
            Assert.True(File.Exists(file));
        }
        finally
        {
            Loc.Set(previous);
            Cleanup(dir);
        }
    }

    [Fact]
    public void Preferences_SaveFailure_IsObservable_AndSuccessfulSaveClearsIt()
    {
        string dir = NewTempDir("prefs-save");
        try
        {
            // A directory path is a deterministic unwritable target on every platform.
            var failing = UserPreferences.Load(dir);
            failing.Language = AppLanguage.Japanese;
            failing.Save();
            Assert.False(string.IsNullOrWhiteSpace(failing.LastSaveError));
            Assert.Contains(ErrorLog.Snapshot(), entry => entry.Category == "preferences" && entry.Message.Contains("保存偏好设置失败", StringComparison.Ordinal));

            string path = Path.Combine(dir, "preferences.txt");
            var prefs = UserPreferences.Load(path);
            Assert.Null(prefs.LastSaveError);
            prefs.Language = AppLanguage.Japanese;
            prefs.IsLight = false;
            prefs.PluginAiApiKey = "test-key";
            prefs.Save();
            Assert.Null(prefs.LastSaveError);

            var loaded = UserPreferences.Load(path);
            Assert.Equal(AppLanguage.Japanese, loaded.Language);
            Assert.False(loaded.IsLight);
            Assert.Equal("test-key", loaded.PluginAiApiKey);
            Assert.Null(loaded.LastSaveError);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public void Preferences_Load_CorruptFileFallsBackWithoutThrowing()
    {
        string dir = NewTempDir("prefs-corrupt");
        try
        {
            string path = Path.Combine(dir, "preferences.txt");
            File.WriteAllText(path, "language=xx\nlight=notabool\n=value\nnoequals\npluginAiKey=test-key\n");
            var prefs = UserPreferences.Load(path);
            Assert.Equal(AppLanguage.ZhHans, prefs.Language);
            Assert.True(prefs.AutoUpdate);
            Assert.Equal("test-key", prefs.PluginAiApiKey);
            Assert.Contains(ErrorLog.Snapshot(), entry => entry.Category == "preferences" && entry.Message.Contains("无法解析", StringComparison.Ordinal));
            prefs.Save();
            Assert.Null(prefs.LastSaveError);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public void UpdateDialog_PlatformPolicy_AndNonWindowsUsesReleasePageOnly()
    {
        Assert.True(UpdateDialogView.SupportsInAppUpdate(true));
        Assert.False(UpdateDialogView.SupportsInAppUpdate(false));
        Assert.Equal(OperatingSystem.IsWindows(), UpdateDialogView.SupportsInAppUpdate(OperatingSystem.IsWindows()));

        var previous = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            store.AvailableUpdate.Value = new UpdateRelease(
                "v0.21.0", "Awam 0.21.0", "Release notes", "https://example.test/releases/v0.21.0",
                "2026-12-19T00:00:00Z", "https://example.test/Awam.exe", "Awam.exe", 1024,
                "sha256:" + new string('a', 64));
            store.OpenUpdateDialog();
            using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
            Assert.True(store.UpdateDialogOpen.Peek());
            Assert.NotNull(session.FindById("update-close"));
            var integrityNote = session.FindById("update-integrity-note");
            Assert.NotNull(integrityNote);
            Assert.Contains("SHA-256", integrityNote!.TextContent);
            if (OperatingSystem.IsWindows())
            {
                Assert.NotNull(session.FindById("update-check"));
                Assert.NotNull(session.FindById("update-download"));
                Assert.NotNull(session.FindById("update-allow-toggle"));
            }
            else
            {
                Assert.NotNull(session.FindById("update-open-release"));
                Assert.Null(session.FindById("update-download"));
                Assert.Null(session.FindById("update-apply"));
                Assert.Null(session.FindById("update-check"));
                Assert.Null(session.FindById("update-allow-toggle"));
            }
            Assert.Equal(0, session.ErrorCount);
            store.CloseUpdateDialog();
        }
        finally
        {
            Loc.Set(previous);
        }
    }

    [Fact]
    public void V021UpdateStrings_AreTranslatedForAllLanguages()
    {
        string[] keys =
        [
            "应用内自动下载与安装更新仅支持 Windows。请在发布页查看并下载适用于当前平台的版本。",
            "更新包在应用前会校验 Authenticode 签名与 SHA-256 摘要（如发布方提供）。",
            "更新包完整性校验失败：{0}",
            "当前程序位于 Program Files 或只读目录，无法自动更新。请打开发布页面手动下载并替换，或以管理员身份安装到可写目录。",
            "无法启动更新程序：{0}",
        ];
        foreach (AppLanguage language in Enum.GetValues<AppLanguage>())
        {
            if (language == AppLanguage.ZhHans) continue;
            foreach (string key in keys)
            {
                string translated = Localizer.Translate(language, key);
                Assert.False(string.IsNullOrWhiteSpace(translated));
                Assert.NotEqual(key, translated);
            }
        }
    }
}
