using System;
using System.Collections.Generic;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI.Headless;
using AwAUI.Platform;

namespace Awam.Tests;

public class LocalizationTests
{
    static readonly (AppLanguage Language, string Code)[] ShippedLanguages =
    {
        (AppLanguage.ZhHans, "zh"),
        (AppLanguage.TraditionalChinese, "zh-tw"),
        (AppLanguage.English, "en"),
        (AppLanguage.Korean, "ko"),
        (AppLanguage.Japanese, "ja"),
        (AppLanguage.German, "de"),
        (AppLanguage.Spanish, "es"),
    };

    [Fact]
    public void ShippedKeys_HaveAllSevenLanguageTranslations()
    {
        var enumLanguages = Enum.GetValues<AppLanguage>();
        Assert.Equal(7, enumLanguages.Length);
        Assert.Equal(ShippedLanguages.Select(item => item.Language).OrderBy(language => language), enumLanguages.OrderBy(language => language));

        foreach (var (language, code) in ShippedLanguages)
        {
            Assert.Equal(code, Localizer.LanguageCode(language));
            Assert.True(Localizer.TryParseLanguage(code, out var parsed), code);
            Assert.Equal(language, parsed);
            Assert.True(Localizer.TryParseLanguage(code.ToUpperInvariant(), out var parsedUpper), code.ToUpperInvariant());
            Assert.Equal(language, parsedUpper);
            // UpdateInstaller restarts the new build with --lang <LanguageCode(...)>; parsing every shipped
            // language code must round-trip without loss so preferences and the restarted UI keep the language.
            Assert.True(Localizer.HasCompleteTranslations(language), language.ToString());
            Assert.False(string.IsNullOrWhiteSpace(Localizer.LanguageName(language)), language.ToString());
        }

        // Aliases accepted by --lang, preferences.txt and locale-style inputs (all case-insensitive).
        var aliases = new Dictionary<string, AppLanguage>
        {
            ["zh-CN"] = AppLanguage.ZhHans,
            ["zh-Hans"] = AppLanguage.ZhHans,
            ["cn"] = AppLanguage.ZhHans,
            ["zh-TW"] = AppLanguage.TraditionalChinese,
            ["zh-Hant"] = AppLanguage.TraditionalChinese,
            ["zh-HK"] = AppLanguage.TraditionalChinese,
            ["en-US"] = AppLanguage.English,
            ["ko-KR"] = AppLanguage.Korean,
            ["ja-JP"] = AppLanguage.Japanese,
            ["de-DE"] = AppLanguage.German,
            ["es-ES"] = AppLanguage.Spanish,
            ["  ZH-tw  "] = AppLanguage.TraditionalChinese,
        };
        foreach (var pair in aliases)
        {
            Assert.True(Localizer.TryParseLanguage(pair.Key, out var parsed), pair.Key);
            Assert.Equal(pair.Value, parsed);
        }
        Assert.False(Localizer.TryParseLanguage("fr", out _));
        Assert.False(Localizer.TryParseLanguage("", out _));
        Assert.False(Localizer.TryParseLanguage("   ", out _));
        Assert.False(Localizer.TryParseLanguage(null, out _));

        Assert.Equal("设置", Localizer.Translate(AppLanguage.ZhHans, "设置"));
        Assert.Equal("Settings", Localizer.Translate(AppLanguage.English, "设置"));
        Assert.Equal("설정", Localizer.Translate(AppLanguage.Korean, "设置"));
        Assert.Equal("設定", Localizer.Translate(AppLanguage.TraditionalChinese, "设置"));
        Assert.Equal("設定", Localizer.Translate(AppLanguage.Japanese, "设置"));
        Assert.Equal("Einstellungen", Localizer.Translate(AppLanguage.German, "设置"));
        Assert.Equal("Ajustes", Localizer.Translate(AppLanguage.Spanish, "设置"));

        Localizer.ClearMissingKeys();
        foreach (var (language, _) in ShippedLanguages)
        {
            if (language == AppLanguage.ZhHans) continue;
            Assert.NotEqual("设置", Localizer.Translate(language, "设置"));
        }
        Assert.Empty(Localizer.MissingKeys);
    }

    [Fact]
    public void EveryPage_RendersInAllSevenLanguages_WithoutMissingKeys()
    {
        var pages = Enum.GetValues<AwamPage>();
        try
        {
            foreach (var (language, _) in ShippedLanguages)
            {
                Loc.Set(language);
                Localizer.ClearMissingKeys();
                foreach (var page in pages)
                {
                    using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
                    int frames = page is AwamPage.Services or AwamPage.Startup or AwamPage.Connections ? 10 : 5;
                    using var session = HeadlessSession.Start(store, page, light: true, frames: frames);
                    Assert.Equal(0, session.ErrorCount);
                    if (page == AwamPage.Processes)
                    {
                        var row = session.Descendants().First(e => e.GetAttribute("data-process-id") is not null);
                        session.RightClick(row);
                        Assert.NotNull(session.FindById("context-menu"));
                        Loc.Set(language); // keep the language (RightClick does not change it)
                    }
                    AssertNoMissingKeys(language, page.ToString());
                }
                using (var updateStore = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
                {
                    updateStore.AvailableUpdate.Value = new UpdateRelease(
                        "v9.9.9", "Awam v9.9.9", "Release notes", "https://example.test/releases/v9.9.9",
                        "2026-12-16T00:00:00Z", null, null, 0);
                    updateStore.OpenUpdateDialog();
                    using var updateSession = HeadlessSession.Start(updateStore, AwamPage.Processes, light: true, frames: 5);
                    Assert.NotNull(updateSession.FindById(OperatingSystem.IsWindows() ? "update-check" : "update-open-release"));
                    if (OperatingSystem.IsWindows()) Assert.NotNull(updateSession.FindById("update-allow-toggle"));
                    else Assert.Null(updateSession.FindById("update-allow-toggle"));
                    Assert.Equal(0, updateSession.ErrorCount);
                    AssertNoMissingKeys(language, "UpdateDialog");
                }
                using (var trayStore = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
                {
                    var trayPlatform = new HeadlessPlatform();
                    trayStore.AttachPlatform(trayPlatform);
                    Assert.Single(trayPlatform.TrayIcons.Icons);
                    Assert.NotNull(trayPlatform.TrayIcons.Icons[0].ToolTip);
                    Assert.NotNull(trayPlatform.TrayIcons.Icons[0].Menu);
                    trayStore.Tray?.RefreshState(false);
                    AssertNoMissingKeys(language, "Tray");
                }
                using (var cardStore = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
                using (var cardSession = HeadlessSession.Start(cardStore, AwamPage.Processes, light: true, frames: 4, trayCard: true))
                {
                    Assert.Equal(0, cardSession.ErrorCount);
                    Assert.NotNull(cardSession.Window.Framebuffer);
                    AssertNoMissingKeys(language, "TrayCard");
                }
                Assert.Empty(Localizer.MissingKeys);
            }
        }
        finally
        {
            Loc.Set(AppLanguage.ZhHans);
            Localizer.ClearMissingKeys();
        }
    }

    static void AssertNoMissingKeys(AppLanguage language, string scope)
    {
        if (Localizer.MissingKeys.Count == 0) return;
        string keys = string.Join(", ", Localizer.MissingKeys.OrderBy(key => key, StringComparer.Ordinal));
        Assert.Fail($"Missing {language} translation keys on {scope}: {keys}");
    }
}
