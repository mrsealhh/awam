using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Awam.Core;

public enum StartupItemKind
{
    Run,
    StartupFolder,
    PackagedTask,
    ScheduledTask,
}

/// <summary>
/// One Windows logon startup entry: registry Run value, Startup folder shortcut/file, or packaged app startup task.
/// Actions modify only the user's own startup registration (elevation is requested by Windows when needed).
/// </summary>
public sealed record StartupItem(
    string Name,
    string Command,
    string Location,
    string Scope,
    bool Enabled,
    RegistryHive Hive,
    RegistryView View,
    string RunSubKey,
    string ApprovedSubKey,
    StartupItemKind Kind = StartupItemKind.Run,
    string EntryName = "",
    string TargetPath = "",
    string Publisher = "",
    string Description = "",
    string IconPath = "",
    string FilePath = "",
    string PackageFamily = "",
    string PackageFullName = "",
    string TaskId = "",
    bool EnabledByDefault = false,
    bool UserConfigurable = true,
    bool ImmediateRegistration = false)
{
    public bool IsPackaged => Kind == StartupItemKind.PackagedTask;
    public bool IsFolder => Kind == StartupItemKind.StartupFolder;
    public bool IsScheduledTask => Kind == StartupItemKind.ScheduledTask;
    public bool HasMissingTarget => !string.IsNullOrEmpty(TargetPath) && !File.Exists(TargetPath);
}

public static partial class StartupCatalog
{
    const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedRoot = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";
    const string ApprovedRun = ApprovedRoot + @"\Run";
    const string ApprovedRun32 = ApprovedRoot + @"\Run32";
    const string ApprovedFolder = ApprovedRoot + @"\StartupFolder";
    const string SystemAppData = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";
    const string PackagesRepository = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    static string Quote(string value) => "\"" + value + "\"";

