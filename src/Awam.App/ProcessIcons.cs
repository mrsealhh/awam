using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI;
using AwAUI.Graphics;
using AwAUI.Svg;
using AwAUI.UI;

namespace Awam.App;

/// <summary>
/// Resolves process icons the way Argus does: executable path -> cached real icon, resolved on a low-priority
/// background worker so shell metadata lookups never block sampling or UI frames. Live rows for every category
/// use the real exe icon (deduplicated by path); demo rows and protected/inaccessible executables fall back to
/// curated semantic vector glyphs, never filename initials.
/// </summary>
public static class ProcessIcons
{
    const uint ShgfiIcon = 0x100;
    const uint ShgfiLargeIcon = 0;
    const uint DiNormal = 0x0003;
    const int IconSize = 32;
    const uint CoInitApartmentThreaded = 0x2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ShFileInfo
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfoHeader
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfoW(string pszPath, uint dwFileAttributes, out ShFileInfo psfi, uint cbFileInfo, uint uFlags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHDefExtractIconW(string pszIconFile, int iIndex, uint uFlags, out IntPtr phiconLarge, IntPtr phiconSmall, uint nIconSize);

    [DllImport("ole32.dll")]
    static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr hIcon, int cx, int cy, uint istepIfAniCur, IntPtr hbrFlickerFreeDraw, uint diFlags);

    [DllImport("user32.dll")]
    static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfoHeader pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

    readonly record struct IconRequest(int Pid, long CreateTime);

    // Each cached image retains a 32x32 RGBA bitmap (~4 KB) plus its ImageSource wrapper. A typical
    // 500-1000 process session resolves far fewer than 256 distinct executable paths, so this keeps
    // plenty of headroom while bounding retained pixel memory to about 1 MB instead of 1.5+ MB.
    internal const int MaxPathEntries = 4096;
    internal const int MaxImageEntries = 256;
    static readonly ConcurrentDictionary<(int Pid, long CreateTime), string> s_paths = new();
    static readonly ConcurrentDictionary<string, ImageSource?> s_images = new(StringComparer.OrdinalIgnoreCase);
    static readonly ConcurrentDictionary<(int Pid, long CreateTime), byte> s_pending = new();
    static readonly ConcurrentQueue<(int Pid, long CreateTime)> s_pathOrder = new();
    static readonly ConcurrentQueue<string> s_imageOrder = new();
    static readonly ConcurrentQueue<IconRequest> s_queue = new();
    static readonly SemaphoreSlim s_signal = new(0);
    static Action? s_onResolved;
    static int s_workerStarted;

    /// <summary>Invoked (from the icon worker) after one or more live icons became available; the store coalesces a UI refresh.</summary>
    public static Action? OnResolved
    {
        get => Volatile.Read(ref s_onResolved);
        set => Volatile.Write(ref s_onResolved, value);
    }

    /// <summary>Diagnostics/test hooks for the bounded icon caches; never triggers shell extraction.</summary>
    internal static int CachedPathCount => s_paths.Count;
    internal static int CachedImageCount => s_images.Count;
    internal static int PendingIconCount => s_pending.Count;

    public static Node Node(ProcessInfo process, bool demo, int box = 23, int glyph = 12)
    {
        if (!demo && TryGetLiveImage(process, out var source))
        {
            return new Div
            {
                Class = (ClassValue)"app-icon image",
                Style = $"width:{box}px;height:{box}px;",
                Children =
                [
                    new Image { Source = source, Width = box, Height = box, Alt = process.FriendlyName },
                ],
            };
        }
        var (icon, colorClass) = Fallback(process.Meta.ExeName);
        return new Div
        {
            Class = (ClassValue)("app-icon glyph " + colorClass),
            Style = $"width:{box}px;height:{box}px;",
            Children = [new Icon(icon) { Size = glyph + "px" }],
        };
    }

    /// <summary>Loads/caches an arbitrary executable or shortcut icon. Safe to call from a background task.</summary>
    public static void PreloadImage(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        if (s_images.ContainsKey(path)) return;
        ImageSource? image = ExtractImage(path);
        s_images[path] = image;
        s_imageOrder.Enqueue(path);
        while (s_images.Count > MaxImageEntries && s_imageOrder.TryDequeue(out string? oldPath))
        {
            if (!string.Equals(oldPath, path, StringComparison.OrdinalIgnoreCase))
                s_images.TryRemove(oldPath, out _);
        }
    }

