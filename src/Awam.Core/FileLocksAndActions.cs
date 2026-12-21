using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Awam.Core;

public sealed record FileHolder(int Pid, string FriendlyName, string ImageName, string ApplicationPath, string Source = "Restart Manager");

public sealed record FileLockResult(bool Success, string? Error, FileHolder[] Holders, int ScannedFiles = 0, bool Truncated = false, bool Recursive = false, bool HandleScanTruncated = false, int UncheckedFiles = 0, int HandleScanSkipped = 0, int HandleScanDenied = 0);

/// <summary>Uses the Windows Restart Manager to find which processes currently hold a file or a folder tree.</summary>
public static unsafe class FileLockService
{
    public const int MaxScanFiles = 512;
    public const int MaxScanDepth = 8;
    const int SessionBatchSize = 64;

    public static FileLockResult FindHolderProcesses(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return new FileLockResult(false, Localizer.T("请输入或选择一个文件。"), []);
        string fullPath;
        try { fullPath = Path.GetFullPath(path.Trim().Trim('"')); }
        catch (Exception ex) { return new FileLockResult(false, Localizer.F("路径无效：{0}", ex.Message), []); }

        if (Directory.Exists(fullPath))
        {
            if (OperatingSystem.IsMacOS()) return new FileLockResult(false, Localizer.T("仅 Windows 支持文件夹递归扫描。"), []);
            if (!OperatingSystem.IsWindows()) return new FileLockResult(false, MacCatalogs.Unsupported, []);
            var files = new List<string>(64);
            bool truncated = false;
            var pending = new Stack<(string Directory, int Depth)>();
            pending.Push((fullPath, 0));
            while (pending.Count > 0 && !truncated)
            {
                var (directory, depth) = pending.Pop();
                IEnumerable<string> entries;
                try { entries = Directory.EnumerateFileSystemEntries(directory); }
                catch { continue; }
                foreach (string entry in entries)
                {
                    if (files.Count >= MaxScanFiles) { truncated = true; break; }
                    if (Directory.Exists(entry))
                    {
                        if (depth < MaxScanDepth) pending.Push((entry, depth + 1));
                        else truncated = true;
                        continue;
                    }
                    files.Add(entry);
                }
            }
            if (files.Count == 0)
                return new FileLockResult(false, Localizer.T("文件夹中没有可分析的文件。"), [], 0, truncated, true);
            return ScanWindowsFiles(files, recursive: true, truncated, fullPath);
        }
        if (!File.Exists(fullPath)) return new FileLockResult(false, Localizer.F("文件不存在：{0}", fullPath), []);

        if (OperatingSystem.IsMacOS())
        {
            var macResult = MacCatalogs.Holders(fullPath);
            return macResult with { ScannedFiles = 1 };
        }
        if (!OperatingSystem.IsWindows()) return new FileLockResult(false, MacCatalogs.Unsupported, []);
        return ScanWindowsFiles([fullPath], recursive: false, truncated: false, fullPath);
    }

    static FileLockResult ScanWindowsFiles(List<string> files, bool recursive, bool truncated, string targetPath)
    {
        var holders = new List<FileHolder>(16);
        var seen = new HashSet<int>();
        int uncheckedFiles = 0;
        for (int offset = 0; offset < files.Count; offset += SessionBatchSize)
        {
            int count = Math.Min(SessionBatchSize, files.Count - offset);
            var outcome = ScanWindowsBatch(files, offset, count, holders, seen);
            if (outcome.Error is not null)
                return new FileLockResult(false, outcome.Error, [], files.Count, truncated, recursive, UncheckedFiles: uncheckedFiles + outcome.UncheckedFiles);
            uncheckedFiles += outcome.UncheckedFiles;
        }
        var handleStats = default(WindowsFileHandleScanner.HandleScanStats);
        try
        {
            handleStats = WindowsFileHandleScanner.Scan(targetPath, files, recursive, holders, seen);
        }
        catch
        {
            // The handle scan is a best-effort supplement to Restart Manager and never fails the query.
        }
        return new FileLockResult(true, null, holders.ToArray(), files.Count, truncated, recursive, handleStats.Truncated,
            uncheckedFiles, handleStats.Skipped, handleStats.Denied);
    }

