using System;
using System.Globalization;
using System.IO;
using System.Text;
using Awam.Core;
using AwAUI.UI;
using ClassValue = AwAUI.UI.ClassValue;

namespace Awam.App;

/// <summary>Builds CSS theme scope classes and inline glass tokens shared by the app root, portals and previews.</summary>
public static class ThemeRuntime
{
    public static string ThemeClass(AwamStore store) => store.ActiveTheme.CssClass();

    public static string ScopeClass(AwamStore store, string baseClass)
    {
        string cls = store.ActiveTheme.CssClass();
        return string.IsNullOrEmpty(cls) ? baseClass : baseClass + " " + cls;
    }

    static void Append(StringBuilder sb, string name, string value)
    {
        if (sb.Length > 0) sb.Append(';');
        sb.Append(name).Append(':').Append(value);
    }

    static string Rgba(Rgb rgb, double alpha) =>
        string.Create(CultureInfo.InvariantCulture, $"rgba({rgb.R}, {rgb.G}, {rgb.B}, {Math.Clamp(alpha, 0, 1):0.###})");

    /// <summary>Inline custom properties for frosted surfaces (opacity + blur) consumed by the glass theme CSS.</summary>
    public static string RootStyle(AwamStore store)
    {
        var theme = store.ActiveTheme;
        var sb = new StringBuilder(260);
        if (store.FollowSystemAccent.Value && SystemAppearance.TryGetAccentColor(out var baseAccent))
            sb.Append(ThemeCatalog.AccentStyle(baseAccent, store.IsLight.Value).TrimEnd(';'));
        if (!theme.IsGlass())
            return sb.Length > 0 ? sb.ToString() + ";" : string.Empty;
        // Keep glass surfaces close to opaque so text contrast stays stable over any background and the
        // software renderer never has to composite nearly clear cards over animated content. The opacity
        // slider still gives a subtle range (86%..98%) instead of producing washed-out/unstable themes.
        double slider = Math.Clamp(store.GlassOpacity.Value, 0.25, 0.92);
        double t = (slider - 0.25) / 0.67;
        double opacity = 0.86 + t * 0.12;
        double blur = Math.Clamp(store.GlassBlur.Value, 0, 48);
        Append(sb, "--glass-card", Rgba(ThemeCatalog.CardRgb(theme), opacity));
        Append(sb, "--glass-card-2", Rgba(ThemeCatalog.Card2Rgb(theme), Math.Min(0.99, opacity + 0.02)));
        Append(sb, "--glass-card-3", Rgba(ThemeCatalog.Card3Rgb(theme), Math.Min(0.99, opacity + 0.04)));
        // Floating surfaces (menus/dialogs) stay nearly solid for readable text over any page.
        Append(sb, "--glass-menu", Rgba(ThemeCatalog.CardRgb(theme), 0.98));
        Append(sb, "--glass-menu-inner", Rgba(ThemeCatalog.Card2Rgb(theme), 0.98));
        Append(sb, "--glass-item", Rgba(ThemeCatalog.Card3Rgb(theme), 0.96));
        // Softness controls the radial-gradient falloff instead of a per-pixel filter: no blur re-rasterization.
        double softness = 60 + blur * 0.35;
        Append(sb, "--glass-softness", softness.ToString("0.#", CultureInfo.InvariantCulture) + "%");
        return sb.ToString();
    }

    public static bool HasBackgroundImage(AwamStore store)
    {
        if (store.BackgroundStyle.Value != AppBackgroundStyle.Image) return false;
        if (!store.ActiveTheme.IsGlass() && !store.IsPluginBackgroundActive) return false;
        string path = store.BackgroundImagePath.Value;
        if (string.IsNullOrWhiteSpace(path)) return false;
        try { return File.Exists(path); }
        catch { return false; }
    }

    public static string? ResolvedBackgroundImagePath(AwamStore store) =>
        HasBackgroundImage(store) ? store.BackgroundImagePath.Value : null;

