using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Awam.Core;

/// <summary>Lightweight per-user preferences stored as key=value text in LocalAppData (NativeAOT friendly).</summary>
public sealed class UserPreferences
{
    public string FilePath { get; }
    public AppLanguage Language { get; set; } = AppLanguage.ZhHans;
    public bool IsLight { get; set; } = true;
    public bool ReduceMotion { get; set; }
    public bool ShowProcessOverview { get; set; } = true;
    public bool PerformanceClassic { get; set; }
    public double FontScale { get; set; } = 1.0;
    public bool AutoUpdate { get; set; } = true;
    public bool AllowPrerelease { get; set; } = true;
    public bool BackgroundLowPower { get; set; } = true;
    public bool StartHidden { get; set; }
    public bool CloseToTray { get; set; } = true;
    public AppTheme Theme { get; set; } = AppTheme.ClassicLight;
    public AppBackgroundStyle BackgroundStyle { get; set; } = AppBackgroundStyle.Auto;
    public string BackgroundColor { get; set; } = "";
    public string BackgroundImagePath { get; set; } = "";
    public double GlassOpacity { get; set; } = 0.58;
    public double GlassBlur { get; set; } = 22;
    public double BackgroundDim { get; set; } = 0.12;
    public bool ShowDesktopWidget { get; set; }
    public double DesktopWidgetX { get; set; } = double.NaN;
    public double DesktopWidgetY { get; set; } = double.NaN;
    // ---- Optional plugin mode (route exploration; disabled by default) ----
    public bool PluginModeEnabled { get; set; }
    public bool PluginPetEnabled { get; set; }
    public bool PluginThemeTransparencyEnabled { get; set; }
    public bool PluginAiAutoAnalyze { get; set; } = true;
    public string PluginAiEndpoint { get; set; } = PluginAiConfig.DefaultEndpoint;
    public string PluginAiApiKey { get; set; } = string.Empty;
    public string PluginAiModel { get; set; } = PluginAiConfig.DefaultModel;
    public double PluginAiCpuThreshold { get; set; } = PluginAiConfig.DefaultCpuThreshold;
    public double PluginAiMemoryThreshold { get; set; } = PluginAiConfig.DefaultMemoryThreshold;
    public int PluginAiCooldownSeconds { get; set; } = PluginAiConfig.DefaultCooldownSeconds;
    public double PluginPetX { get; set; } = double.NaN;
    public double PluginPetY { get; set; } = double.NaN;
    public double PluginThemeBackgroundOpacity { get; set; } = PluginAiConfig.DefaultBackgroundOpacity;
    public string PluginPetCustomPath { get; set; } = string.Empty;
    // ---- Appearance integration & configurable global hotkeys ----
    public bool FollowSystemAccent { get; set; }
    public bool UseMicaBackdrop { get; set; }
    public bool GlobalHotkeyShowHideEnabled { get; set; } = true;
    public bool GlobalHotkeyQuickOpenEnabled { get; set; } = true;
    public string GlobalHotkeyShowHide { get; set; } = "Ctrl+Alt+Esc";
    public string GlobalHotkeyQuickOpen { get; set; } = "Shift+Space";
    /// <summary>True when the preferences file did not exist when <see cref="Load"/> ran (fresh profile).</summary>
    public bool IsFirstRun { get; private set; }
    /// <summary>
    /// Whether the non-blocking first-run onboarding card has been completed or skipped. Legacy preference
    /// files written before this field existed are treated as already seen so upgrades are not interrupted.
    /// </summary>
    public bool OnboardingSeen { get; set; }
    public List<ProcessRule> Rules { get; } = new();
    /// <summary>Normalized executable image keys (e.g. <c>chrome.exe</c>) watched on the My Favorites page.</summary>
    public List<string> Favorites { get; } = new();
    /// <summary>Serialized column order/width state for the process table and secondary data tables.</summary>
    public Dictionary<string, string> ColumnLayouts { get; } = new(StringComparer.Ordinal);

    /// <summary>Last error message observed while saving preferences; null after a successful save.</summary>
    public string? LastSaveError { get; private set; }

    UserPreferences(string path) => FilePath = path;

    static void RecordPreferencesError(string message, Exception? ex = null)
    {
        try { ErrorLog.Record("preferences", message, ex); }
        catch { }
    }

