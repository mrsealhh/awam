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
        if (!theme.IsGlass()) return string.Empty;
        double opacity = Math.Clamp(store.GlassOpacity.Value, 0.25, 0.92);
        double blur = Math.Clamp(store.GlassBlur.Value, 0, 48);
        var sb = new StringBuilder(180);
        Append(sb, "--glass-card", Rgba(ThemeCatalog.CardRgb(theme), opacity));
        Append(sb, "--glass-card-2", Rgba(ThemeCatalog.Card2Rgb(theme), Math.Min(0.94, opacity + 0.06)));
        Append(sb, "--glass-card-3", Rgba(ThemeCatalog.Card3Rgb(theme), Math.Min(0.96, opacity + 0.12)));
        // Floating surfaces (menus/dialogs) stay frosted but opaque enough for readable text over busy content.
        Append(sb, "--glass-menu", Rgba(ThemeCatalog.CardRgb(theme), Math.Min(0.97, opacity + 0.38)));
        Append(sb, "--glass-menu-inner", Rgba(ThemeCatalog.Card2Rgb(theme), Math.Min(0.96, opacity + 0.36)));
        Append(sb, "--glass-item", Rgba(ThemeCatalog.Card3Rgb(theme), Math.Min(0.9, opacity + 0.24)));
        Append(sb, "--glass-blur", blur.ToString("0.#", CultureInfo.InvariantCulture) + "px");
        return sb.ToString();
    }

    public static bool HasBackgroundImage(AwamStore store)
    {
        if (store.BackgroundStyle.Value != AppBackgroundStyle.Image || !store.ActiveTheme.IsGlass()) return false;
        string path = store.BackgroundImagePath.Value;
        if (string.IsNullOrWhiteSpace(path)) return false;
        try { return File.Exists(path); }
        catch { return false; }
    }

    public static string? ResolvedBackgroundImagePath(AwamStore store) =>
        HasBackgroundImage(store) ? store.BackgroundImagePath.Value : null;

    public static string BackgroundFillStyle(AwamStore store)
    {
        if (store.ActiveTheme.IsGlass())
        {
            var theme = store.ActiveTheme;
            var sb = new StringBuilder(160);
            if (store.BackgroundStyle.Value == AppBackgroundStyle.Solid)
            {
                string? hex = ThemeCatalog.TryNormalizeHexColor(store.BackgroundColor.Value, out var normalized) ? normalized : null;
                Append(sb, "background-image", "none");
                if (hex is not null) Append(sb, "background-color", hex);
            }
            else if (ThemeCatalog.TryNormalizeHexColor(store.BackgroundColor.Value, out var color))
            {
                // Custom color blends as the base tone of the gradient when not in solid mode.
                Append(sb, "--glass-bg-custom", color);
            }
            return sb.ToString();
        }
        return string.Empty;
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
        if (!theme.IsGlass()) return new Div { Class = (ClassValue)"app-bg-layer hidden" };

        var style = store.BackgroundStyle.Value;
        string styleName = style.ToString().ToLowerInvariant();
        var layer = new Div { Id = "app-bg-layer", Class = (ClassValue)("app-bg-layer bg-style-" + styleName) };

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
