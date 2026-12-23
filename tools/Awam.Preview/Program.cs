using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Awam.App;
using Awam.Core;
using AwAUI;
using AwAUI.Headless;
using AwAUI.Imaging;
using AwAUI.Platform;
using AwAUI.Render;
using AwAUI.Text;
using AwAUI.Themes.Fluent;
using AwAUI.UI;

namespace Awam.Preview;

/// <summary>Deterministic headless renderer for Awam screens (used for visual checks and documentation screenshots).</summary>
public static class Program
{
    public static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

        string output = Option("--out") ?? @"artifacts\awam.png";
        string pageText = Option("--page") ?? "processes";
        bool live = Has("--live");
        string? themeOption = Option("--theme");
        bool dark = Has("--dark") || themeOption is "dark" or "classic-dark";
        AppTheme initialTheme;
        if (themeOption is null)
            initialTheme = dark ? AppTheme.ClassicDark : AppTheme.ClassicLight;
        else if (themeOption is "dark" or "classic-dark")
            initialTheme = AppTheme.ClassicDark;
        else if (themeOption is "light" or "classic-light")
            initialTheme = AppTheme.ClassicLight;
        else if (ThemeCatalog.TryParseTheme(themeOption, out var parsedTheme))
            initialTheme = parsedTheme;
        else
            initialTheme = dark ? AppTheme.ClassicDark : AppTheme.ClassicLight;
        bool trayCard = Has("--tray-card");
        bool trayMenu = Has("--tray-menu");
        bool pluginPet = Has("--plugin-pet");
        bool pluginDemo = Has("--plugin-demo");
        int width = Option("--width") is null && pluginPet ? 300 : Option("--width") is null && trayCard ? 448 : Option("--width") is null && trayMenu ? 460 : Dimension("--width", 1600);
        int height = Option("--height") is null && pluginPet ? 340 : Option("--height") is null && trayCard ? 440 : Option("--height") is null && trayMenu ? 720 : Dimension("--height", 1000);
        double scale = 1.0;
        int frames = Dimension("--frames", 6);

