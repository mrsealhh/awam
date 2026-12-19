using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Awam.Core;

/// <summary>AI provider settings for the optional desktop-pet plugin (OpenAI-compatible Chat Completions).</summary>
public sealed record PluginAiConfig(string Endpoint, string ApiKey, string Model)
{
    public const string DefaultEndpoint = "https://api.openai.com/v1/chat/completions";
    public const string DefaultModel = "gpt-4o-mini";
    public const double DefaultCpuThreshold = 85;
    public const double DefaultMemoryThreshold = 90;
    public const int DefaultCooldownSeconds = 120;
    public const double DefaultBackgroundOpacity = 0.7;

    public static PluginAiConfig Normalize(string? endpoint, string? apiKey, string? model) =>
        new(NormalizeEndpoint(endpoint), CleanLine(apiKey), CleanLine(model));

    static string NormalizeEndpoint(string? endpoint)
    {
        string cleaned = CleanLine(endpoint);
        if (cleaned.Length == 0) return cleaned;
        if (!Uri.TryCreate(cleaned, UriKind.Absolute, out var uri)) return cleaned;
        if (uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return cleaned;
        if (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
            return IsAllowedPlainHttpEndpoint(uri) ? cleaned : DefaultEndpoint;
        // Keep other/malformed schemes intact so TryValidate can reject them instead of silently switching endpoints.
        return cleaned;
    }

    /// <summary>Plain HTTP is allowed only for the exact local hosts used by local model gateways (e.g. Ollama).</summary>
    public static bool IsAllowedPlainHttpEndpoint(Uri uri)
    {
        if (!uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)) return false;
        string host = uri.Host;
        if (host.Length >= 2 && host[0] == '[' && host[^1] == ']') host = host[1..^1];
        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.Equals("127.0.0.1", StringComparison.Ordinal)
            || host.Equals("::1", StringComparison.Ordinal);
    }

    public static bool TryValidateEndpoint(string? endpoint, out string? error)
    {
        string cleaned = CleanLine(endpoint);
        if (cleaned.Length == 0)
        {
            error = Localizer.T("请填写 AI 接口地址。");
            return false;
        }
        if (!Uri.TryCreate(cleaned, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            error = Localizer.T("AI 接口地址必须是 http 或 https 的完整 URL。");
            return false;
        }
        if (uri.Scheme == Uri.UriSchemeHttp && !IsAllowedPlainHttpEndpoint(uri))
        {
            error = Localizer.T("AI 接口地址：非本机地址必须使用 HTTPS。");
            return false;
        }
        error = null;
        return true;
    }

    static string CleanLine(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var sb = new StringBuilder(value.Length);
        foreach (char c in value)
            if (c != '\r' && c != '\n' && !char.IsControl(c)) sb.Append(c);
        return sb.ToString().Trim();
    }

    public bool TryValidate(out string? error)
    {
        if (!TryValidateEndpoint(Endpoint, out error)) return false;
        if (string.IsNullOrWhiteSpace(Model))
        {
            error = Localizer.T("请填写 AI 模型名称。");
            return false;
        }
        error = null;
        return true;
    }
}

/// <summary>Metrics crossing the configured thresholds at one sample.</summary>
public sealed record PerformanceTrigger(
    double CpuPercent,
    double MemoryPercent,
    double CpuThreshold,
    double MemoryThreshold)
{
    public bool CpuBreached => CpuThreshold > 0 && CpuPercent >= CpuThreshold;
    public bool MemoryBreached => MemoryThreshold > 0 && MemoryPercent >= MemoryThreshold;
}

/// <summary>
/// Edge-triggered threshold latch with cooldown: fires once when a monitored metric reaches its threshold,
/// stays quiet while the same spike persists, re-arms after all metrics recover, and honors the cooldown.
/// </summary>
public sealed class PerformanceThresholdMonitor
{
    bool _latched;
    long _lastTriggerMs = long.MinValue;

    public bool Latched => _latched;

    public PerformanceTrigger? Observe(double cpuPercent, double memoryPercent, double cpuThreshold, double memoryThreshold,
        long nowMs, double cooldownSeconds)
    {
        bool over = (cpuThreshold > 0 && cpuPercent >= cpuThreshold) ||
                    (memoryThreshold > 0 && memoryPercent >= memoryThreshold);
        if (!over)
        {
            _latched = false;
            return null;
        }
        if (_latched) return null;
        long cooldownMs = (long)Math.Max(0, Math.Round(cooldownSeconds * 1000.0));
        if (cooldownMs > 0 && _lastTriggerMs != long.MinValue && nowMs - _lastTriggerMs < cooldownMs)
            return null;
        _latched = true;
        _lastTriggerMs = nowMs;
        return new PerformanceTrigger(cpuPercent, memoryPercent, cpuThreshold, memoryThreshold);
    }

    public void Reset()
    {
        _latched = false;
        _lastTriggerMs = long.MinValue;
    }
}

public sealed record PluginAiResponse(bool Success, string Content, string? Error, string Model)
{
    public static PluginAiResponse Fail(string error, string model) => new(false, string.Empty, error, model);
}

public sealed record PluginAnalysisRecord(
    string Content,
    string TriggerSummary,
    string Model,
    DateTimeOffset Timestamp,
    bool Automatic);

/// <summary>Prompt construction, JSON request/response handling and display helpers for the AI pet plugin.</summary>
public static class PluginAiText
{
    public static string DescribeTrigger(PerformanceTrigger trigger)
    {
        var parts = new List<string>(2);
        if (trigger.CpuBreached)
            parts.Add(Localizer.F("CPU {0}%（阈值 {1}%）", trigger.CpuPercent.ToString("0.#", CultureInfo.InvariantCulture), trigger.CpuThreshold.ToString("0.#", CultureInfo.InvariantCulture)));
        if (trigger.MemoryBreached)
            parts.Add(Localizer.F("内存 {0}%（阈值 {1}%）", trigger.MemoryPercent.ToString("0.#", CultureInfo.InvariantCulture), trigger.MemoryThreshold.ToString("0.#", CultureInfo.InvariantCulture)));
        if (parts.Count == 0)
            return Localizer.T("手动分析");
        return string.Join(Localizer.T("、"), parts);
    }

    public static string Shorten(string? text, int maxChars = 80)
    {
        string clean = (text ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        while (clean.Contains("  ", StringComparison.Ordinal)) clean = clean.Replace("  ", " ", StringComparison.Ordinal);
        if (clean.Length <= maxChars) return clean;
        return clean[..Math.Max(0, maxChars - 1)].TrimEnd() + "…";
    }

    public static string BuildSystemPrompt(AppLanguage language)
    {
        string languageName = Localizer.LanguageName(language);
        return Localizer.F(
            "你是 Awam 应用里的个人任务看板娘桌宠，称呼用户为“主人”。你负责在检测到性能指标超过阈值时静默分析原因，并给出简洁、可执行的建议。" +
            "只根据用户提供的本机快照数据判断，不要编造不存在的进程或数值；优先给出最多 3 条最重要的排查/优化建议，每条 1-2 句话。" +
            "请使用{0}回答。", languageName);
    }

    public static string BuildUserPrompt(MonitorSnapshot snapshot, PerformanceTrigger? trigger, AppLanguage language, DateTimeOffset now, string? apiKey = null)
    {
        var sb = new StringBuilder(720);
        sb.AppendLine(trigger is null
            ? Localizer.T("请分析当前系统性能快照（手动触发）。")
            : Localizer.F("触发原因：{0}。请分析当前系统性能快照并给出优化建议。", DescribeTrigger(trigger)));
        sb.AppendLine(Localizer.F("时间：{0}；数据源：{1}", now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), snapshot.IsDemo ? Localizer.T("演示数据") : Localizer.T("实时系统数据")));
        sb.AppendLine(Localizer.F("总体：CPU {0}%（{1} 逻辑处理器）；内存 {2}%（已用 {3} / 总共 {4}）；GPU {5}；磁盘读 {6} 写 {7}；网络接收 {8} 发送 {9}；进程数 {10}。",
            snapshot.CpuPercent.ToString("0.0", CultureInfo.InvariantCulture),
            snapshot.CpuPerCore.Length > 0 ? snapshot.CpuPerCore.Length.ToString(CultureInfo.InvariantCulture) : "?",
            snapshot.MemoryPercent.ToString("0.0", CultureInfo.InvariantCulture),
            Formatting.Bytes(snapshot.MemoryUsedBytes),
            Formatting.Bytes(snapshot.MemoryTotalBytes),
            snapshot.GpuAvailable ? snapshot.GpuPercent.ToString("0.0", CultureInfo.InvariantCulture) + "%" : Localizer.T("不可用"),
            Formatting.Rate(snapshot.DiskReadBytesPerSec),
            Formatting.Rate(snapshot.DiskWriteBytesPerSec),
            Formatting.Rate(snapshot.NetRecvBytesPerSec),
            Formatting.Rate(snapshot.NetSendBytesPerSec),
            snapshot.TotalProcesses));
        var processes = snapshot.Processes;
        if (processes.Length > 0)
        {
            var top = new List<ProcessInfo>(Math.Min(8, processes.Length));
            for (int i = 0; i < processes.Length; i++)
            {
                var candidate = processes[i];
                if (candidate.Pid <= 4) continue;
                top.Add(candidate);
            }
            top.Sort(static (a, b) =>
            {
                int cmp = b.CpuPercent.CompareTo(a.CpuPercent);
                return cmp != 0 ? cmp : b.EffectivePrivateWorkingSetBytes.CompareTo(a.EffectivePrivateWorkingSetBytes);
            });
            if (top.Count > 8) top.RemoveRange(8, top.Count - 8);
            sb.AppendLine(Localizer.T("CPU/内存占用最高的进程（Top 8）："));
            for (int i = 0; i < top.Count; i++)
            {
                var p = top[i];
                sb.Append("- ").Append(SanitizeProcessLabel(p.FriendlyName)).Append(" [PID ").Append(p.Pid.ToString(CultureInfo.InvariantCulture))
                    .Append("] CPU ").Append(p.CpuPercent.ToString("0.0", CultureInfo.InvariantCulture)).Append("% · ")
                    .Append(Localizer.T("内存")).Append(' ').Append(Formatting.Bytes(p.EffectivePrivateWorkingSetBytes));
                if (snapshot.GpuAvailable && p.GpuPercent > 0.01)
                    sb.Append(" · GPU ").Append(p.GpuPercent.ToString("0", CultureInfo.InvariantCulture)).Append('%');
                sb.AppendLine();
            }
        }
        sb.Append(Localizer.F("请使用{0}输出分析结果。", Localizer.LanguageName(language)));
        return RedactSecret(sb.ToString(), apiKey);
    }

    /// <summary>Strips control characters and any directory prefix from a process label before it leaves the machine.</summary>
    public static string SanitizeProcessLabel(string? label)
    {
        if (string.IsNullOrWhiteSpace(label)) return "?";
        var sb = new StringBuilder(label.Length);
        foreach (char c in label)
            if (c != '\r' && c != '\n' && !char.IsControl(c)) sb.Append(c);
        string clean = sb.ToString().Trim();
        if (clean.Length == 0) return "?";
        int slash = Math.Max(clean.LastIndexOf('\\'), clean.LastIndexOf('/'));
        if (slash >= 0)
        {
            clean = clean[(slash + 1)..].Trim();
            if (clean.Length == 0) return "?";
        }
        // Defensive: never pass command-line switches that might be appended to a process label.
        int switchIndex = clean.IndexOf(" -", StringComparison.Ordinal);
        if (switchIndex > 0) clean = clean[..switchIndex].Trim();
        if (clean.Length == 0) return "?";
        return Shorten(clean, 64);
    }

    /// <summary>Defensively removes an API key from prompt/error text; very short keys are left alone to avoid mangling text.</summary>
    public static string RedactSecret(string? text, string? secret)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrWhiteSpace(secret)) return text ?? string.Empty;
        string trimmed = secret.Trim();
        if (trimmed.Length < 4) return text;
        return text.Contains(trimmed, StringComparison.Ordinal)
            ? text.Replace(trimmed, "[REDACTED]", StringComparison.Ordinal)
            : text;
    }

