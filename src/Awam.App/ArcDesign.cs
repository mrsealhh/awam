using System;
using AwA.Arc;
using AwAUI.UI;

namespace Awam.App;

/// <summary>Shared by desktop, the headless preview and interaction tests.</summary>
public static class ArcDesign
{
    static ArcDesign()
    {
        ArcTheme.Register();
        ArcControls.Register();
    }

    public static void Attach(UIRoot root, AwamStore store)
    {
        Apply(store);
        store.RegisterHost(root.Host);
        ArcTheme.Attach(root);
    }

    internal static void Apply(AwamStore store) => ArcTheme.Apply(theme => theme
        .Dark(!store.IsLight.Peek()).Accent(ArcAccentPreset.Blue).Density(ArcDensity.Compact)
        .Motion(store.ReduceMotion.Peek() ? ArcMotionLevel.Off : ArcMotionLevel.Full));

    // Overlay/menu entry animation was intentionally removed: it adds full-surface fade invalidation on
    // every popup/tab transition and read the process-global Arc motion state from component Build (which
    // is thread-local in AwAUI tests). All entrances now render immediately.
    internal static string Enter(string css) => css;

    internal static Node Action(string id, string label, NodeList children, Action<PointerEvent> click,
        string css, bool disabled, string? tooltip, bool loading = false)
    {
        // Keep native nodes for caption controls and dense selectors with custom sizing/drag behavior.
        if (!css.StartsWith("btn", StringComparison.Ordinal) || css.Contains("icon-btn", StringComparison.Ordinal))
        {
            var native = new AwAUI.UI.Button
            {
                Id = id, Class = (ClassValue)(disabled ? css + " disabled" : css),
                Children = children, OnClick = disabled ? null : click,
            };
            native.Attributes["aria-label"] = label;
            if (disabled) native.Attributes["aria-disabled"] = "true";
            if (tooltip is not null) native.Attributes["title"] = tooltip;
            return native;
        }

        var variant = css.Contains("danger", StringComparison.Ordinal) ? ButtonVariant.Danger
            : css.Contains("primary", StringComparison.Ordinal) ? ButtonVariant.Primary
            : css.Contains("ghost", StringComparison.Ordinal) ? ButtonVariant.Ghost : ButtonVariant.Secondary;
        var attrs = new AttributeDictionary { ["id"] = id, ["aria-label"] = label };
        if (tooltip is not null) attrs["title"] = tooltip;
        return new AwA.Arc.Button
        {
            Rest = attrs, Size = ControlSize.Small, Variant = variant, Disabled = disabled,
            IsLoading = loading, Children = children, OnClick = disabled || loading ? null : click,
        };
    }
}
