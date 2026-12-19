using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Awam.Core;

/// <summary>Visual theme preset. Classic light/dark are flat; the Glass* presets use frosted translucent surfaces.</summary>
public enum AppTheme
{
    ClassicLight = 0,
    ClassicDark = 1,
    GlassAurora = 2,
    GlassFrost = 3,
    GlassObsidian = 4,
    GlassRose = 5,
    GlassOcean = 6,
    GlassMint = 7,
}

/// <summary>Background composition style for frosted glass themes.</summary>
public enum AppBackgroundStyle
{
    Auto = 0,
    Mesh = 1,
    Grid = 2,
    Solid = 3,
    Image = 4,
}

public readonly record struct Rgb(byte R, byte G, byte B);

public static class ThemeCatalog
{
    public static readonly AppTheme[] AllThemes =
    [
        AppTheme.ClassicLight,
        AppTheme.ClassicDark,
        AppTheme.GlassAurora,
        AppTheme.GlassFrost,
        AppTheme.GlassObsidian,
        AppTheme.GlassRose,
        AppTheme.GlassOcean,
        AppTheme.GlassMint,
    ];

    public static readonly AppTheme[] GlassThemes =
    [
        AppTheme.GlassAurora,
        AppTheme.GlassFrost,
        AppTheme.GlassObsidian,
        AppTheme.GlassRose,
        AppTheme.GlassOcean,
        AppTheme.GlassMint,
    ];

    public static readonly AppBackgroundStyle[] BackgroundStyles =
    [
        AppBackgroundStyle.Auto,
        AppBackgroundStyle.Mesh,
        AppBackgroundStyle.Grid,
        AppBackgroundStyle.Solid,
        AppBackgroundStyle.Image,
    ];

    public static bool IsGlass(this AppTheme theme) => theme >= AppTheme.GlassAurora;

    public static bool IsLightTheme(this AppTheme theme) => theme is
        AppTheme.ClassicLight or AppTheme.GlassFrost or AppTheme.GlassRose or AppTheme.GlassMint;

    public static string Key(this AppTheme theme) => theme switch
    {
        AppTheme.ClassicLight => "classic-light",
        AppTheme.ClassicDark => "classic-dark",
        AppTheme.GlassAurora => "glass-aurora",
        AppTheme.GlassFrost => "glass-frost",
        AppTheme.GlassObsidian => "glass-obsidian",
        AppTheme.GlassRose => "glass-rose",
        AppTheme.GlassOcean => "glass-ocean",
        AppTheme.GlassMint => "glass-mint",
        _ => "classic-light",
    };

    /// <summary>CSS classes applied to the root/scope so palette and glass tokens resolve.</summary>
    public static string CssClass(this AppTheme theme) => theme switch
    {
        AppTheme.ClassicLight => "theme-light",
        AppTheme.ClassicDark => "",
        AppTheme.GlassAurora => "glass glass-aurora",
        AppTheme.GlassFrost => "theme-light glass glass-frost",
        AppTheme.GlassObsidian => "glass glass-obsidian",
        AppTheme.GlassRose => "theme-light glass glass-rose",
        AppTheme.GlassOcean => "glass glass-ocean",
        AppTheme.GlassMint => "theme-light glass glass-mint",
        _ => "",
    };

    public static bool TryParseTheme(string? text, out AppTheme theme)
    {
        theme = AppTheme.ClassicLight;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string trimmed = text.Trim();
        if (int.TryParse(trimmed, out int numeric) && Enum.IsDefined(typeof(AppTheme), numeric))
        {
            theme = (AppTheme)numeric;
            return true;
        }
        string normalized = trimmed.Replace("-", "").Replace("_", "");
        foreach (var candidate in AllThemes)
        {
            if (candidate.ToString().Equals(normalized, StringComparison.OrdinalIgnoreCase) ||
                candidate.Key().Replace("-", "").Equals(normalized, StringComparison.OrdinalIgnoreCase))
            {
                theme = candidate;
                return true;
            }
        }
        return false;
    }

    public static bool TryParseBackgroundStyle(string? text, out AppBackgroundStyle style)
    {
        if (int.TryParse(text, out int numeric) && Enum.IsDefined(typeof(AppBackgroundStyle), numeric))
        {
            style = (AppBackgroundStyle)numeric;
            return true;
        }
        return Enum.TryParse(text, ignoreCase: true, out style) && Enum.IsDefined(style);
    }

    /// <summary>Switches between light/dark while staying in the same family (glass ↔ glass, classic ↔ classic).</summary>
    public static AppTheme ToggleBrightness(AppTheme theme) => theme switch
    {
        AppTheme.ClassicLight => AppTheme.ClassicDark,
        AppTheme.ClassicDark => AppTheme.ClassicLight,
        AppTheme.GlassAurora => AppTheme.GlassFrost,
        AppTheme.GlassFrost => AppTheme.GlassAurora,
        AppTheme.GlassObsidian => AppTheme.GlassRose,
        AppTheme.GlassRose => AppTheme.GlassObsidian,
        AppTheme.GlassOcean => AppTheme.GlassMint,
        AppTheme.GlassMint => AppTheme.GlassOcean,
        _ => AppTheme.ClassicLight,
    };

