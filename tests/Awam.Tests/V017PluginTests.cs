using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Awam.App;
using Awam.Core;
using AwAUI;
using AwAUI.Platform;

namespace Awam.Tests;

public class V017PluginTests
{
    static MonitorSnapshot DemoSnapshot(AwamStore store) => store.Snapshot.Peek();

    static Task<PluginAiResponse> Ok(string content) =>
        Task.FromResult(new PluginAiResponse(true, content, null, "fake-model"));

    [Fact]
    public void PerformanceThresholdMonitor_EdgeTriggersCooldownRecoveryAndBothMetrics()
    {
        var monitor = new PerformanceThresholdMonitor();
        Assert.Null(monitor.Observe(50, 50, 80, 90, 0, 60));

        var first = monitor.Observe(81, 50, 80, 90, 1_000, 60);
        Assert.NotNull(first);
        Assert.True(first!.CpuBreached);
        Assert.False(first.MemoryBreached);

        // Same spike stays latched (no repeated requests every sample).
        Assert.Null(monitor.Observe(95, 95, 80, 90, 2_000, 60));
        Assert.Null(monitor.Observe(70, 80, 80, 90, 3_000, 60));

        // Metrics recover, re-arming the edge; cooldown still holds inside its window.
        Assert.Null(monitor.Observe(85, 50, 80, 90, 30_000, 60));
        Assert.Null(monitor.Observe(85, 50, 80, 90, 60_000, 60));
        var second = monitor.Observe(85, 50, 80, 90, 62_000, 60);
        Assert.NotNull(second);

        // Memory-only breach; zero threshold disables a metric.
        monitor.Reset();
        var memoryOnly = monitor.Observe(10, 91, 0, 90, 100, 60);
        Assert.NotNull(memoryOnly);
        Assert.False(memoryOnly!.CpuBreached);
        Assert.True(memoryOnly.MemoryBreached);

        monitor.Reset();
        var both = monitor.Observe(92, 93, 80, 90, 100, 0);
        Assert.NotNull(both);
        Assert.True(both!.CpuBreached && both.MemoryBreached);
    }

    [Fact]
    public void PluginAiConfig_ValidatesAndSanitizes()
    {
        var normalized = PluginAiConfig.Normalize("  https://example.test/v1/chat/completions\r\n", " sk-a\nb ", " model-x\t");
        Assert.Equal("https://example.test/v1/chat/completions", normalized.Endpoint);
        Assert.Equal("sk-ab", normalized.ApiKey);
        Assert.Equal("model-x", normalized.Model);
        Assert.True(normalized.TryValidate(out _));

        Assert.False(new PluginAiConfig("", "k", "m").TryValidate(out var emptyError));
        Assert.Contains("AI", emptyError!);
        Assert.False(new PluginAiConfig("ftp://example.test", "k", "m").TryValidate(out var schemeError));
        Assert.Contains("http", schemeError!);
        Assert.False(new PluginAiConfig("https://example.test", "k", "").TryValidate(out var modelError));
        Assert.Contains("模型", modelError!);
    }

    [Fact]
    public void PluginAiPrompt_RequestJsonEscapesAndIncludesSnapshot()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var snapshot = DemoSnapshot(store);
        var trigger = new PerformanceTrigger(91.2, 42.5, 85, 90);
        var config = new PluginAiConfig("https://example.test/v1/chat/completions", "sk-test", "model \"x\"");
        string system = PluginAiText.BuildSystemPrompt(AppLanguage.English);
        string user = PluginAiText.BuildUserPrompt(snapshot, trigger, AppLanguage.English, DateTimeOffset.UnixEpoch);
        Assert.Contains("English", system);
        Assert.Contains("91.2%", PluginAiText.DescribeTrigger(trigger));
        Assert.Contains("CPU", user);
        Assert.Contains("PID", user);
        Assert.Contains("进程", user);