    public static string BuildRequestJson(PluginAiConfig config, string systemPrompt, string userPrompt)
    {
        string safeSystem = RedactSecret(systemPrompt, config.ApiKey);
        string safeUser = RedactSecret(userPrompt, config.ApiKey);
        var sb = new StringBuilder(512 + safeSystem.Length + safeUser.Length);
        sb.Append("{\"model\":");
        AppendJsonString(sb, config.Model);
        sb.Append(",\"messages\":[{\"role\":\"system\",\"content\":");
        AppendJsonString(sb, safeSystem);
        sb.Append("},{\"role\":\"user\",\"content\":");
        AppendJsonString(sb, safeUser);
        sb.Append("}],\"temperature\":0.3}");
        return sb.ToString();
    }

    static void AppendJsonString(StringBuilder sb, string value)
    {
        sb.Append('"');
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
    }

    public static PluginAiResponse ParseResponse(string responseText, string model)
    {
        if (string.IsNullOrWhiteSpace(responseText))
            return PluginAiResponse.Fail(Localizer.T("AI 返回内容为空。"), model);
        try
        {
            using var doc = JsonDocument.Parse(responseText);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return PluginAiResponse.Fail(Localizer.T("AI 返回内容格式无法识别。"), model);
            if (root.TryGetProperty("error", out var error))
            {
                string message = error.ValueKind switch
                {
                    JsonValueKind.String => error.GetString() ?? string.Empty,
                    JsonValueKind.Object when error.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String => m.GetString() ?? string.Empty,
                    _ => Localizer.T("AI 服务返回错误。"),
                };
                return PluginAiResponse.Fail(Localizer.F("AI 服务返回错误：{0}", message), model);
            }
            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
                return PluginAiResponse.Fail(Localizer.T("AI 返回内容缺少 choices。"), model);
            var first = choices[0];
            string? content = null;
            if (first.ValueKind == JsonValueKind.Object)
            {
                if (first.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.Object)
                {
                    if (message.TryGetProperty("content", out var messageContent))
                    {
                        if (messageContent.ValueKind == JsonValueKind.String) content = messageContent.GetString();
                        else if (messageContent.ValueKind == JsonValueKind.Array) content = ReadContentParts(messageContent);
                    }
                }
                if (string.IsNullOrWhiteSpace(content) && first.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
                    content = text.GetString();
            }
            content = content?.Trim();
            if (string.IsNullOrWhiteSpace(content))
                return PluginAiResponse.Fail(Localizer.T("AI 返回内容为空。"), model);
            return new PluginAiResponse(true, content, null, model);
        }
        catch (JsonException ex)
        {
            return PluginAiResponse.Fail(Localizer.F("AI 返回不是有效 JSON：{0}", ex.Message), model);
        }
    }

    static string ReadContentParts(JsonElement parts)
    {
        var sb = new StringBuilder();
        foreach (var part in parts.EnumerateArray())
        {
            if (part.ValueKind == JsonValueKind.String)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(part.GetString());
            }
            else if (part.ValueKind == JsonValueKind.Object)
            {
                string type = part.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "";
                if (type.Length > 0 && !type.Equals("text", StringComparison.OrdinalIgnoreCase) && !type.Equals("output_text", StringComparison.OrdinalIgnoreCase)) continue;
                if (part.TryGetProperty("text", out var text))
                {
                    if (text.ValueKind == JsonValueKind.String)
                    {
                        if (sb.Length > 0 && sb[^1] != '\n') sb.Append('\n');
                        sb.Append(text.GetString());
                    }
                    else if (text.ValueKind == JsonValueKind.Object && text.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.String)
                    {
                        if (sb.Length > 0 && sb[^1] != '\n') sb.Append('\n');
                        sb.Append(value.GetString());
                    }
                }
            }
        }
        return sb.ToString();
    }
}