    internal readonly record struct RmBatchAttempt(string? GlobalError, string? BatchError);
    internal readonly record struct RmBatchOutcome(string? Error, int UncheckedFiles);

    /// <summary>
    /// Scans one Restart Manager batch and isolates failures by binary splitting. A session-start failure is
    /// global and returned as an error; registration/list failures only split the affected range, and a single
    /// failing file is counted in <see cref="RmBatchOutcome.UncheckedFiles"/> instead of failing the whole query.
    /// </summary>
    internal static RmBatchOutcome ScanWindowsBatch(List<string> files, int offset, int count, List<FileHolder> holders, HashSet<int> seen)
    {
        return ScanWindowsBatchIsolated(files, offset, count, holders, seen, ScanWindowsBatchAttempt);
    }

    internal static RmBatchOutcome ScanWindowsBatchIsolated(List<string> files, int offset, int count,
        List<FileHolder> holders, HashSet<int> seen,
        Func<List<string>, int, int, List<FileHolder>, HashSet<int>, RmBatchAttempt> attempt)
    {
        var probe = attempt(files, offset, count, holders, seen);
        if (probe.GlobalError is not null) return new RmBatchOutcome(probe.GlobalError, 0);
        if (probe.BatchError is null) return new RmBatchOutcome(null, 0);
        if (count <= 1) return new RmBatchOutcome(null, 1);
        int leftCount = count / 2;
        var left = ScanWindowsBatchIsolated(files, offset, leftCount, holders, seen, attempt);
        if (left.Error is not null) return left;
        var right = ScanWindowsBatchIsolated(files, offset + leftCount, count - leftCount, holders, seen, attempt);
        int uncheckedFiles = left.UncheckedFiles + right.UncheckedFiles;
        return new RmBatchOutcome(right.Error, uncheckedFiles);
    }

    static RmBatchAttempt ScanWindowsBatchAttempt(List<string> files, int offset, int count, List<FileHolder> holders, HashSet<int> seen)
    {
        uint session = 0;
        char* key = stackalloc char[33];
        int status = Native.RmStartSession(out session, 0, key);
        if (status != 0)
            return new RmBatchAttempt(Localizer.F("无法启动 Restart Manager 会话：{0}", new Win32Exception(status).Message), null);
        try
        {
            nint* pointers = (nint*)NativeMemory.Alloc((nuint)count, (nuint)sizeof(nint));
            try
            {
                for (int i = 0; i < count; i++) pointers[i] = 0;
                for (int i = 0; i < count; i++)
                    pointers[i] = Marshal.StringToHGlobalUni(files[offset + i]);
                status = Native.RmRegisterResources(session, (uint)count, (char**)pointers, 0, 0, 0, 0);
            }
            finally
            {
                for (int i = 0; i < count; i++)
                    if (pointers[i] != 0) Marshal.FreeHGlobal(pointers[i]);
                NativeMemory.Free(pointers);
            }
            if (status != 0)
                return new RmBatchAttempt(null, Localizer.F("注册文件失败：{0}", new Win32Exception(status).Message));

            uint needed = 0, actual = 0, reasons = 0;
            status = Native.RmGetList(session, out needed, ref actual, null, out reasons);
            const int ErrorMoreData = 234;
            if (status != 0 && status != ErrorMoreData)
                return new RmBatchAttempt(null, Localizer.F("枚举占用进程失败：{0}", new Win32Exception(status).Message));
            if (needed == 0) return new RmBatchAttempt(null, null);
            int stride = Marshal.SizeOf<Native.RmProcessInfo>();
            Native.RmProcessInfo* entries = (Native.RmProcessInfo*)NativeMemory.Alloc((nuint)needed, (nuint)stride);
            try
            {
                actual = needed;
                status = Native.RmGetList(session, out needed, ref actual, entries, out reasons);
                if (status != 0)
                    return new RmBatchAttempt(null, Localizer.F("枚举占用进程失败：{0}", new Win32Exception(status).Message));
                for (int i = 0; i < actual; i++)
                {
                    byte* entry = (byte*)entries + i * stride;
                    int pid = *(int*)entry;
                    if (!seen.Add(pid)) continue;
                    string appPath = Marshal.PtrToStringUni((nint)(entry + 12)) ?? ""; // RM_UNIQUE_PROCESS is 12 bytes (DWORD + FILETIME)
                    string imageName = "";
                    try { imageName = Path.GetFileName(appPath); } catch { }
                    if (string.IsNullOrEmpty(imageName))
                    {
                        try { using var p = Process.GetProcessById(pid); imageName = p.ProcessName; } catch { imageName = "unknown"; }
                    }
                    string friendly;
                    try { friendly = ProcessCatalog.Get(imageName).FriendlyName; }
                    catch { friendly = imageName; }
                    holders.Add(new FileHolder(pid, friendly, Formatting.ExeLabel(imageName), appPath, "Restart Manager"));
                }
                return new RmBatchAttempt(null, null);
            }
            finally
            {
                NativeMemory.Free(entries);
            }
        }
        finally
        {
            Native.RmEndSession(session);
        }
    }
}

