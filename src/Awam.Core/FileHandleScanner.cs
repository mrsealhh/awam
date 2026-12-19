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
    const int MaxEntries = 2_000_000;
    const int TimeBudgetMs = 2500;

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
    {
        if (!OperatingSystem.IsWindows() || IntPtr.Size != 8) return false;
        string root = NormalizePath(targetPath).TrimEnd('\\', '/');
        if (root.Length == 0) return false;
        string rootPrefix = root + "\\";
        var fileSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < scannedFiles.Count; i++)
        {
            try { fileSet.Add(NormalizePath(scannedFiles[i])); }
            catch { }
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
            if (probeHandle == 0 || probeHandle == -1) return false;

            int size = 4 * 1024 * 1024;
            byte* buffer = null;
            try
            {
                int status = 0;
                int needed = 0;
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    buffer = (byte*)NativeMemory.Realloc(buffer, (nuint)size);
                    if (buffer == null) return false;
                    status = Native.NtQuerySystemInformation(SystemExtendedHandleInformation, buffer, size, out needed);
                    if (status == 0) break;
                    if (status != unchecked((int)0xC0000004) && status != unchecked((int)0x80000005)) return false;
                    size = Math.Max(needed + 64 * 1024, size * 2);
                }
                if (status != 0) return false;

                nuint total = *(nuint*)buffer;
                int count = total > (nuint)MaxEntries ? MaxEntries : (int)total;
                byte* first = buffer + IntPtr.Size * 2;
                const int stride = 40;

                // Discover the File object type index from the probe handle we already own in the snapshot.
                uint? fileTypeIndex = DiscoverFileTypeIndex(first, count, stride, probeHandle);
                if (fileTypeIndex is null) return false;

                char* pathBuffer = stackalloc char[1024];
                var processes = new Dictionary<int, nint>(64);
                long started = Stopwatch.GetTimestamp();
                bool truncated = total > (nuint)count;
                try
                {
                    for (int i = 0; i < count; i++)
                    {
                        if ((i & 0xFFF) == 0 && Stopwatch.GetElapsedTime(started).TotalMilliseconds > TimeBudgetMs)
                        {
                            truncated = true;
                            break;
                        }
                        byte* entry = first + i * stride;
                        ushort typeIndex = *(ushort*)(entry + 30);
                        if (typeIndex != (ushort)fileTypeIndex.Value) continue;
                        int pid = (int)*(nint*)(entry + 8);
                        if (pid <= 4) continue;
                        nint handleValue = *(nint*)(entry + 16);
                        if (handleValue == 0) continue;

                        if (!processes.TryGetValue(pid, out nint process))
                        {
                            process = OpenProcess(ProcessDupHandle, false, pid);
                            processes[pid] = process;
                        }
                        if (process == 0) continue;
                        if (!DuplicateHandle(process, handleValue, GetCurrentProcess(), out nint duplicate, 0, false, DuplicateSameAccess))
                            continue;
                        try
                        {
                            if (GetFileType(duplicate) != 1) continue; // disk files/directories only
                            uint length = GetFinalPathNameByHandleW(duplicate, pathBuffer, 1024, 0);
                            if (length == 0 || length >= 1024) continue;
                            string path = new string(pathBuffer, 0, (int)length);
                            path = StripPrefix(path);
                            bool match = fileSet.Contains(path) ||
                                (recursive && (path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                                               path.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)));
                            if (!match) continue;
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
                }
                finally
                {
                    foreach (var pair in processes)
                        if (pair.Value != 0) CloseHandle(pair.Value);
                }
                return truncated;
            }
            finally
            {
                if (buffer != null) NativeMemory.Free(buffer);
            }
        }
        finally
        {
            probeStream?.Dispose();
        }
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