    public static string BackgroundFillStyle(AwamStore store)
    {
        if (store.ActiveTheme.IsGlass() || store.IsPluginBackgroundActive)
        {
            var sb = new StringBuilder(160);
            bool solid = store.BackgroundStyle.Value == AppBackgroundStyle.Solid;
            bool hasColor = ThemeCatalog.TryNormalizeHexColor(store.BackgroundColor.Value, out var color);
            if (solid)
            {
                Append(sb, "background-image", "none");
                if (hasColor) Append(sb, "background-color", color);
            }
            else if (hasColor)
            {
                // Custom color blends as the base tone of the gradient when not in solid mode.
                Append(sb, "--glass-bg-custom", color);
            }
            return sb.ToString();
        }
        return string.Empty;
    }

    /// <summary>Plugin 2: custom opacity of the theme background layer (classic and glass themes).</summary>
    public static string BackgroundLayerStyle(AwamStore store)
    {
        if (!store.IsPluginBackgroundActive) return string.Empty;
        double opacity = Math.Clamp(store.PluginThemeBackgroundOpacity.Value, 0.05, 1.0);
        return "opacity:" + opacity.ToString("0.##", CultureInfo.InvariantCulture) + ";";
    }

    public static string BackgroundDimStyle(AwamStore store)
    {
        double dim = ThemeRuntime.HasBackgroundImage(store) ? Math.Max(0.18, store.BackgroundDim.Value) : store.BackgroundDim.Value;
        dim = Math.Clamp(dim, 0, 0.85);
        return string.Create(CultureInfo.InvariantCulture, $"background-color:rgba(0, 0, 0, {dim:0.###});");
    }
}

/// <summary>Backdrop layer behind the app content: glass gradient, blobs/grid or a user background image + dim overlay.</summary>
public sealed partial class AppBackgroundView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var theme = store.ActiveTheme;
        bool pluginBackground = store.PluginModeEnabled.Value && store.PluginThemeTransparencyEnabled.Value;
        _ = store.PluginThemeBackgroundOpacity.Value;
        if (store.UseMicaBackdrop.Value || (!theme.IsGlass() && !pluginBackground))
            return new Div { Class = (ClassValue)"app-bg-layer hidden" };

        var style = store.BackgroundStyle.Value;
        string styleName = style.ToString().ToLowerInvariant();
        var layer = new Div
        {
            Id = "app-bg-layer",
            Class = (ClassValue)("app-bg-layer bg-style-" + styleName + (theme.IsGlass() ? "" : " plugin-bg-classic")),
            Style = ThemeRuntime.BackgroundLayerStyle(store),
        };

        string? imagePath = ThemeRuntime.ResolvedBackgroundImagePath(store);
        if (imagePath is not null)
        {
            layer.Children.Add(new Image
            {
                Id = "app-bg-image",
                Source = ImageSource.FromFile(imagePath),
                Alt = "",
                Class = (ClassValue)"app-bg-image",
            });
        }
        else
        {
            layer.Children.Add(new Div { Id = "app-bg-fill", Class = (ClassValue)"app-bg-fill", Style = ThemeRuntime.BackgroundFillStyle(store) });
            if (style is AppBackgroundStyle.Auto or AppBackgroundStyle.Mesh)
            {
                layer.Children.Add(new Div { Class = (ClassValue)"app-bg-blob blob-a" });
                layer.Children.Add(new Div { Class = (ClassValue)"app-bg-blob blob-b" });
                layer.Children.Add(new Div { Class = (ClassValue)"app-bg-blob blob-c" });
            }
            else if (style == AppBackgroundStyle.Grid)
            {
                layer.Children.Add(new Div { Id = "app-bg-grid", Class = (ClassValue)"app-bg-grid" });
            }
        }
        if (store.BackgroundDim.Value > 0.001 || style == AppBackgroundStyle.Image)
            layer.Children.Add(new Div { Id = "app-bg-dim", Class = (ClassValue)"app-bg-dim", Style = ThemeRuntime.BackgroundDimStyle(store) });
        return layer;
    }
}