    public static UserPreferences Load(string? path = null)
    {
        path ??= DefaultPath();
        bool fileExists = File.Exists(path);
        var prefs = new UserPreferences(path) { IsFirstRun = !fileExists };
        bool themeExplicit = false;
        bool onboardingExplicit = false;
        int widgetPlacementVersion = 0;
        int malformedLines = 0;
        try
        {
            if (fileExists)
            {
                foreach (string raw in File.ReadAllLines(path))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0)
                    {
                        if (!string.IsNullOrWhiteSpace(raw)) malformedLines++;
                        continue;
                    }
                    string key = raw[..eq].Trim();
                    string value = raw[(eq + 1)..].Trim();
                    switch (key)
                    {
                        case "language" when Localizer.TryParseLanguage(value, out var lang): prefs.Language = lang; break;
                        case "light" when bool.TryParse(value, out var light): prefs.IsLight = light; break;
                        case "theme" when ThemeCatalog.TryParseTheme(value, out var theme):
                            prefs.Theme = theme;
                            prefs.IsLight = theme.IsLightTheme();
                            themeExplicit = true;
                            break;
                        case "bgStyle" when ThemeCatalog.TryParseBackgroundStyle(value, out var bgStyle): prefs.BackgroundStyle = bgStyle; break;
                        case "bgColor": prefs.BackgroundColor = value; break;
                        case "bgImage": prefs.BackgroundImagePath = value; break;
                        case "glassOpacity" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var opacity):
                            prefs.GlassOpacity = Math.Clamp(opacity, 0.25, 0.92);
                            break;
                        case "glassBlur" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var blur):
                            prefs.GlassBlur = Math.Clamp(blur, 0, 48);
                            break;
                        case "bgDim" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var dim):
                            prefs.BackgroundDim = Math.Clamp(dim, 0, 0.85);
                            break;
                        case "reduceMotion" when bool.TryParse(value, out var reduce): prefs.ReduceMotion = reduce; break;
                        case "showProcessOverview" when bool.TryParse(value, out var showOverview): prefs.ShowProcessOverview = showOverview; break;
                        case "performanceClassic" when bool.TryParse(value, out var performanceClassic): prefs.PerformanceClassic = performanceClassic; break;
                        case "fontScale" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var fontScale) && double.IsFinite(fontScale):
                            prefs.FontScale = Math.Clamp(Math.Round(fontScale, 2), 0.85, 1.4);
                            break;
                        case "showDesktopWidget" when bool.TryParse(value, out var widget): prefs.ShowDesktopWidget = widget; break;
                        case "widgetX" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var widgetX) && double.IsFinite(widgetX):
                            prefs.DesktopWidgetX = widgetX;
                            break;
                        case "widgetY" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var widgetY) && double.IsFinite(widgetY):
                            prefs.DesktopWidgetY = widgetY;
                            break;
                        case "widgetPlacement" when int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var widgetPlacement):
                            widgetPlacementVersion = widgetPlacement;
                            break;
                        case "pluginMode" when bool.TryParse(value, out var pluginMode): prefs.PluginModeEnabled = pluginMode; break;
                        case "pluginPet" when bool.TryParse(value, out var pluginPet): prefs.PluginPetEnabled = pluginPet; break;
                        case "pluginThemeTransparency" when bool.TryParse(value, out var pluginTheme): prefs.PluginThemeTransparencyEnabled = pluginTheme; break;
                        case "pluginAiAuto" when bool.TryParse(value, out var pluginAiAuto): prefs.PluginAiAutoAnalyze = pluginAiAuto; break;
                        case "pluginAiEndpoint": prefs.PluginAiEndpoint = PluginAiConfig.Normalize(value, null, null).Endpoint; break;
                        case "pluginAiKey": prefs.PluginAiApiKey = PluginAiConfig.Normalize(null, PluginSecretStore.Unprotect(value), null).ApiKey; break;
                        case "pluginAiModel": prefs.PluginAiModel = PluginAiConfig.Normalize(null, null, value).Model; break;
                        case "pluginAiCpu" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var cpuThreshold) && double.IsFinite(cpuThreshold):
                            prefs.PluginAiCpuThreshold = Math.Clamp(cpuThreshold, 10, 99);
                            break;
                        case "pluginAiMem" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var memThreshold) && double.IsFinite(memThreshold):
                            prefs.PluginAiMemoryThreshold = Math.Clamp(memThreshold, 10, 99);
                            break;
                        case "pluginAiCooldown" when int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var cooldown):
                            prefs.PluginAiCooldownSeconds = Math.Clamp(cooldown, 10, 600);
                            break;
                        case "pluginPetX" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var petX) && double.IsFinite(petX):
                            prefs.PluginPetX = petX;
                            break;
                        case "pluginPetY" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var petY) && double.IsFinite(petY):
                            prefs.PluginPetY = petY;
                            break;
                        case "pluginBgOpacity" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var pluginBgOpacity) && double.IsFinite(pluginBgOpacity):
                            prefs.PluginThemeBackgroundOpacity = Math.Clamp(pluginBgOpacity, 0.05, 1.0);
                            break;
                        case "pluginPetCustom":
                            prefs.PluginPetCustomPath = value;
                            break;
                        case "autoUpdate" when bool.TryParse(value, out var auto): prefs.AutoUpdate = auto; break;
                        case "allowPrerelease" when bool.TryParse(value, out var pre): prefs.AllowPrerelease = pre; break;
                        case "backgroundLowPower" when bool.TryParse(value, out var lowPower): prefs.BackgroundLowPower = lowPower; break;
                        case "startHidden" when bool.TryParse(value, out var hidden): prefs.StartHidden = hidden; break;
                        case "closeToTray" when bool.TryParse(value, out var closeTray): prefs.CloseToTray = closeTray; break;
                        case "followSystemAccent" when bool.TryParse(value, out var followAccent): prefs.FollowSystemAccent = followAccent; break;
                        case "useMica" when bool.TryParse(value, out var mica): prefs.UseMicaBackdrop = mica; break;
                        case "hotkeyShowHideEnabled" when bool.TryParse(value, out var showEnabled): prefs.GlobalHotkeyShowHideEnabled = showEnabled; break;
                        case "hotkeyQuickOpenEnabled" when bool.TryParse(value, out var quickEnabled): prefs.GlobalHotkeyQuickOpenEnabled = quickEnabled; break;
                        case "hotkeyShowHide" when value.Length is > 0 and <= 64: prefs.GlobalHotkeyShowHide = value; break;
                        case "hotkeyQuickOpen" when value.Length is > 0 and <= 64: prefs.GlobalHotkeyQuickOpen = value; break;
                        case "onboardingSeen" when bool.TryParse(value, out var onboardingSeen):
                            prefs.OnboardingSeen = onboardingSeen;
                            onboardingExplicit = true;
                            break;
                        case "rule" when ProcessRule.TryParse(value, out var rule) && rule is not null:
                            prefs.Rules.RemoveAll(r => string.Equals(r.ImageName, rule.ImageName, StringComparison.OrdinalIgnoreCase));
                            prefs.Rules.Add(rule);
                            break;
                        case "favorite":
                            string favoriteKey = ProcessRule.NormalizeImage(value);
                            if (favoriteKey.Length > 0 && !prefs.Favorites.Exists(f => string.Equals(f, favoriteKey, StringComparison.OrdinalIgnoreCase)))
                                prefs.Favorites.Add(favoriteKey);
                            break;
                        case var layoutKey when layoutKey.StartsWith("layout.", StringComparison.Ordinal):
                            string layoutName = layoutKey["layout.".Length..];
                            if (layoutName.Length is > 0 and <= 32 && value.Length <= 16384)
                                prefs.ColumnLayouts[layoutName] = value;
                            break;
                    }
                }
                if (malformedLines > 0)
                    RecordPreferencesError("偏好设置文件包含 " + malformedLines + " 行无法解析的内容：" + path);
            }
        }
        catch (Exception ex)
        {
            // Corrupt/unreadable preferences fall back to defaults, but leave a trace for diagnostics.
            RecordPreferencesError("读取偏好设置失败：" + path + "：" + ex.Message, ex);
        }
        // One-time migration: legacy builds could persist an unintended dragged card position (often near the
        // top-left while trying to click the old drag-anywhere card). Revision 2 adds explicit open/reset controls
        // and restores the top-right default once; later user drags persist normally.
        if (fileExists && widgetPlacementVersion < 2)
        {
            prefs.DesktopWidgetX = double.NaN;
            prefs.DesktopWidgetY = double.NaN;
        }
        // Existing preference files without the key belong to upgraded users: treat onboarding as already seen.
        if (fileExists && !onboardingExplicit) prefs.OnboardingSeen = true;
        if (!themeExplicit)
            prefs.Theme = prefs.IsLight ? AppTheme.ClassicLight : AppTheme.ClassicDark;
        prefs.BackgroundColor = ThemeCatalog.TryNormalizeHexColor(prefs.BackgroundColor, out var normalizedColor) ? normalizedColor : "";
        return prefs;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var theme = Theme.IsLightTheme() == IsLight ? Theme : ThemeCatalog.ToggleBrightness(Theme);
            var lines = new List<string>
            {
                "language=" + Localizer.LanguageCode(Language),
                "light=" + (IsLight ? "true" : "false"),
                "theme=" + theme.Key(),
                "bgStyle=" + BackgroundStyle.ToString(),
                "bgColor=" + BackgroundColor,
                "bgImage=" + BackgroundImagePath.Replace('\r', ' ').Replace('\n', ' '),
                "glassOpacity=" + GlassOpacity.ToString("0.###", CultureInfo.InvariantCulture),
                "glassBlur=" + GlassBlur.ToString("0.###", CultureInfo.InvariantCulture),
                "bgDim=" + BackgroundDim.ToString("0.###", CultureInfo.InvariantCulture),
                "showDesktopWidget=" + (ShowDesktopWidget ? "true" : "false"),
                "widgetX=" + (double.IsFinite(DesktopWidgetX) ? DesktopWidgetX.ToString("0.###", CultureInfo.InvariantCulture) : ""),
                "widgetY=" + (double.IsFinite(DesktopWidgetY) ? DesktopWidgetY.ToString("0.###", CultureInfo.InvariantCulture) : ""),
                "widgetPlacement=2",
                "pluginMode=" + (PluginModeEnabled ? "true" : "false"),
                "pluginPet=" + (PluginPetEnabled ? "true" : "false"),
                "pluginThemeTransparency=" + (PluginThemeTransparencyEnabled ? "true" : "false"),
                "pluginAiAuto=" + (PluginAiAutoAnalyze ? "true" : "false"),
                "pluginAiEndpoint=" + PluginAiConfig.Normalize(PluginAiEndpoint, null, null).Endpoint,
                "pluginAiKey=" + PluginSecretStore.Protect(PluginAiConfig.Normalize(null, PluginAiApiKey, null).ApiKey),
                "pluginAiModel=" + PluginAiConfig.Normalize(null, null, PluginAiModel).Model,
                "pluginAiCpu=" + PluginAiCpuThreshold.ToString("0.#", CultureInfo.InvariantCulture),
                "pluginAiMem=" + PluginAiMemoryThreshold.ToString("0.#", CultureInfo.InvariantCulture),
                "pluginAiCooldown=" + PluginAiCooldownSeconds.ToString(CultureInfo.InvariantCulture),
                "pluginPetX=" + (double.IsFinite(PluginPetX) ? PluginPetX.ToString("0.###", CultureInfo.InvariantCulture) : ""),
                "pluginPetY=" + (double.IsFinite(PluginPetY) ? PluginPetY.ToString("0.###", CultureInfo.InvariantCulture) : ""),
                "pluginBgOpacity=" + PluginThemeBackgroundOpacity.ToString("0.###", CultureInfo.InvariantCulture),
                "pluginPetCustom=" + PluginPetCustomPath.Replace('\r', ' ').Replace('\n', ' '),
                "reduceMotion=" + (ReduceMotion ? "true" : "false"),
                "showProcessOverview=" + (ShowProcessOverview ? "true" : "false"),
                "performanceClassic=" + (PerformanceClassic ? "true" : "false"),
                "fontScale=" + FontScale.ToString("0.##", CultureInfo.InvariantCulture),
                "autoUpdate=" + (AutoUpdate ? "true" : "false"),
                "allowPrerelease=" + (AllowPrerelease ? "true" : "false"),
                "backgroundLowPower=" + (BackgroundLowPower ? "true" : "false"),
                "startHidden=" + (StartHidden ? "true" : "false"),
                "closeToTray=" + (CloseToTray ? "true" : "false"),
                "followSystemAccent=" + (FollowSystemAccent ? "true" : "false"),
                "useMica=" + (UseMicaBackdrop ? "true" : "false"),
                "hotkeyShowHideEnabled=" + (GlobalHotkeyShowHideEnabled ? "true" : "false"),
                "hotkeyQuickOpenEnabled=" + (GlobalHotkeyQuickOpenEnabled ? "true" : "false"),
                "hotkeyShowHide=" + GlobalHotkeyShowHide,
                "hotkeyQuickOpen=" + GlobalHotkeyQuickOpen,
                "onboardingSeen=" + (OnboardingSeen ? "true" : "false"),
            };
            for (int i = 0; i < Rules.Count; i++) lines.Add("rule=" + Rules[i].Serialize());
            for (int i = 0; i < Favorites.Count; i++)
            {
                string favoriteKey = ProcessRule.NormalizeImage(Favorites[i]);
                if (favoriteKey.Length > 0) lines.Add("favorite=" + favoriteKey);
            }
            if (ColumnLayouts.Count > 0)
            {
                var layoutKeys = new List<string>(ColumnLayouts.Keys);
                layoutKeys.Sort(StringComparer.Ordinal);
                foreach (string key in layoutKeys)
                {
                    if (string.IsNullOrWhiteSpace(key)) continue;
                    lines.Add("layout." + key + "=" + ColumnLayouts[key].Replace('\r', ' ').Replace('\n', ' '));
                }
            }
            File.WriteAllLines(FilePath, lines);
            LastSaveError = null;
        }
        catch (Exception ex)
        {
            // Preferences remain optional, but surface the failure instead of swallowing it silently.
            LastSaveError = ex.Message;
            RecordPreferencesError("保存偏好设置失败：" + FilePath + "：" + ex.Message, ex);
        }
    }

    public static string DefaultPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Awam", "preferences.txt");
}

