using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Awam.Core;

/// <summary>On-demand, unprivileged queries only. Never run a subprocess on the sampling path.</summary>
internal static class MacCatalogs
{
    public static string Unsupported => Localizer.T("此操作仅适用于 Windows。");

    static string[] Run(string file, bool allowEmpty, params string[] args)
    {
        var info = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new InvalidOperationException(file);
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(8000))
        {
            process.Kill();
            throw new TimeoutException(file);
        }
        string text = output.GetAwaiter().GetResult();
        string detail = error.GetAwaiter().GetResult().Trim();
        if (process.ExitCode != 0 && text.Length == 0 && !(allowEmpty && process.ExitCode == 1 && detail.Length == 0))
            throw new InvalidOperationException(detail.Length > 0 ? detail : $"{file}: {process.ExitCode}");
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    public static ServiceInfo[] Services(out string? error)
    {
        error = null;
        try
        {
            var services = new List<ServiceInfo>();
            foreach (string line in Run("/bin/launchctl", false, "list"))
            {
                var fields = line.Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length != 3 || fields[0] == "PID") continue;
                bool running = int.TryParse(fields[0], out int pid) && pid > 0;
                services.Add(new(fields[2], fields[2], "launchd", running ? ServiceState.Running : ServiceState.Stopped, -1, pid));
            }
            return services.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        catch (Exception ex) { error = ex.Message; return []; }
    }

    public static StartupItem[] Startup(out string? error)
    {
        error = null;
        var items = new List<StartupItem>();
        string user = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library/LaunchAgents");
        foreach (var directory in new[] { user, "/Library/LaunchAgents", "/Library/LaunchDaemons" })
        {
            if (!Directory.Exists(directory)) continue;
            try
            {
                foreach (string file in Directory.EnumerateFiles(directory, "*.plist"))
                    items.Add(new(Path.GetFileNameWithoutExtension(file), file, Path.GetFileName(directory),
                        directory == user ? Localizer.T("当前用户") : Localizer.T("所有用户"), false, default, default, "", ""));
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { error = ex.Message; }
        }
        return items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static FileLockResult Holders(string path)
    {
        try
        {
            var holders = new Dictionary<int, FileHolder>();
            int pid = 0;
            foreach (var line in Run("/usr/sbin/lsof", true, "-nP", "-Fpc", "--", path))
            {
                if (line[0] == 'p') int.TryParse(line.AsSpan(1), out pid);
                if (line[0] == 'c' && pid > 0) holders[pid] = new(pid, line[1..], line[1..], ProcessActions.TryGetPath(pid) ?? "");
            }
            return new(true, null, holders.Values.ToArray());
        }
        catch (Exception ex) { return new(false, ex.Message, []); }
    }

    public static ConnectionInfo[] Connections(MonitorSnapshot? snapshot, out string? error)
    {
        error = null;
        try { return ParseConnections(Run("/usr/sbin/lsof", true, "-nP", "-i", "-FpcftPnT"), snapshot); }
        catch (Exception ex) { error = ex.Message; return []; }
    }

    internal static ConnectionInfo[] ParseConnections(IEnumerable<string> lines, MonitorSnapshot? snapshot)
    {
        var rows = new List<ConnectionInfo>();
        int pid = 0;
        string command = "", protocol = "", endpoint = "", state = "";
        bool ipv6 = false;
        void Flush()
        {
            if (pid <= 0 || protocol is not ("TCP" or "UDP") || endpoint.Length == 0) return;
            var pair = endpoint.Split("->", 2, StringSplitOptions.None);
            var local = SplitEndpoint(pair[0]);
            var remote = pair.Length == 2 ? SplitEndpoint(pair[1]) : ("", 0);
            var process = snapshot?.FindProcess(pid);
            rows.Add(new ConnectionInfo
            {
                Protocol = protocol, IsUdp = protocol == "UDP", IsIpv6 = ipv6,
                LocalAddress = local.Item1, LocalPort = local.Item2, RemoteAddress = remote.Item1, RemotePort = remote.Item2,
                State = protocol == "UDP" ? "UDP" : state, StateCode = state switch { "LISTEN" => 2, "ESTABLISHED" => 5, _ => 0 },
                Pid = pid, ProcessName = process?.Name ?? command, FriendlyName = process?.FriendlyName ?? command,
            });
        }
        foreach (var line in lines)
        {
            if (line.Length == 0) continue;
            switch (line[0])
            {
                case 'p': case 'f':
                    Flush();
                    endpoint = protocol = state = "";
                    ipv6 = false;
                    if (line[0] == 'p') { int.TryParse(line.AsSpan(1), out pid); command = ""; }
                    break;
                case 'c': command = line[1..]; break;
                case 't': ipv6 = line == "tIPv6"; break;
                case 'P': protocol = line[1..]; break;
                case 'n': endpoint = line[1..]; break;
                case 'T' when line.StartsWith("TST=", StringComparison.Ordinal): state = line[4..]; break;
            }
        }
        Flush();
        return rows.ToArray();
    }

    static (string, int) SplitEndpoint(string value)
    {
        int colon = value.LastIndexOf(':');
        if (colon <= 0) return (value, 0);
        _ = ushort.TryParse(value.AsSpan(colon + 1), out var port);
        return (value[..colon].Trim('[', ']'), port);
    }
}
