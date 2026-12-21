using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Awam.Core;

/// <summary>
/// User-mode handle-table supplement to Restart Manager. Enumerates SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX once,
/// filters by the File object type index discovered from a known local file handle, duplicates candidate
/// handles with PROCESS_DUP_HANDLE and resolves their DOS paths with GetFinalPathNameByHandleW. This finds
/// shared opens and directory/current-directory handles outside Restart Manager without NtQueryObject calls.
/// </summary>
internal static unsafe class WindowsFileHandleScanner
{
    const int SystemExtendedHandleInformation = 64;
    const uint ProcessDupHandle = 0x0040;
    const uint DuplicateSameAccess = 0x00000002;
    // Extremely leaky third-party hosts can push the system handle table past 2M entries; keep enough
    // headroom to inspect later PIDs while still bounding the transient snapshot buffer (~160 MB at 4M).
    const int MaxEntries = 4_000_000;
    const int TimeBudgetMs = 2500;
    const int HeavyProcessFileHandles = 512;
    const int FileIdInfoClass = 18; // FILE_INFORMATION_CLASS.FileIdInfo
    const int MaxFinalPathChars = 32768;
    const int ErrorAccessDenied = 5;

    [StructLayout(LayoutKind.Sequential)]
    struct FileIdInfo
    {
        public ulong VolumeSerialNumber;
        public ulong FileIdLow;
        public ulong FileIdHigh;
    }

    readonly record struct FileIdKey(ulong VolumeSerialNumber, ulong FileIdLow, ulong FileIdHigh);

    internal readonly record struct HandleScanStats(bool Truncated, int Skipped, int Denied);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CloseHandle(nint handle);

