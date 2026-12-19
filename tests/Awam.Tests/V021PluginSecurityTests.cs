using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Awam.App;
using Awam.Core;
using AwAUI;
using AwAUI.Platform;

namespace Awam.Tests;

public class V021PluginSecurityTests
{
    const string PrivacyHintText =
        "隐私提示：启用 AI 分析后，Awam 会将当前性能指标摘要与占用最高的 Top 8 进程名称（含 PID、CPU、内存及可用时的 GPU 占用）发送到你在上方填写的 AI 接口地址；不会发送进程完整路径、命令行、本机文件路径或 API Key（API Key 仅用于请求的 Authorization 头，Windows 下以系统 DPAPI 加密保存在本机 preferences.txt，其他平台仅做兼容编码）。";
    const string KeyNoteText =
        "兼容 OpenAI Chat Completions 格式（例如 OpenAI / 本地兼容网关）。API Key 在 Windows 下以系统 DPAPI 加密保存在本机 preferences.txt（其他平台仅做兼容编码）；不填写 Key 时不会发送 Authorization 头。非本机地址必须使用 HTTPS，http 仅允许 localhost、127.0.0.1 或 [::1]。";
    const string HttpsErrorText = "AI 接口地址：非本机地址必须使用 HTTPS。";

    static MonitorSnapshot SnapshotWithProcesses(params ProcessInfo[] processes) => new()
    {
        Timestamp = DateTimeOffset.UnixEpoch,
        IsEmpty = false,
        CpuPercent = 42.5,
        MemoryPercent = 70.25,
        MemoryUsedBytes = 8L * 1024 * 1024 * 1024,
        MemoryTotalBytes = 16L * 1024 * 1024 * 1024,
        GpuAvailable = true,
        GpuPercent = 12.5,
        Processes = processes,
        TotalProcesses = processes.Length,
    };

    static ProcessInfo ProcessWithLabel(int pid, string label, double cpuPercent, long privateBytes, double gpuPercent = 0) =>
        new(pid, 0, 1, label, new ProcessMetadata(label, label, "", 0), ProcessCategory.Application, cpuPercent,
            WorkingSetBytes: privateBytes, CommitBytes: privateBytes, DiskReadBytesPerSec: 0, DiskWriteBytesPerSec: 0,
            Threads: 12, Handles: 180, PriorityClass: 0x20, CreateTime100ns: 1, GpuPercent: gpuPercent,
            PrivateWorkingSetBytes: privateBytes);

