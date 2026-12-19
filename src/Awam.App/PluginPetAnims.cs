using System;
using System.Collections.Generic;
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

public enum PluginPetClip
{
    Idle,
    Walk,
    Floating,
    Wave,
    Happy,
    Drag,
    Think,
}

/// <summary>
/// Embedded animated WebP clips for the desktop pet. Source animations are MIT-licensed
/// (Bai-Cute/big-blue-fish-desktop-pet assets/fish/compat, derived from PC2005-cloud/dsh-pet).
/// Awam pre-processes them into transparent 220x208 cells and lets AwAUI's own Image pipeline
/// play the animated WebP; see Assets/Pet/Anims/NOTICE.txt and tools/build-pet-anims.py.
/// Decoded <see cref="ImageSource"/> instances are cached on demand in a small bounded LRU so idle
/// pets do not keep every clip's decoded frames resident when the animation state switches.
/// </summary>
public static class PluginPetAnims
{
    public const float CellWidth = 220f;
    public const float CellHeight = 208f;

    static readonly Dictionary<PluginPetClip, (string Resource, string Key)> s_resources = new()
    {
        [PluginPetClip.Idle] = ("Awam.App.Assets.Pet.Anims.idle.webp", "awam-pet-anim-idle"),
        [PluginPetClip.Walk] = ("Awam.App.Assets.Pet.Anims.walk.webp", "awam-pet-anim-walk"),
        [PluginPetClip.Floating] = ("Awam.App.Assets.Pet.Anims.float.webp", "awam-pet-anim-float"),
        [PluginPetClip.Wave] = ("Awam.App.Assets.Pet.Anims.wave.webp", "awam-pet-anim-wave"),
        [PluginPetClip.Happy] = ("Awam.App.Assets.Pet.Anims.happy.webp", "awam-pet-anim-happy"),
        [PluginPetClip.Drag] = ("Awam.App.Assets.Pet.Anims.drag.webp", "awam-pet-anim-drag"),
        [PluginPetClip.Think] = ("Awam.App.Assets.Pet.Anims.think.webp", "awam-pet-anim-think"),
    };

    const int MaxCachedClipSources = 2;
    static readonly object CacheGate = new();
    static readonly Dictionary<PluginPetClip, ImageSource> s_sourceCache = new();
    static readonly LinkedList<PluginPetClip> s_sourceRecency = new();

    internal static int MaxCachedClips => MaxCachedClipSources;

    internal static int CachedClipCount
    {
        get
        {
            lock (CacheGate) return s_sourceCache.Count;
        }
    }

    public static readonly IReadOnlyList<PluginPetClip> All =
        [PluginPetClip.Idle, PluginPetClip.Walk, PluginPetClip.Floating, PluginPetClip.Wave, PluginPetClip.Happy, PluginPetClip.Drag, PluginPetClip.Think];

    public static ImageSource Source(PluginPetClip clip)
    {
        var info = s_resources[clip];
        lock (CacheGate)
        {
            if (s_sourceCache.TryGetValue(clip, out var cached))
            {
                TouchLocked(clip);
                return cached;
            }
        }

        // Decode outside the lock so a slow reload never blocks other clips or diagnostics.
        var source = ImageSource.FromBytes(LoadBytes(info.Resource), info.Key);
        lock (CacheGate)
        {
            if (s_sourceCache.TryGetValue(clip, out var existing))
            {
                TouchLocked(clip);
                return existing;
            }
            s_sourceCache[clip] = source;
            s_sourceRecency.AddFirst(clip);
            while (s_sourceCache.Count > MaxCachedClipSources)
            {
                var oldest = s_sourceRecency.Last!.Value;
                s_sourceRecency.RemoveLast();
                s_sourceCache.Remove(oldest);
            }
        }
        return source;
    }

    /// <summary>Drops all cached decoded clips so their frames can be collected; the next Source call reloads on demand.</summary>
    public static void ReleaseCachedSources()
    {
        lock (CacheGate)
        {
            s_sourceCache.Clear();
            s_sourceRecency.Clear();
        }
    }

    static void TouchLocked(PluginPetClip clip)
    {
        var node = s_sourceRecency.Find(clip);
        if (node is null || node == s_sourceRecency.First) return;
        s_sourceRecency.Remove(node);
        s_sourceRecency.AddFirst(node);
    }

    public static string FileStem(PluginPetClip clip) => clip == PluginPetClip.Floating ? "float" : clip.ToString().ToLowerInvariant();

    public static byte[] EncodedBytes(PluginPetClip clip) => LoadBytes(s_resources[clip].Resource);

    /// <summary>Maps pet interaction/animation state to the clip that should currently play.</summary>
    public static PluginPetClip ResolveClip(bool dragging, bool poked, bool busy, bool playing, PluginPetMood mood, PluginPetViewKind pose)
    {
        if (dragging) return PluginPetClip.Drag;
        if (poked) return PluginPetClip.Wave;
        if (busy) return PluginPetClip.Think;
        if (playing) return PluginPetClip.Happy;
        if (mood == PluginPetMood.Swim)
            return pose is PluginPetViewKind.Left or PluginPetViewKind.Right ? PluginPetClip.Walk : PluginPetClip.Floating;
        return PluginPetClip.Idle;
    }

    /// <summary>The walk clip faces left natively; right-facing movement mirrors it with CSS scaleX(-1).</summary>
    public static bool IsMirrored(PluginPetClip clip, PluginPetViewKind pose) =>
        clip == PluginPetClip.Walk && pose == PluginPetViewKind.Right;

    static byte[] LoadBytes(string resourceName)
    {
        using var stream = typeof(PluginPetAnims).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException("Embedded pet animation is missing: " + resourceName);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
