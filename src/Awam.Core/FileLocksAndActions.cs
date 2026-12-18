using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Awam.Core;

public sealed record FileHolder(int Pid, string FriendlyName, string ImageName, string ApplicationPath);

public sealed record FileLockResult(bool Success, string? Error, FileHolder[] Holders);

/// <summary>Uses the Windows Restart Manager to find which processes currently hold a file.</summary>
public static unsafe class FileLockService
{
    public static FileLockResult FindHolderProcesses(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return new FileLockResult(false, Localizer.T("请输入或选择一个文件。"), []);
        string fullPath;
        try { fullPath = Path.GetFullPath(path.Trim().Trim('"')); }
        catch (Exception ex) { return new FileLockResult(false, Localizer.F("路径无效：{0}", ex.Message), []); }
        if (Directory.Exists(fullPath)) return new FileLockResult(false, Localizer.T("Restart Manager 按文件登记占用；文件夹请展开后选择具体文件。"), []);
        if (!File.Exists(fullPath)) return new FileLockResult(false, Localizer.F("文件不存在：{0}", fullPath), []);

        if (OperatingSystem.IsMacOS()) return MacCatalogs.Holders(fullPath);
        if (!OperatingSystem.IsWindows()) return new FileLockResult(false, MacCatalogs.Unsupported, []);
        uint session = 0;
        char* key = stackalloc char[33];
        int status = Native.RmStartSession(out session, 0, key);
        if (status != 0) return new FileLockResult(false, Localizer.F("无法启动 Restart Manager 会话：{0}", new Win32Exception(status).Message), []);
        try
        {
            fixed (char* pathPtr = fullPath)
            {
                char** files = &pathPtr;
                status = Native.RmRegisterResources(session, 1, files, 0, 0, 0, 0);
            }
            if (status != 0) return new FileLockResult(false, Localizer.F("注册文件失败：{0}", new Win32Exception(status).Message), []);

            uint needed = 0, count = 0, reasons = 0;
            status = Native.RmGetList(session, out needed, ref count, null, out reasons);
            if (needed == 0) return new FileLockResult(true, null, []);
            int stride = Marshal.SizeOf<Native.RmProcessInfo>();
            Native.RmProcessInfo* entries = (Native.RmProcessInfo*)NativeMemory.Alloc((nuint)needed, (nuint)stride);
            try
            {
                count = needed;
                status = Native.RmGetList(session, out needed, ref count, entries, out reasons);
                if (status != 0)
                    return new FileLockResult(false, Localizer.F("枚举占用进程失败：{0}", new Win32Exception(status).Message), []);
                var holders = new List<FileHolder>((int)count);
                var seen = new HashSet<int>();
                for (int i = 0; i < count; i++)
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
                    holders.Add(new FileHolder(pid, friendly, Formatting.ExeLabel(imageName), appPath));
                }
                return new FileLockResult(true, null, holders.ToArray());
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
public static unsafe class ProcessActions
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
}
