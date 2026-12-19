using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AwAUI.Imaging;
using AwAUI.UI;

namespace Awam.App;

/// <summary>
/// Local custom pet appearance import. Users can provide a single transparent animated WebP/GIF/PNG
/// (used for every state) or a folder with per-state clips named idle/walk/float/wave/happy/drag/think.
/// Imported files are copied into %LOCALAPPDATA%\Awam\pets\custom and loaded through AwAUI's
/// native animated-image decoder; the default embedded animations remain the fallback.
/// </summary>
public static class PluginPetCustomPets
{
    public const int MaxFileBytes = 24 * 1024 * 1024;
    internal const long DefaultCacheBudgetBytes = 32L * 1024 * 1024;
    const int MaxCachedEntries = 28;
    static readonly string[] AllowedExtensions = [".webp", ".gif", ".png", ".jpg", ".jpeg"];
    static readonly object Gate = new();
    static readonly Dictionary<string, CacheEntry> Cache = new(StringComparer.Ordinal);
    static readonly LinkedList<CacheEntry> s_recency = new();
    static long s_cacheBudgetBytes = DefaultCacheBudgetBytes;
    static long s_cachedBytes;

    sealed class CacheEntry
    {
        public required string Key { get; init; }
        public required ImageSource Source { get; init; }
        public required long Bytes { get; init; }
        public LinkedListNode<CacheEntry>? Node { get; set; }
    }

    /// <summary>Encoded-byte budget for cached decoded custom pet sources; evicts least-recently-used entries to stay within it.</summary>
    internal static long CacheBudgetBytes
    {
        get
        {
            lock (Gate) return s_cacheBudgetBytes;
        }
        set
        {
            lock (Gate)
            {
                s_cacheBudgetBytes = Math.Max(0, value);
                TrimToBudgetLocked();
            }
        }
    }

    internal static int CachedCount
    {
        get
        {
            lock (Gate) return Cache.Count;
        }
    }

    internal static long CachedBytes
    {
        get
        {
            lock (Gate) return s_cachedBytes;
        }
    }

    /// <summary>Drops every cached custom pet source so decoded frames can be collected immediately.</summary>
    public static void ClearCache()
    {
        lock (Gate) ClearCacheLocked();
    }

    static void ClearCacheLocked()
    {
        Cache.Clear();
        s_recency.Clear();
        s_cachedBytes = 0;
    }

    static void TrimToBudgetLocked(long incomingBytes = 0, bool reserveEntry = false)
    {
        while (s_recency.Last is { } oldest &&
               (s_cachedBytes + incomingBytes > s_cacheBudgetBytes ||
                Cache.Count + (reserveEntry ? 1 : 0) > MaxCachedEntries))
        {
            RemoveLocked(oldest.Value);
        }
    }

    static void RemoveLocked(CacheEntry entry)
    {
        if (entry.Node is { } node) s_recency.Remove(node);
        entry.Node = null;
        if (Cache.Remove(entry.Key)) s_cachedBytes -= entry.Bytes;
    }

    static void TouchLocked(CacheEntry entry)
    {
        if (entry.Node is null || entry.Node == s_recency.First) return;
        s_recency.Remove(entry.Node);
        s_recency.AddFirst(entry.Node);
    }

    static void StoreLocked(string key, ImageSource source, long bytes)
    {
        if (Cache.TryGetValue(key, out var existing))
        {
            TouchLocked(existing);
            return;
        }
        TrimToBudgetLocked(bytes, reserveEntry: true);
        if (bytes > s_cacheBudgetBytes || Cache.Count >= MaxCachedEntries) return;
        var entry = new CacheEntry { Key = key, Source = source, Bytes = bytes };
        entry.Node = s_recency.AddFirst(entry);
        Cache[key] = entry;
        s_cachedBytes += bytes;
    }

    public static string RootDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Awam", "pets", "custom");

