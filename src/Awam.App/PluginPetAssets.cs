using System;
using System.IO;
using AwAUI.UI;

namespace Awam.App;

public enum PluginPetViewKind
{
    Front,
    Left,
    Right,
    Back,
}

/// <summary>
/// Embedded sprites for the desktop pet. Artwork comes from the open-source MIT-licensed
/// 1190fasheqi/dafeiyu-pet project (front / side / back three-view sprites); side_right.png is a
/// horizontally mirrored derivative of side_left.png generated for right-facing movement.
/// See Assets/Pet/LICENSE.txt and Assets/Pet/NOTICE.txt.
/// </summary>
public static class PluginPetAssets
{
    const double FrontAspect = 229.0 / 306.0;
    const double SideAspect = 200.0 / 306.0;
    const double BackAspect = 228.0 / 306.0;

    static readonly Lazy<ImageSource> s_front = new(() => Load("Awam.App.Assets.Pet.front.png", "awam-pet-front"), isThreadSafe: true);
    static readonly Lazy<ImageSource> s_left = new(() => Load("Awam.App.Assets.Pet.side_left.png", "awam-pet-side-left"), isThreadSafe: true);
    static readonly Lazy<ImageSource> s_right = new(() => Load("Awam.App.Assets.Pet.side_right.png", "awam-pet-side-right"), isThreadSafe: true);
    static readonly Lazy<ImageSource> s_back = new(() => Load("Awam.App.Assets.Pet.back.png", "awam-pet-back"), isThreadSafe: true);

    public static ImageSource For(PluginPetViewKind view) => view switch
    {
        PluginPetViewKind.Left => s_left.Value,
        PluginPetViewKind.Right => s_right.Value,
        PluginPetViewKind.Back => s_back.Value,
        _ => s_front.Value,
    };

    public static (float Width, float Height) DisplaySize(PluginPetViewKind view, float height = 186f)
    {
        float aspect = view switch
        {
            PluginPetViewKind.Left or PluginPetViewKind.Right => (float)SideAspect,
            PluginPetViewKind.Back => (float)BackAspect,
            _ => (float)FrontAspect,
        };
        return ((float)Math.Round(height * aspect, 1), height);
    }

    static ImageSource Load(string resourceName, string key)
    {
        using var stream = typeof(PluginPetAssets).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException("Embedded pet asset is missing: " + resourceName);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return ImageSource.FromBytes(buffer.ToArray(), key);
    }
}