/// <summary>Safe wrappers for process actions. PIDs 0/4 and the current process are always protected.</summary>
public static unsafe partial class ProcessActions
{
    public static string? TryGetPath(int pid)
    {
        if (pid <= 0) return null;
        if (OperatingSystem.IsMacOS()) return MacSystemSampler.GetPath(pid);
        if (OperatingSystem.IsLinux())
        {
            try
            {
                var target = new FileInfo("/proc/" + pid + "/exe").ResolveLinkTarget(false);
                return target?.FullName;
            }
            catch { return null; }
        }
        if (!OperatingSystem.IsWindows()) return null;
        nint handle = Native.OpenProcess(Native.ProcessQueryLimitedInformation, false, pid);
        if (handle == 0) return null;
        try
        {
            char* buffer = stackalloc char[1024];
            uint size = 1024;
            return Native.QueryFullProcessImageNameW(handle, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : null;
        }
        finally
        {
            Native.CloseHandle(handle);
        }
    }

    public static bool IsProtected(int pid) => pid <= 4 || pid == Environment.ProcessId;

    /// <summary>True when an image name refers to the Windows shell process (explorer or explorer.exe).</summary>
    public static bool IsExplorerImage(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        string image = name.Trim();
        if (image.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) image = image[..^4];
        return string.Equals(image, "explorer", StringComparison.OrdinalIgnoreCase);
    }

    static bool HasExplorerProcess()
    {
        var processes = Process.GetProcessesByName("explorer");
        bool any = processes.Length > 0;
        for (int i = 0; i < processes.Length; i++) processes[i].Dispose();
        return any;
    }

    /// <summary>Restarts the Windows shell (explorer.exe). Returns null on success or a readable error.</summary>
    public static string? RestartExplorer()
    {
        if (!OperatingSystem.IsWindows()) return Localizer.T("当前平台不支持重启资源管理器。");
        try
        {
            var existing = Process.GetProcessesByName("explorer");
            var oldIds = new List<int>(existing.Length);
            bool accessDenied = false;
            for (int i = 0; i < existing.Length; i++)
            {
                var process = existing[i];
                oldIds.Add(process.Id);
                try
                {
                    if (!process.HasExited) process.Kill();
                }
                catch (Win32Exception ex) when (ex.NativeErrorCode == 5)
                {
                    accessDenied = true;
                }
                catch (InvalidOperationException)
                {
                    // Already exited between enumeration and Kill.
                }
                finally
                {
                    process.Dispose();
                }
            }
            if (accessDenied) return Localizer.T("拒绝访问：重启资源管理器可能需要管理员权限。");

            if (oldIds.Count > 0)
            {
                var wait = Stopwatch.StartNew();
                while (wait.ElapsedMilliseconds < 2500)
                {
                    bool anyOldAlive = false;
                    for (int i = 0; i < oldIds.Count; i++)
                    {
                        try
                        {
                            using var p = Process.GetProcessById(oldIds[i]);
                            if (!p.HasExited) { anyOldAlive = true; break; }
                        }
                        catch (ArgumentException) { }
                        catch (InvalidOperationException) { }
                    }
                    if (!anyOldAlive) break;
                    Thread.Sleep(100);
                }
                wait.Restart();
                while (wait.ElapsedMilliseconds < 3000)
                {
                    if (HasExplorerProcess()) return null; // Windows AutoRestartShell already relaunched the shell
                    Thread.Sleep(100);
                }
            }

            if (!HasExplorerProcess())
            {
                using var started = Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
                var wait = Stopwatch.StartNew();
                while (wait.ElapsedMilliseconds < 2500)
                {
                    if (HasExplorerProcess()) return null;
                    Thread.Sleep(100);
                }
            }
            return HasExplorerProcess() ? null : Localizer.T("资源管理器已结束，但未能自动重新启动。");
        }
        catch (Exception ex)
        {
            return Localizer.F("重启资源管理器失败：{0}", ex.Message);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ShellExecuteInfoW
    {
        public uint cbSize;
        public uint fMask;
        public nint hwnd;
        public nint lpVerb;
        public nint lpFile;
        public nint lpParameters;
        public nint lpDirectory;
        public int nShow;
        public nint hInstApp;
        public nint lpIDList;
        public nint lpClass;
        public nint hkeyClass;
        public uint dwHotKey;
        public nint hIconOrMonitor;
        public nint hProcess;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool ShellExecuteExW(ref ShellExecuteInfoW info);

    /// <summary>Splits a command line into executable + argument tail (double quotes protect paths with spaces).</summary>
    internal static bool TryParseCommandLine(string? commandLine, out string fileName, out string arguments)
    {
        fileName = "";
        arguments = "";
        if (string.IsNullOrWhiteSpace(commandLine)) return false;
        string text = commandLine.Trim();
        if (text[0] == '"')
        {
            int end = text.IndexOf('"', 1);
            if (end <= 1) return false;
            fileName = text[1..end].Trim();
            arguments = text[(end + 1)..].Trim();
        }
        else
        {
            int split = text.IndexOfAny([' ', '\t']);
            if (split < 0) fileName = text;
            else
            {
                fileName = text[..split];
                arguments = text[(split + 1)..].Trim();
            }
        }
        if (fileName.Length == 0) return false;
        fileName = Environment.ExpandEnvironmentVariables(fileName);
        return true;
    }

    /// <summary>Launches a command through the shell, optionally elevated with UAC. Returns null on success.</summary>
    public static string? RunNewTask(string? commandLine, bool asAdmin)
    {
        if (!OperatingSystem.IsWindows()) return Localizer.T("当前平台不支持运行新任务。");
        if (string.IsNullOrWhiteSpace(commandLine)) return Localizer.T("请输入要运行的程序或命令。");
        if (!TryParseCommandLine(commandLine, out string fileName, out string arguments)) return Localizer.T("无法解析命令行。");

        nint verb = Marshal.StringToHGlobalUni(asAdmin ? "runas" : "open");
        nint file = Marshal.StringToHGlobalUni(fileName);
        nint args = arguments.Length == 0 ? 0 : Marshal.StringToHGlobalUni(arguments);
        try
        {
            var info = new ShellExecuteInfoW
            {
                cbSize = (uint)Marshal.SizeOf<ShellExecuteInfoW>(),
                fMask = 0x00000040, // SEE_MASK_NOCLOSEPROCESS
                lpVerb = verb,
                lpFile = file,
                lpParameters = args,
                nShow = 1, // SW_SHOWNORMAL
            };
            if (!ShellExecuteExW(ref info))
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 1223 /* ERROR_CANCELLED */) return Localizer.T("已取消管理员授权。");
                return Localizer.F("启动新任务失败：{0}", new Win32Exception(err).Message);
            }
            if (info.hProcess != 0) Native.CloseHandle(info.hProcess);
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(verb);
            Marshal.FreeHGlobal(file);
            if (args != 0) Marshal.FreeHGlobal(args);
        }
    }

    /// <summary>Opens Explorer with the process executable selected. Returns null on success or a readable error.</summary>
    public static string? OpenFileLocation(int pid)
    {
        string? path = TryGetPath(pid);
        if (string.IsNullOrEmpty(path)) return Localizer.T("无法读取进程的可执行文件路径（可能需要更高权限或进程已退出）。");
        try
        {
            if (!File.Exists(path)) return Localizer.F("可执行文件已不存在：{0}", path);
            if (OperatingSystem.IsMacOS())
            {
                using var finder = Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { "-R", path } });
                return null;
            }
            if (OperatingSystem.IsLinux())
            {
                var opener = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
                opener.ArgumentList.Add(Path.GetDirectoryName(path) ?? "/");
                using var opened = Process.Start(opener);
                return null;
            }
            if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            return null;
        }
        catch (Exception ex)
        {
            return Localizer.F("打开文件位置失败：{0}", ex.Message);
        }
    }