    [Fact]
    public void PluginSecretStore_RoundTripsAndProtectsOnWindows()
    {
        const string secret = "sk-plugin-secret-1234567890";
        string protectedValue = PluginSecretStore.Protect(secret);
        Assert.NotEmpty(protectedValue);
        Assert.NotEqual(secret, protectedValue);
        Assert.True(PluginSecretStore.IsProtected(protectedValue));
        Assert.DoesNotContain(secret, protectedValue);
        Assert.Equal(secret, PluginSecretStore.Unprotect(protectedValue));

        if (OperatingSystem.IsWindows())
        {
            Assert.StartsWith(PluginSecretStore.DpapiPrefix, protectedValue);
            string protectedAgain = PluginSecretStore.Protect(secret);
            Assert.StartsWith(PluginSecretStore.DpapiPrefix, protectedAgain);
            Assert.NotEqual(protectedValue, protectedAgain);
            Assert.Equal(secret, PluginSecretStore.Unprotect(protectedAgain));
        }
        else
        {
            Assert.StartsWith(PluginSecretStore.PlainPrefix, protectedValue);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void PluginSecretStore_BlankSecretsRoundTripAsEmpty(string? value)
    {
        Assert.Equal(string.Empty, PluginSecretStore.Protect(value));
        Assert.Equal(string.Empty, PluginSecretStore.Unprotect(value));
        Assert.False(PluginSecretStore.IsProtected(value));
    }

    [Fact]
    public void PluginSecretStore_LegacyPlaintextAndCompatibilityEncodingAreReadable()
    {
        const string legacy = "sk-legacy-plain-123";
        Assert.False(PluginSecretStore.IsProtected(legacy));
        Assert.Equal(legacy, PluginSecretStore.Unprotect(legacy));

        string encoded = PluginSecretStore.PlainPrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes("sk-cross-platform-123"));
        Assert.True(PluginSecretStore.IsProtected(encoded));
        Assert.Equal("sk-cross-platform-123", PluginSecretStore.Unprotect(encoded));
    }

    [Theory]
    [InlineData("dpapi:v1:")]
    [InlineData("dpapi:v1:not-base64!!!")]
    [InlineData("dpapi:v1:AAAA")]
    [InlineData("dpapi:v1:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("plain:v1:")]
    [InlineData("plain:v1:%%%")]
    public void PluginSecretStore_CorruptPayloadReturnsEmptyWithoutThrowing(string stored)
    {
        Exception? thrown = Record.Exception(() => PluginSecretStore.Unprotect(stored));
        Assert.Null(thrown);
        Assert.Equal(string.Empty, PluginSecretStore.Unprotect(stored));
    }

    [Fact]
    public void PluginSecretStore_NonWindowsCannotDecryptDpapiPayload()
    {
        if (OperatingSystem.IsWindows()) return;
        Assert.Equal(string.Empty, PluginSecretStore.Unprotect("dpapi:v1:AAAA"));
    }

    [Fact]
    public void Preferences_LegacyPlaintextKeyIsReadableAndRewrittenProtected()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-plugin-secret-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "preferences.txt");
        const string legacy = "sk-legacy-prefs-123456";
        try
        {
            File.WriteAllLines(path, ["pluginAiKey=" + legacy]);
            var prefs = UserPreferences.Load(path);
            Assert.Equal(legacy, prefs.PluginAiApiKey);
            Assert.False(PluginSecretStore.IsProtected(prefs.PluginAiApiKey));

            prefs.Save();
            string raw = File.ReadAllText(path);
            string line = File.ReadLines(path).Single(l => l.StartsWith("pluginAiKey=", StringComparison.Ordinal));
            string stored = line["pluginAiKey=".Length..];
            Assert.DoesNotContain(legacy, raw);
            Assert.True(PluginSecretStore.IsProtected(stored));
            if (OperatingSystem.IsWindows())
                Assert.StartsWith(PluginSecretStore.DpapiPrefix, stored);
            else
                Assert.StartsWith(PluginSecretStore.PlainPrefix, stored);

            var reloaded = UserPreferences.Load(path);
            Assert.Equal(legacy, reloaded.PluginAiApiKey);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Theory]
    [InlineData("https://example.test/v1/chat/completions")]
    [InlineData("https://api.openai.com/v1/chat/completions")]
    [InlineData("http://localhost:11434/v1/chat/completions")]
    [InlineData("http://127.0.0.1:11434/v1/chat/completions")]
    [InlineData("http://[::1]:11434/v1/chat/completions")]
    public void PluginAiConfig_NormalizeAllowsHttpsAndLoopbackHttp(string endpoint)
    {
        var config = PluginAiConfig.Normalize("  " + endpoint + "\r\n", " sk-test-key ", " model-z ");
        Assert.Equal(endpoint, config.Endpoint);
        Assert.Equal("sk-test-key", config.ApiKey);
        Assert.Equal("model-z", config.Model);
        Assert.True(config.TryValidate(out string? error), error);
        Assert.Null(error);
    }

    [Theory]
    [InlineData("http://example.com/v1/chat/completions")]
    [InlineData("http://192.168.1.20:11434/v1/chat/completions")]
    [InlineData("http://localhost.evil.test/v1/chat/completions")]
    [InlineData("http://127.0.0.1.evil.test/v1/chat/completions")]
    [InlineData("http://127.0.0.2:11434/v1/chat/completions")]
    [InlineData("http://user@example.com/v1")]
    public void PluginAiConfig_InsecurePlainHttpNonLoopbackFallsBackAndIsRejected(string endpoint)
    {
        var normalized = PluginAiConfig.Normalize(endpoint, "sk-test-key", "m");
        Assert.Equal(PluginAiConfig.DefaultEndpoint, normalized.Endpoint);
        Assert.True(normalized.TryValidate(out _));

        var direct = new PluginAiConfig(endpoint, "sk-test-key", "m");
        Assert.False(direct.TryValidate(out string? error));
        Assert.NotNull(error);
        Assert.Contains("HTTPS", error!);
    }

    [Theory]
    [InlineData("ftp://example.test")]
    [InlineData("not-a-url")]
    [InlineData("")]
    [InlineData("   ")]
    public void PluginAiConfig_InvalidEndpointRemainsInvalid(string endpoint)
    {
        var normalized = PluginAiConfig.Normalize(endpoint, "k", "m");
        Assert.False(normalized.TryValidate(out _));
    }

    [Fact]
    public async Task PluginAiClient_RejectsInsecureNonLoopbackBeforeCallingTransport()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var snapshot = store.Snapshot.Peek();
        const string key = "sk-secret-never-log-1234";
        int calls = 0;
        var config = new PluginAiConfig("http://example.com/v1/chat/completions", key, "fake-model");
        var result = await PluginAiClient.AnalyzeAsync(config, snapshot, null, AppLanguage.English,
            (_, _, _) => { calls++; return Task.FromResult("{}"); });
        Assert.False(result.Success);
        Assert.Equal(0, calls);
        Assert.DoesNotContain(key, result.Error ?? "");
    }

    [Fact]
    public async Task PluginAiClient_AllowsLoopbackHttpAndKeepsKeyOutOfBodyAndErrors()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var snapshot = store.Snapshot.Peek();
        const string key = "sk-secret-never-log-5678";
        const string endpoint = "http://127.0.0.1:11434/v1/chat/completions";
        int calls = 0;
        string? seenEndpoint = null;
        string? seenBody = null;
        PluginAiConfig? seenConfig = null;
        var result = await PluginAiClient.AnalyzeAsync(new PluginAiConfig(endpoint, key, "fake-model"), snapshot, null, AppLanguage.English,
            (cfg, body, _) =>
            {
                calls++;
                seenConfig = cfg;
                seenEndpoint = cfg.Endpoint;
                seenBody = body;
                return Task.FromResult("""{"choices":[{"message":{"content":"ok"}}]}""");
            });
        Assert.True(result.Success);
        Assert.Equal(1, calls);
        Assert.Equal(endpoint, seenEndpoint);
        Assert.Equal(key, seenConfig!.ApiKey);
        Assert.DoesNotContain(key, seenBody!);

        var failed = await PluginAiClient.AnalyzeAsync(new PluginAiConfig(endpoint, key, "fake-model"), snapshot, null, AppLanguage.English,
            (_, _, _) => Task.FromException<string>(new InvalidOperationException("server echoed " + key)));
        Assert.False(failed.Success);
        Assert.DoesNotContain(key, failed.Error!);
        Assert.Contains("[REDACTED]", failed.Error!);
    }

