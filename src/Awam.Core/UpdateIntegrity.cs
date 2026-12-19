using System;
using System.IO;
using System.Security.Cryptography;

namespace Awam.Core;

/// <summary>Structured result of verifying an update package's size and SHA-256 digest.</summary>
public sealed record UpdateIntegrityResult(
    bool Ok,
    string? Error,
    string? ActualSha256,
    long ActualSize);

/// <summary>
/// Pure, AOT-friendly update package integrity checks shared by the downloader, installer script and UI.
/// Empty digests and zero sizes mean "not provided" and skip the corresponding check.
/// </summary>
public static class UpdateIntegrity
{
    public const int Sha256HexLength = 64;

    /// <summary>
    /// Normalizes a SHA-256 digest such as <c>sha256:ABC...</c> or a bare 64-character hex string to lowercase hex.
    /// Returns true with <paramref name="normalized"/> = null when the digest is empty (skip check).
    /// Returns false with an error message for unsupported algorithms or malformed hex.
    /// </summary>
    public static bool TryNormalizeDigest(string? digest, out string? normalized, out string? error)
    {
        normalized = null;
        error = null;
        if (string.IsNullOrWhiteSpace(digest)) return true;
        string value = digest.Trim();
        int colon = value.IndexOf(':');
        if (colon >= 0)
        {
            string algorithm = value[..colon].Trim();
            if (!algorithm.Equals("sha256", StringComparison.OrdinalIgnoreCase))
            {
                error = "不支持的摘要算法：" + algorithm;
                return false;
            }
            value = value[(colon + 1)..].Trim();
        }
        if (value.Length != Sha256HexLength)
        {
            error = "SHA-256 摘要长度无效。";
            return false;
        }
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!hex)
            {
                error = "SHA-256 摘要包含非十六进制字符。";
                return false;
            }
        }
        normalized = value.ToLowerInvariant();
        return true;
    }

    /// <summary>Verifies the file exists, matches <paramref name="expectedSize"/> (when &gt; 0) and its SHA-256 digest (when provided).</summary>
    public static UpdateIntegrityResult Verify(string? filePath, string? expectedSha256, long expectedSize)
    {
        if (!TryNormalizeDigest(expectedSha256, out string? normalized, out string? digestError))
            return new UpdateIntegrityResult(false, digestError, null, 0);
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return new UpdateIntegrityResult(false, "更新文件不存在：" + (filePath ?? ""), null, 0);
        try
        {
            long actualSize;
            string actualHash;
            using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan))
            {
                actualSize = stream.Length;
                byte[] hash = SHA256.HashData(stream);
                actualHash = Convert.ToHexString(hash).ToLowerInvariant();
            }
            if (expectedSize > 0 && actualSize != expectedSize)
                return new UpdateIntegrityResult(false, "更新文件大小不符：期望 " + expectedSize + " 字节，实际 " + actualSize + " 字节。", actualHash, actualSize);
            if (normalized is not null && !string.Equals(normalized, actualHash, StringComparison.OrdinalIgnoreCase))
                return new UpdateIntegrityResult(false, "更新文件 SHA-256 摘要不符：期望 " + normalized + "，实际 " + actualHash + "。", actualHash, actualSize);
            return new UpdateIntegrityResult(true, null, actualHash, actualSize);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new UpdateIntegrityResult(false, "读取更新文件失败：" + ex.Message, null, 0);
        }
    }
}
