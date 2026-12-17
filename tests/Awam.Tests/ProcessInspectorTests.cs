using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Awam.App;
using Awam.Core;
using AwAUI.Headless;
using AwAUI.Platform;

namespace Awam.Tests;

public class ProcessInspectorTests
{
    [Fact]
    public void Fingerprint_ComputesKnownSha256_ReusesCache_AndInvalidatesWhenFileChanges()
    {
        string directory = Path.Combine(Path.GetTempPath(), "awam-fp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "sample.bin");
            byte[] original = Encoding.UTF8.GetBytes("awam fingerprint sample");
            File.WriteAllBytes(path, original);
            ProcessFingerprintService.ClearCache();

            var first = ProcessFingerprintService.Compute(path);
            Assert.Equal(Convert.ToHexString(SHA256.HashData(original)).ToLowerInvariant(), first.Sha256);
            Assert.Equal(original.Length, first.SizeBytes);
            Assert.Equal(64, first.Sha256.Length);
            Assert.True(ProcessFingerprintService.TryGetCached(path, out var cached));
            Assert.Same(first, cached);

            var second = ProcessFingerprintService.Compute(path);
            Assert.Same(first, second);

            byte[] changed = Encoding.UTF8.GetBytes("awam fingerprint sample with changed content");
            File.WriteAllBytes(path, changed);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(2));
            var third = ProcessFingerprintService.Compute(path);
            Assert.NotSame(first, third);
            Assert.NotEqual(first.Sha256, third.Sha256);
            Assert.Equal(Convert.ToHexString(SHA256.HashData(changed)).ToLowerInvariant(), third.Sha256);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }

    [Fact]
    public void Fingerprint_CacheIsBounded()
    {
        string directory = Path.Combine(Path.GetTempPath(), "awam-fp-bound-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            ProcessFingerprintService.ClearCache();
            for (int i = 0; i < 72; i++)
            {
                string path = Path.Combine(directory, "f" + i + ".bin");
                File.WriteAllText(path, "payload-" + i);
                _ = ProcessFingerprintService.Compute(path);
            }
            Assert.InRange(ProcessFingerprintService.CachedCount, 1, 64);
        }
        finally
        {
            ProcessFingerprintService.ClearCache();
            try { Directory.Delete(directory, true); } catch { }
        }
    }

    [Fact]
    public void Fingerprint_CurrentExecutable_ProducesSha256AndSignatureMetadata()
    {
        string path = Environment.ProcessPath!;
        ProcessFingerprintService.ClearCache();
        var fingerprint = ProcessFingerprintService.Compute(path);
        Assert.Equal(64, fingerprint.Sha256.Length);
        Assert.True(fingerprint.SizeBytes > 0);
        Assert.Equal(Path.GetFullPath(path), fingerprint.Path, ignoreCase: true);
        if (!OperatingSystem.IsWindows())
            Assert.Equal(SignatureStatus.Unavailable, fingerprint.SignatureStatus);
        if (fingerprint.SignatureStatus is SignatureStatus.Verified or SignatureStatus.Untrusted or SignatureStatus.Invalid)
        {
            Assert.False(string.IsNullOrWhiteSpace(fingerprint.Signer));
            Assert.False(string.IsNullOrWhiteSpace(fingerprint.CertificateSha256));
        }
    }