    [Fact]
    public void PluginAiText_SanitizesProcessPathsAndRedactsApiKeyFromPromptAndRequest()
    {
        const string key = "sk-prompt-secret-987654";
        const string windowsPath = @"C:\Users\Alice\Documents\Private\payroll.exe";
        const string unixPath = "/Users/alice/Secret Projects/token-tool";
        var snapshot = SnapshotWithProcesses(
            ProcessWithLabel(4242, windowsPath, 91.5, 400L * 1024 * 1024, 4.5),
            ProcessWithLabel(5151, unixPath, 72.25, 300L * 1024 * 1024));

        string userPrompt = PluginAiText.BuildUserPrompt(snapshot, new PerformanceTrigger(91.5, 70.25, 85, 90),
            AppLanguage.English, DateTimeOffset.UnixEpoch, key);
        Assert.Contains("payroll.exe", userPrompt);
        Assert.Contains("token-tool", userPrompt);
        Assert.Contains("4242", userPrompt);
        Assert.Contains("91.5", userPrompt);
        Assert.DoesNotContain(@"C:\Users\Alice", userPrompt);
        Assert.DoesNotContain("/Users/alice", userPrompt);
        Assert.DoesNotContain("Private", userPrompt);
        Assert.DoesNotContain("Secret Projects", userPrompt);
        Assert.DoesNotContain(key, userPrompt);

        Assert.Equal("payroll.exe", PluginAiText.SanitizeProcessLabel(windowsPath));
        Assert.Equal("token-tool", PluginAiText.SanitizeProcessLabel(unixPath));
        Assert.Equal("app.exe", PluginAiText.SanitizeProcessLabel(@"C:\Users\Alice\app.exe --api-key=" + key));
        Assert.Equal("?", PluginAiText.SanitizeProcessLabel(@"C:\"));

        string json = PluginAiText.BuildRequestJson(
            new PluginAiConfig("https://example.test/v1/chat/completions", key, "model-z"),
            "system " + key, userPrompt + " leaked " + key);
        Assert.DoesNotContain(key, json);
        Assert.Contains("[REDACTED]", json);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("model-z", doc.RootElement.GetProperty("model").GetString());
        Assert.Equal(2, doc.RootElement.GetProperty("messages").GetArrayLength());
    }

    [Fact]
    public void Store_SavePluginAiConfig_FallsBackForInsecureHttpEndpoint()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        Assert.True(store.SavePluginAiConfig("http://example.com/v1/chat/completions", "sk-store-secret-1234", "model-z"));
        Assert.Equal(PluginAiConfig.DefaultEndpoint, store.PluginAiEndpoint.Peek());
        Assert.Equal("model-z", store.PluginAiModel.Peek());
    }

    [Fact]
    public void PluginAiPage_ShowsPersistentPrivacyHint()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Plugins, light: true, frames: 5, width: 1600, height: 1460);
            Assert.Equal(0, session.ErrorCount);
            Assert.NotNull(session.FindById("plugin-ai-privacy-hint"));