/// <summary>Executes one AI analysis request off the caller's thread; transport can be replaced in tests.</summary>
public sealed class PluginAiClient
{
    public static async Task<PluginAiResponse> AnalyzeAsync(
        PluginAiConfig config,
        MonitorSnapshot snapshot,
        PerformanceTrigger? trigger,
        AppLanguage language,
        Func<PluginAiConfig, string, CancellationToken, Task<string>>? postJson = null,
        CancellationToken cancellationToken = default)
    {
        if (!PluginAiConfig.TryValidateEndpoint(config.Endpoint, out string? endpointError))
            return PluginAiResponse.Fail(endpointError ?? Localizer.T("AI 配置无效。"), PluginAiConfig.Normalize(null, null, config.Model).Model);
        config = PluginAiConfig.Normalize(config.Endpoint, config.ApiKey, config.Model);
        if (!config.TryValidate(out string? validationError))
            return PluginAiResponse.Fail(validationError ?? Localizer.T("AI 配置无效。"), config.Model);
        string systemPrompt = PluginAiText.BuildSystemPrompt(language);
        string userPrompt = PluginAiText.BuildUserPrompt(snapshot, trigger, language, DateTimeOffset.Now, config.ApiKey);
        string requestBody = PluginAiText.BuildRequestJson(config, systemPrompt, userPrompt);
        try
        {
            string raw = postJson is not null
                ? await postJson(config, requestBody, cancellationToken).ConfigureAwait(false)
                : await Task.Run(() => PluginWinHttp.PostJson(config.Endpoint, config.ApiKey, requestBody, cancellationToken), cancellationToken).ConfigureAwait(false);
            var parsed = PluginAiText.ParseResponse(raw, config.Model);
            return parsed.Success
                ? parsed with { Content = PluginAiText.RedactSecret(parsed.Content, config.ApiKey) }
                : parsed with { Error = PluginAiText.RedactSecret(parsed.Error, config.ApiKey) };
        }
        catch (OperationCanceledException)
        {
            return PluginAiResponse.Fail(Localizer.T("AI 分析已取消。"), config.Model);
        }
        catch (Exception ex)
        {
            return PluginAiResponse.Fail(PluginAiText.RedactSecret(ex.Message, config.ApiKey), config.Model);
        }
    }
}

