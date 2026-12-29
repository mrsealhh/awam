using System;
using System.IO;
using System.Threading;
using Awam.App;
using Awam.Core;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.Threading;
using AwAUI.UI;
using Xunit;

namespace Awam.Tests;

public class V0204FeatureTests
{
    [Fact]
    public void HotkeyParser_ParsesNormalizesAndRejectsInvalidChords()
    {
        Assert.True(HotkeyChordParser.TryParse("ctrl + alt + esc", out var chord));
        Assert.Equal(HotkeyChordParser.ModControl | HotkeyChordParser.ModAlt, chord.Modifiers);
        Assert.Equal(0x1Bu, chord.VirtualKey);
        Assert.Equal("Ctrl+Alt+Esc", chord.Display);

        Assert.True(HotkeyChordParser.TryParse("Shift+Space", out chord));
        Assert.Equal("Shift+Space", chord.Display);
        Assert.Equal(0x20u, chord.VirtualKey);

        Assert.True(HotkeyChordParser.TryParse("F12+Win", out chord));
        Assert.Equal("Win+F12", chord.Display);
        Assert.Equal(0x7Bu, chord.VirtualKey);

        Assert.False(HotkeyChordParser.TryParse("", out _));
        Assert.False(HotkeyChordParser.TryParse("Ctrl", out _));
        Assert.False(HotkeyChordParser.TryParse("Esc", out _));
        Assert.False(HotkeyChordParser.TryParse("Ctrl+A+B", out _));
        Assert.False(HotkeyChordParser.TryParse("Ctrl+Ctrl+A", out _));
        Assert.False(HotkeyChordParser.TryParse("Shift+NotAKey", out _));
    }

    [Fact]
    public void DoubleTapChordDetector_TriggersOnSecondTargetTapWithModifiers()
    {
        const uint target = 0x20;
        var detector = new DoubleTapChordDetector(target);
        Assert.False(detector.OnKey(true, true, 0xA0, 100)); // modifier key ignored
        Assert.False(detector.OnKey(true, true, target, 200));
        Assert.False(detector.OnKey(true, true, target, 220)); // auto-repeat ignored
        Assert.False(detector.OnKey(false, true, target, 240));
        Assert.True(detector.OnKey(true, true, target, 500)); // second tap within gap
        Assert.False(detector.OnKey(false, true, target, 520));
        Assert.False(detector.OnKey(true, true, target, 900)); // starts a new sequence
        detector.Reset();
        Assert.False(detector.OnKey(true, true, target, 1_000));
        Assert.False(detector.OnKey(false, true, target, 1_050));
        detector.OnModifierReleased();
        Assert.False(detector.OnKey(true, true, target, 1_200));
        Assert.False(detector.OnKey(false, true, target, 1_250));
        Assert.False(detector.OnKey(true, true, target, 2_000)); // gap expired
        Assert.False(detector.OnKey(false, true, target, 2_050));
        Assert.True(detector.OnKey(true, true, target, 2_200));
    }

    [Fact]
    public void AccentStyle_ProducesReadableTokensForLightAndDarkSurfaces()
    {
        string light = ThemeCatalog.AccentStyle(new Rgb(0, 120, 215), isLight: true);
        string dark = ThemeCatalog.AccentStyle(new Rgb(0, 120, 215), isLight: false);
        Assert.Contains("--accent:#", light);
        Assert.Contains("--accent-soft:rgba(", light);
        Assert.Contains("--accent-ink:", light);
        Assert.Contains("--accent:#", dark);
        Assert.NotEqual(light, dark);

        // Bright accents are darkened on light surfaces, while very dark accents are lifted on dark surfaces.
        string brightLight = ThemeCatalog.AccentStyle(new Rgb(255, 245, 120), isLight: true);
        string brightDark = ThemeCatalog.AccentStyle(new Rgb(255, 245, 120), isLight: false);
        Assert.DoesNotContain("--accent:#fff578", brightLight);
        string darkLift = ThemeCatalog.AccentStyle(new Rgb(15, 18, 28), isLight: false);
        Assert.DoesNotContain("--accent:#0f121c", darkLift);
        if (OperatingSystem.IsWindows())
        {
            _ = SystemAppearance.TryGetAccentColor(out var systemAccent);
            Assert.InRange(systemAccent.R, (byte)0, (byte)255);
        }
    }