    /// <summary>Renders a cached path icon if available, otherwise a semantic fallback glyph.</summary>
    public static Node IconForPath(string? path, string fallbackName, int box = 22, int glyph = 12)
    {
        if (!string.IsNullOrWhiteSpace(path) && s_images.TryGetValue(path, out var image) && image is not null)
        {
            return new Div
            {
                Class = (ClassValue)"app-icon image",
                Style = $"width:{box}px;height:{box}px;",
                Children = [new Image { Source = image, Width = box, Height = box, Alt = fallbackName }],
            };
        }
        var (icon, colorClass) = Fallback(string.IsNullOrWhiteSpace(fallbackName) ? "unknown" : fallbackName);
        return new Div
        {
            Class = (ClassValue)("app-icon glyph " + colorClass),
            Style = $"width:{box}px;height:{box}px;",
            Children = [new Icon(icon) { Size = glyph + "px" }],
        };
    }

    /// <summary>Returns the cached real icon for a process, or schedules background resolution and returns false.</summary>
    public static bool TryGetLiveImage(ProcessInfo process, out ImageSource source)
    {
        source = null!;
        var key = (process.Pid, process.CreateTime100ns);
        if (!s_paths.TryGetValue(key, out string? path))
        {
            RequestIcon(key);
            return false;
        }
        if (string.IsNullOrEmpty(path)) return false;
        if (s_images.TryGetValue(path, out var image) && image is not null)
        {
            source = image;
            return true;
        }
        return false;
    }