    public const string AiPrompt =
        "请为我制作一套 Awam 任务管理器桌面宠物自定义形象动画素材。\n" +
        "角色可以是蓝色大肥鱼或任意原创形象（必须是你原创或已获授权、可商用的角色，不要使用未授权版权形象）。\n\n" +
        "【方案一：单个动画文件（推荐，最简单）】\n" +
        "导出 1 个透明背景的动画 WebP 或 GIF：\n" +
        "- 尺寸：推荐 220×208 像素（或同比例 440×416）；角色居中、脚底对齐画布底部，四周留少量透明边距；\n" +
        "- 背景必须透明（alpha 通道），不要带纯色底、黑底、白底、矩形卡片、边框、水印或字幕；\n" +
        "- 循环播放；动作自然流畅，2~4 秒一个循环；\n" +
        "- 文件不超过 24MB。\n" +
        "这个单文件会被用于桌宠的待机、移动、点击、拖拽等所有状态。\n\n" +
        "【方案二：分状态动画文件（进阶）】\n" +
        "如果希望不同状态播放不同动画，请生成以下命名的一组文件（.webp/.gif/.png 均可，透明背景，统一 220×208）：\n" +
        "- idle.webp：待机（呼吸、眨眼、轻微摆动，循环 2~4 秒）\n" +
        "- walk.webp：侧向行走/小跑循环（角色朝左；向右移动时程序自动水平镜像，1~2 秒循环）\n" +
        "- float.webp：正面漂浮/原地踏步（循环 1~3 秒）\n" +
        "- wave.webp：点击回应（挥手/笑脸/元气回应，一次性播放 1~2 秒）\n" +
        "- happy.webp：开心/打闹（蹦跳、爱心、庆祝，一次性播放 1.5~2.5 秒）\n" +
        "- drag.webp：被拖拽悬空反馈（手脚晃动/飘浮，循环 1~2 秒）\n" +
        "- think.webp：思考/分析中（托腮、问号、思考气泡，循环 2~4 秒）\n" +
        "把这一组文件放在同一文件夹，导入时选择其中任意一个文件，Awam 会自动读取同目录下同名的全部状态动画；缺失的状态会回退到 custom.webp（即你选择的文件）或默认内置动画。\n\n" +
        "【制作提示】\n" +
        "1. 保持角色在同一画布中位置稳定（水平居中、脚底基线固定），避免帧间大小跳动；\n" +
        "2. 循环动画首尾动作要顺滑衔接，不要突然跳帧；\n" +
        "3. 如果你只有视频生成工具：先输出纯色绿幕/黑底 MP4/WebM，再用 ffmpeg 抠底并导出透明 WebP/GIF；\n" +
        "4. 最终在 Awam 配件页点击「导入自定义桌宠…」选择文件即可，无需修改程序。";