    public static Rgb CardRgb(AppTheme theme) => theme switch
    {
        AppTheme.GlassAurora => new Rgb(27, 33, 43),
        AppTheme.GlassFrost => new Rgb(250, 251, 253),
        AppTheme.GlassObsidian => new Rgb(29, 27, 24),
        AppTheme.GlassRose => new Rgb(252, 251, 251),
        AppTheme.GlassOcean => new Rgb(23, 39, 43),
        AppTheme.GlassMint => new Rgb(251, 253, 252),
        _ => new Rgb(32, 32, 36),
    };

    public static Rgb Card2Rgb(AppTheme theme) => theme switch
    {
        AppTheme.GlassAurora => new Rgb(34, 42, 54),
        AppTheme.GlassFrost => new Rgb(241, 244, 248),
        AppTheme.GlassObsidian => new Rgb(37, 34, 29),
        AppTheme.GlassRose => new Rgb(243, 239, 239),
        AppTheme.GlassOcean => new Rgb(30, 49, 53),
        AppTheme.GlassMint => new Rgb(239, 245, 242),
        _ => new Rgb(42, 42, 48),
    };

    public static Rgb Card3Rgb(AppTheme theme) => theme switch
    {
        AppTheme.GlassAurora => new Rgb(45, 56, 72),
        AppTheme.GlassFrost => new Rgb(231, 236, 243),
        AppTheme.GlassObsidian => new Rgb(48, 44, 37),
        AppTheme.GlassRose => new Rgb(234, 228, 229),
        AppTheme.GlassOcean => new Rgb(39, 62, 66),
        AppTheme.GlassMint => new Rgb(228, 238, 233),
        _ => new Rgb(56, 56, 64),
    };

    public static bool TryNormalizeHexColor(string? value, out string hex)
    {
        hex = "";
        if (string.IsNullOrWhiteSpace(value)) return false;
        string s = value.Trim();
        if (s[0] != '#') s = "#" + s;
        string body = s[1..];
        if (body.Length is not (3 or 6 or 8)) return false;
        for (int i = 0; i < body.Length; i++)
            if (!Uri.IsHexDigit(body[i])) return false;
        hex = s.ToLowerInvariant();
        return true;
    }

    /// <summary>Formats inline accent CSS custom properties for the root scope while following a system accent color.</summary>
    public static string AccentStyle(Rgb baseAccent, bool isLight)
    {
        var accent = AdaptAccentForSurface(baseAccent, isLight);
        var hover = isLight
            ? new Rgb((byte)(accent.R * 0.86), (byte)(accent.G * 0.86), (byte)(accent.B * 0.86))
            : Blend(accent, new Rgb(255, 255, 255), 0.18);
        double luminance = RelativeLuminance(accent);
        string ink = luminance > 0.55 ? "#071422" : "#ffffff";
        return string.Create(CultureInfo.InvariantCulture,
            $"--accent:#{Hex(accent)};--accent-hover:#{Hex(hover)};--accent-ink:{ink};" +
            $"--accent-soft:rgba({accent.R}, {accent.G}, {accent.B}, {(isLight ? "0.10" : "0.15")});" +
            $"--accent-border:rgba({accent.R}, {accent.G}, {accent.B}, {(isLight ? "0.34" : "0.38")});");
    }

    static Rgb AdaptAccentForSurface(Rgb accent, bool isLight)
    {
        double lum = RelativeLuminance(accent);
        if (isLight && lum > 0.55) return Blend(accent, new Rgb(0, 0, 0), 0.38);
        if (!isLight && lum < 0.26) return Blend(accent, new Rgb(255, 255, 255), 0.35);
        return accent;
    }

    static double RelativeLuminance(Rgb c) =>
        (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    static Rgb Blend(Rgb a, Rgb b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return new Rgb(
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    static string Hex(Rgb c) => c.R.ToString("X2", CultureInfo.InvariantCulture) +
        c.G.ToString("X2", CultureInfo.InvariantCulture) + c.B.ToString("X2", CultureInfo.InvariantCulture);
}

/// <summary>Reads the Windows personalization accent color without additional telemetry.</summary>
public static class SystemAppearance
{
    [DllImport("dwmapi.dll")]
    static extern int DwmGetColorizationColor(out uint colorization, out int opaqueBlend);

    public static bool TryGetAccentColor(out Rgb color)
    {
        color = default;
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM", false);
            object? value = key?.GetValue("AccentColor", null);
            if (value is int i && i != 0)
            {
                uint v = unchecked((uint)i);
                color = new Rgb((byte)(v & 0xFF), (byte)((v >> 8) & 0xFF), (byte)((v >> 16) & 0xFF));
                return true;
            }
            if (value is long l && l != 0)
            {
                uint v = unchecked((uint)l);
                color = new Rgb((byte)(v & 0xFF), (byte)((v >> 8) & 0xFF), (byte)((v >> 16) & 0xFF));
                return true;
            }
        }
        catch
        {
            // Fall through to DwmGetColorizationColor or caller default.
        }
        try
        {
            if (DwmGetColorizationColor(out uint argb, out _) == 0 && (argb & 0x00FFFFFF) != 0)
            {
                color = new Rgb((byte)((argb >> 16) & 0xFF), (byte)((argb >> 8) & 0xFF), (byte)(argb & 0xFF));
                return true;
            }
        }
        catch
        {
            // Optional system integration.
        }
        return false;
    }
}
