using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Awam.Core;

/// <summary>Parsed non-system Scheduled Task (Task Scheduler XML schema, namespace agnostic).</summary>
public sealed record ScheduledTaskInfo(
    string TaskPath,
    string FolderPath,
    string TaskName,
    string Command,
    string TargetPath,
    string Arguments,
    bool HasBootTrigger,
    bool HasLogonTrigger,
    string LogonUserId,
    string PrincipalAccount,
    bool HighestRunLevel,
    bool Enabled,
    string Description,
    string Author,
    bool IsOsComponent);

public static partial class StartupCatalog
{
    const int MaxTaskFolders = 512;
    const int MaxTaskDepth = 16;
    static readonly string[] s_scriptHosts =
    [
        "cmd.exe", "powershell.exe", "pwsh.exe", "wscript.exe", "cscript.exe",
        "mshta.exe", "rundll32.exe", "regsvr32.exe", "conhost.exe", "schtasks.exe",
    ];

    static void ReadScheduledTasks(List<StartupItem> items)
    {
        string tasksRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "Tasks");
        if (!Directory.Exists(tasksRoot)) return;
        string currentSid = WindowsTokenService.GetCurrentUserSid() ?? "";
        string windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\', '/');
        int foldersVisited = 0;
        var stack = new Stack<(string Directory, string Relative, int Depth)>();
        stack.Push((tasksRoot, "", 0));

        while (stack.Count > 0 && foldersVisited < MaxTaskFolders)
        {
            var (directory, relative, depth) = stack.Pop();
            if (IsSystemTaskFolder(relative)) continue;
            foldersVisited++;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(directory); }
            catch { files = []; }
            foreach (string file in files)
            {
                string fileName = Path.GetFileName(file);
                if (string.IsNullOrEmpty(fileName)) continue;
                string taskRelative = string.IsNullOrEmpty(relative) ? fileName : relative + "\\" + fileName;
                string taskPath = "\\" + taskRelative.Replace('/', '\\');
                ScheduledTaskInfo? parsed;
                try { parsed = ParseTaskFile(file, taskPath); }
                catch { parsed = null; }
                if (parsed is null) continue;
                if (IsMicrosoftFolder(parsed.FolderPath) && parsed.IsOsComponent) continue;
                if (!parsed.HasBootTrigger && !parsed.HasLogonTrigger) continue;

                bool exists = !string.IsNullOrWhiteSpace(parsed.TargetPath) && File.Exists(parsed.TargetPath);
                string publisher = "";
                string description = parsed.Description;
                string fileDescription = "";
                if (exists)
                {
                    var metadata = ReadVersionInfo(parsed.TargetPath);
                    publisher = metadata.Company ?? "";
                    fileDescription = metadata.Description ?? "";
                }
                bool scriptHost = IsScriptHost(parsed.TargetPath);
                string displayName = !scriptHost && !string.IsNullOrWhiteSpace(description)
                    ? description
                    : parsed.TaskName;
                string location = ClassifyScheduledTaskLocation(parsed, currentSid);
                string scope = location.StartsWith(Localizer.T("所有用户"), StringComparison.Ordinal)
                    ? Localizer.T("所有用户")
                    : Localizer.T("当前用户");
                items.Add(new StartupItem(
                    displayName,
                    parsed.Command,
                    location,
                    scope,
                    parsed.Enabled,
                    RegistryHive.LocalMachine,
                    RegistryView.Registry64,
                    "",
                    "",
                    StartupItemKind.ScheduledTask,
                    taskPath,
                    parsed.TargetPath,
                    publisher,
                    Description: string.IsNullOrWhiteSpace(description) ? fileDescription : description,
                    IconPath: "",
                    FilePath: "",
                    PackageFamily: "",
                    PackageFullName: "",
                    TaskId: "",
                    EnabledByDefault: false,
                    UserConfigurable: true,
                    ImmediateRegistration: false));
            }

