using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Awam.Core;

/// <summary>One locally recorded error or warning entry. <see cref="Category"/> is a short stable tag such as "sample", "journal", "update", "preferences", "unhandled" or "app".</summary>
public sealed record ErrorLogEntry(
    DateTimeOffset TimestampUtc,
    string Category,
    string Message,
    string? Exception = null);

/// <summary>
/// Local-only, bounded error log used to make failures observable without telemetry. Entries are kept in a
/// thread-safe in-memory ring (newest appended last) and mirrored to a bounded plain-text file under
/// <c>%LOCALAPPDATA%\Awam\logs\errors.log</c> (or the platform equivalent). Writing failures are swallowed and
/// never recursively logged.
/// </summary>
public static class ErrorLog
{
    public const int Capacity = 100;
    public const int MaxFileLines = 200;
    const int MaxCategoryLength = 64;
    const int MaxMessageLength = 2000;
    const int MaxExceptionLength = 1200;
    const int MaxStackFrames = 4;

    static readonly object s_gate = new();
    static readonly ErrorLogEntry?[] s_ring = new ErrorLogEntry?[Capacity];
    static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);
    static int s_head;
    static int s_count;
    static string? s_trackedPath;
    static int s_trackedLineCount;
    static string? s_storageDirectoryOverride;

    /// <summary>Test/override directory for the local error log. Set to null to use the default local app data directory.</summary>
    internal static string? StorageDirectoryOverride
    {
        get => Volatile.Read(ref s_storageDirectoryOverride);
        set => Volatile.Write(ref s_storageDirectoryOverride, string.IsNullOrWhiteSpace(value) ? null : value);
    }

    /// <summary>Redirects file storage (used by tests). Pass null to restore the default directory.</summary>
    internal static void SetStorageDirectoryForTests(string? directory) => StorageDirectoryOverride = directory;

    /// <summary>Resolved directory containing <c>errors.log</c>.</summary>
    public static string StorageDirectory => ResolveStorageDirectory();

    /// <summary>Resolved full path of the local plain-text error log.</summary>
    public static string LogFilePath => Path.Combine(ResolveStorageDirectory(), "errors.log");

    /// <summary>Resolved full path of the AwAUI Win32 window-procedure exception log (set via AWAUI_WIN32_LOG).</summary>
    public static string Win32LogFilePath => Path.Combine(ResolveStorageDirectory(), "awaui-win32.log");

    static string ResolveStorageDirectory()
    {
        string? over = Volatile.Read(ref s_storageDirectoryOverride);
        if (!string.IsNullOrWhiteSpace(over)) return over;
        string baseDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(baseDirectory)) baseDirectory = Path.GetTempPath();
        return Path.Combine(baseDirectory, "Awam", "logs");
    }

    /// <summary>
    /// Records a single error. Never throws. Newlines and tabs in the category/message/exception are flattened to
    /// spaces so every entry stays one line in memory and on disk. The exception argument is summarized as
    /// type + message + a limited stack trace (at most <see cref="MaxStackFrames"/> frames).
    /// </summary>
    public static void Record(string category, string message, Exception? exception = null)
    {
        try
        {
            string normalizedCategory = NormalizeCategory(category);
            string normalizedMessage = SingleLine(message, MaxMessageLength);
            string? exceptionText = exception is null ? null : SummarizeException(exception);
            var entry = new ErrorLogEntry(DateTimeOffset.UtcNow, normalizedCategory, normalizedMessage, exceptionText);

            lock (s_gate)
            {
                AddToRingLocked(entry);
                try
                {
                    AppendToFileLocked(entry);
                }
                catch
                {
                    // Local logging is best effort: disk full/access denied must never fail the caller or recurse.
                    s_trackedPath = null;
                }
            }
        }
        catch
        {
            // Error logging must never throw.
        }
    }

    static void AddToRingLocked(ErrorLogEntry entry)
    {
        if (s_count < Capacity)
        {
            int index = (s_head + s_count) % Capacity;
            s_ring[index] = entry;
            s_count++;
        }
        else
        {
            s_ring[s_head] = entry;
            s_head = (s_head + 1) % Capacity;
        }
    }

    /// <summary>
    /// Returns a thread-safe copy of the in-memory ring buffer, newest entry first (index 0 is the most recent).
    /// The returned list is a snapshot and is unaffected by later records or <see cref="Clear"/>.
    /// </summary>
    public static IReadOnlyList<ErrorLogEntry> Snapshot()
    {
        lock (s_gate)
        {
            if (s_count == 0) return Array.Empty<ErrorLogEntry>();
            var result = new ErrorLogEntry[s_count];
            for (int i = 0; i < s_count; i++)
            {
                int index = (s_head + s_count - 1 - i) % Capacity;
                result[i] = s_ring[index]!;
            }
            return result;
        }
    }

    /// <summary>
    /// Formats up to <paramref name="max"/> most recent entries as multi-line plain text, newest first.
    /// Returns an empty string when no entries exist.
    /// </summary>
    public static string FormatRecent(int max = 20)
    {
        if (max <= 0) return string.Empty;
        var entries = Snapshot();
        int count = Math.Min(max, entries.Count);
        if (count == 0) return string.Empty;
        var sb = new StringBuilder(count * 160);
        for (int i = 0; i < count; i++)
        {
            if (i > 0) sb.Append(Environment.NewLine);
            sb.Append(FormatEntry(entries[i]));
        }
        return sb.ToString();
    }

    /// <summary>Clears the in-memory ring buffer and deletes the local error log file. Never throws.</summary>
    public static void Clear()
    {
        try
        {
            lock (s_gate)
            {
                Array.Clear(s_ring);
                s_head = 0;
                s_count = 0;
                s_trackedPath = null;
                s_trackedLineCount = 0;
                try
                {
                    string path = Path.Combine(ResolveStorageDirectory(), "errors.log");
                    if (File.Exists(path)) File.Delete(path);
                }
                catch
                {
                    // Best effort cleanup.
                }
            }
        }
        catch
        {
            // Never throw from error logging.
        }
    }

    static void AppendToFileLocked(ErrorLogEntry entry)
    {
        string directory = ResolveStorageDirectory();
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "errors.log");
        if (!string.Equals(s_trackedPath, path, StringComparison.Ordinal))
        {
            s_trackedPath = path;
            s_trackedLineCount = LoadAndTrimExistingLocked(path);
        }

        using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read))
        using (var writer = new StreamWriter(stream, s_utf8))
        {
            writer.Write(FormatEntry(entry));
            writer.Write('\n');
        }
        s_trackedLineCount++;
        if (s_trackedLineCount > MaxFileLines)
            TrimFileLocked(path);
    }

    static int LoadAndTrimExistingLocked(string path)
    {
        if (!File.Exists(path)) return 0;
        string[] lines = File.ReadAllLines(path);
        if (lines.Length <= MaxFileLines) return lines.Length;
        string[] keep = new string[MaxFileLines];
        Array.Copy(lines, lines.Length - MaxFileLines, keep, 0, MaxFileLines);
        File.WriteAllLines(path, keep, s_utf8);
        return MaxFileLines;
    }

    static void TrimFileLocked(string path)
    {
        string[] lines = File.ReadAllLines(path);
        if (lines.Length <= MaxFileLines)
        {
            s_trackedLineCount = lines.Length;
            return;
        }
        string[] keep = new string[MaxFileLines];
        Array.Copy(lines, lines.Length - MaxFileLines, keep, 0, MaxFileLines);
        File.WriteAllLines(path, keep, s_utf8);
        s_trackedLineCount = MaxFileLines;
    }

    static string FormatEntry(ErrorLogEntry entry)
    {
        var sb = new StringBuilder(128);
        sb.Append(entry.TimestampUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
        sb.Append(" [").Append(entry.Category).Append("] ").Append(entry.Message);
        if (!string.IsNullOrEmpty(entry.Exception))
            sb.Append(" | ").Append(entry.Exception);
        return sb.ToString();
    }

    static string NormalizeCategory(string? category)
    {
        string value = SingleLine(category, MaxCategoryLength);
        return value.Length == 0 ? "app" : value;
    }

    static string? SummarizeException(Exception? exception)
    {
        if (exception is null) return null;
        try
        {
            var sb = new StringBuilder(256);
            sb.Append(exception.GetType().FullName ?? exception.GetType().Name);
            string message = SingleLine(exception.Message, 500);
            if (message.Length > 0) sb.Append(": ").Append(message);
            if (exception.InnerException is { } inner)
            {
                sb.Append(" | inner=").Append(inner.GetType().Name);
                string innerMessage = SingleLine(inner.Message, 200);
                if (innerMessage.Length > 0) sb.Append(": ").Append(innerMessage);
            }
            string? stack = exception.StackTrace;
            if (!string.IsNullOrWhiteSpace(stack))
            {
                string[] lines = stack.Replace("\r", string.Empty).Split('\n');
                int appended = 0;
                for (int i = 0; i < lines.Length && appended < MaxStackFrames; i++)
                {
                    string frame = lines[i].Trim();
                    if (frame.Length == 0) continue;
                    if (appended == 0) sb.Append(" | stack: ");
                    else sb.Append(" <- ");
                    sb.Append(frame);
                    appended++;
                }
            }
            return SingleLine(sb.ToString(), MaxExceptionLength);
        }
        catch
        {
            try { return exception.GetType().Name; }
            catch { return "exception"; }
        }
    }

    static string SingleLine(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || maxLength <= 0) return string.Empty;
        var sb = new StringBuilder(Math.Min(value.Length, maxLength));
        bool pendingSpace = false;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c is '\r' or '\n' or '\t' or '\u2028' or '\u2029')
            {
                pendingSpace = sb.Length > 0;
                continue;
            }
            if (pendingSpace)
            {
                if (sb.Length >= maxLength) break;
                sb.Append(' ');
                pendingSpace = false;
            }
            if (sb.Length >= maxLength) break;
            sb.Append(c);
        }
        return sb.ToString().TrimEnd();
    }
}