        string json = PluginAiText.BuildRequestJson(config, system, user);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("model \"x\"", doc.RootElement.GetProperty("model").GetString());
        var messages = doc.RootElement.GetProperty("messages");
        Assert.Equal(2, messages.GetArrayLength());
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        Assert.Contains("English", messages[0].GetProperty("content").GetString()!);
        Assert.Equal("user", messages[1].GetProperty("role").GetString());
        Assert.Contains("CPU", messages[1].GetProperty("content").GetString()!);
    }

    [Fact]
    public void PluginAiText_ParsesOpenAiResponsesAndErrors()
    {
        var ok = PluginAiText.ParseResponse("""{"choices":[{"message":{"content":"  建议检查高占用进程。  "}}]}""", "gpt-test");
        Assert.True(ok.Success);
        Assert.Equal("建议检查高占用进程。", ok.Content);
        Assert.Equal("gpt-test", ok.Model);

        var parts = PluginAiText.ParseResponse("""{"choices":[{"message":{"content":[{"type":"text","text":"第一行"},{"type":"text","text":"第二行"}]}}]}""", "m");
        Assert.True(parts.Success);
        Assert.Contains("第一行", parts.Content);
        Assert.Contains("第二行", parts.Content);

        var legacy = PluginAiText.ParseResponse("""{"choices":[{"text":"old completions"}]}""", "m");
        Assert.True(legacy.Success);
        Assert.Equal("old completions", legacy.Content);

        var apiError = PluginAiText.ParseResponse("""{"error":{"message":"invalid api key"}}""", "m");
        Assert.False(apiError.Success);
        Assert.Contains("invalid api key", apiError.Error!);

        Assert.False(PluginAiText.ParseResponse("not-json", "m").Success);
        Assert.False(PluginAiText.ParseResponse("""{"choices":[]}""", "m").Success);
        Assert.False(PluginAiText.ParseResponse("", "m").Success);
        Assert.Equal("12345…", PluginAiText.Shorten("1234567890", 6));
    }

    [Fact]
    public async Task PluginAiClient_UsesTransportAndValidatesBeforeCalling()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var snapshot = DemoSnapshot(store);
        var config = new PluginAiConfig("https://example.test/v1/chat/completions", "sk-test", "fake-model");
        int calls = 0;
        string? seenBody = null;
        PluginAiConfig? seenConfig = null;
        var result = await PluginAiClient.AnalyzeAsync(config, snapshot, null, AppLanguage.ZhHans,
            (cfg, body, _) =>
            {
                calls++;
                seenConfig = cfg;
                seenBody = body;
                return Task.FromResult("""{"choices":[{"message":{"content":"分析建议"}}]}""");
            });
        Assert.True(result.Success);
        Assert.Equal("分析建议", result.Content);
        Assert.Equal(1, calls);
        Assert.Equal("sk-test", seenConfig!.ApiKey);
        Assert.Contains("\"model\":\"fake-model\"", seenBody);

        int invalidCalls = 0;
        var invalid = await PluginAiClient.AnalyzeAsync(new PluginAiConfig("not-a-url", "", "m"), snapshot, null, AppLanguage.ZhHans,
            (_, _, _) => { invalidCalls++; return Task.FromResult("{}"); });
        Assert.False(invalid.Success);
        Assert.Equal(0, invalidCalls);

        var failed = await PluginAiClient.AnalyzeAsync(config, snapshot, null, AppLanguage.ZhHans,
            (_, _, _) => Task.FromException<string>(new InvalidOperationException("network down")));
        Assert.False(failed.Success);
        Assert.Contains("network down", failed.Error!);
    }

    [Fact]
    public void Preferences_PluginFieldsRoundTrip_AndInvalidConfigRejected()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-plugins-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "preferences.txt");
        try
        {
            var prefs = UserPreferences.Load(path);
            Assert.False(prefs.PluginModeEnabled);
            Assert.False(prefs.PluginPetEnabled);
            Assert.False(prefs.PluginThemeTransparencyEnabled);
            Assert.Equal(PluginAiConfig.DefaultEndpoint, prefs.PluginAiEndpoint);
            Assert.Equal(PluginAiConfig.DefaultModel, prefs.PluginAiModel);
            Assert.Equal(85, prefs.PluginAiCpuThreshold);
            Assert.Equal(90, prefs.PluginAiMemoryThreshold);
            Assert.Equal(120, prefs.PluginAiCooldownSeconds);
            Assert.Equal(0.7, prefs.PluginThemeBackgroundOpacity, 3);

            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            store.AttachPreferences(prefs);
            store.SetPluginModeEnabled(true);
            store.SetPluginPetEnabled(true);
            store.SetPluginThemeTransparencyEnabled(true);
            Assert.True(store.SavePluginAiConfig("  https://example.test/v1/chat/completions ", " sk-test ", " model-a "));
            store.SetPluginAiCpuThreshold(78.5);
            store.SetPluginAiMemoryThreshold(86);
            store.SetPluginAiCooldownSeconds(45);
            store.SetPluginThemeBackgroundOpacity(0.55);
            store.SavePluginPetPosition(321.5, 210.25);
            string customPetDir = Path.Combine(dir, "custom-pet");
            store.PluginPetCustomPath.Value = customPetDir;
            store.SetPluginAiAutoAnalyze(false);

            var loaded = UserPreferences.Load(path);
            Assert.True(loaded.PluginModeEnabled);
            Assert.True(loaded.PluginPetEnabled);
            Assert.True(loaded.PluginThemeTransparencyEnabled);
            Assert.False(loaded.PluginAiAutoAnalyze);
            Assert.Equal("https://example.test/v1/chat/completions", loaded.PluginAiEndpoint);
            Assert.Equal("sk-test", loaded.PluginAiApiKey);
            Assert.Equal("model-a", loaded.PluginAiModel);
            Assert.Equal(78.5, loaded.PluginAiCpuThreshold, 2);
            Assert.Equal(86, loaded.PluginAiMemoryThreshold, 2);
            Assert.Equal(45, loaded.PluginAiCooldownSeconds);
            Assert.Equal(0.55, loaded.PluginThemeBackgroundOpacity, 2);
            Assert.Equal(321.5, loaded.PluginPetX, 2);
            Assert.Equal(210.25, loaded.PluginPetY, 2);
            Assert.Equal(customPetDir, loaded.PluginPetCustomPath);

            using var reloaded = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            reloaded.AttachPreferences(loaded);
            Assert.True(reloaded.PluginModeEnabled.Peek());
            Assert.True(reloaded.IsPluginPetActive);
            Assert.True(reloaded.IsPluginBackgroundActive);
            Assert.Equal(78.5, reloaded.PluginAiCpuThreshold.Peek(), 2);
            Assert.Equal(45, reloaded.PluginAiCooldownSeconds.Peek());
            Assert.Equal(0.55, reloaded.PluginThemeBackgroundOpacity.Peek(), 2);
            Assert.Equal(321.5, reloaded.PluginPetX, 2);
            Assert.Equal(210.25, reloaded.PluginPetY, 2);
            Assert.Equal(customPetDir, reloaded.PluginPetCustomPath.Peek());

            // Invalid endpoint/model are rejected without changing the saved config.
            Assert.False(reloaded.SavePluginAiConfig("ftp://bad", "k", "m"));
            Assert.Contains("无效", reloaded.PluginAiStatus.Peek()!);
            Assert.Equal("https://example.test/v1/chat/completions", reloaded.PluginAiEndpoint.Peek());
            Assert.False(reloaded.SavePluginAiConfig("https://example.test", "k", ""));
            Assert.Equal("model-a", reloaded.PluginAiModel.Peek());
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void PluginMode_WarnsBeforeEnabling_AndGatesPluginToggles()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.SetPluginPetEnabled(true);
        Assert.False(store.PluginPetEnabled.Peek());
        Assert.Contains("请先启用配件模式", store.NoticeText.Peek()!);

        store.RequestPluginMode(true);
        Assert.False(store.PluginModeEnabled.Peek());
        var pending = store.Pending.Peek();
        Assert.NotNull(pending);
        Assert.Contains("性能损耗", pending!.Message);
        Assert.Equal("仍然启用", pending.ConfirmLabel);

        store.ConfirmPending();
        Assert.Null(store.Pending.Peek());
        Assert.True(store.PluginModeEnabled.Peek());

        store.SetPluginPetEnabled(true);
        store.SetPluginThemeTransparencyEnabled(true);
        Assert.True(store.PluginPetEnabled.Peek());
        Assert.True(store.PluginThemeTransparencyEnabled.Peek());
        Assert.True(store.IsPluginPetActive);
        Assert.True(store.IsPluginBackgroundActive);

        store.SetPluginModeEnabled(false);
        Assert.False(store.IsPluginPetActive);
        Assert.False(store.IsPluginBackgroundActive);
        // Individual toggles are retained; re-enabling master restores the active state.
        Assert.True(store.PluginPetEnabled.Peek());
        store.SetPluginModeEnabled(true);
        Assert.True(store.IsPluginPetActive);
        store.SetPluginThemeTransparencyEnabled(false);
        store.SetPluginModeEnabled(false);
        Assert.False(store.PluginThemeTransparencyEnabled.Peek());
    }

    [Fact]
    public void PetThresholdTrigger_RunsBackgroundAnalysis_NotifiesAndOpensReport()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var snapshot = DemoSnapshot(store);
        store.SetPluginModeEnabled(true);
        store.SetPluginPetEnabled(true);
        Assert.True(store.SavePluginAiConfig("https://example.test/v1/chat/completions", "k", "fake-model"));
        store.SetPluginAiCpuThreshold(30);
        store.SetPluginAiMemoryThreshold(30);
        store.SetPluginAiCooldownSeconds(10);

        int calls = 0;
        store.PluginAnalysisRunner = (_, _, _) =>
        {
            calls++;
            return Ok("建议优先检查高占用进程，并关闭不必要的后台程序。");
        };

        Assert.True(store.EvaluatePluginThresholds(snapshot, 1_000));
        Assert.Equal(1, calls);
        var latest = store.PluginLatestAnalysis.Peek();
        Assert.NotNull(latest);
        Assert.Contains("高占用进程", latest!.Content);
        Assert.Contains("CPU", latest.TriggerSummary);
        Assert.Contains("阈值", latest.TriggerSummary);
        Assert.Equal("fake-model", latest.Model);
        Assert.True(store.PluginPetUnread.Peek());
        Assert.False(store.PluginAnalysisBusy.Peek());
        Assert.Contains("主人", store.PluginPetSpeech.Peek()!);
        Assert.Contains("看板娘发来分析结果", store.NoticeText.Peek()!);
        Assert.Contains("分析完成", store.PluginAiStatus.Peek()!);

        // Still-high spike is latched; recovery re-arms, cooldown blocks an immediate re-trigger.
        Assert.False(store.EvaluatePluginThresholds(snapshot, 2_000));
        Assert.Equal(1, calls);
        var calm = snapshot with { CpuPercent = 10, MemoryPercent = 10 };
        Assert.False(store.EvaluatePluginThresholds(calm, 3_000));
        Assert.False(store.EvaluatePluginThresholds(snapshot, 4_000));
        Assert.Equal(1, calls);
        Assert.True(store.EvaluatePluginThresholds(snapshot, 12_000));
        Assert.Equal(2, calls);

        // Manual analysis bypasses the threshold latch.
        store.ManualPluginAnalysis();
        Assert.Equal(3, calls);

        int beforeShow = store.ShowWindowRequests;
        store.OpenPluginAnalysis();
        Assert.True(store.PluginAnalysisOpen.Peek());
        Assert.False(store.PluginPetUnread.Peek());
        Assert.True(store.ShowWindowRequests > beforeShow);
        store.ClosePluginAnalysis();
        Assert.False(store.PluginAnalysisOpen.Peek());
        store.OpenPluginAnalysis();
        Assert.True(store.PluginAnalysisOpen.Peek());
        store.ClosePluginAnalysis();

        // Failure is reported without replacing the last successful report.
        store.PluginAnalysisRunner = (_, _, _) => Task.FromResult(new PluginAiResponse(false, "", "quota exceeded", "fake-model"));
        store.ManualPluginAnalysis();
        Assert.Equal(latest.Content, store.PluginLatestAnalysis.Peek()!.Content);
        Assert.Contains("quota exceeded", store.PluginAiStatus.Peek()!);
        Assert.Contains("AI 分析失败", store.NoticeText.Peek()!);
    }

    [Fact]
    public void DesktopPetRoamer_WandersIdlesPlaysAndStaysWithinWorkArea()
    {
        var roamer = new DesktopPetRoamer(new DesktopRect(0, 0, 1000, 700), 1.0, 300, 340, 24, 24, seed: 12345);
        Assert.Equal(24, roamer.MinX);
        Assert.Equal(676, roamer.MaxX);
        Assert.Equal(24, roamer.MinY);
        Assert.Equal(336, roamer.MaxY);
        double minX = roamer.X, maxX = roamer.X, minY = roamer.Y, maxY = roamer.Y;
        bool sawLeft = roamer.FacingLeft, sawRight = !roamer.FacingLeft;
        bool sawIdle = false, sawPlayful = false, sawJustPlayful = false;
        for (int i = 0; i < 1500; i++)
        {
            roamer.Step(0.04);
            Assert.InRange(roamer.X, roamer.MinX - 0.001, roamer.MaxX + 0.001);
            Assert.InRange(roamer.Y, roamer.MinY - 0.001, roamer.MaxY + 0.001);
            minX = Math.Min(minX, roamer.X); maxX = Math.Max(maxX, roamer.X);
            minY = Math.Min(minY, roamer.Y); maxY = Math.Max(maxY, roamer.Y);
            if (roamer.FacingLeft) sawLeft = true; else sawRight = true;
            if (roamer.Mood == PluginPetMood.Idle) sawIdle = true;
            if (roamer.Mood == PluginPetMood.Playful) sawPlayful = true;
            if (roamer.JustEnteredPlayful) sawJustPlayful = true;
        }
        Assert.True(maxX - minX > 150, $"pet roamed only {maxX - minX:0.#} px horizontally");
        Assert.True(sawIdle, "pet should pause occasionally");
        Assert.True(sawPlayful && sawJustPlayful, "pet should enter playful dashes");
        Assert.True(sawLeft && sawRight, "pet should face both directions while wandering");

        roamer.PlaceAt(-999, 9999);
        Assert.Equal(roamer.MinX, roamer.X);
        Assert.Equal(roamer.MaxY, roamer.Y);
        roamer.Startle();
        Assert.Equal(PluginPetMood.Playful, roamer.Mood);
        roamer.Step(0.04);
        Assert.InRange(roamer.X, roamer.MinX, roamer.MaxX);

        // Drag-throw momentum bounces inside the work area, decays, then settles back into calm swimming.
        roamer.PlaceAt(300, 200);
        roamer.Throw(900, -650);
        Assert.Equal(PluginPetMood.Playful, roamer.Mood);
        double startX = roamer.X, startY = roamer.Y;
        for (int i = 0; i < 100; i++)
        {
            roamer.Step(0.04);
            Assert.InRange(roamer.X, roamer.MinX - 0.001, roamer.MaxX + 0.001);
            Assert.InRange(roamer.Y, roamer.MinY - 0.001, roamer.MaxY + 0.001);
        }
        Assert.True(Math.Abs(roamer.X - startX) + Math.Abs(roamer.Y - startY) > 50);
        Assert.Equal(PluginPetMood.Swim, roamer.Mood);
    }

    [Fact]
    public void PokePet_ReactsWithEffectAndOpensMainPage()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.SetPluginModeEnabled(true);
        store.SetPluginPetEnabled(true);
        store.Navigate(AwamPage.Settings);
        int beforeShow = store.ShowWindowRequests;
        store.PokePluginPet();
        Assert.Equal(AwamPage.Processes, store.Page.Peek());
        Assert.True(store.ShowWindowRequests > beforeShow);
        Assert.Equal("poke", store.PluginPetReaction.Peek());
        Assert.False(string.IsNullOrWhiteSpace(store.PluginPetSpeech.Peek()));
        store.ClearPluginPetReaction();
        Assert.Null(store.PluginPetReaction.Peek());

        store.Navigate(AwamPage.Performance);
        store.OnPluginPetAntic();
        Assert.True(store.PluginPetSpeech.Peek()!.Length > 0);
        store.SetPluginPetMotion(PluginPetViewKind.Left, playing: true);
        Assert.Equal(PluginPetViewKind.Left, store.PluginPetPose.Peek());
        Assert.True(store.PluginPetPlaying.Peek());
    }

    [Fact]
    public void PetPlacement_DefaultsBottomRight_AndClampsSavedPositions()
    {
        var work = new DesktopRect(0, 0, 1920, 1040);
        var origin = PluginPetPlacement.Resolve(work, 1.0, double.NaN, double.NaN, 300, 340);
        Assert.Equal(1920f - 24f - 300f, origin.X, 3);
        Assert.Equal(1040f - 24f - 340f, origin.Y, 3);

        var scaled = PluginPetPlacement.Resolve(new DesktopRect(0, 0, 3840, 2080), 2.0, double.NaN, double.NaN, 300, 340);
        Assert.Equal(1920f - 24f - 300f, scaled.X, 3);
        Assert.Equal(1040f - 24f - 340f, scaled.Y, 3);

        var saved = PluginPetPlacement.Resolve(work, 1.0, 420.5, 180.25, 300, 340);
        Assert.Equal(420.5f, saved.X, 3);
        Assert.Equal(180.25f, saved.Y, 3);

        var clamped = PluginPetPlacement.Resolve(work, 1.0, 99_999, -99_999, 300, 340);
        Assert.Equal(1920f - 24f - 300f, clamped.X, 3);
        Assert.Equal(24f, clamped.Y, 3);

        var leftMonitor = new DesktopRect(-1920, 0, 0, 1040);
        var leftOrigin = PluginPetPlacement.Resolve(leftMonitor, 1.0, double.NaN, double.NaN, 300, 340);
        Assert.Equal(-24f - 300f, leftOrigin.X, 3);
        Assert.Equal(1040f - 24f - 340f, leftOrigin.Y, 3);

        var invalidScale = PluginPetPlacement.Resolve(work, 0, 100, 200, 300, 340);
        Assert.Equal(100f, invalidScale.X, 3);
        Assert.Equal(200f, invalidScale.Y, 3);
    }

    [Fact]
    public void PluginBackground_OpacityAppliedForClassicAndGlassThemes()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 4);
        Assert.Null(session.FindById("app-bg-layer"));

        store.SetPluginModeEnabled(true);
        store.SetPluginThemeTransparencyEnabled(true);
        store.SetPluginThemeBackgroundOpacity(0.55);
        session.Settle(2);
        Assert.Contains("plugin-bg-on", session.FindById("app-root")!.GetAttribute("class") ?? "");
        var layer = session.FindById("app-bg-layer");
        Assert.NotNull(layer);
        Assert.Contains("opacity:0.55", layer!.InlineStyle ?? "");
        Assert.NotNull(session.FindById("app-bg-fill"));
        Assert.Equal(0, session.ErrorCount);

        store.SetPluginThemeBackgroundOpacity(1.0);
        session.Settle(2);
        Assert.Contains("opacity:1", session.FindById("app-bg-layer")!.InlineStyle ?? "");

        store.SetTheme(AppTheme.GlassAurora);
        store.SetPluginThemeBackgroundOpacity(0.4);
        session.Settle(2);
        Assert.Contains("opacity:0.4", session.FindById("app-bg-layer")!.InlineStyle ?? "");

        store.SetPluginThemeTransparencyEnabled(false);
        session.Settle(2);
        var glassLayer = session.FindById("app-bg-layer");
        Assert.NotNull(glassLayer);
        Assert.DoesNotContain("opacity", glassLayer!.InlineStyle ?? "");
        store.SetTheme(AppTheme.ClassicLight);
        session.Settle(2);
        Assert.Null(session.FindById("app-bg-layer"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void PluginPage_Ui_WarningConfirmationControlsAndReportInteraction()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.PluginAnalysisRunner = (_, _, _) => Ok("建议关闭不必要的后台程序，并观察 CPU 是否回落。");
        using var session = HeadlessSession.Start(store, AwamPage.Plugins, light: true, frames: 6, width: 1600, height: 1460);
        Assert.Equal(0, session.ErrorCount);
        Assert.NotNull(session.FindById("plugin-mode-warning"));
        Assert.NotNull(session.FindById("nav-plugins"));
        Assert.NotNull(session.FindById("plugin-mode-toggle"));
        Assert.NotNull(session.FindById("plugin-pet-locked"));
        Assert.NotNull(session.FindById("plugin-theme-locked"));
        Assert.Contains(session.Descendants(), e => e.TextContent?.Contains("性能损耗") == true);

        store.RequestPluginMode(true);
        session.Settle(2);
        Assert.NotNull(session.FindById("modal-confirm"));
        Assert.Contains(session.Descendants(), e => e.TextContent?.Contains("性能损耗") == true);
        session.Click(session.FindById("modal-confirm")!);
        session.Settle(3);
        Assert.True(store.PluginModeEnabled.Peek());
        Assert.Null(session.FindById("plugin-pet-locked"));
        Assert.NotNull(session.FindById("plugin-pet-toggle"));
        Assert.NotNull(session.FindById("plugin-theme-transparency-toggle"));
        Assert.NotNull(session.FindById("plugin-ai-endpoint"));
        Assert.NotNull(session.FindById("plugin-ai-key"));
        Assert.NotNull(session.FindById("plugin-ai-model"));
        Assert.NotNull(session.FindById("plugin-ai-cpu-threshold"));
        Assert.NotNull(session.FindById("plugin-ai-memory-threshold"));
        Assert.NotNull(session.FindById("plugin-ai-cooldown"));
        Assert.NotNull(session.FindById("plugin-theme-bg-opacity"));
        store.SetPluginThemeTransparencyEnabled(true);
        store.SetPluginThemeBackgroundOpacity(0.5);
        session.Settle(2);
        var previewLayer = session.FindById("plugin-bg-preview-layer");
        Assert.NotNull(previewLayer);
        Assert.Contains("opacity:0.5", previewLayer!.InlineStyle ?? "");
        Assert.Contains("plugin-bg-on", session.FindById("app-root")!.GetAttribute("class") ?? "");

        session.Click(session.FindById("plugin-ai-save")!);
        session.Settle(2);
        Assert.Contains("AI 配置已保存", store.NoticeText.Peek()!);

        store.SetPluginPetEnabled(true);
        session.Settle(2);
        session.Click(session.FindById("plugin-analyze-now")!);
        session.Settle(3);
        Assert.NotNull(store.PluginLatestAnalysis.Peek());
        Assert.NotNull(session.FindById("plugin-latest-analysis"));

        session.Click(session.FindById("plugin-open-latest")!);
        session.Settle(2);
        Assert.True(store.PluginAnalysisOpen.Peek());
        Assert.NotNull(session.FindById("plugin-analysis-modal"));
        Assert.Contains("建议关闭", session.FindById("plugin-analysis-content")!.TextContent ?? "");
        session.Click(session.FindById("plugin-analysis-close")!);
        session.Settle(2);
        Assert.False(store.PluginAnalysisOpen.Peek());
        Assert.Null(session.FindById("plugin-analysis-modal"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void PluginPetPreview_RendersHeadlessLightAndDark()
    {
        foreach (bool light in new[] { true, false })
        {
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            store.PluginModeEnabled.Value = true;
            store.PluginPetEnabled.Value = true;
            store.PluginPetSpeech.Value = Loc.T("主人，CPU 91% 已超过阈值，我已在后台悄悄分析完成～");
            store.PluginPetUnread.Value = true;
            store.PluginLatestAnalysis.Value = new PluginAnalysisRecord("建议检查高占用进程。", Loc.T("CPU 91.2%（阈值 85%）"), "gpt-4o-mini", DateTimeOffset.Now, true);
            using var session = HeadlessSession.Start(store, AwamPage.Processes, light, frames: 5, pluginPet: true);
            Assert.Equal(0, session.ErrorCount);
            Assert.NotNull(session.FindById("plugin-pet-view"));
            var bubble = session.FindById("plugin-pet-bubble");
            Assert.NotNull(bubble);
            Assert.Contains("has-unread", bubble!.GetAttribute("class") ?? "");
            Assert.NotNull(session.Window.Framebuffer);
            if (light)
            {
                // Real pointer click on the fish triggers interaction bubbles and opens the main page.
                session.Click(session.FindById("plugin-pet-avatar")!);
                session.Settle(2);
                Assert.NotNull(store.PluginPetReaction.Peek());
                Assert.NotNull(session.FindById("plugin-pet-effect"));
                Assert.Equal(AwamPage.Processes, store.Page.Peek());
                store.ClearPluginPetReaction();
                session.Settle(2);
                Assert.Null(session.FindById("plugin-pet-effect"));
            }
        }
    }

    [Fact]
    public void PetSpeechBubble_HidesOnDemand_RetainsLatestTextAndHoverRevealsIt()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.SetPluginModeEnabled(true);
        store.SetPluginPetEnabled(true);
        Assert.True(store.PluginPetBubbleVisible.Peek());
        store.ShowPluginPetSpeech("hello bubble", 120);
        Assert.Equal("hello bubble", store.PluginPetSpeech.Peek());
        Assert.True(store.PluginPetBubbleVisible.Peek());
        store.HidePluginPetBubble();
        Assert.False(store.PluginPetBubbleVisible.Peek());
        Assert.Equal("hello bubble", store.PluginPetSpeech.Peek());
        store.SetPluginPetHovered(true);
        Assert.True(store.PluginPetBubbleVisible.Peek());
        store.SetPluginPetHovered(false);
        store.HidePluginPetBubble();
        Assert.False(store.PluginPetBubbleVisible.Peek());
    }

    [Fact]
    public void PetHiddenBubble_ShowsUnreadBadge_AndBadgeOpensReport()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.PluginModeEnabled.Value = true;
        store.PluginPetEnabled.Value = true;
        store.PluginLatestAnalysis.Value = new PluginAnalysisRecord("建议检查高占用进程。", Loc.T("CPU 91.2%（阈值 85%）"), "gpt-4o-mini", DateTimeOffset.Now, true);
        store.PluginPetUnread.Value = true;
        store.HidePluginPetBubble();
        store.SetPluginPetMotion(PluginPetViewKind.Left, playing: false, PluginPetMood.Swim);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 4, pluginPet: true);
        Assert.Equal(0, session.ErrorCount);
        Assert.Null(session.FindById("plugin-pet-bubble"));
        var badge = session.FindById("plugin-pet-unread-badge");
        Assert.NotNull(badge);
        Assert.Contains("is-walking", session.FindById("plugin-pet-view")!.GetAttribute("class") ?? "");
        session.Click(badge!);
        session.Settle(2);
        Assert.True(store.PluginAnalysisOpen.Peek());
        Assert.False(store.PluginPetUnread.Peek());
        Assert.Null(session.FindById("plugin-pet-unread-badge"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void PetContextMenu_RightClickDoesNotPoke_AndOutsideLeftClickClosesMenu()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.PluginModeEnabled.Value = true;
        store.PluginPetEnabled.Value = true;
        using var session = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 4, pluginPet: true);
        Assert.Equal(0, session.ErrorCount);
        Assert.Null(session.FindById("plugin-pet-menu"));

        session.RightClick(session.FindById("plugin-pet-avatar")!);
        Assert.True(store.PluginPetMenuOpen.Peek());
        Assert.NotNull(session.FindById("plugin-pet-menu"));
        Assert.NotNull(session.FindById("plugin-pet-menu-main"));
        Assert.NotNull(session.FindById("plugin-pet-menu-dismiss"));
        Assert.NotNull(session.FindById("plugin-pet-menu-close"));
        Assert.NotNull(session.FindById("plugin-pet-menu-plugins"));
        Assert.Equal(AwamPage.Settings, store.Page.Peek());
        Assert.Null(store.PluginPetReaction.Peek());
        Assert.Contains("本次退出", session.FindById("plugin-pet-menu-dismiss")!.TextContent ?? "");
        Assert.Contains("关闭桌宠", session.FindById("plugin-pet-menu-close")!.TextContent ?? "");

        // Clicking outside the menu closes it and must not count as a left-click poke.
        session.ClickAt(4, 4);
        Assert.False(store.PluginPetMenuOpen.Peek());
        Assert.Null(session.FindById("plugin-pet-menu"));
        Assert.Null(store.PluginPetReaction.Peek());

        // Right-clicking the speech bubble opens the same menu instead of opening the report.
        session.RightClick(session.FindById("plugin-pet-bubble")!);
        Assert.True(store.PluginPetMenuOpen.Peek());
        Assert.NotNull(session.FindById("plugin-pet-menu-main"));
        Assert.Equal(AwamPage.Settings, store.Page.Peek());
        Assert.Null(store.PluginPetReaction.Peek());
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void PetContextMenu_ActionsClosePetOrDismissForSession_AndPluginsPageReopens()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-pet-menu-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "preferences.txt");
        try
        {
            var prefs = UserPreferences.Load(path);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            store.AttachPreferences(prefs);
            store.SetPluginModeEnabled(true);
            store.SetPluginPetEnabled(true);
            store.OpenPluginPetMenu();
            store.DismissPluginPetForSession();
            Assert.True(store.PluginPetSessionDismissed.Peek());
            Assert.True(store.PluginPetEnabled.Peek());
            Assert.False(store.IsPluginPetActive);
            Assert.False(store.PluginPetMenuOpen.Peek());
            Assert.Contains("本次", store.NoticeText.Peek()!);
            Assert.True(UserPreferences.Load(path).PluginPetEnabled);

            using var session = HeadlessSession.Start(store, AwamPage.Plugins, light: true, frames: 5);
            Assert.Equal(0, session.ErrorCount);
            var reopen = session.FindById("plugin-pet-reopen");
            Assert.NotNull(reopen);
            Assert.Contains(session.Descendants(), e => e.TextContent?.Contains("本次已退出") == true);
            session.Click(reopen!);
            session.Settle(3);
            Assert.True(store.IsPluginPetActive);
            Assert.False(store.PluginPetSessionDismissed.Peek());
            Assert.Null(session.FindById("plugin-pet-reopen"));
            Assert.Contains(session.Descendants(), e => e.TextContent?.Contains("桌宠运行中") == true);
            Assert.True(UserPreferences.Load(path).PluginPetEnabled);

            // "关闭桌宠" turns the persisted pet switch off; the Plugins page can turn it back on.
            store.OpenPluginPetMenu();
            store.ClosePluginPetFromMenu();
            session.Settle(3);
            Assert.False(store.PluginPetEnabled.Peek());
            Assert.False(store.IsPluginPetActive);
            Assert.False(store.PluginPetMenuOpen.Peek());
            Assert.False(UserPreferences.Load(path).PluginPetEnabled);
            var reopenAfterClose = session.FindById("plugin-pet-reopen");
            Assert.NotNull(reopenAfterClose);
            Assert.Contains(session.Descendants(), e => e.TextContent?.Contains("桌宠已关闭") == true);
            session.Click(reopenAfterClose!);
            session.Settle(3);
            Assert.True(store.PluginPetEnabled.Peek());
            Assert.True(store.IsPluginPetActive);
            Assert.Null(session.FindById("plugin-pet-reopen"));
            Assert.True(UserPreferences.Load(path).PluginPetEnabled);

            // Without plugin mode the reopen action is refused without changing persisted state.
            store.SetPluginModeEnabled(false);
            session.Settle(2);
            store.ReopenPluginPet();
            Assert.False(store.IsPluginPetActive);
            Assert.Contains("配件模式", store.NoticeText.Peek()!);
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void PetContextMenu_ClickingDismissAndCloseItems_UpdatesPetWindow()
    {
        using (var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
        {
            store.PluginModeEnabled.Value = true;
            store.PluginPetEnabled.Value = true;
            using var session = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 4, pluginPet: true);
            session.RightClick(session.FindById("plugin-pet-avatar")!);
            Assert.NotNull(session.FindById("plugin-pet-menu-dismiss"));
            session.Click(session.FindById("plugin-pet-menu-dismiss")!);
            session.Settle(2);
            Assert.True(store.PluginPetSessionDismissed.Peek());
            Assert.True(store.PluginPetEnabled.Peek());
            Assert.False(store.PluginPetMenuOpen.Peek());
            Assert.Equal(0, session.ErrorCount);
        }
        using (var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
        {
            store.PluginModeEnabled.Value = true;
            store.PluginPetEnabled.Value = true;
            using var session = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 4, pluginPet: true);
            session.RightClick(session.FindById("plugin-pet-view")!);
            Assert.NotNull(session.FindById("plugin-pet-menu-close"));
            session.Click(session.FindById("plugin-pet-menu-close")!);
            session.Settle(2);
            Assert.False(store.PluginPetEnabled.Peek());
            Assert.False(store.IsPluginPetActive);
            Assert.False(store.PluginPetMenuOpen.Peek());
            Assert.Equal(0, session.ErrorCount);
        }
    }

    [Fact]
    public void PetCustomImport_CopiesSingleOrPerStateClips_AndResolvesWithFallback()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-custom-pet-" + Guid.NewGuid().ToString("N"));
        string src1 = Path.Combine(dir, "src1");
        string src2 = Path.Combine(dir, "src2");
        string root = Path.Combine(dir, "root");
        Directory.CreateDirectory(src1);
        Directory.CreateDirectory(src2);
        try
        {
            File.WriteAllBytes(Path.Combine(src1, "my-pet.webp"), PluginPetAnims.EncodedBytes(PluginPetClip.Idle));
            File.WriteAllBytes(Path.Combine(src1, "walk.webp"), PluginPetAnims.EncodedBytes(PluginPetClip.Walk));
            File.WriteAllText(Path.Combine(src1, "bad.txt"), "not an image");
            Assert.False(PluginPetCustomPets.TryImport(Path.Combine(src1, "bad.txt"), out _, out string badError, root));
            Assert.Contains("仅支持", badError);

            Assert.True(PluginPetCustomPets.TryImport(Path.Combine(src1, "my-pet.webp"), out string imported, out string error, root), error);
            Assert.Equal(string.Empty, error);
            Assert.True(File.Exists(Path.Combine(imported, "custom.webp")));
            Assert.True(File.Exists(Path.Combine(imported, "walk.webp")));
            Assert.Equal("my-pet.webp", PluginPetCustomPets.DisplayName(imported));
            Assert.NotNull(PluginPetCustomPets.Source(PluginPetClip.Walk, imported));
            Assert.NotNull(PluginPetCustomPets.Source(PluginPetClip.Think, imported));
            Assert.Null(PluginPetCustomPets.Source(PluginPetClip.Walk, string.Empty));

            File.WriteAllBytes(Path.Combine(src2, "solo.webp"), PluginPetAnims.EncodedBytes(PluginPetClip.Happy));
            Assert.True(PluginPetCustomPets.TryImport(Path.Combine(src2, "solo.webp"), out string imported2, out _, root));
            Assert.Equal(imported, imported2);
            Assert.Equal("solo.webp", PluginPetCustomPets.DisplayName(imported2));
            Assert.False(File.Exists(Path.Combine(imported2, "walk.webp")));
            Assert.NotNull(PluginPetCustomPets.Source(PluginPetClip.Walk, imported2));
            Assert.NotNull(PluginPetCustomPets.Source(PluginPetClip.Idle, imported2));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void PetDragTarget_StationaryPointerDoesNotOscillate()
    {
        var origin = new Point(100, 100);
        var grab = new Point(120, 80);
        var firstPointer = new Point(grab.X + 30, grab.Y + 10);
        Point moved = PluginPetView.ComputeDragWindowPosition(origin, firstPointer, grab);
        Assert.Equal(origin.X + 30, moved.X, 3);
        Assert.Equal(origin.Y + 10, moved.Y, 3);
        // Next pointer event with the pointer stationary: local coordinates shift back by the window delta.
        var stationaryLocal = new Point(firstPointer.X - (moved.X - origin.X), firstPointer.Y - (moved.Y - origin.Y));
        Assert.Equal(moved, PluginPetView.ComputeDragWindowPosition(moved, stationaryLocal, grab));
    }

    [Fact]
    public void AccessoriesPage_UsesSettingsRefreshLayout_AndShowsCustomPetControls()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.SetPluginModeEnabled(true);
        using var session = HeadlessSession.Start(store, AwamPage.Plugins, light: true, frames: 6);
        Assert.Equal(0, session.ErrorCount);
        Assert.NotNull(session.FindById("plugin-pet-custom-import"));
        Assert.NotNull(session.FindById("plugin-pet-custom-prompt"));
        Assert.NotNull(session.FindById("plugin-pet-custom-name"));
        Assert.Contains("默认大肥鱼动画", session.FindById("plugin-pet-custom-name")!.TextContent ?? "");
        Assert.Contains("配件模式", session.Descendants().Select(e => e.TextContent).FirstOrDefault(t => t?.Contains("配件模式") == true) ?? "");
        // Same refreshed card layout as Settings: hero + status tiles + section labels + settings-card heads with icons.
        Assert.Contains(session.Descendants(), e => (e.GetAttribute("class") ?? "").Contains("settings-hero"));
        Assert.Contains(session.Descendants(), e => (e.GetAttribute("class") ?? "").Contains("settings-columns"));
        Assert.Contains(session.Descendants(), e => (e.GetAttribute("class") ?? "").Contains("settings-section-label"));
        Assert.True(session.Descendants().Count(e => (e.GetAttribute("class") ?? "").Contains("settings-card-icon")) >= 3);
        Assert.DoesNotContain("插件", string.Join("\n", session.Descendants().Select(e => e.TextContent)));
    }

    [Fact]
    public void PetAnimations_EmbeddedWebPClips_AreAnimatedAndResolveByState()
    {
        foreach (PluginPetClip clip in Enum.GetValues<PluginPetClip>())
        {
            byte[] bytes = PluginPetAnims.EncodedBytes(clip);
            Assert.True(bytes.Length > 100_000, $"{clip} bytes={bytes.Length}");
            var animation = AwAUI.Imaging.ImageDecoder.DecodeAnimation(bytes);
            Assert.True(animation.FrameCount >= 20, $"{clip} frames={animation.FrameCount}");
            Assert.Equal(220, animation.Size.Width);
            Assert.Equal(208, animation.Size.Height);
        }

        Assert.Equal(PluginPetClip.Drag, PluginPetAnims.ResolveClip(true, true, true, true, PluginPetMood.Playful, PluginPetViewKind.Left));
        Assert.Equal(PluginPetClip.Wave, PluginPetAnims.ResolveClip(false, true, true, true, PluginPetMood.Playful, PluginPetViewKind.Left));
        Assert.Equal(PluginPetClip.Think, PluginPetAnims.ResolveClip(false, false, true, true, PluginPetMood.Playful, PluginPetViewKind.Left));
        Assert.Equal(PluginPetClip.Happy, PluginPetAnims.ResolveClip(false, false, false, true, PluginPetMood.Playful, PluginPetViewKind.Left));
        Assert.Equal(PluginPetClip.Walk, PluginPetAnims.ResolveClip(false, false, false, false, PluginPetMood.Swim, PluginPetViewKind.Left));
        Assert.Equal(PluginPetClip.Walk, PluginPetAnims.ResolveClip(false, false, false, false, PluginPetMood.Swim, PluginPetViewKind.Right));
        Assert.Equal(PluginPetClip.Floating, PluginPetAnims.ResolveClip(false, false, false, false, PluginPetMood.Swim, PluginPetViewKind.Back));
        Assert.Equal(PluginPetClip.Floating, PluginPetAnims.ResolveClip(false, false, false, false, PluginPetMood.Swim, PluginPetViewKind.Front));
        Assert.Equal(PluginPetClip.Idle, PluginPetAnims.ResolveClip(false, false, false, false, PluginPetMood.Idle, PluginPetViewKind.Front));
        Assert.True(PluginPetAnims.IsMirrored(PluginPetClip.Walk, PluginPetViewKind.Right));
        Assert.False(PluginPetAnims.IsMirrored(PluginPetClip.Walk, PluginPetViewKind.Left));
        Assert.False(PluginPetAnims.IsMirrored(PluginPetClip.Idle, PluginPetViewKind.Right));
    }

    [Fact]
    public void PluginLocalization_ActivePagePetAndReport_HaveNoMissingKeys()
    {
        try
        {
            foreach (var language in new[] { AppLanguage.English, AppLanguage.Korean })
            {
                Loc.Set(language);
                Localizer.ClearMissingKeys();
                using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
                store.SetPluginModeEnabled(true);
                store.SetPluginPetEnabled(true);
                store.SetPluginThemeTransparencyEnabled(true);
                store.SavePluginAiConfig("https://example.test/v1/chat/completions", "k", "m");
                store.SetPluginAiCpuThreshold(50);
                store.SetPluginAiMemoryThreshold(50);
                store.SetPluginAiCooldownSeconds(30);
                store.SetPluginThemeBackgroundOpacity(0.6);
                store.RequestPluginMode(true); // already enabled; also exercises warning/dialog table paths below
                store.PluginAnalysisRunner = (_, _, _) => Ok("Check top CPU consumers and retry.");
                store.ManualPluginAnalysis();
                Assert.NotNull(store.PluginLatestAnalysis.Peek());
                using (store)
                {
                    using var session = HeadlessSession.Start(store, AwamPage.Plugins, light: true, frames: 5);
                    Assert.Equal(0, session.ErrorCount);
                    store.OpenPluginAnalysis();
                    session.Settle(2);
                    Assert.NotNull(session.FindById("plugin-analysis-modal"));
                }
                using var petStore = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
                petStore.PluginModeEnabled.Value = true;
                petStore.PluginPetEnabled.Value = true;
                petStore.PluginPetSpeech.Value = Loc.T("看板娘正在分析中，请稍候。");
                petStore.OpenPluginPetMenu();
                using (var petSession = HeadlessSession.Start(petStore, AwamPage.Processes, light: true, frames: 4, pluginPet: true))
                {
                    Assert.Equal(0, petSession.ErrorCount);
                    Assert.NotNull(petSession.FindById("plugin-pet-menu"));
                    petStore.OnPluginPetAntic();
                    petStore.SetPluginPetMotion(PluginPetViewKind.Right, playing: true);
                    petStore.PokePluginPet();
                    petStore.ClearPluginPetReaction();
                }
                petStore.DismissPluginPetForSession();
                using (var dismissedSession = HeadlessSession.Start(petStore, AwamPage.Plugins, light: true, frames: 4))
                {
                    Assert.Equal(0, dismissedSession.ErrorCount);
                    Assert.NotNull(dismissedSession.FindById("plugin-pet-reopen"));
                }
                petStore.ReopenPluginPet();
                petStore.ClosePluginPetFromMenu();
                using (var closedSession = HeadlessSession.Start(petStore, AwamPage.Plugins, light: true, frames: 4))
                {
                    Assert.Equal(0, closedSession.ErrorCount);
                    Assert.NotNull(closedSession.FindById("plugin-pet-reopen"));
                }
                Assert.Empty(Localizer.MissingKeys);
            }
        }
        finally
        {
            Loc.Set(AppLanguage.ZhHans);
        }
    }
}
