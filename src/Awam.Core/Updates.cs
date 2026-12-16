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
    public bool AutoUpdate { get; set; } = true;
    public bool AllowPrerelease { get; set; } = true;

    UserPreferences(string path) => FilePath = path;

    public static UserPreferences Load(string? path = null)
    {
        path ??= DefaultPath();
        var prefs = new UserPreferences(path);
        try
        {
            if (File.Exists(path))
            {
                foreach (string raw in File.ReadAllLines(path))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = raw[..eq].Trim();
                    string value = raw[(eq + 1)..].Trim();
                    switch (key)
                    {
                        case "language" when Localizer.TryParseLanguage(value, out var lang): prefs.Language = lang; break;
                        case "light" when bool.TryParse(value, out var light): prefs.IsLight = light; break;
                        case "reduceMotion" when bool.TryParse(value, out var reduce): prefs.ReduceMotion = reduce; break;
                        case "autoUpdate" when bool.TryParse(value, out var auto): prefs.AutoUpdate = auto; break;
                        case "allowPrerelease" when bool.TryParse(value, out var pre): prefs.AllowPrerelease = pre; break;
                    }
                }
            }
        }
        catch
        {
            // Corrupt/unreadable preferences fall back to defaults.
        }
        return prefs;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath,
            [
                "language=" + (Language == AppLanguage.English ? "en" : Language == AppLanguage.Korean ? "ko" : "zh"),
                "light=" + (IsLight ? "true" : "false"),
                "reduceMotion=" + (ReduceMotion ? "true" : "false"),
                "autoUpdate=" + (AutoUpdate ? "true" : "false"),
                "allowPrerelease=" + (AllowPrerelease ? "true" : "false"),
            ]);
        }
        catch
        {
            // Preferences are optional; ignore I/O failures.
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
    long AssetSize)
{
    public string CleanVersion => Tag.TrimStart('v', 'V');
}

public sealed record UpdateCheckResult(bool Success, UpdateRelease? Release, bool UpToDate, string? Error);

public static class UpdateService
{
    public const string RepoOwner = "mrsealhh";
    public const string RepoName = "awam";
    public const string RepoUrl = "https://github.com/mrsealhh/awam";
    public const string DefaultReleasesApi = "https://api.github.com/repos/mrsealhh/awam/releases?per_page=10";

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
        CancellationToken cancellationToken = default)
    {
        return CheckCoreAsync();
        async Task<UpdateCheckResult> CheckCoreAsync()
        {
            try
            {
                fetchText ??= DefaultFetchTextAsync;
                string json = await fetchText(apiUrl ?? DefaultReleasesApi, cancellationToken).ConfigureAwait(false);
                var release = ParseLatestRelease(json, allowPrerelease);
                if (release is null)
                    return new UpdateCheckResult(true, null, true, null);
                bool newer = CompareVersions(release.Tag, currentVersion) > 0;
                return new UpdateCheckResult(true, newer ? release : null, !newer, null);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UriFormatException or FormatException or Win32Exception or TaskCanceledException)
            {
                return new UpdateCheckResult(false, null, false, ex.Message);
            }
        }
    }

    public static UpdateRelease? ParseLatestRelease(string json, bool allowPrerelease)
    {
        var parser = new MiniJsonReader(json);
        var releases = parser.ReadReleases(allowPrerelease);
        UpdateRelease? best = null;
        foreach (var release in releases)
            if (best is null || CompareVersions(release.Tag, best.Tag) > 0) best = release;
        return best;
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
        string safeTag = release.Tag.Length > 0 ? release.Tag : "latest";
        foreach (char c in Path.GetInvalidFileNameChars()) safeTag = safeTag.Replace(c, '_');
        string target = Path.Combine(targetDirectory, "Awam-" + safeTag + ".exe");
        downloader ??= DefaultDownloadAsync;
        return await downloader(release.AssetUrl, target, progress, cancellationToken).ConfigureAwait(false);
    }

    static async Task<string> DefaultFetchTextAsync(string url, CancellationToken ct)
    {
        byte[] data = await Task.Run(() => WinHttp.Get(url, assetSize: 0, progress: null, outputPath: null, ct), ct).ConfigureAwait(false);
        return Encoding.UTF8.GetString(data);
    }

    static async Task<string> DefaultDownloadAsync(string url, string targetPath, IProgress<double>? progress, CancellationToken ct)
    {
        await Task.Run(() => WinHttp.Get(url, assetSize: 0, progress: progress, outputPath: targetPath, ct), ct).ConfigureAwait(false);
        return targetPath;
    }

    static class WinHttp
    {
        const uint AccessAutomaticProxy = 4;
        const uint AccessDefaultProxy = 0;
        const uint FlagSecure = 0x00800000;
        const uint FlagNumber = 0x20000000;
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
                        string headers = "Accept: application/vnd.github+json\r\nUser-Agent: Awam-Updater/1.0\r\n";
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
                        using var memory = outputPath is null ? new MemoryStream(256 * 1024) : null;
                        using var file = outputPath is null ? null : new FileStream(outputPath + ".download", FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: false);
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
                        if (File.Exists(outputPath)) File.Delete(outputPath);
                        File.Move(outputPath + ".download", outputPath);
                        progress?.Report(100);
                        return [];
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
            string? assetUrl = null, assetName = null;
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
                        case "assets": ReadAssets(ref assetUrl, ref assetName, ref assetSize); break;
                        default: SkipValue(); break;
                    }
                    SkipWs();
                    if (Consume(',')) continue;
                    Consume('}');
                    break;
                }
            }
            if (draft || (prerelease && !allowPrerelease) || string.IsNullOrEmpty(tag)) return null;
            return new UpdateRelease(tag, name, body, html, published, assetUrl, assetName, assetSize);
        }

        void ReadAssets(ref string? assetUrl, ref string? assetName, ref long assetSize)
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
                    string name = "", url = "";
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
                                default: SkipValue(); break;
                            }
                            SkipWs();
                            if (Consume(',')) continue;
                            Consume('}');
                            break;
                        }
                    }
                    if (assetName is null && name.Equals("Awam.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        assetName = name;
                        assetUrl = url;
                        assetSize = size;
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