    [DllImport("kernel32.dll")]
    static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool DuplicateHandle(nint sourceProcess, nint sourceHandle, nint targetProcess, out nint targetHandle,
        uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint options);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetFinalPathNameByHandleW(nint handle, char* buffer, uint bufferLength, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetFileInformationByHandleEx(nint hFile, int fileInformationClass, void* fileInformation, uint bufferSize);

    [DllImport("kernel32.dll")]
    static extern uint GetFileType(nint handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetLongPathNameW(string shortPath, char* longPath, uint bufferLength);

    static string NormalizePath(string path)
    {
        string full = Path.GetFullPath(path);
        if (full.Length >= 1024) return full;
        char* buffer = stackalloc char[1024];
        uint length = GetLongPathNameW(full, buffer, 1024);
        return length > 0 && length < 1024 ? new string(buffer, 0, (int)length) : full;
    }

    /// <summary>Adds holders found by handle scan. Returns true when the scan hit its entry/time budget.</summary>
    public static bool ScanInto(string targetPath, IReadOnlyList<string> scannedFiles, bool recursive,
        List<FileHolder> holders, HashSet<int> seen)
        => Scan(targetPath, scannedFiles, recursive, holders, seen).Truncated;

    /// <summary>
    /// Adds holders found by handle scan, matching target paths, recursive directory roots, and file IDs
    /// (so hard-link / alternate-name opens are found). Counters: Skipped = candidate disk handles skipped
    /// because they could not be duplicated (non-access-denied) or whose path could not be resolved
    /// (including paths longer than 32768 chars); Denied = distinct processes whose OpenProcess failed with
    /// access denied plus candidate handles whose DuplicateHandle failed with access denied.
    /// </summary>
    public static HandleScanStats Scan(string targetPath, IReadOnlyList<string> scannedFiles, bool recursive,
        List<FileHolder> holders, HashSet<int> seen)
    {
        if (!OperatingSystem.IsWindows() || IntPtr.Size != 8) return default;
        string root = NormalizePath(targetPath).TrimEnd('\\', '/');
        if (root.Length == 0) return default;
        string rootPrefix = root + "\\";
        var fileSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fileIdSet = new HashSet<FileIdKey>();
        for (int i = 0; i < scannedFiles.Count; i++)
        {
            string normalized;
            try { normalized = NormalizePath(scannedFiles[i]); }
            catch { continue; }
            fileSet.Add(normalized);
            try
            {
                using var targetStream = new FileStream(normalized, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (TryGetFileId(targetStream.SafeFileHandle.DangerousGetHandle(), out var targetId))
                    fileIdSet.Add(targetId);
            }
            catch
            {
                // If a target cannot be opened read-only, path matching still works and FileId matching is skipped for it.
            }
        }

        FileStream? probeStream = null;
        nint probeHandle = 0;
        try
        {
            string? probe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(probe) && File.Exists(probe))
            {
                try
                {
                    probeStream = new FileStream(probe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    probeHandle = probeStream.SafeFileHandle.DangerousGetHandle();
                }
                catch { }
            }
            if (probeHandle == 0 || probeHandle == -1) return default;

            int size = 4 * 1024 * 1024;
            byte* buffer = null;
            char* heapPathBuffer = null;
            int heapPathCapacity = 0;
            try
            {
                int status = 0;
                int needed = 0;
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    buffer = (byte*)NativeMemory.Realloc(buffer, (nuint)size);
                    if (buffer == null) return default;
                    status = Native.NtQuerySystemInformation(SystemExtendedHandleInformation, buffer, size, out needed);
                    if (status == 0) break;
                    if (status != unchecked((int)0xC0000004) && status != unchecked((int)0x80000005)) return default;
                    size = Math.Max(needed + 64 * 1024, size * 2);
                }
                if (status != 0) return default;

                nuint total = *(nuint*)buffer;
                int count = total > (nuint)MaxEntries ? MaxEntries : (int)total;
                byte* first = buffer + IntPtr.Size * 2;
                const int stride = 40;

                // Discover the File object type index from the probe handle we already own in the snapshot.
                uint? fileTypeIndex = DiscoverFileTypeIndex(first, count, stride, probeHandle);
                if (fileTypeIndex is null) return default;

                // Count file handles per PID so a pathologically leaky host (millions of handles)
                // cannot consume the scan budget before normal processes are inspected.
                var fileCounts = new Dictionary<int, int>(64);
                for (int i = 0; i < count; i++)
                {
                    byte* countedEntry = first + i * stride;
                    if (*(ushort*)(countedEntry + 30) != (ushort)fileTypeIndex.Value) continue;
                    int countedPid = (int)*(nint*)(countedEntry + 8);
                    if (countedPid <= 4) continue;
                    fileCounts.TryGetValue(countedPid, out int seenCount);
                    if (seenCount < int.MaxValue) fileCounts[countedPid] = seenCount + 1;
                }
                HashSet<int>? heavyPids = null;
                foreach (var pair in fileCounts)
                {
                    if (pair.Value <= HeavyProcessFileHandles) continue;
                    (heavyPids ??= []).Add(pair.Key);
                }
                int phases = heavyPids is null ? 1 : 2;

                char* pathBuffer = stackalloc char[1024];
                var processes = new Dictionary<int, nint>(64);
                long started = Stopwatch.GetTimestamp();
                bool truncated = total > (nuint)count;
                int skipped = 0;
                int denied = 0;
                try
                {
                    for (int phase = 0; phase < phases; phase++)
                    for (int i = 0; i < count; i++)
                    {
                        if ((i & 0xFFF) == 0 && Stopwatch.GetElapsedTime(started).TotalMilliseconds > TimeBudgetMs)
                        {
                            truncated = true;
                            goto ScanDone;
                        }
                        byte* entry = first + i * stride;
                        ushort typeIndex = *(ushort*)(entry + 30);
                        if (typeIndex != (ushort)fileTypeIndex.Value) continue;
                        int pid = (int)*(nint*)(entry + 8);
                        if (pid <= 4) continue;
                        if (heavyPids is not null)
                        {
                            bool heavy = heavyPids.Contains(pid);
                            if ((phase == 0 && heavy) || (phase == 1 && !heavy)) continue;
                        }
                        nint handleValue = *(nint*)(entry + 16);
                        if (handleValue == 0) continue;

                        if (!processes.TryGetValue(pid, out nint process))
                        {
                            process = OpenProcess(ProcessDupHandle, false, pid);
                            if (process == 0 && Marshal.GetLastWin32Error() == ErrorAccessDenied) denied++;
                            processes[pid] = process;
                        }
                        if (process == 0) continue;
                        if (!DuplicateHandle(process, handleValue, GetCurrentProcess(), out nint duplicate, 0, false, DuplicateSameAccess))
                        {
                            if (Marshal.GetLastWin32Error() == ErrorAccessDenied) denied++;
                            else skipped++;
                            continue;
                        }
                        try
                        {
                            if (GetFileType(duplicate) != 1) continue; // disk files/directories only
                            string? resolved = TryGetFinalPath(duplicate, pathBuffer, 1024, ref heapPathBuffer, ref heapPathCapacity);
                            bool match = false;
                            if (resolved is not null)
                            {
                                string path = StripPrefix(resolved);
                                match = fileSet.Contains(path) ||
                                    (recursive && (path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                                                   path.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)));
                            }
                            if (!match && fileIdSet.Count > 0 && TryGetFileId(duplicate, out var candidateId) && fileIdSet.Contains(candidateId))
                                match = true;
                            if (!match)
                            {
                                if (resolved is null) skipped++; // path unresolvable, too long, or empty
                                continue;
                            }
                            if (seen.Add(pid))
                            {
                                string appPath = ProcessActions.TryGetPath(pid) ?? "";
                                string imageName = "";
                                try { imageName = Path.GetFileName(appPath); } catch { }
                                if (string.IsNullOrEmpty(imageName))
                                {
                                    try { using var processInfo = Process.GetProcessById(pid); imageName = processInfo.ProcessName; }
                                    catch { imageName = "unknown"; }
                                }
                                string friendly;
                                try { friendly = ProcessCatalog.Get(imageName).FriendlyName; }
                                catch { friendly = imageName; }
                                holders.Add(new FileHolder(pid, friendly, Formatting.ExeLabel(imageName), appPath, Localizer.T("句柄扫描")));
                            }
                        }
                        finally
                        {
                            CloseHandle(duplicate);
                        }
                    }
                ScanDone:
                    ;
                }
                finally
                {
                    foreach (var pair in processes)
                        if (pair.Value != 0) CloseHandle(pair.Value);
                }
                return new HandleScanStats(truncated, skipped, denied);
            }
            finally
            {
                if (heapPathBuffer != null) NativeMemory.Free(heapPathBuffer);
                if (buffer != null) NativeMemory.Free(buffer);
            }
        }
        finally
        {
            probeStream?.Dispose();
        }
    }

    static bool TryGetFileId(nint handle, out FileIdKey id)
    {
        id = default;
        if (handle == 0 || handle == -1) return false;
        FileIdInfo info = default;
        if (!GetFileInformationByHandleEx(handle, FileIdInfoClass, &info, (uint)sizeof(FileIdInfo))) return false;
        id = new FileIdKey(info.VolumeSerialNumber, info.FileIdLow, info.FileIdHigh);
        return true;
    }

    static string? TryGetFinalPath(nint handle, char* stackBuffer, int stackCapacity, ref char* heapBuffer, ref int heapCapacity)
    {
        uint length = GetFinalPathNameByHandleW(handle, stackBuffer, (uint)stackCapacity, 0);
        if (length == 0) return null;
        if (length < (uint)stackCapacity) return new string(stackBuffer, 0, (int)length);

        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (length > MaxFinalPathChars) return null;
            int needed = (int)length;
            if (needed < 1) return null;
            char* pathBuffer;
            int capacity;
            if (heapBuffer != null && heapCapacity >= needed)
            {
                pathBuffer = heapBuffer;
                capacity = heapCapacity;
            }
            else
            {
                char* grown = (char*)NativeMemory.Realloc(heapBuffer, (nuint)needed * sizeof(char));
                if (grown == null) return null;
                heapBuffer = grown;
                heapCapacity = needed;
                pathBuffer = heapBuffer;
                capacity = heapCapacity;
            }
            uint written = GetFinalPathNameByHandleW(handle, pathBuffer, (uint)capacity, 0);
            if (written == 0) return null;
            if (written < (uint)capacity) return new string(pathBuffer, 0, (int)written);
            length = written > (uint)capacity ? written : (uint)capacity + 1;
            if (length > MaxFinalPathChars) return null;
        }
        return null;
    }

    static string StripPrefix(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return @"\\" + path[8..];
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path[4..];
        return path;
    }

    static uint? DiscoverFileTypeIndex(byte* first, int count, int stride, nint target)
    {
        int currentPid = Environment.ProcessId;
        for (int i = 0; i < count; i++)
        {
            byte* entry = first + i * stride;
            if ((int)*(nint*)(entry + 8) != currentPid) continue;
            if (*(nint*)(entry + 16) != target) continue;
            ushort index = *(ushort*)(entry + 30);
            if (index != 0) return index;
        }
        return null;
    }
}