public sealed record UpdateRelease(
    string Tag,
    string Name,
    string Body,
    string HtmlUrl,
    string PublishedAt,
    string? AssetUrl,
    string? AssetName,
    long AssetSize,
    string? AssetDigest = null)
{
    public string CleanVersion => Tag.TrimStart('v', 'V');
}

public sealed record UpdateCheckResult(bool Success, UpdateRelease? Release, bool UpToDate, string? Error);

public static class UpdateService
{
    public const string RepoOwner = "mrsealhh";
    public const string RepoName = "awam";
    public const string RepoUrl = "https://github.com/mrsealhh/awam";
    public const string DefaultReleasesAtom = "https://github.com/mrsealhh/awam/releases.atom";
    public const string DefaultReleasesApi = "https://api.github.com/repos/mrsealhh/awam/releases?per_page=10";
    // Legacy standalone executable and the installer-only release package (preferred since v0.26).
    public const string ReleaseAssetName = "Awam.exe";
    public const string PortableAssetName = "Awam.exe";
    public const string InstallerAssetName = "Awam-Setup.exe";
    public const string PreferredAssetName = InstallerAssetName;

    public static int CompareVersions(string a, string b)
    {
        static (int Major, int Minor, int Patch, string Pre) Parse(string value)
        {
            string v = value.Trim().TrimStart('v', 'V');
            string pre = "";
            int dash = v.IndexOf('-');
            if (dash >= 0) { pre = v[(dash + 1)..]; v = v[..dash]; }
            int plus = v.IndexOf('+');
            if (plus >= 0) v = v[..plus];
            string[] parts = v.Split('.');
            int Get(int i) => i < parts.Length && int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 0;
            return (Get(0), Get(1), Get(2), pre);
        }
        var pa = Parse(a);
        var pb = Parse(b);
        int c = pa.Major.CompareTo(pb.Major);
        if (c == 0) c = pa.Minor.CompareTo(pb.Minor);
        if (c == 0) c = pa.Patch.CompareTo(pb.Patch);
        if (c != 0) return c;
        if (pa.Pre.Length == 0 && pb.Pre.Length == 0) return 0;
        if (pa.Pre.Length == 0) return 1; // stable > prerelease
        if (pb.Pre.Length == 0) return -1;
        return string.Compare(pa.Pre, pb.Pre, StringComparison.OrdinalIgnoreCase);
    }

