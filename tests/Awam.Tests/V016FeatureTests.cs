using System;
using System.IO;
using Awam.App;
using Awam.Core;

namespace Awam.Tests;

public class V016FeatureTests
{
    [Fact]
    public void ShiftSpaceDetector_TriggersOnSecondShiftedTap_IgnoresRepeatAndOtherKeys()
    {
        var detector = new ShiftSpaceDetector();
        const int shift = 0x10;
        const int space = 0x20;

        // Unrelated key or Space without Shift never arms the chord.
        Assert.False(detector.OnKey(true, true, 0x41, 100));
        Assert.False(detector.OnKey(true, false, space, 200));
        Assert.False(detector.OnKey(false, false, space, 210));

        // First tap arms, auto-repeat does not complete it, second fresh tap triggers.
        Assert.False(detector.OnKey(true, true, space, 1_000));
        Assert.False(detector.OnKey(true, true, space, 1_030));
        Assert.False(detector.OnKey(false, true, space, 1_060));
        Assert.True(detector.OnKey(true, true, space, 1_220));
        Assert.False(detector.OnKey(false, true, space, 1_250));

        // The chord resets after firing, so the next pair is required again.
        Assert.False(detector.OnKey(true, true, space, 1_400));
        Assert.False(detector.OnKey(false, true, space, 1_440));
        Assert.True(detector.OnKey(true, true, space, 1_500));

        // Shift release resets a pending first tap.
        detector.Reset();
        Assert.False(detector.OnKey(true, true, space, 2_000));
        Assert.False(detector.OnKey(false, true, space, 2_050));
        Assert.False(detector.OnKey(false, false, shift, 2_100));
        Assert.False(detector.OnKey(true, true, shift, 2_150));
        Assert.False(detector.OnKey(true, true, space, 2_200));

        // Chord taps outside the double-tap window start over instead of firing.
        detector.Reset();
        Assert.False(detector.OnKey(true, true, space, 3_000));
        Assert.False(detector.OnKey(false, true, space, 3_030));
        Assert.False(detector.OnKey(true, true, space, 3_000 + ShiftSpaceDetector.MaxGapMs + 1));
        Assert.False(detector.OnKey(false, true, space, 3_700));
        Assert.True(detector.OnKey(true, true, space, 3_750));
    }

    [Fact]
    public void TaskManagerReplacement_ClassifiesOwnedPreservedAndConflictingEntries()
    {
        string expected = "\"C:\\Apps\\Awam.exe\" --task-manager";

        var missing = TaskManagerReplacement.ClassifyValues(
            keyExists: false, hasDebugger: false, debuggerValue: null, debuggerIsString: true,
            hasUseFilter: false, subKeyCount: 0, expected);
        Assert.Equal(TaskManagerReplacementState.Disabled, missing.State);

        var emptyKey = TaskManagerReplacement.ClassifyValues(
            keyExists: true, hasDebugger: false, debuggerValue: null, debuggerIsString: true,
            hasUseFilter: false, subKeyCount: 0, expected);
        Assert.Equal(TaskManagerReplacementState.Disabled, emptyKey.State);

        var owned = TaskManagerReplacement.ClassifyValues(
            keyExists: true, hasDebugger: true, debuggerValue: expected.ToUpperInvariant(), debuggerIsString: true,
            hasUseFilter: false, subKeyCount: 0, expected);
        Assert.Equal(TaskManagerReplacementState.Enabled, owned.State);

        var foreign = TaskManagerReplacement.ClassifyValues(
            keyExists: true, hasDebugger: true, debuggerValue: "\"C:\\Other\\Argus.exe\"", debuggerIsString: true,
            hasUseFilter: false, subKeyCount: 0, expected);
        Assert.Equal(TaskManagerReplacementState.Conflict, foreign.State);
        Assert.Contains("Argus.exe", foreign.Detail);

        var filtered = TaskManagerReplacement.ClassifyValues(
            keyExists: true, hasDebugger: true, debuggerValue: expected, debuggerIsString: true,
            hasUseFilter: true, subKeyCount: 0, expected);
        Assert.Equal(TaskManagerReplacementState.Conflict, filtered.State);
        Assert.Contains("UseFilter", filtered.Detail);

        var nonString = TaskManagerReplacement.ClassifyValues(
            keyExists: true, hasDebugger: true, debuggerValue: null, debuggerIsString: false,
            hasUseFilter: false, subKeyCount: 0, expected);
        Assert.Equal(TaskManagerReplacementState.Conflict, nonString.State);

        var nested = TaskManagerReplacement.ClassifyValues(
            keyExists: true, hasDebugger: true, debuggerValue: expected, debuggerIsString: true,
            hasUseFilter: false, subKeyCount: 2, expected);
        Assert.Equal(TaskManagerReplacementState.Conflict, nested.State);
        Assert.Contains("2", nested.Detail);

        // Other IFEO values without Debugger/UseFilter/subkeys are harmless to preserve.
        var otherValueOnly = TaskManagerReplacement.ClassifyValues(
            keyExists: true, hasDebugger: false, debuggerValue: null, debuggerIsString: true,
            hasUseFilter: false, subKeyCount: 0, expected);
        Assert.Equal(TaskManagerReplacementState.Disabled, otherValueOnly.State);
    }