    public static bool TryImport(string sourcePath, out string importedDirectory, out string error, string? rootOverride = null)
    {
        importedDirectory = string.Empty;
        error = string.Empty;
        string tempDir = string.Empty;
        try
        {
            string full = Path.GetFullPath(sourcePath);
            if (!File.Exists(full)) { error = "找不到所选文件。"; return false; }
            string ext = Path.GetExtension(full).ToLowerInvariant();
            if (!IsAllowedExtension(ext)) { error = "仅支持 .webp、.gif、.png、.jpg、.jpeg 图片文件。"; return false; }
            if (!ValidateFile(full, out error)) return false;

            string sourceDir = Path.GetDirectoryName(full) ?? ".";
            string root = rootOverride ?? RootDirectory;
            string parentDir = Path.GetDirectoryName(root) ?? root;
            Directory.CreateDirectory(parentDir);
            tempDir = Path.Combine(parentDir, "import-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            File.Copy(full, Path.Combine(tempDir, "custom" + ext), overwrite: true);
            File.WriteAllText(Path.Combine(tempDir, "name.txt"), Path.GetFileName(full), Encoding.UTF8);

            foreach (var clip in PluginPetAnims.All)
            {
                string stem = PluginPetAnims.FileStem(clip);
                foreach (string allowedExt in AllowedExtensions)
                {
                    string candidate = Path.Combine(sourceDir, stem + allowedExt);
                    if (!File.Exists(candidate)) continue;
                    if (!ValidateFile(candidate, out _)) continue;
                    string dest = Path.Combine(tempDir, stem + allowedExt);
                    if (!string.Equals(Path.GetFullPath(candidate), Path.GetFullPath(Path.Combine(sourceDir, Path.GetFileName(full))), StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(dest, Path.Combine(tempDir, "custom" + ext), StringComparison.OrdinalIgnoreCase))
                    {
                        File.Copy(candidate, dest, overwrite: true);
                    }
                    break;
                }
            }

            ClearCache();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            Directory.Move(tempDir, root);
            tempDir = string.Empty;
            importedDirectory = root;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            if (tempDir.Length > 0)
            {
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }
    }

    public static void DeleteSaved(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return;
        try
        {
            string full = Path.GetFullPath(directory);
            string root = Path.GetFullPath(RootDirectory);
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase) && Directory.Exists(root))
                Directory.Delete(root, recursive: true);
            ClearCache();
        }
        catch { }
    }

    public static string? DisplayName(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return null;
        try
        {
            string namePath = Path.Combine(directory, "name.txt");
            if (File.Exists(namePath))
            {
                string name = File.ReadAllText(namePath, Encoding.UTF8).Trim();
                if (name.Length > 0) return name;
            }
        }
        catch { }
        return "custom";
    }

    public static ImageSource? Source(PluginPetClip clip, string? customDirectory)
    {
        if (string.IsNullOrWhiteSpace(customDirectory) || !Directory.Exists(customDirectory)) return null;
        string stem = PluginPetAnims.FileStem(clip);
        string? path = null;
        foreach (string ext in AllowedExtensions)
        {
            string candidate = Path.Combine(customDirectory, stem + ext);
            if (File.Exists(candidate)) { path = candidate; break; }
        }
        if (path is null)
        {
            foreach (string ext in AllowedExtensions)
            {
                string candidate = Path.Combine(customDirectory, "custom" + ext);
                if (File.Exists(candidate)) { path = candidate; break; }
            }
        }
        if (path is null) return null;
        try
        {
            var info = new FileInfo(path);
            string key = $"awam-pet-custom:{info.FullName}:{info.LastWriteTimeUtc.Ticks}:{info.Length}";
            lock (Gate)
            {
                if (Cache.TryGetValue(key, out var cached))
                {
                    TouchLocked(cached);
                    return cached.Source;
                }
            }
            if (info.Length <= 0 || info.Length > MaxFileBytes) return null;
            byte[] bytes = File.ReadAllBytes(path);
            if (!IsValidImageBytes(bytes)) return null;
            var source = ImageSource.FromBytes(bytes, key);
            lock (Gate)
            {
                if (Cache.TryGetValue(key, out var existing))
                {
                    TouchLocked(existing);
                    return existing.Source;
                }
                StoreLocked(key, source, bytes.Length);
            }
            return source;
        }
        catch
        {
            return null;
        }
    }

    static bool IsValidImageBytes(byte[] bytes)
    {
        try
        {
            if (bytes.Length <= 0 || bytes.Length > MaxFileBytes) return false;
            var animation = ImageDecoder.DecodeAnimation(bytes);
            if (animation.FrameCount < 1) return false;
            int w = animation.Size.Width, h = animation.Size.Height;
            return w >= 8 && h >= 8 && w <= 2048 && h <= 2048;
        }
        catch
        {
            return false;
        }
    }

    static bool ValidateFile(string path, out string error)
    {
        error = string.Empty;
        try
        {
            var info = new FileInfo(path);
            if (info.Length <= 0) { error = "文件为空。"; return false; }
            if (info.Length > MaxFileBytes) { error = "文件超过 24MB 限制。"; return false; }
            byte[] bytes = File.ReadAllBytes(path);
            var animation = ImageDecoder.DecodeAnimation(bytes);
            if (animation.FrameCount < 1) { error = "无法读取动画帧。"; return false; }
            int w = animation.Size.Width, h = animation.Size.Height;
            if (w < 8 || h < 8 || w > 2048 || h > 2048) { error = "图片尺寸需在 8~2048 像素之间。"; return false; }
            return true;
        }
        catch (Exception ex)
        {
            error = "图片格式无效或不支持：" + ex.Message;
            return false;
        }
    }

    static bool IsAllowedExtension(string ext) => Array.IndexOf(AllowedExtensions, ext) >= 0;
}