    static void RequestIcon((int Pid, long CreateTime) key)
    {
        if (s_paths.ContainsKey(key)) return;
        if (!s_pending.TryAdd(key, 0)) return;
        s_queue.Enqueue(new IconRequest(key.Pid, key.CreateTime));
        if (Interlocked.CompareExchange(ref s_workerStarted, 1, 0) == 0)
        {
            var thread = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = "Awam.ProcessIcons",
                Priority = ThreadPriority.BelowNormal,
            };
            thread.Start();
        }
        s_signal.Release();
    }

    static void WorkerLoop()
    {
        if (OperatingSystem.IsWindows()) try { CoInitializeEx(IntPtr.Zero, CoInitApartmentThreaded); } catch { }
        while (true)
        {
            s_signal.Wait();
            bool notify = false;
            while (s_queue.TryDequeue(out var request))
            {
                var key = (request.Pid, request.CreateTime);
                try
                {
                    string path = ProcessActions.TryGetPath(request.Pid) ?? string.Empty;
                    ImageSource? image = null;
                    if (path.Length > 0 && !s_images.TryGetValue(path, out image))
                    {
                        image = ExtractImage(path);
                        s_images[path] = image;
                        s_imageOrder.Enqueue(path);
                        while (s_images.Count > MaxImageEntries && s_imageOrder.TryDequeue(out string? oldPath))
                        {
                            if (!string.Equals(oldPath, path, StringComparison.OrdinalIgnoreCase))
                                s_images.TryRemove(oldPath, out _);
                        }
                    }
                    if (string.IsNullOrEmpty(path)) image = null;
                    s_paths[key] = path;
                    s_pathOrder.Enqueue(key);
                    while (s_paths.Count > MaxPathEntries && s_pathOrder.TryDequeue(out var oldKey))
                    {
                        if (oldKey != key) s_paths.TryRemove(oldKey, out _);
                    }
                    if (image is not null) notify = true;
                }
                catch
                {
                    s_paths[key] = string.Empty;
                    s_pathOrder.Enqueue(key);
                }
                finally
                {
                    s_pending.TryRemove(key, out _);
                }
            }
            if (notify)
            {
                try { OnResolved?.Invoke(); } catch { }
            }
        }
    }

    [DllImport("awam")]
    static extern unsafe int aw_icon([MarshalAs(UnmanagedType.LPUTF8Str)] string path, byte* bytes, int size);

    static unsafe ImageSource? ExtractImage(string path)
    {
        if (OperatingSystem.IsMacOS())
        {
            var pixels = new byte[IconSize * IconSize * 4];
            fixed (byte* buffer = pixels) if (aw_icon(path, buffer, IconSize) == 0) return null;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int alpha = pixels[i + 3];
                if (alpha is 0 or 255) continue;
                for (int c = 0; c < 3; c++) pixels[i + c] = (byte)Math.Min(255, pixels[i + c] * 255 / alpha);
            }
            return ImageSource.FromBitmap(Bitmap.FromRgbaUnpremultiplied(pixels, new PixelSize(IconSize, IconSize)));
        }
        try
        {
            IntPtr hIcon = IntPtr.Zero;
            var info = new ShFileInfo();
            IntPtr result = SHGetFileInfoW(path, 0, out info, (uint)Marshal.SizeOf<ShFileInfo>(), ShgfiIcon | ShgfiLargeIcon);
            if (result != IntPtr.Zero && info.hIcon != IntPtr.Zero)
            {
                hIcon = info.hIcon;
            }
            else
            {
                int hr = SHDefExtractIconW(path, 0, 0, out hIcon, IntPtr.Zero, IconSize);
                if (hr != 0 || hIcon == IntPtr.Zero) return null;
            }
            try { return IconToImageSource(hIcon); }
            finally { DestroyIcon(hIcon); }
        }
        catch
        {
            return null;
        }
    }

    static unsafe ImageSource? IconToImageSource(IntPtr icon)
    {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) return null;
        IntPtr memDc = CreateCompatibleDC(screenDc);
        if (memDc == IntPtr.Zero) { ReleaseDC(IntPtr.Zero, screenDc); return null; }
        IntPtr dib = IntPtr.Zero;
        IntPtr old = IntPtr.Zero;
        try
        {
            var header = new BitmapInfoHeader
            {
                biSize = (uint)sizeof(BitmapInfoHeader),
                biWidth = IconSize,
                biHeight = -IconSize,
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0,
            };
            dib = CreateDIBSection(memDc, ref header, 0, out IntPtr bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero || bits == IntPtr.Zero) return null;
            old = SelectObject(memDc, dib);
            byte* clear = stackalloc byte[IconSize * IconSize * 4];
            new Span<byte>(clear, IconSize * IconSize * 4).Clear();
            Buffer.MemoryCopy(clear, (void*)bits, IconSize * IconSize * 4, IconSize * IconSize * 4);
            DrawIconEx(memDc, 0, 0, icon, IconSize, IconSize, 0, IntPtr.Zero, DiNormal);

            byte[] bgra = new byte[IconSize * IconSize * 4];
            Marshal.Copy(bits, bgra, 0, bgra.Length);
            bool hasAlpha = false;
            for (int i = 3; i < bgra.Length; i += 4)
                if (bgra[i] != 0) { hasAlpha = true; break; }
            byte[] rgba = new byte[bgra.Length];
            for (int i = 0; i < bgra.Length; i += 4)
            {
                rgba[i] = bgra[i + 2];
                rgba[i + 1] = bgra[i + 1];
                rgba[i + 2] = bgra[i];
                rgba[i + 3] = hasAlpha ? bgra[i + 3] : (byte)255;
            }
            var bitmap = Bitmap.FromRgbaUnpremultiplied(rgba, new PixelSize(IconSize, IconSize));
            return ImageSource.FromBitmap(bitmap);
        }
        finally
        {
            if (old != IntPtr.Zero) SelectObject(memDc, old);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    public static (SvgDocument Icon, string ColorClass) Fallback(string exeName)
    {
        string n = exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exeName[..^4] : exeName;
        return n.ToLowerInvariant() switch
        {
            "msedge" or "chrome" or "firefox" or "brave" or "opera" or "iexplore" => (UiIcons.Globe, "blue"),
            "explorer" or "files" or "nautilus" => (UiIcons.Folder, "orange"),
            "code" or "code - insiders" or "cursor" or "devenv" or "idea64" or "pycharm64" or "rider64" => (UiIcons.Code, "blue"),
            "windowsterminal" or "pwsh" or "powershell" or "cmd" or "conhost" or "openconsole" or "wt" or "bash" or "wsl" => (UiIcons.Terminal, "slate"),
            "teams" or "ms-teams" or "wechat" or "weixin" or "qq" or "dingtalk" or "feishu" or "slack" or "discord" => (UiIcons.Chat, "green"),
            "spotify" or "music" or "cloudmusic" or "qqmusic" => (UiIcons.Play, "green"),
            "steam" or "game" => (UiIcons.Play, "purple"),
            "mspaint" or "paint" or "photoshop" or "figma" => (UiIcons.Palette, "pink"),
            "notepad" or "notepad++" or "wordpad" => (UiIcons.Note, "amber"),
            "taskmgr" or "perfmon" => (UiIcons.Activity, "teal"),
            "system" or "registry" or "memcompression" or "secure system" or "idle" => (UiIcons.Settings, "slate"),
            "svchost" or "services" or "lsass" or "csrss" or "smss" or "wininit" or "winlogon" or "dwm" => (UiIcons.Server, "purple"),
            "msmpeng" or "securityhealthservice" => (UiIcons.Server, "teal"),
            _ => (UiIcons.AppWindow, ColorFromName(n)),
        };
    }

    static string ColorFromName(string name)
    {
        int hash = 0;
        for (int i = 0; i < name.Length; i++) hash = unchecked(hash * 31 + char.ToUpperInvariant(name[i]));
        return ((hash & 0x7fffffff) % 6) switch
        {
            0 => "blue",
            1 => "purple",
            2 => "green",
            3 => "orange",
            4 => "pink",
            _ => "slate",
        };
    }
}