            if (depth >= MaxTaskDepth) continue;
            IEnumerable<string> subdirs;
            try { subdirs = Directory.EnumerateDirectories(directory); }
            catch { subdirs = []; }
            foreach (string sub in subdirs)
            {
                string name = Path.GetFileName(sub);
                if (string.IsNullOrEmpty(name)) continue;
                stack.Push((sub, string.IsNullOrEmpty(relative) ? name : relative + "\\" + name, depth + 1));
            }
        }
    }

    static string ClassifyScheduledTaskLocation(ScheduledTaskInfo task, string currentSid)
    {
        string principalSid = WindowsTokenService.ResolveAccountSid(task.PrincipalAccount) ?? "";
        var logonSid = WindowsTokenService.ResolveAccountSid(task.LogonUserId) ?? "";
        if (task.HasBootTrigger)
        {
            return Localizer.T("所有用户 · 计划任务");
        }
        if (task.HasLogonTrigger && (string.IsNullOrWhiteSpace(task.LogonUserId) || IsBroadGroupSid(logonSid)))
        {
            return Localizer.T("所有用户 · 计划任务");
        }
        if (IsSystemServiceSid(principalSid))
            return Localizer.T("系统 · 计划任务");
        if (IsBroadGroupSid(principalSid))
            return Localizer.T("所有用户 · 计划任务");
        if (IsOtherUserSid(principalSid, currentSid) || (task.HasLogonTrigger && IsOtherUserSid(logonSid, currentSid)))
            return Localizer.T("其他用户 · 计划任务");
        return Localizer.T("当前用户 · 计划任务");
    }

    static bool IsSystemServiceSid(string? sid) =>
        sid is "S-1-5-18" or "S-1-5-19" or "S-1-5-20";

    static bool IsBroadGroupSid(string? sid) =>
        sid is "S-1-1-0" or "S-1-5-4" or "S-1-5-11" or "S-1-5-32-544" or "S-1-5-32-545";

    static bool IsOtherUserSid(string? sid, string currentSid)
    {
        if (string.IsNullOrEmpty(sid)) return false;
        if (IsSystemServiceSid(sid) || IsBroadGroupSid(sid)) return false;
        return !string.Equals(sid, currentSid, StringComparison.OrdinalIgnoreCase);
    }

    static bool IsScriptHost(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string name = Path.GetFileName(path);
        for (int i = 0; i < s_scriptHosts.Length; i++)
            if (string.Equals(name, s_scriptHosts[i], StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static bool IsSystemTaskFolder(string relativeFolder)
    {
        if (string.IsNullOrEmpty(relativeFolder)) return false;
        string normalized = relativeFolder.Replace('/', '\\').Trim('\\');
        return normalized.Equals("Microsoft\\Windows", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("Microsoft\\Windows\\", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsMicrosoftFolder(string folderPath)
    {
        string normalized = (folderPath ?? "").Replace('/', '\\').Trim('\\');
        return normalized.Equals("Microsoft", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("Microsoft\\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Parses a Task Scheduler XML file. Unreadable, malformed or non-trigger tasks return null.</summary>
    public static ScheduledTaskInfo? ParseTaskFile(string path, string taskPath)
    {
        try
        {
            string xml = ReadTaskXmlText(path);
            return ParseTaskXml(xml, taskPath);
        }
        catch
        {
            return null;
        }
    }

    static string ReadTaskXmlText(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return System.Text.Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return System.Text.Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return System.Text.Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        return System.Text.Encoding.UTF8.GetString(bytes);
    }

    /// <summary>Parses Task Scheduler XML text (namespace agnostic), used by the loader and unit tests.</summary>
    public static ScheduledTaskInfo? ParseTaskXml(string xml, string taskPath)
    {
        try
        {
            // Reuse the compact packaged-manifest tokenizer instead of System.Xml.Linq to keep NativeAOT small.
            return TryParseManifestXml(xml, out var root)
                ? ParseTaskElement(root, taskPath)
                : null;
        }
        catch
        {
            return null;
        }
    }

    static ScheduledTaskInfo? ParseTaskElement(MiniElement? root, string taskPath)
    {
        if (root is null || !string.Equals(root.Name, "Task", StringComparison.OrdinalIgnoreCase)) return null;
        if (!IsValidScheduledTaskPath(taskPath, out string folderPath, out string taskName)) return null;

        bool hasBoot = false, hasLogon = false;
        string logonUser = "";
        var triggers = root.Child("Triggers");
        if (triggers is not null)
        {
            for (int i = 0; i < triggers.Children.Count; i++)
            {
                var trigger = triggers.Children[i];
                string kind = trigger.Name;
                if (!string.Equals(kind, "BootTrigger", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(kind, "LogonTrigger", StringComparison.OrdinalIgnoreCase))
                    continue;
                string enabledText = trigger.Child("Enabled")?.Value ?? "";
                if (string.Equals(enabledText, "false", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(kind, "BootTrigger", StringComparison.OrdinalIgnoreCase)) hasBoot = true;
                else
                {
                    hasLogon = true;
                    string user = trigger.Child("UserId")?.Value ?? "";
                    if (logonUser.Length == 0) logonUser = user;
                }
            }
        }
        if (!hasBoot && !hasLogon) return null;

        string rawCommand = "";
        string rawArgs = "";
        string workingDir = "";
        var actions = root.Child("Actions");
        if (actions is not null)
        {
            for (int i = 0; i < actions.Children.Count; i++)
            {
                var action = actions.Children[i];
                if (!string.Equals(action.Name, "Exec", StringComparison.OrdinalIgnoreCase)) continue;
                string command = action.Child("Command")?.Value ?? "";
                if (string.IsNullOrWhiteSpace(command)) continue;
                rawCommand = command;
                rawArgs = action.Child("Arguments")?.Value ?? "";
                workingDir = action.Child("WorkingDirectory")?.Value ?? "";
                break;
            }
        }
        if (string.IsNullOrWhiteSpace(rawCommand)) return null;

        string targetPath = ResolveTaskProgram(rawCommand, workingDir);
        if (string.IsNullOrWhiteSpace(targetPath)) return null;
        string commandLine = "\"" + targetPath + "\"" + (string.IsNullOrWhiteSpace(rawArgs) ? "" : " " + rawArgs.Trim());

        bool enabled = true;
        var settingsNode = root.Child("Settings");
        if (settingsNode is not null)
        {
            string enabledText = settingsNode.Child("Enabled")?.Value ?? "";
            if (string.Equals(enabledText, "false", StringComparison.OrdinalIgnoreCase)) enabled = false;
        }

        string principalAccount = "";
        bool highest = false;
        var principals = root.Child("Principals");
        var principal = principals?.Child("Principal");
        if (principal is not null)
        {
            principalAccount = principal.Child("UserId")?.Value ?? "";
            if (principalAccount.Length == 0) principalAccount = principal.Child("GroupId")?.Value ?? "";
            highest = string.Equals(principal.Child("RunLevel")?.Value, "HighestAvailable", StringComparison.OrdinalIgnoreCase);
        }

        var registration = root.Child("RegistrationInfo");
        string description = registration?.Child("Description")?.Value ?? "";
        string author = registration?.Child("Author")?.Value ?? "";

        string windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\', '/');
        bool osComponent = targetPath.StartsWith(windowsDir + "\\", StringComparison.OrdinalIgnoreCase)
            || targetPath.StartsWith(windowsDir + "/", StringComparison.OrdinalIgnoreCase);
        string fileName = Path.GetFileNameWithoutExtension(taskName);
        if (string.IsNullOrWhiteSpace(fileName)) fileName = taskName;

        return new ScheduledTaskInfo(
            taskPath,
            folderPath,
            fileName,
            commandLine,
            targetPath,
            rawArgs.Trim(),
            hasBoot,
            hasLogon,
            logonUser,
            principalAccount,
            highest,
            enabled,
            description ?? "",
            author ?? "",
            osComponent);
    }

    /// <summary>Resolves an Exec action program like Task Scheduler: working directory, System32, Windows and PATH.</summary>
    public static string ResolveTaskProgram(string rawCommand, string workingDirectory)
    {
        if (string.IsNullOrWhiteSpace(rawCommand)) return "";
        string expanded = Environment.ExpandEnvironmentVariables(rawCommand.Trim());
        for (int i = 0; i < 8; i++)
        {
            if (expanded.Length >= 2 && expanded[0] == '"' && expanded[^1] == '"')
                expanded = expanded[1..^1].Trim();
            else break;
        }
        if (expanded.Length == 0) return "";
        bool hasPathSeparator = expanded.Contains('\\') || expanded.Contains('/') || expanded.Contains(':');
        if (!hasPathSeparator)
        {
            string dir = workingDirectory?.Trim() ?? "";
            if (Path.IsPathRooted(dir) && Directory.Exists(dir))
            {
                string? found = FindExecutableInDirectory(dir, expanded);
                if (found is not null) return found;
            }
            string system32 = Environment.SystemDirectory;
            if (!string.IsNullOrEmpty(system32))
            {
                string? found = FindExecutableInDirectory(system32, expanded);
                if (found is not null) return found;
            }
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrEmpty(windows))
            {
                string? found = FindExecutableInDirectory(windows, expanded);
                if (found is not null) return found;
            }
            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
            {
                foreach (string part in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                {
                    string entry = part.Trim().Trim('"');
                    if (entry.Length == 0) continue;
                    string? found = FindExecutableInDirectory(entry, expanded);
                    if (found is not null) return found;
                }
            }
            return expanded;
        }
        bool rooted = Path.IsPathRooted(expanded);
        if (rooted && string.IsNullOrEmpty(Path.GetExtension(expanded)) && !File.Exists(expanded))
        {
            string exe = expanded + ".exe";
            if (File.Exists(exe)) return exe;
        }
        return expanded;
    }

    static string? FindExecutableInDirectory(string directory, string fileName)
    {
        try
        {
            string candidate = Path.Combine(directory, fileName);
            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            if (string.IsNullOrEmpty(Path.GetExtension(fileName)))
            {
                string withExe = candidate + ".exe";
                if (File.Exists(withExe)) return Path.GetFullPath(withExe);
            }
        }
        catch { }
        return null;
    }

    /// <summary>Validates a Task Scheduler path such as \Vendor\Updater\LogonCheck; system Windows tree is refused.</summary>
    public static bool IsValidScheduledTaskPath(string? taskPath, out string folderPath, out string taskName)
    {
        folderPath = "\\";
        taskName = "";
        if (string.IsNullOrEmpty(taskPath) || taskPath.Length < 2 || taskPath[0] != '\\' || taskPath[^1] == '\\')
            return false;
        if (taskPath.Contains('/')) return false;
        for (int i = 0; i < taskPath.Length; i++)
            if (char.IsControl(taskPath[i])) return false;
        string[] parts = taskPath[1..].Split('\\');
        for (int i = 0; i < parts.Length; i++)
            if (parts[i].Length == 0 || parts[i] == "." || parts[i] == "..") return false;
        taskName = parts[^1];
        folderPath = parts.Length <= 1 ? "\\" : "\\" + string.Join('\\', parts, 0, parts.Length - 1);
        if (IsSystemTaskFolder(folderPath.TrimStart('\\'))) return false;
        return true;
    }

    static string? RunSchtasks(params string[] arguments)
    {
        try
        {
            string exe = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            for (int i = 0; i < arguments.Length; i++) psi.ArgumentList.Add(arguments[i]);
            using var process = Process.Start(psi);
            if (process is null) return Localizer.T("无法启动任务计划程序命令行。");
            if (!process.WaitForExit(15000))
            {
                try { process.Kill(); } catch { }
                return Localizer.T("任务计划程序操作超时。");
            }
            if (process.ExitCode == 0) return null;
            int code = process.ExitCode;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try { return Localizer.F("任务计划程序操作失败（退出码 {0}）：需要管理员权限，或任务不存在。", code); }
                catch { }
            }
            return Localizer.T("任务计划程序操作失败：需要管理员权限，或任务不存在。");
        }
        catch (Exception ex)
        {
            return Localizer.F("任务计划程序操作失败：{0}", ex.Message);
        }
    }

    static string? SetScheduledTaskEnabled(string taskPath, bool enabled)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        if (!IsValidScheduledTaskPath(taskPath, out _, out _))
            return Localizer.T("无效的计划任务路径。");
        return RunSchtasks("/Change", "/TN", taskPath, enabled ? "/ENABLE" : "/DISABLE");
    }

    static string? DeleteScheduledTask(string taskPath)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        if (!IsValidScheduledTaskPath(taskPath, out _, out _))
            return Localizer.T("无效的计划任务路径。");
        return RunSchtasks("/Delete", "/TN", taskPath, "/F");
    }
}