    public static Task<UpdateCheckResult> CheckAsync(
        string currentVersion,
        bool allowPrerelease,
        string? apiUrl = null,
        Func<string, CancellationToken, Task<string>>? fetchText = null,
        Func<string, CancellationToken, Task<bool>>? probeAsset = null,
        CancellationToken cancellationToken = default)
    {
        return CheckCoreAsync();
        async Task<UpdateCheckResult> CheckCoreAsync()
        {
            // In the real app the REST API is tried first because it only lists published releases with
            // concrete assets/digests. The Atom feed is the fallback for shared-NAT API rate limits, but
            // it may briefly include an annotated tag before its GitHub Release/assets exist, so any
            // Atom candidate is checked with a lightweight asset probe before being offered as an update.
            bool defaultNetwork = apiUrl is null && fetchText is null && probeAsset is null;
            var fetch = fetchText ?? DefaultFetchTextAsync;
            var probe = probeAsset ?? (defaultNetwork ? DefaultProbeAssetAsync : null);
            string primaryUrl = apiUrl ?? (defaultNetwork ? DefaultReleasesApi : DefaultReleasesAtom);
            try
            {
                string text = await fetch(primaryUrl, cancellationToken).ConfigureAwait(false);
                return await EvaluateWithAvailabilityAsync(text, currentVersion, allowPrerelease, probe, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (IsUpdateException(ex))
            {
                if (apiUrl is null && fetchText is null && !cancellationToken.IsCancellationRequested)
                {
                    string fallbackUrl = string.Equals(primaryUrl, DefaultReleasesApi, StringComparison.Ordinal)
                        ? DefaultReleasesAtom
                        : DefaultReleasesApi;
                    try
                    {
                        string fallback = await DefaultFetchTextAsync(fallbackUrl, cancellationToken).ConfigureAwait(false);
                        return await EvaluateWithAvailabilityAsync(fallback, currentVersion, allowPrerelease, probe, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception fallbackEx) when (IsUpdateException(fallbackEx))
                    {
                        return new UpdateCheckResult(false, null, false, fallbackEx.Message);
                    }
                }
                return new UpdateCheckResult(false, null, false, ex.Message);
            }
        }
    }

    static async Task<UpdateCheckResult> EvaluateWithAvailabilityAsync(
        string text,
        string currentVersion,
        bool allowPrerelease,
        Func<string, CancellationToken, Task<bool>>? probeAsset,
        CancellationToken cancellationToken)
    {
        var result = EvaluateReleaseText(text, currentVersion, allowPrerelease);
        if (result.Release is not { } release) return result;
        if (string.IsNullOrEmpty(release.AssetUrl))
            return new UpdateCheckResult(true, null, true, null);
        if (probeAsset is null) return result;
        bool reachable = false;
        try
        {
            reachable = await probeAsset(release.AssetUrl, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsUpdateException(ex))
        {
            reachable = false;
        }
        if (!reachable)
            return new UpdateCheckResult(true, null, true, null);
        return result;
    }

    static UpdateCheckResult EvaluateReleaseText(string text, string currentVersion, bool allowPrerelease)
    {
        var release = ParseLatestRelease(text, allowPrerelease);
        if (release is null) return new UpdateCheckResult(true, null, true, null);
        bool newer = CompareVersions(release.Tag, currentVersion) > 0;
        return new UpdateCheckResult(true, newer ? release : null, !newer, null);
    }

    static bool IsUpdateException(Exception ex) =>
        ex is IOException or InvalidOperationException or UriFormatException or FormatException or Win32Exception or TaskCanceledException;

    public static UpdateRelease? ParseLatestRelease(string text, bool allowPrerelease)
    {
        if (LooksLikeAtom(text)) return ParseLatestAtomRelease(text, allowPrerelease);
        var parser = new MiniJsonReader(text);
        var releases = parser.ReadReleases(allowPrerelease);
        return NewestRelease(releases);
    }

    public static UpdateRelease? ParseLatestAtomRelease(string xml, bool allowPrerelease)
    {
        var list = new List<UpdateRelease>();
        int pos = 0;
        while (pos < xml.Length)
        {
            int start = xml.IndexOf("<entry", pos, StringComparison.Ordinal);
            if (start < 0) break;
            int openEnd = xml.IndexOf('>', start);
            if (openEnd < 0) break;
            int end = xml.IndexOf("</entry>", openEnd, StringComparison.Ordinal);
            if (end < 0) break;
            string entry = xml.Substring(openEnd + 1, end - openEnd - 1);
            pos = end + "</entry>".Length;

            string? link = ReadAtomAlternateLink(entry);
            if (string.IsNullOrEmpty(link)) continue;
            string tag = ExtractReleaseTag(link);
            if (string.IsNullOrEmpty(tag)) continue;
            string clean = tag.TrimStart('v', 'V');
            if (!allowPrerelease && clean.Contains('-')) continue;
            string title = XmlDecode(ReadXmlElement(entry, "title"));
            string updated = XmlDecode(ReadXmlElement(entry, "updated"));
            string contentHtml = XmlDecode(ReadXmlElement(entry, "content"));
            string body = HtmlToPlainText(contentHtml);
            string assetUrl = RepoUrl + "/releases/download/" + tag + "/" + PreferredAssetName;
            list.Add(new UpdateRelease(tag, title.Length > 0 ? title : tag, body, link, updated, assetUrl, PreferredAssetName, 0));
        }
        return NewestRelease(list);
    }

    static UpdateRelease? NewestRelease(List<UpdateRelease> releases)
    {
        UpdateRelease? best = null;
        for (int i = 0; i < releases.Count; i++)
            if (best is null || CompareVersions(releases[i].Tag, best.Tag) > 0) best = releases[i];
        return best;
    }

    static bool LooksLikeAtom(string text)
    {
        int i = 0;
        while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
        return i < text.Length && text[i] == '<';
    }

    static string? ReadAtomAlternateLink(string entry)
    {
        int pos = 0;
        string? first = null;
        while (pos < entry.Length)
        {
            int start = entry.IndexOf("<link", pos, StringComparison.Ordinal);
            if (start < 0) break;
            int end = entry.IndexOf('>', start);
            if (end < 0) break;
            string tag = entry.Substring(start, end - start + 1);
            pos = end + 1;
            string? href = ReadAttribute(tag, "href");
            if (string.IsNullOrEmpty(href)) continue;
            href = XmlDecode(href);
            if (tag.Contains("rel=\"alternate\"", StringComparison.Ordinal) || tag.Contains("rel='alternate'", StringComparison.Ordinal)) return href;
            first ??= href;
        }
        return first;
    }

    static string ExtractReleaseTag(string url)
    {
        const string marker = "/releases/tag/";
        int index = url.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0) return "";
        string tag = url[(index + marker.Length)..];
        int slash = tag.IndexOfAny(['/', '?', '#']);
        if (slash >= 0) tag = tag[..slash];
        return Uri.UnescapeDataString(tag);
    }

    static string ReadAttribute(string tag, string name)
    {
        string needle = name + "=\"";
        int index = tag.IndexOf(needle, StringComparison.Ordinal);
        if (index < 0)
        {
            needle = name + "='";
            index = tag.IndexOf(needle, StringComparison.Ordinal);
        }
        if (index < 0) return "";
        int valueStart = index + needle.Length;
        char quote = needle[^1];
        int valueEnd = tag.IndexOf(quote, valueStart);
        return valueEnd < 0 ? "" : tag[valueStart..valueEnd];
    }

    static string ReadXmlElement(string xml, string name)
    {
        string open = "<" + name;
        int pos = 0;
        while (pos < xml.Length)
        {
            int start = xml.IndexOf(open, pos, StringComparison.Ordinal);
            if (start < 0) return "";
            int afterName = start + open.Length;
            if (afterName < xml.Length && xml[afterName] != '>' && !char.IsWhiteSpace(xml[afterName]))
            {
                pos = afterName;
                continue;
            }
            int openEnd = xml.IndexOf('>', afterName);
            if (openEnd < 0) return "";
            int close = xml.IndexOf("</" + name + ">", openEnd + 1, StringComparison.Ordinal);
            if (close < 0) return "";
            return xml.Substring(openEnd + 1, close - openEnd - 1);
        }
        return "";
    }

    static string XmlDecode(string value)
    {
        if (string.IsNullOrEmpty(value) || value.IndexOf('&') < 0) return value;
        var sb = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c != '&') { sb.Append(c); continue; }
            int semi = value.IndexOf(';', i + 1);
            if (semi < 0 || semi - i > 12) { sb.Append(c); continue; }
            string entity = value[(i + 1)..semi];
            if (!AppendEntity(sb, entity)) sb.Append('&').Append(entity).Append(';');
            i = semi;
        }
        return sb.ToString();
    }

    static bool AppendEntity(StringBuilder sb, string entity)
    {
        switch (entity)
        {
            case "lt": sb.Append('<'); return true;
            case "gt": sb.Append('>'); return true;
            case "amp": sb.Append('&'); return true;
            case "quot": sb.Append('"'); return true;
            case "apos": sb.Append('\''); return true;
            case "nbsp": sb.Append(' '); return true;
        }
        if (entity.Length > 1 && entity[0] == '#')
        {
            bool hex = entity.Length > 2 && (entity[1] == 'x' || entity[1] == 'X');
            string digits = hex ? entity[2..] : entity[1..];
            if (int.TryParse(digits, hex ? NumberStyles.HexNumber : NumberStyles.None, CultureInfo.InvariantCulture, out int code) && code > 0 && code <= 0x10FFFF)
            {
                sb.Append(char.ConvertFromUtf32(code));
                return true;
            }
        }
        return false;
    }

    static string HtmlToPlainText(string html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        var sb = new StringBuilder(html.Length);
        for (int i = 0; i < html.Length; i++)
        {
            char c = html[i];
            if (c != '<') { sb.Append(c); continue; }
            int end = html.IndexOf('>', i + 1);
            if (end < 0) break;
            string tag = html.Substring(i + 1, end - i - 1).Trim();
            string lower = tag.ToLowerInvariant();
            if (lower.StartsWith("li", StringComparison.Ordinal)) sb.Append("\n- ");
            else if (lower.StartsWith("/p", StringComparison.Ordinal) || lower.StartsWith("/li", StringComparison.Ordinal) ||
                     lower.StartsWith("/h", StringComparison.Ordinal) || lower.StartsWith("br", StringComparison.Ordinal) ||
                     lower.StartsWith("/div", StringComparison.Ordinal)) sb.Append('\n');
            i = end;
        }
        string decoded = XmlDecode(sb.ToString());
        var lines = new List<string>();
        foreach (string raw in decoded.Replace("\r", "").Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0)
            {
                if (lines.Count > 0 && lines[^1].Length != 0) lines.Add("");
                continue;
            }
            lines.Add(line);
        }
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        return string.Join("\n", lines);
    }