/// <summary>Minimal WinHTTP POST transport for OpenAI-compatible endpoints (Windows only; no HttpClient AOT cost).</summary>
internal static class PluginWinHttp
{
    const uint AccessAutomaticProxy = 4;
    const uint AccessDefaultProxy = 0;
    const uint FlagSecure = 0x00800000;
    const uint FlagNumber = 0x20000000;
    const uint QueryStatusCode = 19;
    const uint OptionRedirectPolicy = 108;
    const uint RedirectPolicyDisallowHttpsToHttp = 1;
    const int MaxResponseBytes = 2 * 1024 * 1024;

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

    public static string PostJson(string url, string? apiKey, string json, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException(Localizer.T("AI 网络请求当前仅支持 Windows。"));
        var uri = new Uri(url);
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException(Localizer.T("AI 接口地址必须是 http 或 https 的完整 URL。"));
        if (uri.Scheme == Uri.UriSchemeHttp && !PluginAiConfig.IsAllowedPlainHttpEndpoint(uri))
            throw new InvalidOperationException(Localizer.T("AI 接口地址：非本机地址必须使用 HTTPS。"));
        bool https = uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase);
        string key = (apiKey ?? string.Empty).Replace("\r", "").Replace("\n", "").Trim();
        IntPtr session = WinHttpOpen("Awam-Plugin/1.0", AccessAutomaticProxy, null, null, 0);
        if (session == IntPtr.Zero) session = WinHttpOpen("Awam-Plugin/1.0", AccessDefaultProxy, null, null, 0);
        if (session == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            WinHttpSetTimeouts(session, 8000, 8000, 10000, 30000);
            ushort port = (ushort)(uri.IsDefaultPort ? (https ? 443 : 80) : uri.Port);
            IntPtr connect = WinHttpConnect(session, uri.Host, port, 0);
            if (connect == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                string path = string.IsNullOrEmpty(uri.PathAndQuery) ? "/" : uri.PathAndQuery;
                IntPtr request = WinHttpOpenRequest(connect, "POST", path, null, null, null, https ? FlagSecure : 0);
                if (request == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                try
                {
                    uint redirectPolicy = RedirectPolicyDisallowHttpsToHttp;
                    WinHttpSetOption(request, OptionRedirectPolicy, ref redirectPolicy, sizeof(uint));
                    string headers = "Content-Type: application/json\r\nAccept: application/json\r\nUser-Agent: Awam-Plugin/1.0\r\n" +
                        (key.Length > 0 ? "Authorization: Bearer " + key + "\r\n" : string.Empty);
                    byte[] body = Encoding.UTF8.GetBytes(json);
                    IntPtr bodyPtr = Marshal.AllocHGlobal(Math.Max(1, body.Length));
                    try
                    {
                        if (body.Length > 0) Marshal.Copy(body, 0, bodyPtr, body.Length);
                        if (!WinHttpSendRequest(request, headers, (uint)headers.Length, bodyPtr, (uint)body.Length, (uint)body.Length, IntPtr.Zero))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                    }
                    finally { Marshal.FreeHGlobal(bodyPtr); }
                    if (!WinHttpReceiveResponse(request, IntPtr.Zero))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    uint status = 0;
                    uint statusLen = sizeof(uint);
                    unsafe
                    {
                        if (!WinHttpQueryHeaders(request, QueryStatusCode | FlagNumber, IntPtr.Zero, &status, ref statusLen, IntPtr.Zero))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                    }
                    using var memory = new MemoryStream(4096);
                    byte[] buffer = new byte[8192];
                    unsafe
                    {
                        fixed (byte* ptr = buffer)
                        {
                            while (true)
                            {
                                ct.ThrowIfCancellationRequested();
                                if (!WinHttpReadData(request, ptr, (uint)buffer.Length, out uint read))
                                    throw new Win32Exception(Marshal.GetLastWin32Error());
                                if (read == 0) break;
                                if (memory.Length + read > MaxResponseBytes) throw new InvalidDataException(Localizer.T("AI 响应过大。"));
                                memory.Write(buffer, 0, (int)read);
                            }
                        }
                    }
                    string response = Encoding.UTF8.GetString(memory.GetBuffer(), 0, (int)memory.Length);
                    if (status < 200 || status >= 300)
                    {
                        string detail = PluginAiText.ParseResponse(response, "").Error ?? PluginAiText.Shorten(response, 160);
                        throw new InvalidOperationException(Localizer.F("AI 接口返回 HTTP {0}：{1}", status, detail));
                    }
                    return response;
                }
                finally { WinHttpCloseHandle(request); }
            }
            finally { WinHttpCloseHandle(connect); }
        }
        finally { WinHttpCloseHandle(session); }
    }
}