        var page = Enum.TryParse<AwamPage>(pageText, ignoreCase: true, out var parsed) ? parsed : AwamPage.Processes;
        if (Option("--lang") is { } langText && Localizer.TryParseLanguage(langText, out var language))
            Loc.Set(language);
        var store = AwamStore.CreateDefault(demo: !live, primeDemoSnapshot: !live);
        if (Option("--favorites") is { } favoritesText)
        {
            foreach (string name in favoritesText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                store.SetFavoriteImage(name, true);
            store.NoticeText.Value = null;
        }
        if (Has("--update"))
        {
            store.AvailableUpdate.Value = new UpdateRelease(
                "v0.14.0", "Awam v0.14.0",
                "- Card matrix process context menu and tray right-click menu with dynamic viewport clamping and auto-flip\n- Restored local machine hardware info panel with a navigation-bar toggle\n- Six frosted glass themes plus background style, color, image, opacity, blur and dim settings\n- AwAUI 0.2.22 source submodule with frame/layout performance improvements; faster tab switching\n- Retains v0.13.0 I/O, network, handles columns, grouped performance devices and full startup coverage",
                "https://github.com/mrsealhh/awam/releases/tag/v0.14.0", "2026-12-17T00:00:00Z",
                "https://github.com/mrsealhh/awam/releases/download/v0.14.0/Awam.exe", "Awam.exe", 13787648);
            store.OpenUpdateDialog();
        }
        store.Page.Value = page;
        store.Theme.Value = initialTheme;
        store.IsLight.Value = initialTheme.IsLightTheme();
        if (Option("--font-scale") is { } fontScaleText && double.TryParse(fontScaleText, NumberStyles.Float, CultureInfo.InvariantCulture, out double fontScale))
            store.FontScale.Value = Math.Clamp(Math.Round(fontScale, 2), 0.85, 1.4);
        if (Option("--bg-style") is { } bgStyleText && ThemeCatalog.TryParseBackgroundStyle(bgStyleText, out var parsedBgStyle))
            store.BackgroundStyle.Value = parsedBgStyle;
        if (Option("--bg-color") is { } bgColorText)
            store.BackgroundColor.Value = ThemeCatalog.TryNormalizeHexColor(bgColorText, out var hexColor) ? hexColor : "";
        if (Option("--bg-image") is { } bgImageText)
        {
            store.BackgroundImagePath.Value = bgImageText;
            if (store.BackgroundStyle.Value == AppBackgroundStyle.Auto) store.BackgroundStyle.Value = AppBackgroundStyle.Image;
        }
        if (Option("--glass-opacity") is { } opacityText && double.TryParse(opacityText, NumberStyles.Float, CultureInfo.InvariantCulture, out var opacityValue))
            store.GlassOpacity.Value = Math.Clamp(opacityValue, 0.25, 0.92);
        if (Option("--glass-blur") is { } blurText && double.TryParse(blurText, NumberStyles.Float, CultureInfo.InvariantCulture, out var blurValue))
            store.GlassBlur.Value = Math.Clamp(blurValue, 0, 48);
        if (Option("--bg-dim") is { } dimText && double.TryParse(dimText, NumberStyles.Float, CultureInfo.InvariantCulture, out var dimValue))
            store.BackgroundDim.Value = Math.Clamp(dimValue, 0, 0.85);
        if (Option("--select") is { } selectText && int.TryParse(selectText, out int pid)) store.SelectedPid.Value = pid;
        if (Option("--perf") is { } perfText && int.TryParse(perfText, out int device)) store.PerformanceDevice.Value = device;
        if (Has("--cores")) store.PerformanceShowCores.Value = true;
        if (Has("--classic")) store.PerformanceClassic.Value = true;
        if (pluginDemo)
        {
            store.PluginModeEnabled.Value = true;
            store.PluginPetEnabled.Value = true;
            store.PluginThemeTransparencyEnabled.Value = true;
            store.PluginThemeBackgroundOpacity.Value = 0.65;
            store.PluginAiAutoAnalyze.Value = true;
            store.PluginAiCpuThreshold.Value = 85;
            store.PluginAiMemoryThreshold.Value = 90;
            store.PluginAiStatus.Value = Loc.T("自动分析已开启：性能指标超过阈值时会后台静默分析。");
            store.PluginLatestAnalysis.Value = new PluginAnalysisRecord(
                Loc.T("主人，检测到 CPU 占用超过设定阈值。建议先检查占用最高的几个进程；如果是持续高负载，可考虑降低采样频率或暂停不必要的后台程序。"),
                Loc.T("CPU 91.2%（阈值 85%）"), "gpt-4o-mini", DateTimeOffset.Now, true);
            store.PluginPetSpeech.Value = Loc.T("主人，CPU 91% 已超过阈值，我已在后台悄悄分析完成～");
            store.PluginPetUnread.Value = true;
            if (Has("--plugin-pet-dismissed")) store.PluginPetSessionDismissed.Value = true;
            if (Has("--plugin-pet-closed")) store.PluginPetEnabled.Value = false;
        }
        if (pluginPet && !pluginDemo)
        {
            store.PluginModeEnabled.Value = true;
            store.PluginPetEnabled.Value = true;
            store.PluginPetSpeech.Value = Loc.T("主人好～我会在桌面自由游动，点我就能打开主页面，点气泡查看分析报告哦～");
            if (Has("--plugin-pet-poke"))
            {
                store.PluginPetReaction.Value = "poke";
                store.PluginPetSpeech.Value = Loc.T("咕噜咕噜～主人点到我啦！");
            }
            if (Has("--plugin-pet-menu")) store.PluginPetMenuOpen.Value = true;
            if (Option("--plugin-pet-pose") is { } poseText && Enum.TryParse<PluginPetViewKind>(poseText, ignoreCase: true, out var petPose))
            {
                store.PluginPetPose.Value = petPose;
                store.PluginPetMoodState.Value = petPose == PluginPetViewKind.Front ? PluginPetMood.Idle : PluginPetMood.Swim;
                store.PluginPetMenuOpen.Value = false;
            }
            if (Has("--plugin-pet-quiet")) store.PluginPetBubbleVisible.Value = false;
            if (Has("--plugin-pet-unread-badge"))
            {
                store.PluginPetUnread.Value = true;
                store.PluginPetBubbleVisible.Value = false;
            }
            if (Option("--plugin-pet-clip") is { } clipText)
            {
                string clipName = clipText.ToLowerInvariant();
                store.PluginPetPose.Value = PluginPetViewKind.Front;
                store.PluginPetMoodState.Value = PluginPetMood.Idle;
                store.PluginPetPlaying.Value = false;
                store.PluginPetDragging.Value = false;
                store.PluginAnalysisBusy.Value = false;
                store.PluginPetReaction.Value = null;
                switch (clipName)
                {
                    case "walk":
                        store.PluginPetPose.Value = PluginPetViewKind.Left;
                        store.PluginPetMoodState.Value = PluginPetMood.Swim;
                        break;
                    case "float":
                        store.PluginPetMoodState.Value = PluginPetMood.Swim;
                        break;
                    case "wave":
                        store.PluginPetReaction.Value = "poke";
                        break;
                    case "happy":
                        store.PluginPetPlaying.Value = true;
                        break;
                    case "drag":
                        store.PluginPetDragging.Value = true;
                        break;
                    case "think":
                        store.PluginAnalysisBusy.Value = true;
                        break;
                }
            }
        }

        Application application = pluginPet
            ? new AwamPluginPetPreviewApplication(store)
            : trayCard
                ? new AwamTrayCardPreviewApplication(store)
                : trayMenu
                    ? new AwamTrayMenuPreviewApplication(store)
                    : new AwamDesktopApplication(store, autoStart: false);
        var platform = new HeadlessPlatform { DefaultScale = scale };
        if (trayMenu) store.AttachPlatform(platform);
        var window = (HeadlessWindow)platform.CreateWindow(new WindowOptions
        {
            Title = "Awam · Awa Task Manager",
            Size = new Size(width, height),
        });
        using var renderer = new SoftwareRenderBackend();
        var clock = new ManualUIClock();
        int errorCount = 0;
        int warningCount = 0;

        var lifetime = new SingleViewApplicationLifetime(window, platform, renderer, CreateTextEngine())
        {
            HostConfiguring = host =>
            {
                host.Root.Clock = clock;
                host.Root.Diagnostic += d =>
                {
                    Console.Error.WriteLine(d.ToString());
                    if (d.Severity == DiagnosticSeverity.Error) errorCount++;
                    else if (d.Severity == DiagnosticSeverity.Warning) warningCount++;
                };
                host.UseFluentTheme();
                ArcDesign.Attach(host.Root, store);
            },
        };

        using var session = lifetime.Attach(application, args);

        // Optional deterministic context-menu preview: open the real row menu at a fixed (or given) anchor.
        if (Option("--menu") is { } menuText && int.TryParse(menuText, out int menuPid))
        {
            var menuSnap = store.Snapshot.Peek();
            var menuRows = ProcessViewLogic.BuildRows(menuSnap, store.ViewMode.Peek(), store.Query.Peek(),
                store.SortColumn.Peek(), store.SortDescending.Peek(), store.IsCollapsed, store.GetLeak);
            var target = menuRows.FirstOrDefault(r => !r.IsGroup && r.Process.Pid == menuPid);
            double menuX = 420, menuY = 230;
            if (Option("--menu-x") is { } mx && double.TryParse(mx, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedX)) menuX = parsedX;
            if (Option("--menu-y") is { } my && double.TryParse(my, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedY)) menuY = parsedY;
            if (target is not null) store.OpenRowContextMenu(target, menuX, menuY);
        }

        if (Option("--service-menu") is { } serviceMenuName)
        {
            var services = ServiceCatalog.Load(out _);
            var targetService = services.FirstOrDefault(s => string.Equals(s.Name, serviceMenuName, StringComparison.OrdinalIgnoreCase))
                ?? services.FirstOrDefault();
            if (targetService is not null) store.OpenServiceContextMenu(targetService, 460, 170);
        }
        if (Option("--service-select") is { } serviceSelectName)
        {
            var services = ServiceCatalog.Load(out _);
            var targetService = services.FirstOrDefault(s => string.Equals(s.Name, serviceSelectName, StringComparison.OrdinalIgnoreCase))
                ?? services.FirstOrDefault();
            if (targetService is not null) store.SelectService(targetService.Name);
        }
        if (Has("--startup-menu"))
        {
            var items = StartupCatalog.Load(out _);
            if (items.Length > 0) store.OpenStartupContextMenu(items[0], 460, 180);
        }
        if (Has("--connection-menu"))
        {
            var connectionSnapshot = store.IsDemo.Peek() ? null : store.Snapshot.Peek();
            var connections = ConnectionCatalog.Load(connectionSnapshot, out _);
            if (connections.Length > 0) store.OpenConnectionContextMenu(connections[0], 460, 180);
        }

        for (int i = 0; i < frames; i++)
        {
            // Pages backed by async system catalogs (services, startup, connections) need a short wall-clock slice
            // so their background Task.Run completes and posts results back before the final frame is captured.
            if (page is AwamPage.Services or AwamPage.Startup or AwamPage.Connections) Thread.Sleep(45);
            clock.Advance(platform.FrameInterval);
            platform.RunFrame();
        }

        var framebuffer = window.Framebuffer ?? throw new InvalidOperationException("No frame was rendered.");
        string fullOutput = Path.GetFullPath(output);
        if (Localizer.MissingKeys.Count > 0)
            File.WriteAllText(Path.ChangeExtension(fullOutput, ".missing.txt"), string.Join("\n", Localizer.MissingKeys.OrderBy(k => k)));
        Directory.CreateDirectory(Path.GetDirectoryName(fullOutput)!);
        PngCodec.Save(framebuffer, fullOutput);
        Console.WriteLine($"Wrote {fullOutput} ({framebuffer.Width}x{framebuffer.Height}, page={page}, live={live}, theme={initialTheme.Key()}, lang={Loc.Current}, warnings={warningCount}, errors={errorCount})");
        return errorCount == 0 && warningCount == 0 ? 0 : 1;

        bool Has(string flag) => Array.IndexOf(args, flag) >= 0;
        string? Option(string flag)
        {
            int i = Array.IndexOf(args, flag);
            return i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[i + 1] : null;
        }
        int Dimension(string flag, int fallback) =>
            Option(flag) is { } text && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int v) && v is >= 1 and <= 4096 ? v : fallback;
    }

    static TextEngine CreateTextEngine()
    {
        var fonts = new FontCollection { SystemFonts = SystemFonts.Default };
        string? fontFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", "msyh.ttc");
        if (File.Exists(fontFile))
        {
            try { fonts.RegisterFile(fontFile); } catch { }
        }
        foreach (string generic in new[] { "sans-serif", "system-ui", "ui-sans-serif", "serif" })
            fonts.SetGenericFamily(generic, "Microsoft YaHei UI");
        foreach (string generic in new[] { "monospace", "ui-monospace" })
            fonts.SetGenericFamily(generic, "Consolas");
        return new DefaultTextEngine(fonts);
    }
}