    public static string PackageFileName(UpdateRelease release)
    {
        string safeTag = release.Tag.Length > 0 ? release.Tag : "latest";
        foreach (char c in Path.GetInvalidFileNameChars()) safeTag = safeTag.Replace(c, '_');
        bool installer = string.Equals(release.AssetName, InstallerAssetName, StringComparison.OrdinalIgnoreCase);
        return (installer ? "Awam-Setup-" : "Awam-") + safeTag + ".exe";
    }

    public static string PackagePath(UpdateRelease release, string targetDirectory) =>
        Path.Combine(targetDirectory, PackageFileName(release));

    /// <summary>
    /// Returns an already-downloaded package for this release when its size/SHA-256 still match the release
    /// metadata, so a restart without applying does not download the same package again.
    /// </summary>
    public static string? TryReuseVerifiedDownload(UpdateRelease release, string targetDirectory)
    {
        if (string.IsNullOrEmpty(release.AssetUrl) || string.IsNullOrEmpty(targetDirectory)) return null;
        // Without a digest or size from the release metadata there is nothing to verify a cached file against;
        // download it again rather than trusting an arbitrary local file with the expected name.
        if (string.IsNullOrEmpty(release.AssetDigest) && release.AssetSize <= 0) return null;
        string path = PackagePath(release, targetDirectory);
        if (!File.Exists(path)) return null;
        var check = UpdateIntegrity.Verify(path, release.AssetDigest, release.AssetSize);
        if (check.Ok) return path;
        TryDeleteFile(path);
        return null;
    }

