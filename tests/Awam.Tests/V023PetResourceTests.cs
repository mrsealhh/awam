using System;
using System.IO;
using System.Threading.Tasks;
using Awam.App;
using AwAUI.Imaging;
using Xunit;

namespace Awam.Tests;

public class V023PetResourceTests
{
    const long MaxEmbeddedAnimTotalBytes = 3_400_000;

    static readonly (PluginPetClip Clip, int Frames, int FrameMs, int Loop, long MaxBytes)[] ExpectedClips =
    [
        (PluginPetClip.Idle, 80, 125, 0, 690_000),
        (PluginPetClip.Walk, 66, 100, 0, 530_000),
        (PluginPetClip.Floating, 80, 125, 0, 690_000),
        (PluginPetClip.Wave, 28, 83, 1, 250_000),
        (PluginPetClip.Happy, 34, 83, 1, 340_000),
        (PluginPetClip.Drag, 50, 100, 0, 460_000),
        (PluginPetClip.Think, 80, 125, 0, 730_000),
    ];

    static string CreateTempRoot(string tag)
    {
        string root = Path.Combine(Path.GetTempPath(), "awam-" + tag + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    static void TryDelete(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch { }
    }

    [Fact]
    public void EmbeddedAnims_StayWithinSizeBudget_AndDecodeWithExpectedTimeline()
    {
        Assert.Equal(ExpectedClips.Length, PluginPetAnims.All.Count);
        long total = 0;
        foreach (var expected in ExpectedClips)
        {
            byte[] bytes = PluginPetAnims.EncodedBytes(expected.Clip);
            Assert.True(bytes.Length > 10_000, $"{expected.Clip} bytes={bytes.Length}");
            Assert.True(bytes.Length <= expected.MaxBytes, $"{expected.Clip} grew to {bytes.Length} bytes (limit {expected.MaxBytes})");
            Assert.Equal((byte)'R', bytes[0]);
            Assert.Equal((byte)'I', bytes[1]);
            Assert.Equal((byte)'F', bytes[2]);
            Assert.Equal((byte)'F', bytes[3]);
            Assert.Equal((byte)'W', bytes[8]);
            Assert.Equal((byte)'E', bytes[9]);
            Assert.Equal((byte)'B', bytes[10]);
            Assert.Equal((byte)'P', bytes[11]);
            total += bytes.Length;

            var animation = ImageDecoder.DecodeAnimation(bytes);
            Assert.Equal(220, animation.Size.Width);
            Assert.Equal(208, animation.Size.Height);
            Assert.Equal(expected.Frames, animation.FrameCount);
            Assert.Equal(expected.Loop, animation.LoopCount);
            Assert.Equal(TimeSpan.FromMilliseconds(expected.FrameMs * expected.Frames), animation.TotalDuration);
            Assert.All(animation.Frames, frame => Assert.Equal(TimeSpan.FromMilliseconds(expected.FrameMs), frame.Duration));
        }
        Assert.True(total <= MaxEmbeddedAnimTotalBytes, $"embedded pet animations total {total} bytes (limit {MaxEmbeddedAnimTotalBytes})");
    }

    [Fact]
    public void Anims_SourceCache_IsBoundedAndReloadsOnDemand()
    {
        try
        {
            PluginPetAnims.ReleaseCachedSources();
            Assert.Equal(0, PluginPetAnims.CachedClipCount);
            Assert.InRange(PluginPetAnims.MaxCachedClips, 1, 4);

            foreach (var clip in PluginPetAnims.All)
            {
                var source = PluginPetAnims.Source(clip);
                Assert.NotNull(source);
                Assert.InRange(PluginPetAnims.CachedClipCount, 1, PluginPetAnims.MaxCachedClips);
            }
            Assert.Equal(PluginPetAnims.MaxCachedClips, PluginPetAnims.CachedClipCount);

            // Clips evicted by later switches still reload on demand without growing past the cap.
            Assert.NotNull(PluginPetAnims.Source(PluginPetClip.Idle));
            Assert.InRange(PluginPetAnims.CachedClipCount, 1, PluginPetAnims.MaxCachedClips);
            Assert.NotNull(PluginPetAnims.Source(PluginPetClip.Happy));
            Assert.InRange(PluginPetAnims.CachedClipCount, 1, PluginPetAnims.MaxCachedClips);
            var think = PluginPetAnims.Source(PluginPetClip.Think);
            Assert.NotNull(think);
            Assert.Same(think, PluginPetAnims.Source(PluginPetClip.Think));
            Assert.InRange(PluginPetAnims.CachedClipCount, 1, PluginPetAnims.MaxCachedClips);

            PluginPetAnims.ReleaseCachedSources();
            Assert.Equal(0, PluginPetAnims.CachedClipCount);
            var reloaded = PluginPetAnims.Source(PluginPetClip.Think);
            Assert.NotNull(reloaded);
            Assert.NotSame(think, reloaded);
            Assert.Equal(1, PluginPetAnims.CachedClipCount);
        }
        finally
        {
            PluginPetAnims.ReleaseCachedSources();
        }
    }

    [Fact]
    public void Anims_SourceCache_HandlesConcurrentAccessWithoutExceedingCap()
    {
        try
        {
            PluginPetAnims.ReleaseCachedSources();
            Parallel.For(0, 96, i =>
            {
                var clip = PluginPetAnims.All[i % PluginPetAnims.All.Count];
                Assert.NotNull(PluginPetAnims.Source(clip));
                Assert.InRange(PluginPetAnims.CachedClipCount, 0, PluginPetAnims.MaxCachedClips);
            });
            Assert.InRange(PluginPetAnims.CachedClipCount, 1, PluginPetAnims.MaxCachedClips);
        }
        finally
        {
            PluginPetAnims.ReleaseCachedSources();
        }
    }

    [Fact]
    public void CustomPets_SourceCache_RespectsByteBudgetAndLru_AndClearCacheResets()
    {
        string root = CreateTempRoot("pet-cache");
        long originalBudget = PluginPetCustomPets.CacheBudgetBytes;
        PluginPetCustomPets.ClearCache();
        try
        {
            string waveDir = Path.Combine(root, "wave");
            string happyDir = Path.Combine(root, "happy");
            string dragDir = Path.Combine(root, "drag");
            string fallbackDir = Path.Combine(root, "fallback");
            string emptyDir = Path.Combine(root, "empty");
            Directory.CreateDirectory(waveDir);
            Directory.CreateDirectory(happyDir);
            Directory.CreateDirectory(dragDir);
            Directory.CreateDirectory(fallbackDir);
            Directory.CreateDirectory(emptyDir);
            string wavePath = Path.Combine(waveDir, "wave.webp");
            string happyPath = Path.Combine(happyDir, "happy.webp");
            string dragPath = Path.Combine(dragDir, "drag.webp");
            string fallbackPath = Path.Combine(fallbackDir, "custom.webp");
            File.WriteAllBytes(wavePath, PluginPetAnims.EncodedBytes(PluginPetClip.Wave));
            File.WriteAllBytes(happyPath, PluginPetAnims.EncodedBytes(PluginPetClip.Happy));
            File.WriteAllBytes(dragPath, PluginPetAnims.EncodedBytes(PluginPetClip.Drag));
            File.WriteAllBytes(fallbackPath, PluginPetAnims.EncodedBytes(PluginPetClip.Idle));
            long waveBytes = new FileInfo(wavePath).Length;
            long happyBytes = new FileInfo(happyPath).Length;
            long dragBytes = new FileInfo(dragPath).Length;
            long fallbackBytes = new FileInfo(fallbackPath).Length;
            Assert.True(waveBytes > 0 && happyBytes > 0 && dragBytes > 0 && fallbackBytes > 0);

            PluginPetCustomPets.CacheBudgetBytes = happyBytes + dragBytes;
            Assert.Equal(0, PluginPetCustomPets.CachedCount);
            Assert.Equal(0L, PluginPetCustomPets.CachedBytes);

            Assert.Null(PluginPetCustomPets.Source(PluginPetClip.Wave, null));
            Assert.Null(PluginPetCustomPets.Source(PluginPetClip.Wave, string.Empty));
            Assert.Null(PluginPetCustomPets.Source(PluginPetClip.Wave, "   "));
            Assert.Null(PluginPetCustomPets.Source(PluginPetClip.Wave, Path.Combine(root, "missing")));
            Assert.Null(PluginPetCustomPets.Source(PluginPetClip.Wave, emptyDir));
            Assert.Equal(0, PluginPetCustomPets.CachedCount);
            Assert.Equal(0L, PluginPetCustomPets.CachedBytes);

            var wave = PluginPetCustomPets.Source(PluginPetClip.Wave, waveDir);
            Assert.NotNull(wave);
            Assert.Equal(1, PluginPetCustomPets.CachedCount);
            Assert.Equal(waveBytes, PluginPetCustomPets.CachedBytes);
            Assert.Same(wave, PluginPetCustomPets.Source(PluginPetClip.Wave, waveDir));
            Assert.Equal(1, PluginPetCustomPets.CachedCount);

            var happy = PluginPetCustomPets.Source(PluginPetClip.Happy, happyDir);
            Assert.NotNull(happy);
            Assert.Equal(2, PluginPetCustomPets.CachedCount);
            Assert.Equal(waveBytes + happyBytes, PluginPetCustomPets.CachedBytes);
            Assert.True(PluginPetCustomPets.CachedBytes <= PluginPetCustomPets.CacheBudgetBytes);

            // Touch Wave so Happy becomes the oldest entry; adding Drag must evict Happy only.
            Assert.Same(wave, PluginPetCustomPets.Source(PluginPetClip.Wave, waveDir));
            var drag = PluginPetCustomPets.Source(PluginPetClip.Drag, dragDir);
            Assert.NotNull(drag);
            Assert.Equal(2, PluginPetCustomPets.CachedCount);
            Assert.Equal(waveBytes + dragBytes, PluginPetCustomPets.CachedBytes);
            Assert.True(PluginPetCustomPets.CachedBytes <= PluginPetCustomPets.CacheBudgetBytes);

            // Happy was evicted, so it is decoded again; Wave (now oldest) is evicted to stay within budget.
            var happyAgain = PluginPetCustomPets.Source(PluginPetClip.Happy, happyDir);
            Assert.NotNull(happyAgain);
            Assert.NotSame(happy, happyAgain);
            Assert.Equal(2, PluginPetCustomPets.CachedCount);
            Assert.Equal(happyBytes + dragBytes, PluginPetCustomPets.CachedBytes);
            Assert.True(PluginPetCustomPets.CachedBytes <= PluginPetCustomPets.CacheBudgetBytes);
            Assert.Same(drag, PluginPetCustomPets.Source(PluginPetClip.Drag, dragDir));

            // A folder with only custom.webp serves every clip from the same cached source.
            var fallback = PluginPetCustomPets.Source(PluginPetClip.Wave, fallbackDir);
            Assert.NotNull(fallback);
            Assert.Equal(1, PluginPetCustomPets.CachedCount);
            Assert.Equal(fallbackBytes, PluginPetCustomPets.CachedBytes);
            var fallbackForThink = PluginPetCustomPets.Source(PluginPetClip.Think, fallbackDir);
            Assert.NotNull(fallbackForThink);
            Assert.Same(fallback, fallbackForThink);

            // Shrinking the budget trims existing entries; a single entry larger than the budget still loads but is not retained.
            PluginPetCustomPets.CacheBudgetBytes = waveBytes - 1;
            Assert.Equal(0, PluginPetCustomPets.CachedCount);
            Assert.Equal(0L, PluginPetCustomPets.CachedBytes);
            var oversizedForBudget = PluginPetCustomPets.Source(PluginPetClip.Drag, dragDir);
            Assert.NotNull(oversizedForBudget);
            Assert.Equal(0, PluginPetCustomPets.CachedCount);
            Assert.Equal(0L, PluginPetCustomPets.CachedBytes);
            Assert.True(PluginPetCustomPets.CachedBytes <= PluginPetCustomPets.CacheBudgetBytes);

            PluginPetCustomPets.CacheBudgetBytes = happyBytes + dragBytes;
            Assert.NotNull(PluginPetCustomPets.Source(PluginPetClip.Wave, waveDir));
            Assert.NotNull(PluginPetCustomPets.Source(PluginPetClip.Happy, happyDir));
            Assert.NotNull(PluginPetCustomPets.Source(PluginPetClip.Drag, dragDir));
            Assert.Equal(2, PluginPetCustomPets.CachedCount);
            Assert.Equal(happyBytes + dragBytes, PluginPetCustomPets.CachedBytes);
            Assert.True(PluginPetCustomPets.CachedBytes <= PluginPetCustomPets.CacheBudgetBytes);

            PluginPetCustomPets.ClearCache();
            Assert.Equal(0, PluginPetCustomPets.CachedCount);
            Assert.Equal(0L, PluginPetCustomPets.CachedBytes);

            // After clearing, the same valid file decodes into a fresh source instance.
            var reloadedWave = PluginPetCustomPets.Source(PluginPetClip.Wave, waveDir);
            Assert.NotNull(reloadedWave);
            Assert.NotSame(wave, reloadedWave);
            Assert.Equal(1, PluginPetCustomPets.CachedCount);
        }
        finally
        {
            PluginPetCustomPets.CacheBudgetBytes = originalBudget;
            PluginPetCustomPets.ClearCache();
            TryDelete(root);
        }
    }

    [Fact]
    public void CustomPets_Source_ReturnsNullForMissingCorruptEmptyOrOversizeFiles()
    {
        string root = CreateTempRoot("pet-invalid");
        long originalBudget = PluginPetCustomPets.CacheBudgetBytes;
        PluginPetCustomPets.ClearCache();
        try
        {
            string corruptDir = Path.Combine(root, "corrupt");
            string zeroDir = Path.Combine(root, "zero");
            string oversizeDir = Path.Combine(root, "oversize");
            string emptyDir = Path.Combine(root, "empty");
            Directory.CreateDirectory(corruptDir);
            Directory.CreateDirectory(zeroDir);
            Directory.CreateDirectory(oversizeDir);
            Directory.CreateDirectory(emptyDir);
            File.WriteAllBytes(Path.Combine(corruptDir, "wave.webp"), new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
            File.WriteAllBytes(Path.Combine(zeroDir, "wave.webp"), Array.Empty<byte>());
            string oversizePath = Path.Combine(oversizeDir, "wave.webp");
            using (var stream = new FileStream(oversizePath, FileMode.Create, FileAccess.Write, FileShare.None))
                stream.SetLength(PluginPetCustomPets.MaxFileBytes + 1);

            Assert.Null(PluginPetCustomPets.Source(PluginPetClip.Wave, corruptDir));
            Assert.Null(PluginPetCustomPets.Source(PluginPetClip.Wave, zeroDir));
            Assert.Null(PluginPetCustomPets.Source(PluginPetClip.Wave, oversizeDir));
            Assert.Null(PluginPetCustomPets.Source(PluginPetClip.Wave, emptyDir));
            Assert.Null(PluginPetCustomPets.Source(PluginPetClip.Wave, string.Empty));
            Assert.Null(PluginPetCustomPets.Source(PluginPetClip.Wave, Path.Combine(root, "missing")));
            Assert.Equal(0, PluginPetCustomPets.CachedCount);
            Assert.Equal(0L, PluginPetCustomPets.CachedBytes);
        }
        finally
        {
            PluginPetCustomPets.CacheBudgetBytes = originalBudget;
            PluginPetCustomPets.ClearCache();
            TryDelete(root);
        }
    }
}