            store.SetPluginModeEnabled(true);
            session.Settle(3);
            Assert.Equal(0, session.ErrorCount);
            var hint = session.FindById("plugin-ai-privacy-hint");
            Assert.NotNull(hint);
            Assert.Contains("Top 8", hint!.TextContent ?? "");
            Assert.Contains("API Key", hint.TextContent ?? "");
            Assert.NotNull(session.FindById("plugin-ai-endpoint"));
            Assert.NotNull(session.FindById("plugin-ai-key"));
            Assert.NotNull(session.FindById("plugin-ai-save"));
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }

    [Theory]
    [InlineData(AppLanguage.English)]
    [InlineData(AppLanguage.Korean)]
    [InlineData(AppLanguage.TraditionalChinese)]
    [InlineData(AppLanguage.Japanese)]
    [InlineData(AppLanguage.German)]
    [InlineData(AppLanguage.Spanish)]
    public void PluginSecurityStrings_AreTranslatedInAllSevenLanguages(AppLanguage language)
    {
        foreach (string key in new[] { PrivacyHintText, KeyNoteText, HttpsErrorText })
        {
            string translated = Localizer.Translate(language, key);
            Assert.NotEqual(key, translated);
            Assert.False(string.IsNullOrWhiteSpace(translated));
            Assert.DoesNotContain("\uFFFD", translated);
        }
    }
}