    /// <summary>Deletes stale downloaded update packages and partial downloads, keeping only <paramref name="keepFileName"/> when given.</summary>
    public static int CleanupOldDownloads(string targetDirectory, string? keepFileName = null)
    {
        if (string.IsNullOrWhiteSpace(targetDirectory) || !Directory.Exists(targetDirectory)) return 0;
        int removed = 0;
        try
        {
            foreach (string file in Directory.EnumerateFiles(targetDirectory))
            {
                string name = Path.GetFileName(file);
                bool prefixed = name.StartsWith("Awam-", StringComparison.OrdinalIgnoreCase);
                bool partial = prefixed && (name.EndsWith(".download", StringComparison.OrdinalIgnoreCase)
                    || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
                bool package = prefixed && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                if (!partial && !package) continue;
                if (!string.IsNullOrEmpty(keepFileName) && string.Equals(name, keepFileName, StringComparison.OrdinalIgnoreCase)) continue;
                try { File.Delete(file); removed++; } catch { }
            }
        }
        catch
        {
        }
        return removed;
    }

    public static bool DeleteDownload(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            if (!File.Exists(path)) return false;
            File.Delete(path);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static async Task<string> DownloadAsync(
        UpdateRelease release,
        string targetDirectory,
        IProgress<double>? progress = null,
        Func<string, string, IProgress<double>?, CancellationToken, Task<string>>? downloader = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(release.AssetUrl))
            throw new InvalidOperationException(Localizer.T("该版本没有可下载的 Awam.exe 资产。"));
        Directory.CreateDirectory(targetDirectory);
        string target = PackagePath(release, targetDirectory);
        string tempTarget = target + ".download";
        downloader ??= (url, path, report, ct) => DefaultDownloadAsync(url, path, report, release.AssetSize, ct);
        string produced;
        try
        {
            produced = await downloader(release.AssetUrl, target, progress, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // A failed downloader must not leave a partial package behind for a later reuse attempt.
            TryDeleteFile(target);
            TryDeleteFile(tempTarget);
            throw;
        }
        string actualPath = string.IsNullOrEmpty(produced) ? target : produced;
        var check = UpdateIntegrity.Verify(actualPath, release.AssetDigest, release.AssetSize);
        if (!check.Ok)
        {
            TryDeleteFile(actualPath);
            if (!string.Equals(actualPath, target, StringComparison.OrdinalIgnoreCase)) TryDeleteFile(target);
            string downloadTemp = target + ".download";
            if (!string.Equals(actualPath, downloadTemp, StringComparison.OrdinalIgnoreCase)) TryDeleteFile(downloadTemp);
            string error = check.Error ?? "Update integrity check failed.";
            try { ErrorLog.Record("update", "download integrity check failed: " + error); }
            catch { }
            throw new InvalidDataException(error);
        }
        string leftoverTemp = target + ".download";
        if (!string.Equals(actualPath, leftoverTemp, StringComparison.OrdinalIgnoreCase)) TryDeleteFile(leftoverTemp);
        CleanupOldDownloads(targetDirectory, Path.GetFileName(actualPath));
        return actualPath;
    }

    static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { }
    }

    static async Task<string> DefaultFetchTextAsync(string url, CancellationToken ct)
    {
        byte[] data = await Task.Run(() => WinHttp.Get(url, assetSize: 0, progress: null, outputPath: null, ct), ct).ConfigureAwait(false);
        return Encoding.UTF8.GetString(data);
    }

    static Task<bool> DefaultProbeAssetAsync(string url, CancellationToken ct) =>
        Task.Run(() => WinHttp.Probe(url, ct), ct);

    static async Task<string> DefaultDownloadAsync(string url, string targetPath, IProgress<double>? progress, long expectedSize, CancellationToken ct)
    {
        await Task.Run(() => WinHttp.Get(url, assetSize: expectedSize, progress: progress, outputPath: targetPath, ct), ct).ConfigureAwait(false);
        return targetPath;
    }

    static class WinHttp
    {
        const uint AccessAutomaticProxy = 4;
        const uint AccessDefaultProxy = 0;
        const uint FlagSecure = 0x00800000;
        const uint FlagNumber = 0x20000000;
        const uint QueryContentLength = 5;
        const uint QueryStatusCode = 19;
        const uint OptionRedirectPolicy = 108;
        const uint RedirectPolicyAlways = 2;

        [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr WinHttpOpen(string? pszAgentW, uint dwAccessType, string? pszProxyW, string? pszProxyBypassW, uint dwFlags);
        [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr WinHttpConnect(IntPtr hSession, string pswzServerName, ushort nServerPort, uint dwReserved);
        [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr WinHttpOpenRequest(IntPtr hConnect, string? pwszVerb, string? pwszObjectName, string? pwszVersion, string? pwszReferrer, string? ppwszAcceptTypes, uint dwFlags);
        [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool WinHttpSendRequest(IntPtr hRequest, string? lpszHeaders, uint dwHeadersLength, IntPtr lpOptional, uint dwOptionalLength, uint dwTotalLength, IntPtr dwContext);
        [DllImport("winhttp.dll", SetLastError = true)]
        static extern bool WinHttpReceiveResponse(IntPtr hRequest, IntPtr lpReserved);
        [DllImport("winhttp.dll", SetLastError = true)]
        static extern unsafe bool WinHttpQueryHeaders(IntPtr hRequest, uint dwInfoLevel, IntPtr pwszName, uint* lpdwBufferLength, ref uint lpdwBufferLengthOut, IntPtr pdwIndex);
        [DllImport("winhttp.dll", SetLastError = true)]
        static extern unsafe bool WinHttpReadData(IntPtr hRequest, byte* lpBuffer, uint dwNumberOfBytesToRead, out uint lpdwNumberOfBytesRead);
        [DllImport("winhttp.dll", SetLastError = true)]
        static extern bool WinHttpSetTimeouts(IntPtr hInternet, int resolve, int connect, int send, int receive);
        [DllImport("winhttp.dll", SetLastError = true)]
        static extern bool WinHttpSetOption(IntPtr hInternet, uint dwOption, ref uint lpBuffer, uint dwBufferLength);
        [DllImport("winhttp.dll", SetLastError = true)]
        static extern bool WinHttpCloseHandle(IntPtr hInternet);

        public static unsafe byte[] Get(string url, long assetSize, IProgress<double>? progress, string? outputPath, CancellationToken ct)
        {
            var uri = new Uri(url);
            bool https = uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase);
            IntPtr session = WinHttpOpen("Awam-Updater/1.0", AccessAutomaticProxy, null, null, 0);
            if (session == IntPtr.Zero) session = WinHttpOpen("Awam-Updater/1.0", AccessDefaultProxy, null, null, 0);
            if (session == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                WinHttpSetTimeouts(session, 8000, 8000, 10000, 15000);
                ushort port = (ushort)(uri.IsDefaultPort ? (https ? 443 : 80) : uri.Port);
                IntPtr connect = WinHttpConnect(session, uri.Host, port, 0);
                if (connect == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                try
                {
                    string path = string.IsNullOrEmpty(uri.PathAndQuery) ? "/" : uri.PathAndQuery;
                    IntPtr request = WinHttpOpenRequest(connect, "GET", path, null, null, null, https ? FlagSecure : 0);
                    if (request == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                    try
                    {
                        uint redirectPolicy = RedirectPolicyAlways;
                        WinHttpSetOption(request, OptionRedirectPolicy, ref redirectPolicy, sizeof(uint));
                        bool atom = uri.AbsolutePath.EndsWith(".atom", StringComparison.OrdinalIgnoreCase);
                        string headers = atom
                            ? "Accept: application/atom+xml, application/xml;q=0.9, */*;q=0.8\r\nUser-Agent: Awam-Updater/1.0\r\n"
                            : "Accept: application/vnd.github+json\r\nUser-Agent: Awam-Updater/1.0\r\n";
                        if (!WinHttpSendRequest(request, headers, (uint)headers.Length, IntPtr.Zero, 0, 0, IntPtr.Zero))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                        if (!WinHttpReceiveResponse(request, IntPtr.Zero))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                        uint status = 0;
                        uint statusLen = sizeof(uint);
                        if (!WinHttpQueryHeaders(request, QueryStatusCode | FlagNumber, IntPtr.Zero, &status, ref statusLen, IntPtr.Zero))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                        if (status < 200 || status >= 300)
                            throw new InvalidOperationException("HTTP " + status);
                        long total = assetSize;
                        if (total <= 0)
                        {
                            // Atom fallback releases do not carry an asset size; learn it from the response so the
                            // dialog still shows determinate progress instead of a frozen 0%.
                            uint contentLength = 0;
                            uint contentLengthSize = sizeof(uint);
                            if (WinHttpQueryHeaders(request, QueryContentLength | FlagNumber, IntPtr.Zero, &contentLength, ref contentLengthSize, IntPtr.Zero) && contentLength > 0)
                                total = contentLength;
                        }
                        string? tempPath = outputPath is null ? null : outputPath + ".download";
                        using var memory = outputPath is null ? new MemoryStream(256 * 1024) : null;
                        FileStream? file = null;
                        try
                        {
                            if (tempPath is not null)
                            {
                                try { if (File.Exists(tempPath)) File.Delete(tempPath); }
                                catch { }
                                file = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: false);
                            }
                            Stream output = outputPath is null ? memory! : file!;
                            byte[] buffer = new byte[81920];
                            long done = 0;
                            fixed (byte* ptr = buffer)
                            {
                                while (true)
                                {
                                    ct.ThrowIfCancellationRequested();
                                    if (!WinHttpReadData(request, ptr, (uint)buffer.Length, out uint read))
                                        throw new Win32Exception(Marshal.GetLastWin32Error());
                                    if (read == 0) break;
                                    output.Write(buffer, 0, (int)read);
                                    done += read;
                                    if (total > 0) progress?.Report(Math.Clamp(done * 100.0 / total, 0, 100));
                                    if (memory is not null && done > 8 * 1024 * 1024) throw new InvalidDataException("Response too large.");
                                }
                            }
                            output.Flush();
                            if (outputPath is null) return memory!.ToArray();
                            file!.Dispose();
                            file = null;
                            // Atomic same-directory replace: a failed move leaves the previous exe untouched.
                            File.Move(tempPath!, outputPath, overwrite: true);
                            progress?.Report(100);
                            return [];
                        }
                        catch
                        {
                            if (file is not null)
                            {
                                try { file.Dispose(); } catch { }
                                file = null;
                            }
                            if (tempPath is not null)
                            {
                                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                            }
                            throw;
                        }
                    }
                    finally { WinHttpCloseHandle(request); }
                }
                finally { WinHttpCloseHandle(connect); }
            }
            finally { WinHttpCloseHandle(session); }
        }

        /// <summary>
        /// Lightweight reachability probe for a release asset (GET Range 0-0, following HTTPS redirects only)
        /// so an annotated tag in the Atom feed without an uploaded Release asset never produces a 404 offer.
        /// </summary>
        public static unsafe bool Probe(string url, CancellationToken ct)
        {
            var uri = new Uri(url);
            bool https = uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase);
            if (!https) throw new InvalidOperationException("HTTPS required for update asset probe.");
            IntPtr session = WinHttpOpen("Awam-Updater/1.0", AccessAutomaticProxy, null, null, 0);
            if (session == IntPtr.Zero) session = WinHttpOpen("Awam-Updater/1.0", AccessDefaultProxy, null, null, 0);
            if (session == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                WinHttpSetTimeouts(session, 8000, 8000, 10000, 15000);
                ushort port = (ushort)(uri.IsDefaultPort ? 443 : uri.Port);
                IntPtr connect = WinHttpConnect(session, uri.Host, port, 0);
                if (connect == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                try
                {
                    string path = string.IsNullOrEmpty(uri.PathAndQuery) ? "/" : uri.PathAndQuery;
                    IntPtr request = WinHttpOpenRequest(connect, "GET", path, null, null, null, FlagSecure);
                    if (request == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                    try
                    {
                        const uint RedirectPolicyDisallowHttpsToHttp = 1;
                        uint redirectPolicy = RedirectPolicyDisallowHttpsToHttp;
                        WinHttpSetOption(request, OptionRedirectPolicy, ref redirectPolicy, sizeof(uint));
                        const string headers = "Range: bytes=0-0\r\nAccept: application/octet-stream\r\nUser-Agent: Awam-Updater/1.0\r\n";
                        ct.ThrowIfCancellationRequested();
                        if (!WinHttpSendRequest(request, headers, (uint)headers.Length, IntPtr.Zero, 0, 0, IntPtr.Zero))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                        if (!WinHttpReceiveResponse(request, IntPtr.Zero))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                        uint status = 0;
                        uint statusLen = sizeof(uint);
                        if (!WinHttpQueryHeaders(request, QueryStatusCode | FlagNumber, IntPtr.Zero, &status, ref statusLen, IntPtr.Zero))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                        return status is 200 or 206;
                    }
                    finally { WinHttpCloseHandle(request); }
                }
                finally { WinHttpCloseHandle(connect); }
            }
            finally { WinHttpCloseHandle(session); }
        }
    }

    /// <summary>Tiny JSON reader for the GitHub releases payload; avoids pulling System.Text.Json into the NativeAOT image.</summary>
    sealed class MiniJsonReader
    {
        readonly string _text;
        int _index;
        public MiniJsonReader(string text) => _text = text;

        public List<UpdateRelease> ReadReleases(bool allowPrerelease)
        {
            var list = new List<UpdateRelease>();
            SkipWs();
            if (!Consume('[')) return list;
            SkipWs();
            if (Peek(']')) { _index++; return list; }
            while (_index < _text.Length)
            {
                SkipWs();
                if (Peek('{'))
                {
                    var release = ReadRelease(allowPrerelease);
                    if (release is not null) list.Add(release);
                }
                else SkipValue();
                SkipWs();
                if (Consume(',')) continue;
                if (Consume(']')) break;
                if (_index >= _text.Length) break;
                _index++;
            }
            return list;
        }

        UpdateRelease? ReadRelease(bool allowPrerelease)
        {
            if (!Consume('{')) return null;
            string tag = "", name = "", body = "", html = "", published = "";
            bool draft = false, prerelease = false;
            string? assetUrl = null, assetName = null, assetDigest = null;
            long assetSize = 0;
            SkipWs();
            if (!Peek('}'))
            {
                while (_index < _text.Length)
                {
                    SkipWs();
                    string key = ReadString();
                    SkipWs();
                    if (!Consume(':')) break;
                    SkipWs();
                    switch (key)
                    {
                        case "tag_name": tag = ReadStringValue(); break;
                        case "name": name = ReadStringValue(); break;
                        case "body": body = ReadStringValue(); break;
                        case "html_url": html = ReadStringValue(); break;
                        case "published_at": published = ReadStringValue(); break;
                        case "draft": draft = ReadBool(); break;
                        case "prerelease": prerelease = ReadBool(); break;
                        case "assets": ReadAssets(ref assetUrl, ref assetName, ref assetSize, ref assetDigest); break;
                        default: SkipValue(); break;
                    }
                    SkipWs();
                    if (Consume(',')) continue;
                    Consume('}');
                    break;
                }
            }
            if (draft || (prerelease && !allowPrerelease) || string.IsNullOrEmpty(tag)) return null;
            return new UpdateRelease(tag, name, body, html, published, assetUrl, assetName, assetSize, assetDigest);
        }

        void ReadAssets(ref string? assetUrl, ref string? assetName, ref long assetSize, ref string? assetDigest)
        {
            SkipWs();
            if (!Consume('[')) { SkipValue(); return; }
            SkipWs();
            if (Consume(']')) return;
            while (_index < _text.Length)
            {
                SkipWs();
                if (Peek('{'))
                {
                    string name = "", url = "", digest = "";
                    long size = 0;
                    _index++;
                    SkipWs();
                    if (!Peek('}'))
                    {
                        while (_index < _text.Length)
                        {
                            SkipWs();
                            string key = ReadString();
                            SkipWs();
                            if (!Consume(':')) break;
                            SkipWs();
                            switch (key)
                            {
                                case "name": name = ReadStringValue(); break;
                                case "browser_download_url": url = ReadStringValue(); break;
                                case "size": size = ReadLong(); break;
                                case "digest": digest = ReadStringValue(); break;
                                default: SkipValue(); break;
                            }
                            SkipWs();
                            if (Consume(',')) continue;
                            Consume('}');
                            break;
                        }
                    }
                    // Prefer the installer package (current release policy); fall back to a standalone exe for
                    // legacy releases that only uploaded Awam.exe. Asset order in the API response is arbitrary.
                    bool isInstaller = name.Equals(InstallerAssetName, StringComparison.OrdinalIgnoreCase);
                    bool isLegacyExe = name.Equals(ReleaseAssetName, StringComparison.OrdinalIgnoreCase);
                    bool replaceLegacy = isInstaller && string.Equals(assetName, ReleaseAssetName, StringComparison.OrdinalIgnoreCase);
                    if ((isInstaller || isLegacyExe) && (assetName is null || replaceLegacy))
                    {
                        assetName = name;
                        assetUrl = url;
                        assetSize = size;
                        assetDigest = string.IsNullOrWhiteSpace(digest) ? null : digest.Trim();
                    }
                }
                else SkipValue();
                SkipWs();
                if (Consume(',')) continue;
                if (Consume(']')) break;
                if (_index >= _text.Length) break;
                _index++;
            }
        }

        void SkipWs()
        {
            while (_index < _text.Length && char.IsWhiteSpace(_text[_index])) _index++;
        }

        bool Peek(char c) => _index < _text.Length && _text[_index] == c;

        bool Consume(char c)
        {
            if (_index < _text.Length && _text[_index] == c) { _index++; return true; }
            return false;
        }

        string ReadStringValue()
        {
            SkipWs();
            if (Peek('"')) return ReadString();
            SkipValue();
            return "";
        }

        string ReadString()
        {
            if (!Consume('"')) return "";
            var sb = new StringBuilder();
            while (_index < _text.Length)
            {
                char c = _text[_index++];
                if (c == '"') break;
                if (c == '\\' && _index < _text.Length)
                {
                    char e = _text[_index++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u' when _index + 4 <= _text.Length:
                            if (int.TryParse(_text.AsSpan(_index, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                sb.Append((char)code);
                            _index += 4;
                            break;
                        default: sb.Append(e); break;
                    }
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        bool ReadBool()
        {
            SkipWs();
            if (string.CompareOrdinal(_text, _index, "true", 0, 4) == 0) { _index += 4; return true; }
            if (string.CompareOrdinal(_text, _index, "false", 0, 5) == 0) { _index += 5; return false; }
            SkipValue();
            return false;
        }

        long ReadLong()
        {
            SkipWs();
            int start = _index;
            while (_index < _text.Length && (char.IsDigit(_text[_index]) || _text[_index] == '-')) _index++;
            long.TryParse(_text.AsSpan(start, _index - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value);
            return value;
        }

        void SkipValue()
        {
            SkipWs();
            if (_index >= _text.Length) return;
            char c = _text[_index];
            if (c == '"') { ReadString(); return; }
            if (c == '{' || c == '[')
            {
                char open = c, close = c == '{' ? '}' : ']';
                _index++;
                int depth = 1;
                while (_index < _text.Length && depth > 0)
                {
                    char x = _text[_index++];
                    if (x == '"') { _index--; ReadString(); continue; }
                    if (x == open) depth++;
                    else if (x == close) depth--;
                }
                return;
            }
            while (_index < _text.Length && _text[_index] is not (',' or '}' or ']') && !char.IsWhiteSpace(_text[_index])) _index++;
        }
    }
}