    /// <summary>Opens Explorer with an arbitrary file or folder selected. Returns null on success or a readable error.</summary>
    public static string? OpenFileLocationPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return Localizer.T("未提供路径。");
        path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
        if (!File.Exists(path) && !Directory.Exists(path)) return Localizer.F("路径不存在：{0}", path);
        try
        {
            if (OperatingSystem.IsMacOS())
            {
                using var finder = Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { "-R", path } });
                return null;
            }
            if (OperatingSystem.IsLinux())
            {
                var opener = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
                opener.ArgumentList.Add(File.Exists(path) ? Path.GetDirectoryName(path) ?? "/" : path);
                using var opened = Process.Start(opener);
                return null;
            }
            if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
            if (File.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            else
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            return null;
        }
        catch (Exception ex)
        {
            return Localizer.F("打开文件位置失败：{0}", ex.Message);
        }
    }

    /// <summary>Extracts the executable from a service command line (quoted or first token).</summary>
    public static string? ServiceExecutablePath(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return null;
        string command = Environment.ExpandEnvironmentVariables(commandLine.Trim());
        if (command.StartsWith('"'))
        {
            int end = command.IndexOf('"', 1);
            if (end > 1) return command[1..end];
        }
        int space = command.IndexOfAny([' ', '\t']);
        string binary = space >= 0 ? command[..space] : command;
        return string.IsNullOrWhiteSpace(binary) ? null : binary.Trim('"');
    }

    /// <summary>True when a process no longer exists or the PID/creation time identifies a different instance.</summary>
    public static bool IsProcessGone(int pid, long expectedCreateTime100ns = 0)
    {
        if (pid <= 0) return true;
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.HasExited) return true;
            if (expectedCreateTime100ns > 0)
            {
                try
                {
                    long actual = process.StartTime.ToUniversalTime().ToFileTime();
                    if (Math.Abs(actual - expectedCreateTime100ns) > TimeSpan.TicksPerSecond * 2) return true;
                }
                catch
                {
                    // Creation time can be unavailable for protected processes; assume the PID is still live.
                }
            }
            return false;
        }
        catch (ArgumentException) { return true; }
        catch (InvalidOperationException) { return true; }
        catch { return false; }
    }

    /// <summary>True when a kill error means the target already exited or its PID was reused by another process.</summary>
    public static bool IsGoneError(string? error) =>
        error is not null &&
        (string.Equals(error, Localizer.T("进程已经退出。"), StringComparison.Ordinal) ||
         string.Equals(error, Localizer.T("目标进程已退出或被另一个实例替换，请刷新后重试。"), StringComparison.Ordinal));

    /// <summary>Terminates a process (optionally its entire tree). Returns null on success or a readable error.</summary>
    public static string? Kill(int pid, bool entireTree, long expectedCreateTime100ns = 0)
    {
        if (IsProtected(pid)) return Localizer.T("该进程受保护，不能结束。");
        try
        {
            using var process = Process.GetProcessById(pid);
            if (expectedCreateTime100ns > 0)
            {
                try
                {
                    long actual = process.StartTime.ToUniversalTime().ToFileTime();
                    if (Math.Abs(actual - expectedCreateTime100ns) > TimeSpan.TicksPerSecond * 2)
                        return Localizer.T("目标进程已退出或被另一个实例替换，请刷新后重试。");
                }
                catch
                {
                    // StartTime can be unavailable for protected processes; fall through to Kill and report its error.
                }
            }
            process.Kill(entireProcessTree: entireTree);
            // Wait briefly so the next snapshot refresh already excludes the terminated process.
            try { process.WaitForExit(2000); } catch { }
            return null;
        }
        catch (ArgumentException) { return Localizer.T("进程已经退出。"); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 5) { return Localizer.T("拒绝访问：结束此进程可能需要管理员权限。"); }
        catch (InvalidOperationException) { return Localizer.T("进程已经退出。"); }
        catch (Exception ex) { return ex.Message; }
    }

    const int ProcessPowerThrottlingClass = 4; // PROCESS_INFORMATION_CLASS.ProcessPowerThrottling
    const uint PowerThrottlingVersion = 1;
    const uint ExecutionSpeedMask = 0x1; // PROCESS_POWER_THROTTLING_EXECUTION_SPEED

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessPowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    static string EfficiencyError(int error) => error switch
    {
        5 => Localizer.T("拒绝访问：调整该进程的效率模式可能需要管理员权限。"),
        87 or 50 => Localizer.T("当前 Windows 版本不支持效率模式（需要 Windows 11 22H2 或更新版本）。"),
        _ => new Win32Exception(error).Message,
    };

    /// <summary>Reads whether EcoQoS efficiency mode (power throttling execution speed) is enabled for a process.</summary>
    public static string? GetEfficiencyMode(int pid, out bool enabled)
    {
        enabled = false;
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        if (pid <= 0) return Localizer.T("无效的进程 ID。");
        nint handle = Native.OpenProcess(Native.ProcessQueryLimitedInformation, false, pid);
        if (handle == 0)
        {
            int err = Marshal.GetLastWin32Error();
            return err == 5 ? Localizer.T("无法读取效率模式：拒绝访问。") : new Win32Exception(err).Message;
        }
        try
        {
            ProcessPowerThrottlingState state = default;
            if (!Native.GetProcessInformation(handle, ProcessPowerThrottlingClass, &state, (uint)sizeof(ProcessPowerThrottlingState)))
                return EfficiencyError(Marshal.GetLastWin32Error());
            enabled = (state.StateMask & ExecutionSpeedMask) != 0;
            return null;
        }
        finally
        {
            Native.CloseHandle(handle);
        }
    }

    /// <summary>Enables or disables EcoQoS efficiency mode. Null = success; protected processes are always rejected.</summary>
    public static string? SetEfficiencyMode(int pid, bool enabled)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        if (IsProtected(pid)) return Localizer.T("该进程受保护，不能调整效率模式。");
        nint handle = Native.OpenProcess(Native.ProcessSetInformation | Native.ProcessQueryLimitedInformation, false, pid);
        if (handle == 0)
        {
            int err = Marshal.GetLastWin32Error();
            return err == 5 ? Localizer.T("拒绝访问：调整该进程的效率模式可能需要管理员权限。") : new Win32Exception(err).Message;
        }
        try
        {
            var state = new ProcessPowerThrottlingState
            {
                Version = PowerThrottlingVersion,
                ControlMask = ExecutionSpeedMask,
                StateMask = enabled ? ExecutionSpeedMask : 0u,
            };
            if (Native.SetProcessInformation(handle, ProcessPowerThrottlingClass, &state, (uint)sizeof(ProcessPowerThrottlingState))) return null;
            return EfficiencyError(Marshal.GetLastWin32Error());
        }
        finally
        {
            Native.CloseHandle(handle);
        }
    }

    /// <summary>Sets a Win32 priority class (0x40 low, 0x20 normal, 0x80 high, ...). Null = success.</summary>
    public static string? SetPriority(int pid, uint priorityClass)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        if (IsProtected(pid)) return Localizer.T("该进程受保护，不能调整优先级。");
        if (priorityClass is not (0x40 or 0x4000 or 0x20 or 0x8000 or 0x80))
            return Localizer.T("不支持的优先级。");
        nint handle = Native.OpenProcess(Native.ProcessSetInformation | Native.ProcessQueryLimitedInformation, false, pid);
        if (handle == 0)
        {
            int err = Marshal.GetLastWin32Error();
            return err == 5 ? Localizer.T("拒绝访问：调整该进程优先级可能需要管理员权限。") : new Win32Exception(err).Message;
        }
        try
        {
            if (Native.SetPriorityClass(handle, priorityClass)) return null;
            int err = Marshal.GetLastWin32Error();
            return err == 5 ? Localizer.T("拒绝访问：调整该进程优先级可能需要管理员权限。") : new Win32Exception(err).Message;
        }
        finally
        {
            Native.CloseHandle(handle);
        }
    }

    /// <summary>True on Windows, where ntdll's NtSuspendProcess/NtResumeProcess are available.</summary>
    public static bool IsSuspensionSupported => OperatingSystem.IsWindows();

    /// <summary>
    /// Suspends or resumes all threads of a process. Null = success; protected processes are always rejected,
    /// and a non-zero creation time must match the current process instance before any action is taken.
    /// </summary>
    public static string? SetSuspended(int pid, bool suspended, long createTime100ns = 0)
    {
        if (!OperatingSystem.IsWindows()) return Localizer.T("仅 Windows 支持暂停或恢复进程。");
        if (pid <= 0) return Localizer.T("无效的进程 ID。");
        if (IsProtected(pid)) return Localizer.T("该进程受保护，不能暂停或恢复。");

        nint handle = Native.OpenProcess(ProcessSuspendResume | Native.ProcessQueryLimitedInformation, false, pid);
        if (handle == 0)
        {
            int err = Marshal.GetLastWin32Error();
            if (err == 5) return Localizer.T("拒绝访问：暂停或恢复此进程可能需要管理员权限。");
            if (err == 3 || err == 87) return Localizer.T("进程已经退出。");
            return Localizer.F("无法打开进程：{0}", new Win32Exception(err).Message);
        }
        try
        {
            if (createTime100ns != 0)
            {
                if (!Native.GetProcessTimes(handle, out long creation, out _, out _, out _))
                    return Localizer.T("进程已经退出。");
                if (creation != createTime100ns)
                    return Localizer.T("目标进程已退出或被另一个实例替换，请刷新后重试。");
            }

            int status;
            try
            {
                status = suspended ? NtSuspendProcess(handle) : NtResumeProcess(handle);
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                return Localizer.T("当前系统不支持暂停或恢复进程。");
            }
            if (status == 0) return null;
            if (status == unchecked((int)0xC0000022))
                return Localizer.T("拒绝访问：暂停或恢复此进程可能需要管理员权限。");
            return Localizer.F("暂停或恢复进程失败（NTSTATUS 0x{0:X8}）。", unchecked((uint)status));
        }
        finally
        {
            Native.CloseHandle(handle);
        }
    }
}