    [Fact]
    public void Preferences_RoundTripNewAppearanceAndHotkeyFields()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-prefs-0204-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "preferences.txt");
        try
        {
            var prefs = UserPreferences.Load(path);
            Assert.True(prefs.GlobalHotkeyShowHideEnabled);
            Assert.True(prefs.GlobalHotkeyQuickOpenEnabled);
            Assert.Equal("Ctrl+Alt+Esc", prefs.GlobalHotkeyShowHide);
            Assert.Equal("Shift+Space", prefs.GlobalHotkeyQuickOpen);
            Assert.False(prefs.FollowSystemAccent);
            Assert.False(prefs.UseMicaBackdrop);
            prefs.FollowSystemAccent = true;
            prefs.UseMicaBackdrop = true;
            prefs.GlobalHotkeyShowHideEnabled = false;
            prefs.GlobalHotkeyQuickOpenEnabled = false;
            prefs.GlobalHotkeyShowHide = "Ctrl+Alt+K";
            prefs.GlobalHotkeyQuickOpen = "Ctrl+Shift+J";
            prefs.Save();
            var loaded = UserPreferences.Load(path);
            Assert.True(loaded.FollowSystemAccent);
            Assert.True(loaded.UseMicaBackdrop);
            Assert.False(loaded.GlobalHotkeyShowHideEnabled);
            Assert.False(loaded.GlobalHotkeyQuickOpenEnabled);
            Assert.Equal("Ctrl+Alt+K", loaded.GlobalHotkeyShowHide);
            Assert.Equal("Ctrl+Shift+J", loaded.GlobalHotkeyQuickOpen);
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void UpdateSignature_ClassificationAndUnsignedConfirmation()
    {
        Assert.Equal(UpdatePackageVerdict.Verified, UpdateInstaller.ClassifySignature(SignatureStatus.Verified));
        Assert.Equal(UpdatePackageVerdict.UnsignedPackage, UpdateInstaller.ClassifySignature(SignatureStatus.NotSigned));
        Assert.Equal(UpdatePackageVerdict.Rejected, UpdateInstaller.ClassifySignature(SignatureStatus.Invalid));
        Assert.Equal(UpdatePackageVerdict.Rejected, UpdateInstaller.ClassifySignature(SignatureStatus.Untrusted));
        Assert.Equal(UpdatePackageVerdict.Rejected, UpdateInstaller.ClassifySignature(SignatureStatus.Unavailable));
        if (!OperatingSystem.IsWindows()) return;

        var previousLanguage = Loc.Current;
        string dir = Path.Combine(Path.GetTempPath(), "awam-upd-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(dir, "Awam.exe");
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            Directory.CreateDirectory(dir);
            File.WriteAllText(file, "not a signed binary");
            var inspection = UpdateInstaller.InspectPackage(file);
            Assert.Equal(UpdatePackageVerdict.UnsignedPackage, inspection.Verdict);
            Assert.Contains("未签名", inspection.Status);

            var previousDispatcher = AwAUI.UI.Reactive.CurrentThreadDispatcher;
            AwAUI.UI.Reactive.CurrentThreadDispatcher = InlineDispatcher.Instance;
            AwamStore store;
            try { store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true); }
            finally { AwAUI.UI.Reactive.CurrentThreadDispatcher = previousDispatcher; }
            using (store)
            {
                var previousContext = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(null);
                var previousThread = AwAUI.UI.Reactive.CurrentThreadDispatcher;
                AwAUI.UI.Reactive.CurrentThreadDispatcher = InlineDispatcher.Instance;
                try
                {
                    store.UpdateDownloadPath.Value = file;
                    store.ApplyUpdate();
                    // The production continuation captures the UI context; tests intentionally run the
                    // inspection on a worker thread and use an inline dispatcher for state updates.
                    Assert.True(SpinWait.SpinUntil(() => store.Pending.Peek() is not null, 5000),
                        $"Pending was null. error={store.UpdateError.Peek() ?? "<null>"}; note={store.UpdateSecurityNote.Peek() ?? "<null>"}; downloading={store.UpdateDownloading.Peek()}");
                }
                finally
                {
                    AwAUI.UI.Reactive.CurrentThreadDispatcher = previousThread;
                    SynchronizationContext.SetSynchronizationContext(previousContext);
                }
                var pending = store.Pending.Peek();
                Assert.NotNull(pending);
                Assert.Equal("应用未签名更新", pending!.Title);
                Assert.Contains("未签名", store.UpdateSecurityNote.Peek() ?? "");
                store.DismissPending();
                Assert.Null(store.Pending.Peek());
            }
        }
        finally
        {
            Loc.Set(previousLanguage);
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }

    sealed class InlineDispatcher : IDispatcher
    {
        public static readonly InlineDispatcher Instance = new();
        public bool CheckAccess() => true;
        public void Post(Action action) => action();
    }

    [Fact]
    public void Ui_Settings_ExposesAccentMicaAndEditableGlobalHotkeys()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 6, height: 3000);
            Assert.NotNull(session.FindById("settings-follow-accent"));
            Assert.NotNull(session.FindById("settings-mica-backdrop"));
            Assert.NotNull(session.FindById("settings-hotkey-show-enabled"));
            Assert.NotNull(session.FindById("settings-hotkey-show"));
            Assert.NotNull(session.FindById("settings-hotkey-show-apply"));
            Assert.NotNull(session.FindById("settings-hotkey-quick-enabled"));
            Assert.NotNull(session.FindById("settings-hotkey-quick"));
            Assert.NotNull(session.FindById("settings-hotkey-quick-apply"));

            store.GlobalHotkeyShowHideDraft.Value = "ctrl+alt+k";
            session.Settle(2);
            session.Click(session.FindById("settings-hotkey-show-apply")!);
            Assert.Equal("Ctrl+Alt+K", store.GlobalHotkeyShowHide.Peek());
            Assert.Equal("Ctrl+Alt+K", store.GlobalHotkeyShowHideDraft.Peek());
            Assert.Contains(session.Descendants(), e => (e.TextContent ?? "").Contains("当前全局热键", StringComparison.Ordinal) && (e.TextContent ?? "").Contains("Ctrl+Alt+K", StringComparison.Ordinal));

            store.GlobalHotkeyQuickOpenDraft.Value = "bogus";
            session.Settle(2);
            session.Click(session.FindById("settings-hotkey-quick-apply")!);
            Assert.Contains("热键格式无效", store.NoticeText.Peek() ?? "");
            Assert.Equal("Shift+Space", store.GlobalHotkeyQuickOpen.Peek());

            store.ResetUiDefaults();
            session.Settle(2);
            Assert.Equal("Ctrl+Alt+Esc", store.GlobalHotkeyShowHide.Peek());
            Assert.Equal("Shift+Space", store.GlobalHotkeyQuickOpen.Peek());
            Assert.True(store.GlobalHotkeyShowHideEnabled.Peek());
            Assert.False(store.FollowSystemAccent.Peek());
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }
}
