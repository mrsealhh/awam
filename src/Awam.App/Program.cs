using System;
using Awam.Core;
using AwAUI;
using AwAUI.Desktop;
using AwAUI.Platform;
using AwAUI.Themes.Fluent;
using AwAUI.UI;

namespace Awam.App;

public static class Program
{
    public static int Main(string[] args)
    {
        bool preferGpu = Array.IndexOf(args, "--software") < 0;
        bool demo = Array.IndexOf(args, "--demo") >= 0;
        bool noHistory = Array.IndexOf(args, "--no-history") >= 0;
        using var singleInstance = new SingleInstanceGuard("Awam.SingleInstance.v1");
        if (!singleInstance.IsOwner) return 0;
        var preferences = UserPreferences.Load();
        if (OptionValue(args, "--lang") is { } langText && Localizer.TryParseLanguage(langText, out var language))
        {
            preferences.Language = language;
            Loc.Set(language);
        }
        else
        {
            Loc.Set(preferences.Language);
        }
        var store = AwamStore.CreateDefault(demo, primeDemoSnapshot: demo, enablePersistence: !noHistory);
        store.AttachPreferences(preferences);
        singleInstance.StartListening(() => store.ShowMainWindow());

        var builder = AwAppBuilder.Create()
            .UsePlatformDetect()
            .UseGpuRenderer(preferGpu)
            .UseDefaultTextEngine()
            .ConfigureHost((host, ctx) =>
            {
                host.UseFluentTheme();
                ArcDesign.Attach(host.Root, store);
                store.AttachPlatform(ctx.Platform);
            });

        return builder.RunApplication(new AwamDesktopApplication(store), args);
    }

    static string? OptionValue(string[] args, string flag)
    {
        int index = Array.IndexOf(args, flag);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}

public sealed class AwamDesktopApplication : Application
{
    readonly AwamStore _store;
    readonly bool _autoStart;

    public AwamDesktopApplication(AwamStore store, bool autoStart = true)
    {
        _store = store;
        _autoStart = autoStart;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        switch (Lifetime)
        {
            case DesktopApplicationLifetime desktop:
                // Manual without Position lets AwAUI center the window on the monitor using its actual DPI-aware
                // working area (its CenterScreen path double-applies DPI scaling and can go off-screen at 125%).
                // 1260x700 logical also fits a 1366x768 work area while remaining comfortable at 125%/150%.
                var window = new Window(new WindowOptions
                {
                    Title = Loc.T("Awam · Awa Task Manager — Argus 复刻验证（AwAUI）"),
                    Size = new Size(1260, 700),
                    MinWidth = 920,
                    MinHeight = 600,
                    Icon = AppIcon.WindowBitmap,
                    Decorations = WindowDecorations.None,
                    StartupLocation = WindowStartupLocation.Manual,
                });
                _store.HostWindow = window;
                window.IsActiveChanged += (w, active) => _store.IsWindowActive.Value = active;
                _store.IsMaximized.Value = window.WindowState == WindowState.Maximized;
                window.StateChanged += w => _store.IsMaximized.Value = w.WindowState == WindowState.Maximized;
                window.Content = new AwamApp(_store, autoStart: _autoStart);
                desktop.MainWindow = window;
                break;
            case SingleViewApplicationLifetime singleView:
                singleView.MainView = new AwamApp(_store, autoStart: _autoStart);
                break;
        }
    }

    public override void OnExit(int exitCode)
    {
        _store.Dispose();
        base.OnExit(exitCode);
    }
}