    [Fact]
    public void Handles_CurrentProcess_ResolvesOpenFileAndNamedMutex()
    {
        if (!OperatingSystem.IsWindows()) return;

        string tempFile = Path.Combine(Path.GetTempPath(), "awam-handle-" + Guid.NewGuid().ToString("N") + ".txt");
        string token = "AwamHandleTest_" + Guid.NewGuid().ToString("N");
        File.WriteAllText(tempFile, "handle test");
        try
        {
            using var file = new FileStream(tempFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var mutex = new Mutex(true, "Local\\" + token);
            var result = ProcessHandleService.Load(Environment.ProcessId, 1024);

            Assert.True(result.Success, result.Error);
            Assert.Null(result.Error);
            Assert.True(result.TotalCount > 0);
            Assert.NotEmpty(result.Handles);
            Assert.All(result.Handles, h => Assert.False(string.IsNullOrWhiteSpace(h.TypeName)));
            // A busy test host can own more than the 1024-handle inspection cap; the newly opened file/mutex
            // handles then fall outside the returned prefix. Full-suite runs still exercise truncation; isolated /
            // normal runs verify the file and mutex resolution.
            if (!result.Truncated)
            {
                Assert.Contains(result.Handles, h => h.TypeName.Equals("File", StringComparison.OrdinalIgnoreCase)
                    && h.Name.EndsWith(Path.GetFileName(tempFile), StringComparison.OrdinalIgnoreCase));
                Assert.Contains(result.Handles, h => h.Name.Contains(token, StringComparison.OrdinalIgnoreCase));
            }
        }
        finally
        {
            try { File.Delete(tempFile); } catch { }
        }
    }

    [Fact]
    public void Handles_RejectsInvalidProcessId()
    {
        var result = ProcessHandleService.Load(-123);
        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.Empty(result.Handles);
    }

    [Fact]
    public void DetailTabs_RenderLoadedHandlesAndFingerprintFields()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 4);
        var row = session.Descendants().First(e => e.GetAttribute("data-process-id") is not null);
        session.Click(row);

        var handles = new ProcessHandleSnapshot(true, null,
            [new ProcessHandleEntry(0x44, "File", @"C:\Temp\demo.txt", 0x120089)], 1, false);
        store.DetailHandles.Value = new ProcessHandlesInspection(false, handles, null);
        store.DetailTab.Value = AwamStore.DetailTabHandles;
        session.Settle(3);
        var list = session.FindById("detail-handles-list");
        Assert.NotNull(list);
        Assert.Equal("1", list!.GetAttribute("data-handle-count"));
        Assert.Contains(session.Descendants(), e => (e.GetAttribute("title") ?? "").Contains("demo.txt"));

        string hash = new string('a', 64);
        var fingerprint = new ProcessFingerprint(@"C:\Temp\demo.exe", 2048, DateTime.UtcNow, hash,
            SignatureStatus.Verified, "CN=Demo Signer", "CN=Demo CA", new string('b', 64),
            DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(30), null);
        store.DetailFingerprint.Value = new ProcessFingerprintInspection(false, fingerprint, null);
        store.DetailTab.Value = AwamStore.DetailTabFingerprint;
        session.Settle(3);
        Assert.Contains(session.Descendants(), e => e.GetAttribute("data-sha256") == hash);
        Assert.NotNull(session.FindById("detail-copy-fingerprint"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void DetailTabs_Demo_ShowLocalizedHandleAndFingerprintMessages_AndResetOnSelection()
    {
        try
        {
            foreach (var language in new[] { AppLanguage.English, AppLanguage.Korean, AppLanguage.ZhHans })
            {
                Loc.Set(language);
                Localizer.ClearMissingKeys();
                using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
                using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);

                var rows = session.Descendants().Where(e => e.GetAttribute("data-process-id") is not null).ToArray();
                Assert.True(rows.Length >= 2);
                session.Click(rows[0]);
                Assert.Equal(AwamStore.DetailTabOverview, store.DetailTab.Peek());
                Assert.NotNull(session.FindById("detail-tab-overview"));
                Assert.NotNull(session.FindById("detail-tab-handles"));
                Assert.NotNull(session.FindById("detail-tab-fingerprint"));

                session.Click(session.FindById("detail-tab-handles")!);
                session.Settle(3);
                Assert.Equal(AwamStore.DetailTabHandles, store.DetailTab.Peek());
                Assert.NotNull(session.FindById("detail-handles-retry"));
                Assert.False(store.DetailHandles.Peek().Loading);

                session.Click(session.FindById("detail-tab-fingerprint")!);
                session.Settle(3);
                Assert.Equal(AwamStore.DetailTabFingerprint, store.DetailTab.Peek());
                Assert.NotNull(session.FindById("detail-fingerprint-retry"));

                int secondPid = int.Parse(rows[1].GetAttribute("data-process-id")!, System.Globalization.CultureInfo.InvariantCulture);
                store.SelectProcessExplicit(secondPid);
                session.Settle(3);
                Assert.Equal(AwamStore.DetailTabOverview, store.DetailTab.Peek());
                Assert.Equal(0, session.ErrorCount);
                Assert.Empty(Localizer.MissingKeys);
            }
        }
        finally
        {
            Loc.Set(AppLanguage.ZhHans);
        }
    }
}
