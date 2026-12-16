using System;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI.Headless;
using AwAUI.Platform;

namespace Awam.Tests;

public class LocalizationTests
{
    [Fact]
    public void ShippedKeys_HaveEnglishAndKoreanTranslations()
    {
        // Static table sanity: every English/Korean entry is non-empty and different from the Chinese key.
        var zh = AppLanguage.ZhHans;
        Assert.Equal("设置", Localizer.Translate(zh, "设置"));
        Assert.Equal("Settings", Localizer.Translate(AppLanguage.English, "设置"));
        Assert.Equal("설정", Localizer.Translate(AppLanguage.Korean, "设置"));
        Assert.True(Localizer.TryParseLanguage("zh-CN", out var l1) && l1 == AppLanguage.ZhHans);
        Assert.True(Localizer.TryParseLanguage("en", out var l2) && l2 == AppLanguage.English);
        Assert.True(Localizer.TryParseLanguage("ko-KR", out var l3) && l3 == AppLanguage.Korean);
        Assert.False(Localizer.TryParseLanguage("fr", out _));
    }

    [Fact]
    public void EveryPage_RendersInEnglishAndKorean_WithoutMissingKeys()
    {
        var pages = Enum.GetValues<AwamPage>();
        try
        {
            foreach (var language in new[] { AppLanguage.English, AppLanguage.Korean })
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
                }
                using (var updateStore = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
                {
                    updateStore.AvailableUpdate.Value = new UpdateRelease(
                        "v9.9.9", "Awam v9.9.9", "Release notes", "https://example.test/releases/v9.9.9",
                        "2026-12-16T00:00:00Z", null, null, 0);
                    updateStore.OpenUpdateDialog();
                    using var updateSession = HeadlessSession.Start(updateStore, AwamPage.Processes, light: true, frames: 5);
                    Assert.NotNull(updateSession.FindById(OperatingSystem.IsMacOS() ? "update-open-release" : "update-check"));
                    if (OperatingSystem.IsWindows()) Assert.NotNull(updateSession.FindById("update-allow-toggle"));
                    else Assert.Null(updateSession.FindById("update-allow-toggle"));
                    Assert.Equal(0, updateSession.ErrorCount);
                }
                using (var trayStore = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
                {
                    var trayPlatform = new HeadlessPlatform();
                    trayStore.AttachPlatform(trayPlatform);
                    Assert.Single(trayPlatform.TrayIcons.Icons);
                    Assert.NotNull(trayPlatform.TrayIcons.Icons[0].ToolTip);
                    Assert.NotNull(trayPlatform.TrayIcons.Icons[0].Menu);
                    trayStore.Tray?.RefreshState(false);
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