    [Fact]
    public void TaskManagerReplacement_CommandQuotesExecutableAndUsesLauncherArgument()
    {
        Assert.Equal("\"C:\\Program Files\\Awam\\Awam.exe\" --task-manager",
            TaskManagerReplacement.CommandFor("  \"C:\\Program Files\\Awam\\Awam.exe\"  "));
        Assert.Contains("--task-manager", TaskManagerReplacement.ExpectedCommand);
        Assert.Equal(OperatingSystem.IsWindows(), TaskManagerReplacement.IsSupported);
    }

    [Fact]
    public void DesktopWidgetPlacement_DefaultsToTopRight_AndClampsSavedPositions()
    {
        // 1920x1080 logical work area at 100% scale (minus a 40px taskbar) with the 348x324 card.
        var work = new DesktopRect(0, 0, 1920, 1040);
        var origin = DesktopWidgetPlacement.Resolve(work, 1.0, double.NaN, double.NaN, 348, 324);
        Assert.Equal(1920f - 16f - 348f, origin.X, 3);
        Assert.Equal(16f, origin.Y, 3);

        double scaledX = 1920 - 16 - 348, scaledY = 16;
        var scaledOrigin = DesktopWidgetPlacement.Resolve(new DesktopRect(0, 0, 3840, 2080), 2.0, double.NaN, double.NaN, 348, 324);
        Assert.Equal((float)scaledX, scaledOrigin.X, 3);
        Assert.Equal((float)scaledY, scaledOrigin.Y, 3);

        var saved = DesktopWidgetPlacement.Resolve(work, 1.0, 640.5, 300.25, 348, 324);
        Assert.Equal(640.5f, saved.X, 3);
        Assert.Equal(300.25f, saved.Y, 3);

        var clamped = DesktopWidgetPlacement.Resolve(work, 1.0, 99_999, -99_999, 348, 324);
        Assert.Equal(1920f - 16f - 348f, clamped.X, 3);
        Assert.Equal(16f, clamped.Y, 3);

        // Partial saved coordinates fall back to the default corner.
        var partial = DesktopWidgetPlacement.Resolve(work, 1.0, 100, double.NaN, 348, 324);
        Assert.Equal(1920f - 16f - 348f, partial.X, 3);
        Assert.Equal(16f, partial.Y, 3);

        // Secondary monitor to the left of the primary (negative coordinates).
        var leftMonitor = new DesktopRect(-1920, 0, 0, 1040);
        var leftOrigin = DesktopWidgetPlacement.Resolve(leftMonitor, 1.0, double.NaN, double.NaN, 348, 324);
        Assert.Equal(-16f - 348f, leftOrigin.X, 3);
        Assert.Equal(16f, leftOrigin.Y, 3);

        // Invalid scale falls back to 1.0 instead of producing non-finite coordinates.
        var invalidScale = DesktopWidgetPlacement.Resolve(work, 0, 100, 200, 348, 324);
        Assert.Equal(100f, invalidScale.X, 3);
        Assert.Equal(200f, invalidScale.Y, 3);

        // Very small work areas still resolve to finite inside coordinates.
        var tiny = DesktopWidgetPlacement.Resolve(new DesktopRect(0, 0, 300, 200), 1.0, double.NaN, double.NaN, 348, 324);
        Assert.Equal(16f, tiny.X, 3);
        Assert.Equal(16f, tiny.Y, 3);
    }

    [Fact]
    public void DesktopWidgetPreferences_AndSettingsControls_RoundTrip()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-widget-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "preferences.txt");
        try
        {
            var prefs = UserPreferences.Load(path);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            store.AttachPreferences(prefs);
            Assert.False(store.ShowDesktopWidget.Peek());
            Assert.True(double.IsNaN(store.DesktopWidgetX));
            Assert.True(double.IsNaN(store.DesktopWidgetY));

            store.SetShowDesktopWidget(true);
            Assert.True(store.ShowDesktopWidget.Peek());
            store.SaveDesktopWidgetPosition(412.5, 88.25);
            var loaded = UserPreferences.Load(path);
            Assert.True(loaded.ShowDesktopWidget);
            Assert.Equal(412.5, loaded.DesktopWidgetX, 3);
            Assert.Equal(88.25, loaded.DesktopWidgetY, 3);

            using var reloaded = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            reloaded.AttachPreferences(loaded);
            Assert.True(reloaded.ShowDesktopWidget.Peek());
            Assert.Equal(412.5, reloaded.DesktopWidgetX, 3);
            Assert.Equal(88.25, reloaded.DesktopWidgetY, 3);

            reloaded.ResetDesktopWidgetPosition();
            Assert.True(double.IsNaN(reloaded.DesktopWidgetX));
            Assert.True(double.IsNaN(reloaded.DesktopWidgetY));
            var reset = UserPreferences.Load(path);
            Assert.True(reset.ShowDesktopWidget);
            Assert.True(double.IsNaN(reset.DesktopWidgetX));
            Assert.True(double.IsNaN(reset.DesktopWidgetY));

            reloaded.SetShowDesktopWidget(false);
            Assert.False(UserPreferences.Load(path).ShowDesktopWidget);

            using var session = HeadlessSession.Start(reloaded, AwamPage.Settings, light: true, frames: 5);
            Assert.NotNull(session.FindById("settings-desktop-widget"));
            Assert.NotNull(session.FindById("settings-desktop-widget-reset"));
            Assert.NotNull(session.FindById("settings-taskmgr-refresh"));
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