    public static StartupItem[] Load(out string? error)
    {
        if (!OperatingSystem.IsWindows())
        {
            if (OperatingSystem.IsMacOS()) return MacCatalogs.Startup(out error);
            error = MacCatalogs.Unsupported;
            return [];
        }
        error = null;
        var items = new List<StartupItem>(32);
        bool comInitialized = false;
        int coHr = 0;
        try
        {
            coHr = CoInitializeEx(IntPtr.Zero, 0 /* COINIT_MULTITHREADED */);
            comInitialized = coHr >= 0;
            ReadHive(RegistryHive.CurrentUser, RegistryView.Registry64, Localizer.T("当前用户"), items);
            ReadHive(RegistryHive.LocalMachine, RegistryView.Registry64, Localizer.T("所有用户"), items);
            ReadHive(RegistryHive.LocalMachine, RegistryView.Registry32, Localizer.T("所有用户"), items);
            ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup),
                RegistryHive.CurrentUser, RegistryView.Registry64, Localizer.T("当前用户"), items);
            string commonStartup = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                @"Microsoft\Windows\Start Menu\Programs\StartUp");
            ReadFolder(commonStartup, RegistryHive.LocalMachine, RegistryView.Registry64, Localizer.T("所有用户"), items);
            ReadPackagedTasks(items);
            ReadScheduledTasks(items);
            items.Sort(static (a, b) =>
            {
                int c = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                if (c != 0) return c;
                return string.Compare(a.EntryName, b.EntryName, StringComparison.OrdinalIgnoreCase);
            });
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }
        finally
        {
            if (comInitialized) CoUninitialize();
        }
        return items.ToArray();
    }

    static bool IsEnabled(RegistryKey? approved, string name)
    {
        try
        {
            if (approved?.GetValue(name) is byte[] state && state.Length > 0)
                return (state[0] & 1) == 0;
        }
        catch { }
        return true;
    }

    static string Expand(string value)
    {
        if (string.IsNullOrEmpty(value) || !value.Contains('%')) return value?.Trim() ?? "";
        try { return Environment.ExpandEnvironmentVariables(value).Trim(); }
        catch { return value.Trim(); }
    }

    static string RunLocation(RegistryHive hive, RegistryView view)
    {
        if (hive == RegistryHive.CurrentUser) return Localizer.T("当前用户 · Run 注册表");
        return view == RegistryView.Registry32
            ? Localizer.T("所有用户 · Run 注册表（32 位）")
            : Localizer.T("所有用户 · Run 注册表");
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static void ReadHive(RegistryHive hive, RegistryView view, string scope, List<StartupItem> items)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        using var runKey = baseKey.OpenSubKey(RunPath);
        if (runKey is null) return;
        string approvedPath = view == RegistryView.Registry32 ? ApprovedRun32 : ApprovedRun;
        using var approvedKey = baseKey.OpenSubKey(approvedPath);
        string location = RunLocation(hive, view);
        foreach (string valueName in runKey.GetValueNames())
        {
            if (string.IsNullOrWhiteSpace(valueName)) continue;
            string raw = runKey.GetValue(valueName, "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
            string command = Expand(raw);
            if (string.IsNullOrWhiteSpace(command)) continue;
            string? target = ResolveExecutableFromCommand(command);
            bool exists = target is not null && File.Exists(target);
            var metadata = exists ? ReadVersionInfo(target!) : default;
            string friendly = !string.IsNullOrWhiteSpace(metadata.Description)
                ? metadata.Description!
                : target is not null && !string.IsNullOrWhiteSpace(Path.GetFileName(target))
                    ? Path.GetFileName(target)
                    : valueName;
            items.Add(new StartupItem(
                friendly, command, location, scope, IsEnabled(approvedKey, valueName), hive, view,
                RunPath, approvedPath,
                StartupItemKind.Run, valueName, target ?? "", metadata.Company ?? "", metadata.Description ?? "",
                exists ? target! : ""));
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static void ReadFolder(string folder, RegistryHive hive, RegistryView view, string scope, List<StartupItem> items)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return;
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        using var approvedKey = baseKey.OpenSubKey(ApprovedFolder);
        string location = hive == RegistryHive.CurrentUser
            ? Localizer.T("当前用户 · 启动文件夹")
            : Localizer.T("所有用户 · 启动文件夹");
        string[] files;
        try { files = Directory.GetFiles(folder); }
        catch { return; }
        foreach (string file in files)
        {
            string fileName = Path.GetFileName(file);
            if (string.Equals(fileName, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            bool isLink = fileName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
            string command;
            string? target = null;
            string description = "";
            string arguments = "";
            string iconPath = file;
            if (isLink)
            {
                if (WindowsShortcut.TryResolve(file, out var link))
                {
                    target = link.TargetPath;
                    arguments = link.Arguments;
                    description = link.Description;
                    if (!string.IsNullOrWhiteSpace(link.IconPath)) iconPath = Environment.ExpandEnvironmentVariables(link.IconPath);
                    command = !string.IsNullOrWhiteSpace(target)
                        ? Quote(target) + (string.IsNullOrWhiteSpace(arguments) ? "" : " " + arguments)
                        : Quote(file);
                }
                else
                {
                    command = Quote(file);
                }
            }
            else
            {
                target = file;
                command = Quote(file);
            }
            bool targetExists = !string.IsNullOrWhiteSpace(target) && File.Exists(target);
            var metadata = targetExists ? ReadVersionInfo(target!) : default;
            if (string.IsNullOrWhiteSpace(description)) description = metadata.Description ?? "";
            string friendly = fileName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                ? fileName[..^4]
                : fileName;
            string icon = targetExists ? target! : File.Exists(iconPath) ? iconPath : "";
            items.Add(new StartupItem(
                friendly, command, location, scope, IsEnabled(approvedKey, fileName), hive, view,
                "", ApprovedFolder,
                StartupItemKind.StartupFolder, fileName, target ?? "", metadata.Company ?? "", description,
                icon, file));
        }
    }

    static string? ResolveExecutableFromCommand(string command)
    {
        string cmd = command.Trim();
        if (cmd.Length == 0) return null;
        string first;
        if (cmd[0] == '"')
        {
            int end = cmd.IndexOf('"', 1);
            if (end <= 1) return null;
            first = cmd[1..end];
        }
        else
        {
            bool found = false;
            first = cmd;
            for (int i = 0; i < cmd.Length; i++)
            {
                if (cmd[i] != ' ' && cmd[i] != '\t') continue;
                string candidate = cmd[..i];
                if (candidate.Length == 0) break;
                if (LooksLikeFile(candidate))
                {
                    first = candidate;
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                if (LooksLikeFile(cmd)) first = cmd;
                else
                {
                    int sp = cmd.IndexOfAny([' ', '\t']);
                    first = sp > 0 ? cmd[..sp] : cmd;
                }
            }
        }
        return FindExecutable(first);
    }

    static bool LooksLikeFile(string candidate) =>
        File.Exists(candidate) ||
        (!candidate.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(candidate + ".exe"));

    static string? FindExecutable(string first)
    {
        if (string.IsNullOrWhiteSpace(first)) return null;
        first = first.Trim().Trim('"');
        if (first.Length == 0) return null;
        if (first.IndexOfAny(['\\', '/', ':']) >= 0) return first;
        var dirs = new List<string>(8);
        dirs.Add(Environment.CurrentDirectory);
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
        dirs.Add(Path.Combine(systemRoot, "System32"));
        string? path = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrEmpty(path))
            dirs.AddRange(path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        bool hasExt = Path.HasExtension(first);
        foreach (string dir in dirs)
        {
            try
            {
                string candidate = Path.Combine(dir, first);
                if (File.Exists(candidate)) return candidate;
                if (!hasExt)
                {
                    candidate += ".exe";
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch { }
        }
        return first;
    }

    readonly record struct VersionMetadata(string? Description, string? Company);

    static VersionMetadata ReadVersionInfo(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            string? description = string.IsNullOrWhiteSpace(info.FileDescription) ? null : info.FileDescription.Trim();
            string? company = string.IsNullOrWhiteSpace(info.CompanyName) ? null : info.CompanyName.Trim();
            return new VersionMetadata(description, company);
        }
        catch
        {
            return default;
        }
    }

    // ---- Packaged startup tasks -------------------------------------------------------------

    static int? ReadDword(RegistryKey? key, string name)
    {
        if (key is null) return null;
        try
        {
            object? value = key.GetValue(name);
            return value switch
            {
                int i => i,
                long l => unchecked((int)l),
                byte[] bytes when bytes.Length >= 4 => BitConverter.ToInt32(bytes, 0),
                _ => null,
            };
        }
        catch { return null; }
    }

    static bool DecodePackagedState(int? state, int? userEnabled, bool activated, bool enabledByDefault, bool immediate)
    {
        int effective = state ?? (enabledByDefault ? 2 : 0);
        return effective == 2 && (activated || immediate || (userEnabled.HasValue && userEnabled.Value != 0));
    }

    static void ReadPackagedTasks(List<StartupItem> items)
    {
        try
        {
            using var repository = Registry.CurrentUser.OpenSubKey(PackagesRepository);
            if (repository is null) return;
            foreach (string fullName in repository.GetSubKeyNames())
            {
                string? root = null;
                try
                {
                    using var packageKey = repository.OpenSubKey(fullName);
                    root = packageKey?.GetValue("PackageRootFolder") as string;
                }
                catch { }
                if (string.IsNullOrWhiteSpace(root)) continue;
                string manifest = Path.Combine(root!, "AppxManifest.xml");
                string xml;
                try
                {
                    if (!File.Exists(manifest)) continue;
                    xml = File.ReadAllText(manifest, Encoding.UTF8);
                }
                catch { continue; }
                if (xml.IndexOf("StartupTask", StringComparison.OrdinalIgnoreCase) < 0) continue;
                try { ParsePackagedManifest(xml, root!, fullName, items); }
                catch { }
            }
        }
        catch { }
    }

    sealed class MiniElement
    {
        readonly Dictionary<string, string> _attributes;
        readonly List<MiniElement> _children = [];
        readonly StringBuilder _text = new();
        public MiniElement(string name, Dictionary<string, string>? attributes = null)
        {
            Name = name;
            _attributes = attributes ?? [];
        }
        public string Name { get; }
        public string Value => _text.ToString().Trim();
        public IReadOnlyList<MiniElement> Children => _children;
        public void AddText(string text) => _text.Append(text);
        public void AddChild(MiniElement child) => _children.Add(child);
        public string? Attribute(string localName) =>
            _attributes.TryGetValue(localName, out string? value) ? value : null;
        public MiniElement? Child(string localName)
        {
            for (int i = 0; i < _children.Count; i++)
                if (_children[i].Name == localName) return _children[i];
            return null;
        }
    }

    static int LocalNameStart(string name)
    {
        int colon = name.LastIndexOf(':');
        return colon >= 0 ? colon + 1 : 0;
    }

    static string DecodeXml(string text)
    {
        if (text.IndexOf('&') < 0) return text;
        return text
            .Replace("&lt;", "<")
            .Replace("&gt;", ">")
            .Replace("&quot;", "\"")
            .Replace("&apos;", "'")
            .Replace("&amp;", "&");
    }

    /// <summary>Tiny, DTD-free manifest tokenizer. Appx manifests only need a handful of named attributes and nested
    /// startupTask elements; avoiding the full XML stack keeps the NativeAOT binary compact.</summary>
    static bool TryParseManifestXml(string xml, out MiniElement? root)
    {
        root = null;
        int n = xml.Length;
        int i = 0;
        var stack = new Stack<MiniElement>();
        while (i < n)
        {
            int lt = xml.IndexOf('<', i);
            if (lt < 0) break;
            if (lt > i && stack.Count > 0) stack.Peek().AddText(DecodeXml(xml[i..lt]));
            if (lt + 1 >= n) return false;
            char next = xml[lt + 1];
            if (next == '?')
            {
                int end = xml.IndexOf("?>", lt + 2, StringComparison.Ordinal);
                if (end < 0) return false;
                i = end + 2;
                continue;
            }
            if (next == '!')
            {
                if (string.CompareOrdinal(xml, lt, "<!--", 0, 4) == 0)
                {
                    int end = xml.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                    if (end < 0) return false;
                    i = end + 3;
                    continue;
                }
                if (string.CompareOrdinal(xml, lt, "<![CDATA[", 0, 9) == 0)
                {
                    int end = xml.IndexOf("]]>", lt + 9, StringComparison.Ordinal);
                    if (end < 0) return false;
                    if (stack.Count > 0) stack.Peek().AddText(xml[(lt + 9)..end]);
                    i = end + 3;
                    continue;
                }
                if (string.CompareOrdinal(xml, lt, "<!DOCTYPE", 0, 9) == 0) return false;
                int skip = xml.IndexOf('>', lt + 2);
                if (skip < 0) return false;
                i = skip + 1;
                continue;
            }
            if (next == '/')
            {
                int end = xml.IndexOf('>', lt + 2);
                if (end < 0) return false;
                if (stack.Count > 0) stack.Pop();
                i = end + 1;
                continue;
            }
            int pos = lt + 1;
            int nameStart = pos;
            while (pos < n && !char.IsWhiteSpace(xml[pos]) && xml[pos] is not ('/' or '>')) pos++;
            if (pos == nameStart) return false;
            string rawName = xml[nameStart..pos];
            int localStart = LocalNameStart(rawName);
            string localName = rawName[localStart..];
            var attrs = new Dictionary<string, string>(4, StringComparer.Ordinal);
            bool selfClosing = false;
            while (pos < n)
            {
                while (pos < n && char.IsWhiteSpace(xml[pos])) pos++;
                if (pos >= n) return false;
                if (xml[pos] == '>') { pos++; break; }
                if (xml[pos] == '/')
                {
                    if (pos + 1 >= n || xml[pos + 1] != '>') return false;
                    selfClosing = true;
                    pos += 2;
                    break;
                }
                int attrStart = pos;
                while (pos < n && xml[pos] != '=' && !char.IsWhiteSpace(xml[pos]) && xml[pos] != '>' && xml[pos] != '/') pos++;
                if (pos == attrStart) return false;
                string attrName = xml[attrStart..pos];
                while (pos < n && char.IsWhiteSpace(xml[pos])) pos++;
                if (pos >= n || xml[pos] != '=') return false;
                pos++;
                while (pos < n && char.IsWhiteSpace(xml[pos])) pos++;
                if (pos >= n || xml[pos] is not ('"' or '\'')) return false;
                char quote = xml[pos++];
                int valueStart = pos;
                while (pos < n && xml[pos] != quote) pos++;
                if (pos >= n) return false;
                string attrValue = DecodeXml(xml[valueStart..pos]);
                pos++;
                int attrLocal = LocalNameStart(attrName);
                attrs[attrName[attrLocal..]] = attrValue;
            }
            var element = new MiniElement(localName, attrs);
            if (stack.Count == 0)
            {
                if (root is not null) return false;
                root = element;
            }
            else
            {
                stack.Peek().AddChild(element);
            }
            if (!selfClosing) stack.Push(element);
            i = pos;
        }
        return root is not null;
    }

    static string? AttributeValue(MiniElement? element, string localName) => element?.Attribute(localName);

    static string? ChildValue(MiniElement? element, string localName) => element?.Child(localName)?.Value;

    static MiniElement? Child(MiniElement? element, string localName) => element?.Child(localName);

    static unsafe string ResolveResourceName(string fullName, string identityName, string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        const string prefix = "ms-resource:";
        if (!value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return value;
        string resource = value[prefix.Length..];
        string[] uris;
        if (resource.StartsWith("//", StringComparison.Ordinal)) uris = [value];
        else if (resource.StartsWith('/')) uris = [$"ms-resource://{identityName}{resource}"];
        else uris = [$"ms-resource://{identityName}/resources/{resource}", $"ms-resource://{identityName}/{resource}"];
        char* buffer = stackalloc char[512];
        foreach (string uri in uris)
        {
            string source = $"@{{{fullName}? {uri}}}";
            try
            {
                buffer[0] = '\0';
                int hr = SHLoadIndirectString(source, buffer, 512, IntPtr.Zero);
                if (hr == 0 && buffer[0] != '\0') return new string(buffer);
            }
            catch { }
        }
        return "";
    }

    static void ParsePackagedManifest(string xml, string root, string fullName, List<StartupItem> items)
    {
        if (!TryParseManifestXml(xml, out var package) || package is null || package.Name != "Package") return;
        var identity = Child(package, "Identity");
        string identityName = AttributeValue(identity, "Name") ?? "";
        if (string.IsNullOrEmpty(identityName)) return;
        int sep = fullName.LastIndexOf("__", StringComparison.Ordinal);
        string publisherId = sep >= 0 ? fullName[(sep + 2)..] : "";
        string family = publisherId.Length > 0 ? identityName + "_" + publisherId : fullName;
        var properties = Child(package, "Properties");
        string displayNameProperty = ChildValue(properties, "DisplayName") ?? "";
        string publisherProperty = ChildValue(properties, "PublisherDisplayName") ?? "";
        bool managedCapability = false;
        var capabilities = Child(package, "Capabilities");
        if (capabilities is not null)
        {
            foreach (var cap in capabilities.Children)
            {
                if (cap.Name == "CustomCapability" &&
                    string.Equals(AttributeValue(cap, "Name"), "Microsoft.nonUserConfigurableStartupTasks_8wekyb3d8bbwe", StringComparison.OrdinalIgnoreCase))
                {
                    managedCapability = true;
                    break;
                }
            }
        }
        var applications = Child(package, "Applications");
        if (applications is null) return;
        foreach (var application in applications.Children)
        {
            if (application.Name != "Application") continue;
            string appExe = AttributeValue(application, "Executable") ?? "";
            var extensions = Child(application, "Extensions");
            if (extensions is null) continue;
            foreach (var extension in extensions.Children)
            {
                if (extension.Name != "Extension") continue;
                if (!string.Equals(AttributeValue(extension, "Category"), "windows.startupTask", StringComparison.OrdinalIgnoreCase)) continue;
                string? extensionExe = AttributeValue(extension, "Executable");
                string exeRelative = string.IsNullOrWhiteSpace(extensionExe) ? appExe : extensionExe!;
                string parameters = AttributeValue(extension, "Parameters") ?? "";
                foreach (var task in extension.Children)
                {
                    if (task.Name != "StartupTask") continue;
                    string taskId = AttributeValue(task, "TaskId") ?? "";
                    if (!ValidComponent(taskId)) continue;
                    string taskDisplayRaw = AttributeValue(task, "DisplayName") ?? "";
                    bool enabledByDefault = AttributeValue(task, "Enabled") is "true" or "1";
                    bool userConfigurable = !managedCapability ||
                        !(AttributeValue(task, "UserConfigurable") is "false" or "0");
                    bool immediate = managedCapability && AttributeValue(task, "ImmediateRegistration") is "true" or "1";
                    string? exePath = ResolvePackageExecutable(root, exeRelative);
                    bool exists = exePath is not null && File.Exists(exePath);
                    string command = exePath is null ? "" : Quote(exePath) + (string.IsNullOrWhiteSpace(parameters) ? "" : " " + parameters);
                    string taskName = ResolveResourceName(fullName, identityName, taskDisplayRaw);
                    if (string.IsNullOrWhiteSpace(taskName))
                        taskName = ResolveResourceName(fullName, identityName, displayNameProperty);
                    if (string.IsNullOrWhiteSpace(taskName))
                        taskName = identityName;
                    string publisher = ResolveResourceName(fullName, identityName, publisherProperty);
                    if (string.IsNullOrWhiteSpace(publisher)) publisher = publisherProperty;
                    string packageName = ResolveResourceName(fullName, identityName, displayNameProperty);
                    if (string.IsNullOrWhiteSpace(packageName)) packageName = displayNameProperty;

                    bool activated;
                    int? state;
                    int? userEnabled;
                    string familyPath = SystemAppData + "\\" + family;
                    using (var familyKey = Registry.CurrentUser.OpenSubKey(familyPath))
                        activated = ReadDword(familyKey, "WasEverActivated") is int a && a != 0;
                    using (var taskKey = Registry.CurrentUser.OpenSubKey(familyPath + "\\" + taskId))
                    {
                        state = ReadDword(taskKey, "State");
                        userEnabled = ReadDword(taskKey, "UserEnabledStartupOnce");
                    }
                    bool enabled = DecodePackagedState(state, userEnabled, activated, enabledByDefault, immediate);
                    items.Add(new StartupItem(
                        taskName, command, Localizer.T("应用包 · 启动任务"), Localizer.T("当前用户"), enabled,
                        RegistryHive.CurrentUser, RegistryView.Registry64, "", "",
                        StartupItemKind.PackagedTask, taskId, exePath ?? "", publisher, packageName,
                        exists ? exePath! : "", "", family, fullName, taskId,
                        enabledByDefault, userConfigurable, immediate));
                }
            }
        }
    }

    static bool ValidComponent(string value)
    {
        if (string.IsNullOrEmpty(value) || value == "." || value == "..") return false;
        foreach (char c in value)
            if (c is '/' or '\\' || char.IsControl(c)) return false;
        return true;
    }

    static string? ResolvePackageExecutable(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative)) return null;
        if (Path.IsPathRooted(relative)) return null;
        string[] parts = relative.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        foreach (string part in parts)
            if (part == "." || part == "..") return null;
        try { return Path.Combine([root, .. parts]); }
        catch { return null; }
    }

    // ---- Actions ----------------------------------------------------------------------------

    public static string? SetEnabled(StartupItem item, bool enabled)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        try
        {
            if (item.IsScheduledTask) return SetScheduledTaskEnabled(item.EntryName, enabled);
            if (item.IsPackaged) return SetPackagedEnabled(item, enabled);
            return WriteApproved(item.Hive, item.View, item.ApprovedSubKey, item.EntryName, enabled);
        }
        catch (UnauthorizedAccessException)
        {
            return item.Hive == RegistryHive.LocalMachine
                ? Localizer.T("修改所有用户的启动项需要管理员权限。")
                : Localizer.T("没有权限修改此启动项。");
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    static string? WriteApproved(RegistryHive hive, RegistryView view, string approvedPath, string entryName, bool enabled)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        using var key = baseKey.CreateSubKey(approvedPath, writable: true);
        if (key is null) return Localizer.T("无法打开启动项审批注册表键。");
        var state = new byte[12];
        state[0] = enabled ? (byte)0x02 : (byte)0x03;
        if (!enabled)
        {
            long ft = DateTime.UtcNow.ToFileTimeUtc();
            BitConverter.TryWriteBytes(state.AsSpan(4), ft);
        }
        key.SetValue(entryName, state, RegistryValueKind.Binary);
        return null;
    }

    static string? SetPackagedEnabled(StartupItem item, bool enabled)
    {
        if (!item.UserConfigurable)
            return Localizer.T("此启动任务由应用管理，无法从 Awam 修改。");
        string familyPath = SystemAppData + "\\" + item.PackageFamily;
        string taskPath = familyPath + "\\" + item.TaskId;
        using var key = Registry.CurrentUser.CreateSubKey(taskPath, writable: true);
        if (key is null) return Localizer.T("无法打开启动项审批注册表键。");
        if (enabled) key.SetValue("UserEnabledStartupOnce", 1, RegistryValueKind.DWord);
        else key.SetValue("LastDisabledTime", (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds(), RegistryValueKind.DWord);
        int value = enabled ? 2 : 1;
        key.SetValue("State", value, RegistryValueKind.DWord);
        if (ReadDword(key, "State") != value)
            return Localizer.T("写入启动任务状态后校验失败。");
        return null;
    }

    public static string? Delete(StartupItem item)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        try
        {
            switch (item.Kind)
            {
                case StartupItemKind.PackagedTask:
                    return Localizer.T("打包应用的启动任务由应用管理，无法删除。");
                case StartupItemKind.ScheduledTask:
                    return DeleteScheduledTask(item.EntryName);
                case StartupItemKind.StartupFolder:
                {
                    if (!string.IsNullOrWhiteSpace(item.FilePath) && File.Exists(item.FilePath))
                        File.Delete(item.FilePath);
                    ForgetApproved(item.Hive, item.View, item.ApprovedSubKey, item.EntryName);
                    return null;
                }
                default:
                {
                    using var baseKey = RegistryKey.OpenBaseKey(item.Hive, item.View);
                    using var runKey = baseKey.OpenSubKey(item.RunSubKey, writable: true);
                    if (runKey is null) return Localizer.T("启动项已不存在。");
                    runKey.DeleteValue(item.EntryName, throwOnMissingValue: false);
                    ForgetApproved(item.Hive, item.View, item.ApprovedSubKey, item.EntryName);
                    return null;
                }
            }
        }
        catch (UnauthorizedAccessException)
        {
            return item.Hive == RegistryHive.LocalMachine
                ? Localizer.T("删除所有用户的启动项需要管理员权限。")
                : Localizer.T("没有权限删除此启动项。");
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    static void ForgetApproved(RegistryHive hive, RegistryView view, string approvedPath, string entryName)
    {
        if (string.IsNullOrEmpty(approvedPath)) return;
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(approvedPath, writable: true);
            key?.DeleteValue(entryName, throwOnMissingValue: false);
        }
        catch { }
    }

    // ---- Win32 helpers ----------------------------------------------------------------------

    [DllImport("ole32.dll")]
    static extern int CoInitializeEx(IntPtr reserved, uint coInit);

    [DllImport("ole32.dll")]
    static extern void CoUninitialize();

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern unsafe int SHLoadIndirectString(string source, char* output, int outputLength, IntPtr reserved);

    [DllImport("ole32.dll")]
    static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr instance);

    static unsafe class WindowsShortcut
    {
        static readonly Guid ShellLinkClsid = new("00021401-0000-0000-C000-000000000046");
        static readonly Guid ShellLinkIid = new("000214F9-0000-0000-C000-000000000046");
        static readonly Guid PersistFileIid = new("0000010b-0000-0000-C000-000000000046");

        public readonly record struct LinkInfo(string TargetPath, string Arguments, string Description, string IconPath, int IconIndex);

        public static bool TryResolve(string path, out LinkInfo info)
        {
            info = default;
            if (!OperatingSystem.IsWindows() || !File.Exists(path)) return false;
            IntPtr link = IntPtr.Zero;
            IntPtr persist = IntPtr.Zero;
            int coHr = 0;
            bool coInit = false;
            try
            {
                coHr = CoInitializeEx(IntPtr.Zero, 0);
                coInit = coHr >= 0;
                Guid clsid = ShellLinkClsid;
                Guid iid = ShellLinkIid;
                if (CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out link) != 0 || link == IntPtr.Zero) return false;
                IntPtr* linkVtbl = *(IntPtr**)link;
                Guid persistIid = PersistFileIid;
                IntPtr persistPtr = persist;
                var queryInterface = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)linkVtbl[0];
                if (queryInterface(link, &persistIid, &persistPtr) != 0 || persistPtr == IntPtr.Zero) return false;
                persist = persistPtr;
                IntPtr* persistVtbl = *(IntPtr**)persist;
                var load = (delegate* unmanaged[Stdcall]<IntPtr, char*, uint, int>)persistVtbl[5];
                int loadHr;
                fixed (char* pathPtr = path) loadHr = load(persist, pathPtr, 0);
                if (loadHr != 0) return false;

                IntPtr* vtbl = *(IntPtr**)link;
                string target = ReadPath(vtbl[3], link, 1024);
                string arguments = ReadString(vtbl[10], link, 2048);
                string description = ReadString(vtbl[6], link, 512);
                int n = ReadIconLocation(vtbl[16], link, out string iconPath, out int iconIndex);
                info = new LinkInfo(target, arguments, description, n > 0 ? iconPath : "", n > 0 ? iconIndex : 0);
                return !string.IsNullOrWhiteSpace(target) || !string.IsNullOrWhiteSpace(arguments);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (persist != IntPtr.Zero) Release(persist);
                if (link != IntPtr.Zero) Release(link);
                if (coInit) CoUninitialize();
            }
        }

        static string ReadPath(IntPtr method, IntPtr self, int capacity)
        {
            char* buffer = stackalloc char[capacity];
            buffer[0] = '\0';
            var get = (delegate* unmanaged[Stdcall]<IntPtr, char*, int, IntPtr, uint, int>)method;
            int hr = get(self, buffer, capacity, IntPtr.Zero, 0);
            return hr == 0 ? new string(buffer) : "";
        }

        static string ReadString(IntPtr method, IntPtr self, int capacity)
        {
            char* buffer = stackalloc char[capacity];
            buffer[0] = '\0';
            var get = (delegate* unmanaged[Stdcall]<IntPtr, char*, int, int>)method;
            int hr = get(self, buffer, capacity);
            return hr == 0 ? new string(buffer) : "";
        }

        static int ReadIconLocation(IntPtr method, IntPtr self, out string iconPath, out int iconIndex)
        {
            char* buffer = stackalloc char[1024];
            buffer[0] = '\0';
            int index = 0;
            var get = (delegate* unmanaged[Stdcall]<IntPtr, char*, int, int*, int>)method;
            int hr = get(self, buffer, 1024, &index);
            iconPath = hr == 0 ? new string(buffer) : "";
            iconIndex = hr == 0 ? index : 0;
            return hr == 0 ? 1 : 0;
        }

        static void Release(IntPtr instance)
        {
            IntPtr* vtbl = *(IntPtr**)instance;
            var release = (delegate* unmanaged[Stdcall]<IntPtr, uint>)vtbl[2];
            _ = release(instance);
        }
    }
}
