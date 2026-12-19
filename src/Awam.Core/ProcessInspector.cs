using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Awam.Core;

/// <summary>One open kernel handle owned by a process.</summary>
public readonly record struct ProcessHandleEntry(ulong HandleValue, string TypeName, string Name, uint GrantedAccess, uint ObjectTypeIndex = 0);

/// <summary>Result of enumerating the handle table of a single process.</summary>
public sealed record ProcessHandleSnapshot(bool Success, string? Error, ProcessHandleEntry[] Handles, int TotalCount, bool Truncated);

/// <summary>
/// On-demand Windows handle inspector. It duplicates selected handles of the target process just long enough to
/// resolve their object type and name, closes them immediately and never participates in periodic sampling.
/// </summary>
public static unsafe class ProcessHandleService
{
    const uint ProcessDupHandle = 0x0040;
    const uint ProcessQueryLimitedInformation = 0x1000;
    const uint ProcessQueryInformation = 0x0400;
    const int ProcessHandleInformation = 51;
    const int ObjectTypeInformation = 2;
    const int ObjectNameInformation = 1;
    const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);
    const int StatusBufferTooSmall = unchecked((int)0xC0000023);
    const int StatusBufferOverflow = unchecked((int)0x80000005);
    const uint DuplicateSameAccess = 0x00000002;
    const int DefaultResolvedHandles = 1024;
    const int MaxResolvedHandles = 4096;
    const int MaxNameChars = 512;

    [DllImport("ntdll.dll")]
    static extern int NtQueryInformationProcess(nint processHandle, int infoClass, void* buffer, int length, out int returnLength);

    [DllImport("ntdll.dll")]
    static extern int NtQueryObject(nint handle, int infoClass, void* buffer, int length, out int returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CloseHandle(nint handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool DuplicateHandle(nint sourceProcess, nint sourceHandle, nint targetProcess, out nint targetHandle, uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint options);

    [DllImport("kernel32.dll")]
    static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll")]
    static extern uint GetFileType(nint handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetFinalPathNameByHandleW(nint handle, char* buffer, uint bufferLength, uint flags);

    [DllImport("kernel32.dll")]
    static extern uint GetProcessId(nint process);

    [DllImport("kernel32.dll")]
    static extern uint GetThreadId(nint thread);

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessHandleTableEntryInfo
    {
        public nint HandleValue;
        public nuint HandleCount;
        public nint Pointer;
        public uint GrantedAccess;
        public uint ObjectTypeIndex;
        public uint HandleAttributes;
        public uint Reserved;
    }

    public static ProcessHandleSnapshot Load(int pid, int maxHandles = DefaultResolvedHandles)
    {
        if (!OperatingSystem.IsWindows())
            return new ProcessHandleSnapshot(false, Localizer.T("当前平台不支持查看进程句柄。"), [], 0, false);
        if (pid <= 0)
            return new ProcessHandleSnapshot(false, Localizer.T("无效的进程 ID。"), [], 0, false);

        nint process = OpenProcess(ProcessDupHandle | ProcessQueryInformation, false, pid); // ProcessHandleInformation requires QUERY_INFORMATION
        if (process == 0)
            process = OpenProcess(ProcessDupHandle | ProcessQueryLimitedInformation, false, pid);
        if (process == 0)
        {
            int error = Marshal.GetLastWin32Error();
            string message = error == 5
                ? Localizer.T("无法读取进程句柄：拒绝访问（可能需要管理员权限）。")
                : Localizer.F("无法打开进程：{0}", new Win32Exception(error).Message);
            return new ProcessHandleSnapshot(false, message, [], 0, false);
        }

        try
        {
            int bufferLength = 64 * 1024;
            byte* buffer = (byte*)NativeMemory.Alloc((nuint)bufferLength);
            try
            {
                int status = StatusInfoLengthMismatch;
                int needed = 0;
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    status = NtQueryInformationProcess(process, ProcessHandleInformation, buffer, bufferLength, out needed);
                    if (status != StatusInfoLengthMismatch && status != StatusBufferTooSmall) break;
                    int nextLength = Math.Max(needed + 4096, bufferLength * 2);
                    byte* grown = (byte*)NativeMemory.Realloc(buffer, (nuint)nextLength);
                    if (grown == null)
                        return new ProcessHandleSnapshot(false, Localizer.T("读取进程句柄失败：内存不足。"), [], 0, false);
                    buffer = grown;
                    bufferLength = nextLength;
                }
                if (status != 0)
                    return new ProcessHandleSnapshot(false, Localizer.F("读取进程句柄失败：{0}", new Win32Exception(status).Message), [], 0, false);

                nuint total = *(nuint*)buffer;
                if (total == 0)
                    return new ProcessHandleSnapshot(true, null, [], 0, false);
                int cap = Math.Clamp(maxHandles, 1, MaxResolvedHandles);
                int resolveCount = (int)Math.Min(total, (nuint)cap);
                int headerSize = IntPtr.Size * 2; // NumberOfHandles + Reserved
                int stride = sizeof(ProcessHandleTableEntryInfo);
                var entries = new ProcessHandleEntry[resolveCount];
                int entryCount = 0;
                var typeNames = new Dictionary<uint, string>(16);
                nint current = GetCurrentProcess();

                for (int i = 0; i < resolveCount; i++)
                {
                    var entry = *(ProcessHandleTableEntryInfo*)(buffer + headerSize + i * stride);
                    if (entry.HandleValue == 0) continue;
                    if (!DuplicateHandle(process, entry.HandleValue, current, out nint duplicated, 0, false, DuplicateSameAccess))
                        continue;
                    try
                    {
                        if (!typeNames.TryGetValue(entry.ObjectTypeIndex, out string? typeName))
                        {
                            typeName = QueryObjectTypeName(duplicated) ?? Localizer.T("未知类型");
                            typeNames[entry.ObjectTypeIndex] = typeName;
                        }
                        string name = QueryObjectName(duplicated, typeName);
                        entries[entryCount++] = new ProcessHandleEntry((ulong)(long)entry.HandleValue, typeName, name, entry.GrantedAccess, entry.ObjectTypeIndex);
                    }
                    finally
                    {
                        CloseHandle(duplicated);
                    }
                }

                if (entryCount != entries.Length)
                    Array.Resize(ref entries, entryCount);
                Array.Sort(entries, static (a, b) =>
                {
                    bool aNamed = a.Name.Length > 0;
                    bool bNamed = b.Name.Length > 0;
                    if (aNamed != bNamed) return aNamed ? -1 : 1;
                    int cmp = string.Compare(a.TypeName, b.TypeName, StringComparison.OrdinalIgnoreCase);
                    if (cmp != 0) return cmp;
                    cmp = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                    return cmp != 0 ? cmp : a.HandleValue.CompareTo(b.HandleValue);
                });
                int totalCount = total > int.MaxValue ? int.MaxValue : (int)total;
                return new ProcessHandleSnapshot(true, null, entries, totalCount, total > (nuint)resolveCount);
            }
            finally
            {
                NativeMemory.Free(buffer);
            }
        }
        finally
        {
            CloseHandle(process);
        }
    }

    static string? QueryObjectTypeName(nint handle)
    {
        byte* buffer = stackalloc byte[4096];
        int status = NtQueryObject(handle, ObjectTypeInformation, buffer, 4096, out int needed);
        if (status != 0 && status != StatusBufferOverflow && status != StatusInfoLengthMismatch && status != StatusBufferTooSmall)
            return null;
        if (status != 0 && needed > 4096)
        {
            byte* heap = (byte*)NativeMemory.Alloc((nuint)Math.Min(needed, 64 * 1024));
            try
            {
                int size = Math.Min(needed, 64 * 1024);
                status = NtQueryObject(handle, ObjectTypeInformation, heap, size, out _);
                return status == 0 ? ReadUnicodeString(heap, size) : null;
            }
            finally
            {
                NativeMemory.Free(heap);
            }
        }
        return ReadUnicodeString(buffer, 4096);
    }

    static string ReadUnicodeString(byte* buffer, int bufferLength)
    {
        ushort length = *(ushort*)buffer;
        if (length == 0 || length > bufferLength) return string.Empty;
        nint text = *(nint*)(buffer + IntPtr.Size);
        if (text == 0) return string.Empty;
        return new string((char*)text, 0, length / 2);
    }

    static string QueryObjectName(nint handle, string typeName)
    {
        if (typeName.Equals("File", StringComparison.OrdinalIgnoreCase))
        {
            uint fileType = GetFileType(handle);
            if (fileType != 1) return string.Empty; // only disk files have a safe final path query
            return QueryFilePath(handle);
        }
        if (typeName.Equals("Process", StringComparison.OrdinalIgnoreCase))
        {
            uint targetPid = GetProcessId(handle);
            return targetPid == 0 ? string.Empty : $"PID {targetPid}";
        }
        if (typeName.Equals("Thread", StringComparison.OrdinalIgnoreCase))
        {
            uint targetTid = GetThreadId(handle);
            return targetTid == 0 ? string.Empty : $"TID {targetTid}";
        }
        if (!SupportsSafeNameQuery(typeName)) return string.Empty;

        byte* buffer = stackalloc byte[4096];
        int status = NtQueryObject(handle, ObjectNameInformation, buffer, 4096, out int needed);
        if (status != 0)
        {
            if (needed <= 4096 || needed > 64 * 1024) return string.Empty;
            byte* heap = (byte*)NativeMemory.Alloc((nuint)needed);
            try
            {
                status = NtQueryObject(handle, ObjectNameInformation, heap, needed, out _);
                if (status != 0) return string.Empty;
                string result = ReadUnicodeString(heap, needed);
                return Truncate(result);
            }
            finally
            {
                NativeMemory.Free(heap);
            }
        }
        return Truncate(ReadUnicodeString(buffer, 4096));
    }

    static bool SupportsSafeNameQuery(string typeName) =>
        typeName.Equals("Key", StringComparison.OrdinalIgnoreCase) ||
        typeName.Equals("Directory", StringComparison.OrdinalIgnoreCase) ||
        typeName.Equals("SymbolicLink", StringComparison.OrdinalIgnoreCase) ||
        typeName.Equals("Event", StringComparison.OrdinalIgnoreCase) ||
        typeName.Equals("Mutant", StringComparison.OrdinalIgnoreCase) ||
        typeName.Equals("Semaphore", StringComparison.OrdinalIgnoreCase) ||
        typeName.Equals("Section", StringComparison.OrdinalIgnoreCase) ||
        typeName.Equals("Timer", StringComparison.OrdinalIgnoreCase) ||
        typeName.Equals("Job", StringComparison.OrdinalIgnoreCase) ||
        typeName.Equals("IoCompletion", StringComparison.OrdinalIgnoreCase) ||
        typeName.Equals("WaitCompletionPacket", StringComparison.OrdinalIgnoreCase) ||
        typeName.Equals("Token", StringComparison.OrdinalIgnoreCase) ||
        typeName.Equals("Desktop", StringComparison.OrdinalIgnoreCase) ||
        typeName.Equals("Winsta", StringComparison.OrdinalIgnoreCase);

    static string QueryFilePath(nint handle)
    {
        char* buffer = stackalloc char[1024];
        uint length = GetFinalPathNameByHandleW(handle, buffer, 1024, 0);
        if (length == 0) return string.Empty;
        if (length >= 1024)
        {
            if (length > 32 * 1024) return string.Empty;
            char* heap = (char*)NativeMemory.Alloc((nuint)(length + 2), 2);
            try
            {
                uint written = GetFinalPathNameByHandleW(handle, heap, length + 1, 0);
                if (written == 0 || written > length) return string.Empty;
                return Truncate(StripDevicePrefix(new string(heap, 0, (int)written)));
            }
            finally
            {
                NativeMemory.Free(heap);
            }
        }
        return Truncate(StripDevicePrefix(new string(buffer, 0, (int)length)));
    }

    static string StripDevicePrefix(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            return @"\\" + path[8..];
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            return path[4..];
        return path;
    }

    static string Truncate(string value) =>
        value.Length <= MaxNameChars ? value : value[..MaxNameChars] + "…";
}

public enum SignatureStatus
{
    Verified,
    NotSigned,
    Untrusted,
    Invalid,
    Unavailable,
}

/// <summary>SHA-256 file fingerprint and Authenticode signature metadata for an executable image.</summary>
public sealed record ProcessFingerprint(
    string Path,
    long SizeBytes,
    DateTime LastWriteTimeUtc,
    string Sha256,
    SignatureStatus SignatureStatus,
    string? Signer,
    string? Issuer,
    string? CertificateSha256,
    DateTime? NotBefore,
    DateTime? NotAfter,
    int? VerifyError);

/// <summary>
/// Computes file hashes and Authenticode verification on demand, with a small bounded per-path cache keyed by
/// path + size + last-write time. Only invoked when the fingerprint tab is opened, never during periodic sampling.
/// </summary>
public static unsafe class ProcessFingerprintService
{
    const int MaxCacheEntries = 64;

    readonly record struct CacheEntry(long Length, long LastWriteTicks, ProcessFingerprint Value);
    static readonly object s_gate = new();
    static readonly Dictionary<string, CacheEntry> s_cache = new(StringComparer.OrdinalIgnoreCase);
    static readonly LinkedList<string> s_lru = new();

    public static int CachedCount
    {
        get { lock (s_gate) return s_cache.Count; }
    }

    public static void ClearCache()
    {
        lock (s_gate)
        {
            s_cache.Clear();
            s_lru.Clear();
        }
    }

    public static bool TryGetCached(string path, out ProcessFingerprint? fingerprint)
    {
        fingerprint = null;
        string fullPath;
        try { fullPath = Path.GetFullPath(path); }
        catch { return false; }
        var info = new FileInfo(fullPath);
        if (!info.Exists) return false;
        long length = info.Length;
        long ticks = info.LastWriteTimeUtc.Ticks;
        lock (s_gate)
        {
            if (s_cache.TryGetValue(fullPath, out var entry) && entry.Length == length && entry.LastWriteTicks == ticks)
            {
                Touch(fullPath);
                fingerprint = entry.Value;
                return true;
            }
        }
        return false;
    }

    public static ProcessFingerprint Compute(string path, bool useCache = true)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException(Localizer.T("可执行文件路径为空。"), nameof(path));
        string fullPath = Path.GetFullPath(path);
        var info = new FileInfo(fullPath);
        if (!info.Exists) throw new FileNotFoundException(Localizer.F("可执行文件已不存在：{0}", fullPath), fullPath);
        long length = info.Length;
        long ticks = info.LastWriteTimeUtc.Ticks;

        if (useCache)
        {
            lock (s_gate)
            {
                if (s_cache.TryGetValue(fullPath, out var cached) && cached.Length == length && cached.LastWriteTicks == ticks)
                {
                    Touch(fullPath);
                    return cached.Value;
                }
            }
        }

        string sha256;
        using (var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan))
        {
            byte[] hash = SHA256.HashData(stream);
            sha256 = Convert.ToHexString(hash).ToLowerInvariant();
        }

        SignatureStatus status = SignatureStatus.Unavailable;
        string? signer = null;
        string? issuer = null;
        string? certificateSha256 = null;
        DateTime? notBefore = null;
        DateTime? notAfter = null;
        int? verifyError = null;
        if (OperatingSystem.IsWindows())
            (status, signer, issuer, certificateSha256, notBefore, notAfter, verifyError) = ReadSignature(fullPath);

        var result = new ProcessFingerprint(fullPath, length, new DateTime(ticks, DateTimeKind.Utc), sha256,
            status, signer, issuer, certificateSha256, notBefore, notAfter, verifyError);
        if (useCache)
        {
            lock (s_gate)
            {
                if (s_cache.Remove(fullPath))
                    s_lru.Remove(fullPath);
                s_cache[fullPath] = new CacheEntry(length, ticks, result);
                s_lru.AddFirst(fullPath);
                while (s_cache.Count > MaxCacheEntries && s_lru.Last is { } last)
                {
                    s_lru.RemoveLast();
                    s_cache.Remove(last.Value);
                }
            }
        }
        return result;
    }

    static void Touch(string path)
    {
        if (s_lru.First is { } first && string.Equals(first.Value, path, StringComparison.OrdinalIgnoreCase)) return;
        s_lru.Remove(path);
        s_lru.AddFirst(path);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WinTrustFileInfo
    {
        public uint StructSize;
        public nint FilePath;
        public nint FileHandle;
        public nint KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WinTrustData
    {
        public uint StructSize;
        public nint PolicyCallbackData;
        public nint SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public nint File;
        public uint StateAction;
        public nint StateData;
        public nint UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public nint SignatureSettings;
    }

    static readonly Guid s_actionGenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    [DllImport("wintrust.dll", ExactSpelling = true, PreserveSig = true)]
    static extern int WinVerifyTrust(nint window, Guid* actionId, void* data);

    static (SignatureStatus Status, string? Signer, string? Issuer, string? CertificateSha256, DateTime? NotBefore, DateTime? NotAfter, int? Error) ReadSignature(string path)
    {
        int verifyResult = -1;
        try
        {
            verifyResult = VerifyAuthenticode(path);
        }
        catch
        {
            verifyResult = -1;
        }

        string? signer = null;
        string? issuer = null;
        string? certificateSha256 = null;
        DateTime? notBefore = null;
        DateTime? notAfter = null;
        try
        {
#pragma warning disable SYSLIB0057 // Authenticode signer extraction from a PE file has no replacement API.
            var raw = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            using var cert = X509CertificateLoader.LoadCertificate(raw.GetRawCertData());
            signer = cert.Subject;
            issuer = cert.Issuer;
            certificateSha256 = cert.GetCertHashString(HashAlgorithmName.SHA256).ToLowerInvariant();
            notBefore = cert.NotBefore.ToUniversalTime();
            notAfter = cert.NotAfter.ToUniversalTime();
        }
        catch
        {
            // Unsigned or unreadable signature; the status below carries the reason.
        }

        if (verifyResult == 0) return (SignatureStatus.Verified, signer, issuer, certificateSha256, notBefore, notAfter, null);
        if (verifyResult == -1 || verifyResult == unchecked((int)0x800B0100) || cert_missing(signer))
            return (SignatureStatus.NotSigned, null, null, null, null, null, verifyResult == -1 ? null : verifyResult);
        if (verifyResult is unchecked((int)0x800B0109) or unchecked((int)0x800B010A) or unchecked((int)0x800B0101) or unchecked((int)0x800B0111))
            return (SignatureStatus.Untrusted, signer, issuer, certificateSha256, notBefore, notAfter, verifyResult);
        return (SignatureStatus.Invalid, signer, issuer, certificateSha256, notBefore, notAfter, verifyResult);

        static bool cert_missing(string? value) => string.IsNullOrEmpty(value);
    }

    static unsafe int VerifyAuthenticode(string path)
    {
        nint filePath = Marshal.StringToHGlobalUni(path);
        try
        {
            var fileInfo = new WinTrustFileInfo
            {
                StructSize = (uint)Marshal.SizeOf<WinTrustFileInfo>(),
                FilePath = filePath,
                FileHandle = 0,
                KnownSubject = 0,
            };
            var data = new WinTrustData
            {
                StructSize = (uint)Marshal.SizeOf<WinTrustData>(),
                UiChoice = 2, // WTD_UI_NONE
                RevocationChecks = 0, // WTD_REVOKE_NONE
                UnionChoice = 1, // WTD_CHOICE_FILE
                File = (nint)(&fileInfo),
                StateAction = 1, // WTD_STATEACTION_VERIFY
                ProviderFlags = 0x10 | 0x1000, // WTD_REVOCATION_CHECK_NONE | WTD_CACHE_ONLY_URL_RETRIEVAL
            };
            Guid action = s_actionGenericVerifyV2;
            int result = WinVerifyTrust(0, &action, &data);
            data.StateAction = 2; // WTD_STATEACTION_CLOSE
            _ = WinVerifyTrust(0, &action, &data);
            return result;
        }
        finally
        {
            Marshal.FreeHGlobal(filePath);
        }
    }
}
