using System;
using System.Collections.Generic;
using System.IO;
using Awam.App;
using Awam.Core;
using AwAUI.Headless;
using AwAUI.Platform;
using Xunit;

namespace Awam.Tests;

public class V0207FeatureTests
{
    [Fact]
    public void Languages_SevenShippedLanguagesAreCompleteAndParseable()
    {
        var expected = new Dictionary<string, AppLanguage>
        {
            ["zh"] = AppLanguage.ZhHans,
            ["zh-cn"] = AppLanguage.ZhHans,
            ["zh-TW"] = AppLanguage.TraditionalChinese,
            ["zh-Hant"] = AppLanguage.TraditionalChinese,
            ["ja"] = AppLanguage.Japanese,
            ["ja-JP"] = AppLanguage.Japanese,
            ["en"] = AppLanguage.English,
            ["ko-KR"] = AppLanguage.Korean,
            ["de-DE"] = AppLanguage.German,
            ["es-ES"] = AppLanguage.Spanish,
        };
        foreach (var pair in expected)
        {
            Assert.True(Localizer.TryParseLanguage(pair.Key, out var parsed), pair.Key);
            Assert.Equal(pair.Value, parsed);
            Assert.True(Localizer.TryParseLanguage(Localizer.LanguageCode(pair.Value), out var roundTrip));
            Assert.Equal(pair.Value, roundTrip);
        }
        Assert.False(Localizer.TryParseLanguage("fr", out _));
        Assert.False(Localizer.TryParseLanguage("xx", out _));
        Assert.Equal(7, Enum.GetValues<AppLanguage>().Length);
        Assert.Equal("繁體中文", Localizer.LanguageName(AppLanguage.TraditionalChinese));
        Assert.Equal("日本語", Localizer.LanguageName(AppLanguage.Japanese));
        Assert.Equal("Deutsch", Localizer.LanguageName(AppLanguage.German));
        Assert.Equal("Español", Localizer.LanguageName(AppLanguage.Spanish));

        foreach (var language in Enum.GetValues<AppLanguage>())
            Assert.True(Localizer.HasCompleteTranslations(language), language.ToString());
        Assert.Equal("設定", Localizer.Translate(AppLanguage.Japanese, "设置"));
        Assert.Equal("Einstellungen", Localizer.Translate(AppLanguage.German, "设置"));
        Assert.Equal("Ajustes", Localizer.Translate(AppLanguage.Spanish, "设置"));
        Assert.Equal("設定", Localizer.Translate(AppLanguage.TraditionalChinese, "设置"));
    }

    [Fact]
    public void Preferences_RoundTripNewLanguageCodes()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-prefs-0207-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "preferences.txt");
        try
        {
            foreach (var language in new[] { AppLanguage.TraditionalChinese, AppLanguage.Japanese, AppLanguage.German, AppLanguage.Spanish })
            {
                var prefs = UserPreferences.Load(path);
                prefs.Language = language;
                prefs.Save();
                var loaded = UserPreferences.Load(path);
                Assert.Equal(language, loaded.Language);
            }
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void Ui_NewLanguagesRenderSettingsAndProcessesWithoutMissingKeys()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using (var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
            using (var session = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 6, height: 3200))
            {
                foreach (string id in new[]
                {
                    "settings-language-zh", "settings-language-zh-tw", "settings-language-en",
                    "settings-language-ja", "settings-language-ko", "settings-language-de", "settings-language-es",
                })
                    Assert.NotNull(session.FindById(id));
                Assert.Equal(0, session.ErrorCount);
            }

            foreach (var language in new[]
            {
                AppLanguage.TraditionalChinese, AppLanguage.Japanese, AppLanguage.German, AppLanguage.Spanish,
            })
            {
                Loc.Set(language);
                Localizer.ClearMissingKeys();
                using (var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
                using (var settings = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 5, height: 3200))
                {
                    Assert.Equal(0, settings.ErrorCount);
                    Assert.Empty(Localizer.MissingKeys);
                }
                using (var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
                using (var processes = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5))
                {
                    Assert.Equal(0, processes.ErrorCount);
                    Assert.Empty(Localizer.MissingKeys);
                }
            }
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }

    [Fact]
    public void Installer_IsWiredIntoInnoScriptWorkflowAndReadmes()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "README.md"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string root = dir!.FullName;
        string iss = File.ReadAllText(Path.Combine(root, "installer", "Awam.iss"));
        Assert.Contains("PrivilegesRequired=lowest", iss);
        Assert.Contains("OutputBaseFilename=Awam-Setup", iss);
        Assert.Contains("SetupIconFile=..\\src\\Awam.App\\Assets\\awam.ico", iss);
        Assert.Contains("desktopicon", iss);
        Assert.Contains("ArchitecturesInstallIn64BitMode=x64compatible", iss);

        string workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "platforms.yml"));
        Assert.Contains("innosetup-6.7.4.exe", workflow);
        Assert.Contains("awam-windows-installer", workflow);
        Assert.Contains("installer\\Awam.iss", workflow);
        foreach (string readme in new[] { "README.md", "README.en.md", "README.ko.md" })
            Assert.Contains("Awam-Setup.exe", File.ReadAllText(Path.Combine(root, readme)));
    }
}
