using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Awam.PerfProbe;

internal sealed class StressPlan
{
    public int CycleMs { get; set; } = 250;
    public int AppIntervalMs { get; set; } = 500;
    public string[] Pages { get; } = ["Processes", "Performance", "Services", "Startup", "Connections", "History", "Files", "Settings", "About"];
}

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Awam.PerfProbe is Windows-only in this version.");
            if (args.Length == 0 || args[0] is "--help" or "-h") { PrintHelp(); return 0; }
            var options = Options.Parse(args[1..]);
            return args[0].ToLowerInvariant() switch
            {
                "collect" => Collect(options),
                "ab" => Compare(options),
                "stress" => Stress(options),
                "external" => External(options),
                _ => throw new ArgumentException($"Unknown command '{args[0]}'. Use --help."),
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    static int Collect(Options options)
    {
        string exe = Path.GetFullPath(options.Get("--exe", FindAwamExe()));
        string outDir = Path.GetFullPath(options.Get("--out", Path.Combine("artifacts", "perf-probe", DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture))));
        var run = RunScenario(exe, options.Get("--label", Path.GetFileNameWithoutExtension(exe)), outDir,
            options.Number("--seconds", 30, 1, 3600), (int)options.Number("--warmup", 5, 0, 300),
            (int)options.Number("--interval-ms", 1000, 250, 10000), options.Flag("--demo"), options.Flag("--gpu"), options.Flag("--visible"));
        WriteAggregateReport(outDir, [run], "collect");
        Console.WriteLine($"Captured {run.Samples.Count} app samples (pipe snapshots: {run.PipeSnapshots}). Report: {Path.Combine(outDir, "report.html")}");
        return 0;
    }

    static int Compare(Options options)
    {
        string baseExe = Path.GetFullPath(options.Required("--base"));
        string candidateExe = Path.GetFullPath(options.Required("--candidate"));
        int pairs = (int)options.Number("--pairs", 5, 1, 30);
        double seconds = options.Number("--seconds", 30, 1, 3600);
        int warmup = (int)options.Number("--warmup", 5, 0, 300);
        int interval = (int)options.Number("--interval-ms", 1000, 250, 10000);
        string outDir = Path.GetFullPath(options.Get("--out", Path.Combine("artifacts", "perf-probe", "ab-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture))));
        Directory.CreateDirectory(outDir);
        var runs = new List<RunResult>(pairs * 2);
        for (int pair = 1; pair <= pairs; pair++)
        {
            string[] sides = pair % 2 == 1 ? ["base", "candidate"] : ["candidate", "base"];
            foreach (string side in sides)
            {
                string path = side == "base" ? baseExe : candidateExe;
                var run = RunScenario(path, side, Path.Combine(outDir, $"pair-{pair:00}-{side}"), seconds, warmup, interval, options.Flag("--demo"), options.Flag("--gpu"), options.Flag("--visible"));
                run.Pair = pair;
                run.Side = side;
                runs.Add(run);
                Console.WriteLine($"pair {pair}/{pairs} {side}: startup={run.StartupMs:0} ms, samples={run.Samples.Count}");
            }
        }
        WriteAggregateReport(outDir, runs, "ab");
        return 0;
    }

    static int Stress(Options options)
    {
        string exe = Path.GetFullPath(options.Get("--exe", FindAwamExe()));
        string outDir = Path.GetFullPath(options.Get("--out", Path.Combine("artifacts", "perf-probe", "stress-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture))));
        int cycleMs = (int)options.Number("--cycle-ms", 250, 25, 60000);
        int appIntervalMs = (int)options.Number("--app-interval-ms", 500, 500, 5000);
        var plan = new StressPlan { CycleMs = cycleMs, AppIntervalMs = appIntervalMs };
        var run = RunScenario(exe, options.Get("--label", "stress-" + Path.GetFileNameWithoutExtension(exe)), outDir,
            options.Number("--seconds", 30, 1, 3600), (int)options.Number("--warmup", 2, 0, 300),
            (int)options.Number("--interval-ms", 1000, 250, 10000), options.Flag("--demo"), options.Flag("--gpu"), options.Flag("--visible"), plan);
        WriteAggregateReport(outDir, [run], "stress");
        Console.WriteLine($"Stress complete: {run.StressCommandsSent} navigation commands sent, {run.StressAcks} acknowledged, {run.Samples.Count} app samples. Report: {Path.Combine(outDir, "report.html")}");
        return 0;
    }

    static int External(Options options)
    {
        string exe = Path.GetFullPath(options.Required("--exe"));
        string args = options.Get("--args", "");
        string label = options.Get("--label", Path.GetFileNameWithoutExtension(exe));
        string outDir = Path.GetFullPath(options.Get("--out", Path.Combine("artifacts", "perf-probe", "external-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture))));
        var run = RunExternalScenario(exe, args, label, outDir,
            options.Number("--seconds", 12, 1, 3600), (int)options.Number("--warmup", 3, 0, 300),
            (int)options.Number("--interval-ms", 1000, 250, 10000), options.Flag("--isolate-profile"));
        WriteAggregateReport(outDir, [run], "external");
        Console.WriteLine($"External captured {run.WgcFrames.Count} WGC frames; reason: {run.WgcReason}. Report: {Path.Combine(outDir, "report.html")}");
        return 0;
    }

    static RunResult RunExternalScenario(string exe, string args, string label, string outDir, double seconds, int warmup, int intervalMs, bool isolateProfile)
    {
        if (!File.Exists(exe)) throw new FileNotFoundException("External executable not found.", exe);
        Directory.CreateDirectory(outDir);
        string? profile = null;
        if (isolateProfile)
        {
            profile = Path.Combine(outDir, "profile");
            Directory.CreateDirectory(profile);
        }
        var psi = new ProcessStartInfo(exe, args)
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            UseShellExecute = false,
            CreateNoWindow = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (profile is not null)
        {
            psi.Environment["LOCALAPPDATA"] = profile;
            psi.Environment["APPDATA"] = profile;
        }
        var launchUtc = DateTimeOffset.UtcNow;
        var swStart = Stopwatch.StartNew();
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start external executable.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        DateTimeOffset? visibleAt = null;
        long hwnd = 0;
        string windowTitle = "";
        var waitUntil = DateTimeOffset.UtcNow.AddSeconds(45);
        while (DateTimeOffset.UtcNow < waitUntil && !process.HasExited)
        {
            var w = WindowMetrics.Read(process.Id);
            if (w.Visible && w.Width >= 200 && w.Height >= 160)
            {
                visibleAt = DateTimeOffset.UtcNow;
                hwnd = w.Handle;
                windowTitle = w.Title;
                break;
            }
            Thread.Sleep(50);
        }
        if (visibleAt is null)
        {
            bool exited = process.HasExited;
            int? code = exited ? process.ExitCode : null;
            string err = "";
            if (exited) { try { err = stderr.GetAwaiter().GetResult(); } catch { } }
            if (!exited) { try { process.Kill(true); } catch { } }
            throw new TimeoutException($"External target did not show a visible top-level window within 45s (args='{args}', exited={exited}, exitCode={code}, stderr={err.Replace("\r", " ").Replace("\n", " ")})");
        }
        double startupMs = (visibleAt.Value - launchUtc).TotalMilliseconds;
        WindowMetrics.BringToForeground(hwnd);
        Thread.Sleep(250);
        var settledWindow = WindowMetrics.Read(process.Id);
        if (settledWindow.Visible && settledWindow.Handle != 0)
        {
            hwnd = settledWindow.Handle;
            windowTitle = settledWindow.Title;
        }
        using var tree = new ProcessTreeSampler(process.Id);
        using var gpuSampler = new PdhGpuSampler();
        using var wgc = new WgcWindowCapture(hwnd);
        var gpuByPid = new Dictionary<int, double>();
        var run = new RunResult
        {
            Label = label,
            Executable = exe,
            ExecutableSha256 = Sha256(exe),
            ProcessId = process.Id,
            StartedAtUtc = visibleAt.Value,
            StartupMs = startupMs,
            VisibleRequested = true,
            External = true,
            GpuRequested = true,
            IntervalMs = intervalMs,
            DurationSeconds = seconds,
            WarmupSeconds = warmup,
            GpuCountersAvailable = gpuSampler.IsAvailable,
            GpuCountersReason = gpuSampler.Reason,
            WgcAvailable = wgc.IsAvailable,
            WgcReason = wgc.Reason,
            WindowTitleAtStart = windowTitle,
        };
        SystemMetrics.Reset();
        var deadline = visibleAt.Value.AddSeconds(warmup + seconds);
        var nextTree = DateTimeOffset.MinValue;
        while (DateTimeOffset.UtcNow < deadline && !process.HasExited)
        {
            if (DateTimeOffset.UtcNow >= nextTree)
            {
                var processes = tree.Sample();
                if (gpuSampler.IsAvailable) _ = gpuSampler.Sample(gpuByPid, out _);
                foreach (var proc in processes) proc.GpuPercent = gpuByPid.TryGetValue(proc.ProcessId, out double gpuValue) ? gpuValue : 0;
                run.Metrics = processes;
                var system = SystemMetrics.Read();
                var window = WindowMetrics.Read(process.Id);
                system.WindowVisible = window.Visible;
                system.WindowForeground = window.Foreground;
                system.WindowMinimized = window.Minimized;
                system.WindowWidth = window.Width;
                system.WindowHeight = window.Height;
                system.WindowHandle = window.Handle;
                system.WindowTitle = window.Title;
                system.ProcessTree = processes;
                system.ProcessCount = processes.Length;
                system.ThreadCount = processes.Sum(x => x.ThreadCount);
                system.HandleCount = processes.Sum(x => Math.Max(0, x.HandleCount));
                run.SystemSamples.Add(system);
                nextTree = DateTimeOffset.UtcNow.AddMilliseconds(intervalMs);
            }
            Thread.Sleep(100);
        }
        run.EndedAtUtc = DateTimeOffset.UtcNow;
        run.Metrics = tree.Sample();
        try
        {
            if (!process.HasExited)
            {
                process.CloseMainWindow();
                if (!process.WaitForExit(2500))
                {
                    process.Kill(true);
                    process.WaitForExit(3000);
                }
            }
        }
        catch { try { if (!process.HasExited) process.Kill(true); } catch { } }
        run.ExitCode = process.HasExited ? process.ExitCode : null;
        run.StandardOutput = stdout.GetAwaiter().GetResult();
        run.StandardError = stderr.GetAwaiter().GetResult();
        var warmupEnd = visibleAt.Value.AddSeconds(warmup);
        var allWgcFrames = wgc.GetFrames();
        run.WgcFrames = allWgcFrames.Where(f => f.TimestampUtc >= warmupEnd).OrderBy(f => f.RelativeMs).ToList();
        run.WgcDiffAvailable = run.WgcFrames.Any(f => f.DiffAvailable);
        run.WgcDiffError = wgc.DiffError;
        if (run.WgcFrames.Count > 0)
            run.WgcFirstFrameMs = (run.WgcFrames[0].TimestampUtc - visibleAt.Value).TotalMilliseconds;
        run.WgcReason = wgc.IsAvailable
            ? wgc.Reason + $" firstFrameFromVisible={(run.WgcFrames.Count > 0 ? run.WgcFirstFrameMs.ToString("0.0", CultureInfo.InvariantCulture) : "n/a")}ms contentDiff={(run.WgcDiffAvailable ? "available" : "unavailable")}{(run.WgcDiffError.Length > 0 ? " (" + run.WgcDiffError + ")" : "")}"
            : wgc.Reason;
        File.WriteAllText(Path.Combine(outDir, "run.json"), JsonSerializer.Serialize(run, JsonOptions.Indented), new UTF8Encoding(false));
        return run;
    }

    static RunResult RunScenario(string exe, string label, string outDir, double seconds, int warmup, int intervalMs, bool demo, bool gpu, bool visible, StressPlan? stress = null)
    {
        if (!File.Exists(exe)) throw new FileNotFoundException("AWAM executable not found.", exe);
        Directory.CreateDirectory(outDir);
        string profile = Path.Combine(outDir, "profile");
        Directory.CreateDirectory(profile);
        string id = Guid.NewGuid().ToString("N");
        string pipeName = "awam-perf-" + Guid.NewGuid().ToString("N");
        string pref = "language=en\nlight=false\nreduceMotion=" + (visible ? "false" : "true") + "\nautoUpdate=false\nallowPrerelease=false\nbackgroundLowPower=false\nstartHidden=false\ncloseToTray=false\n";
        File.WriteAllText(Path.Combine(profile, "preferences.txt"), pref, new UTF8Encoding(false));
        using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        string args = $"--perf-probe-pipe {Quote(pipeName)} --perf-probe-id {Quote(id)} --perf-probe-profile {Quote(profile)} {(demo ? "--perf-probe-demo" : "")}{(visible ? " --perf-probe-visible" : "")} --no-history {(gpu ? "--gpu" : "--software")}";
        var psi = new ProcessStartInfo(exe, args)
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.Environment["LOCALAPPDATA"] = profile;
        psi.Environment["APPDATA"] = profile;
        var swStart = Stopwatch.StartNew();
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start the target executable.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        Task connect = pipe.WaitForConnectionAsync();
        if (!connect.Wait(TimeSpan.FromSeconds(30)))
        {
            if (!process.HasExited) process.Kill(true);
            throw new TimeoutException("Probe IPC handshake timed out. Target AWAM may not contain the perf-probe adapter.");
        }
        connect.GetAwaiter().GetResult();
        using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true) { AutoFlush = true };
        string readyLine = reader.ReadLine() ?? throw new InvalidOperationException("Target closed probe IPC before ready.");
        using (JsonDocument.Parse(readyLine)) { }
        double startupMs = swStart.Elapsed.TotalMilliseconds;
        int pipeSnapshots = 0;
        int stressAcks = 0;
        int intervalAcks = 0;
        var pipeEvents = new List<string>();
        var pipeSamples = new List<Sample>();
        var pipeFrames = new List<FrameSample>();
        var pipeNavAcks = new List<NavigationAck>();
        var pipeGate = new object();
        using var pipeFile = new StreamWriter(Path.Combine(outDir, "pipe.jsonl"), false, new UTF8Encoding(false)) { AutoFlush = true };
        Task pipePump = Task.Run(() =>
        {
            try
            {
                string? line;
                while ((line = reader.ReadLine()) is not null)
                {
                    lock (pipeGate) pipeFile.WriteLine(line);
                    try
                    {
                        using var doc = JsonDocument.Parse(line);
                        var root = doc.RootElement;
                        string type = root.TryGetProperty("type", out var typeValue) ? typeValue.GetString() ?? "" : "";
                        if (type == "snapshot")
                        {
                            var sample = ParseSample(root);
                            lock (pipeGate) { pipeSnapshots++; pipeSamples.Add(sample); }
                        }
                        else if (type == "frame")
                        {
                            var frame = ParseFrame(root);
                            lock (pipeGate) pipeFrames.Add(frame);
                        }
                        else if (type == "navigate-ack")
                        {
                            var ack = ParseNavigationAck(root);
                            lock (pipeGate)
                            {
                                pipeNavAcks.Add(ack);
                                if (!ack.TimedOut) stressAcks++;
                                if (pipeEvents.Count < 200) pipeEvents.Add(line);
                            }
                        }
                        else
                        {
                            lock (pipeGate)
                            {
                                if (type == "interval-ack") intervalAcks++;
                                if (pipeEvents.Count < 200) pipeEvents.Add(line);
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }
        });
        try { writer.WriteLine("{\"command\":\"status\"}"); } catch { }
        var run = new RunResult
        {
            Label = label,
            Executable = exe,
            ExecutableSha256 = Sha256(exe),
            ProcessId = process.Id,
            StartedAtUtc = DateTimeOffset.UtcNow,
            StartupMs = startupMs,
            Demo = demo,
            GpuRequested = gpu,
            IntervalMs = intervalMs,
            DurationSeconds = seconds,
            WarmupSeconds = warmup,
            Samples = [],
            SystemSamples = [],
            VisibleRequested = visible,
        };
        using var tree = new ProcessTreeSampler(process.Id);
        using var gpuSampler = new PdhGpuSampler();
        var gpuByPid = new Dictionary<int, double>();
        run.GpuCountersAvailable = gpuSampler.IsAvailable;
        run.GpuCountersReason = gpuSampler.Reason;
        SystemMetrics.Reset();
        var deadline = DateTimeOffset.UtcNow.AddSeconds(warmup + seconds);
        var nextTree = DateTimeOffset.MinValue;
        var nextNavigate = DateTimeOffset.UtcNow.AddSeconds(warmup);
        int pageIndex = 0;
        long navId = 0;
        WgcWindowCapture? wgc = null;
        bool wgcAttempted = false;
        string wgcReason = "";
        if (stress is not null)
        {
            run.StressAppIntervalMs = stress.AppIntervalMs;
            try { writer.WriteLine("{\"command\":\"interval\",\"milliseconds\":" + stress.AppIntervalMs.ToString(CultureInfo.InvariantCulture) + "}"); } catch { }
        }
        while (DateTimeOffset.UtcNow < deadline && !process.HasExited)
        {
            if (wgc is null && !wgcAttempted)
            {
                var wnow = WindowMetrics.Read(process.Id);
                if (wnow.Visible && wnow.Handle != 0)
                {
                    wgcAttempted = true;
                    var capture = new WgcWindowCapture(wnow.Handle);
                    wgcReason = capture.Reason;
                    if (capture.IsAvailable) wgc = capture; else capture.Dispose();
                }
            }
            if (DateTimeOffset.UtcNow >= nextTree)
            {
                var processes = tree.Sample();
                if (gpuSampler.IsAvailable) _ = gpuSampler.Sample(gpuByPid, out _);
                foreach (var proc in processes) proc.GpuPercent = gpuByPid.TryGetValue(proc.ProcessId, out double gpuValue) ? gpuValue : 0;
                run.Metrics = processes;
                var system = SystemMetrics.Read();
                var window = WindowMetrics.Read(process.Id);
                system.WindowVisible = window.Visible;
                system.WindowForeground = window.Foreground;
                system.WindowMinimized = window.Minimized;
                system.WindowWidth = window.Width;
                system.WindowHeight = window.Height;
                system.WindowHandle = window.Handle;
                system.WindowTitle = window.Title;
                system.ProcessTree = processes;
                system.ProcessCount = processes.Length;
                system.ThreadCount = processes.Sum(x => x.ThreadCount);
                system.HandleCount = processes.Sum(x => Math.Max(0, x.HandleCount));
                run.SystemSamples.Add(system);
                nextTree = DateTimeOffset.UtcNow.AddMilliseconds(intervalMs);
            }
            if (stress is not null && DateTimeOffset.UtcNow >= nextNavigate)
            {
                string page = stress.Pages[pageIndex++ % stress.Pages.Length];
                long currentNavId = ++navId;
                try { writer.WriteLine("{\"command\":\"navigate\",\"id\":" + currentNavId.ToString(CultureInfo.InvariantCulture) + ",\"page\":\"" + page + "\"}"); run.StressCommandsSent++; } catch { }
                nextNavigate = DateTimeOffset.UtcNow.AddMilliseconds(stress.CycleMs);
            }
            Thread.Sleep(stress is null ? 100 : 25);
        }
        if (stress is not null)
        {
            var drainUntil = DateTimeOffset.UtcNow.AddMilliseconds(2500);
            while (DateTimeOffset.UtcNow < drainUntil && !process.HasExited)
            {
                int currentAcks;
                lock (pipeGate) currentAcks = stressAcks;
                if (currentAcks >= run.StressCommandsSent) break;
                Thread.Sleep(25);
            }
        }
        run.EndedAtUtc = DateTimeOffset.UtcNow;
        run.Metrics = tree.Sample();
        try { writer.WriteLine("{\"command\":\"status\"}"); writer.WriteLine("{\"command\":\"stop\"}"); } catch { }
        if (!process.WaitForExit(5000)) { process.Kill(true); process.WaitForExit(3000); }
        run.ExitCode = process.HasExited ? process.ExitCode : null;
        run.StandardOutput = stdout.GetAwaiter().GetResult();
        run.StandardError = stderr.GetAwaiter().GetResult();
        try { pipePump.Wait(1500); } catch { }
        Sample[] allSamples;
        FrameSample[] allFrames;
        NavigationAck[] allNavAcks;
        lock (pipeGate)
        {
            allSamples = pipeSamples.ToArray();
            allFrames = pipeFrames.ToArray();
            allNavAcks = pipeNavAcks.ToArray();
        }
        var warmupEnd = run.StartedAtUtc.AddSeconds(warmup);
        run.PipeSnapshots = pipeSnapshots;
        run.StressAcks = stressAcks;
        run.StressIntervalAcks = intervalAcks;
        run.PipeEvents = pipeEvents.ToArray();
        run.Samples = allSamples.Where(s => s.TimestampUtc >= warmupEnd).OrderBy(s => s.Sequence).ToList();
        run.Frames = allFrames.Where(f => f.TimestampUtc >= warmupEnd).OrderBy(f => f.Number).ToList();
        run.NavigationAcks = allNavAcks.ToList();
        var wgcFrames = wgc?.GetFrames() ?? [];
        run.WgcAvailable = wgc?.IsAvailable == true;
        run.WgcFrames = wgcFrames.Where(f => f.TimestampUtc >= warmupEnd).OrderBy(f => f.RelativeMs).ToList();
        run.WgcDiffAvailable = run.WgcFrames.Any(f => f.DiffAvailable);
        run.WgcDiffError = wgc?.DiffError ?? "";
        if (run.WgcFrames.Count > 0)
            run.WgcFirstFrameMs = (run.WgcFrames[0].TimestampUtc - run.StartedAtUtc).TotalMilliseconds;
        run.WgcReason = wgc is not null
            ? wgc.Reason + $" firstFrameFromReady={(run.WgcFrames.Count > 0 ? run.WgcFirstFrameMs.ToString("0.0", CultureInfo.InvariantCulture) : "n/a")}ms contentDiff={(run.WgcDiffAvailable ? "available" : "unavailable")}{(run.WgcDiffError.Length > 0 ? " (" + run.WgcDiffError + ")" : "")}"
            : (wgcReason.Length > 0 ? wgcReason : (visible ? "WGC not started: no visible top-level target window observed." : "Hidden-window mode: no visible target window; WGC not started."));
        wgc?.Dispose();
        File.WriteAllLines(Path.Combine(outDir, "samples.jsonl"), allSamples.OrderBy(s => s.Sequence).Select(s => JsonSerializer.Serialize(s)), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "run.json"), JsonSerializer.Serialize(run, JsonOptions.Indented), new UTF8Encoding(false));
        return run;
    }

    static Sample ParseSample(JsonElement root)
    {
        long sequence = GetLong(root, "sequence");
        DateTimeOffset ts = DateTimeOffset.TryParse(GetString(root, "timestampUtc"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) ? parsed : DateTimeOffset.UtcNow;
        return new Sample
        {
            Number = (int)Math.Min(int.MaxValue, sequence),
            TimestampUtc = ts,
            Sequence = sequence,
            ProcessCount = (int)GetLong(root, "totalProcesses"),
            ThreadCount = (int)GetLong(root, "totalThreads"),
            CpuPercent = GetDouble(root, "cpuPercent"),
            MemoryUsedBytes = GetLong(root, "memoryUsedBytes"),
            MemoryTotalBytes = GetLong(root, "memoryTotalBytes"),
            DiskReadBytesPerSec = GetDouble(root, "diskReadBytesPerSec"),
            DiskWriteBytesPerSec = GetDouble(root, "diskWriteBytesPerSec"),
            NetRecvBytesPerSec = GetDouble(root, "netRecvBytesPerSec"),
            NetSendBytesPerSec = GetDouble(root, "netSendBytesPerSec"),
            GpuPercent = root.TryGetProperty("gpuPercent", out var gpu) && gpu.ValueKind == JsonValueKind.Number ? gpu.GetDouble() : null,
            SampleDurationMs = GetDouble(root, "sampleDurationMs"),
            IsEmpty = root.TryGetProperty("empty", out var empty) && empty.ValueKind == JsonValueKind.True,
        };
    }

    static FrameSample ParseFrame(JsonElement root)
    {
        DateTimeOffset ts = DateTimeOffset.TryParse(GetString(root, "timestampUtc"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) ? parsed : DateTimeOffset.UtcNow;
        return new FrameSample
        {
            TimestampUtc = ts,
            Number = GetLong(root, "number"),
            Visible = GetBool(root, "visible"),
            Rendered = GetBool(root, "rendered"),
            BuildMs = GetDouble(root, "buildMs"),
            PaintMs = GetDouble(root, "paintMs"),
            LayoutMs = GetDouble(root, "layoutMs"),
            StyleMs = GetDouble(root, "styleMs"),
            RasterMs = GetDouble(root, "rasterMs"),
            TotalMs = GetDouble(root, "totalMs"),
            DroppedFrames = GetLong(root, "droppedFrames"),
        };
    }

    static NavigationAck ParseNavigationAck(JsonElement root)
    {
        DateTimeOffset ts = DateTimeOffset.TryParse(GetString(root, "utc"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) ? parsed : DateTimeOffset.UtcNow;
        return new NavigationAck
        {
            Id = GetLong(root, "id"),
            Page = GetString(root, "page"),
            TimestampUtc = ts,
            DispatchMs = GetDouble(root, "dispatchMs"),
            RenderMs = GetDouble(root, "renderMs"),
            TotalMs = GetDouble(root, "totalMs"),
            Rendered = GetBool(root, "rendered"),
            TimedOut = GetBool(root, "timedOut"),
        };
    }

    static bool GetBool(JsonElement root, string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    static string GetString(JsonElement root, string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static long GetLong(JsonElement root, string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n) ? n : 0;
    static double GetDouble(JsonElement root, string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d) ? d : 0;

    static void WriteAggregateReport(string outDir, List<RunResult> runs, string mode)
    {
        Directory.CreateDirectory(outDir);
        bool gpuAvailable = runs.Any(r => r.GpuCountersAvailable);
        string gpuReason = runs.FirstOrDefault(r => r.GpuCountersAvailable)?.GpuCountersReason is { Length: > 0 } okReason
            ? okReason
            : (runs.FirstOrDefault(r => r.GpuCountersReason.Length > 0)?.GpuCountersReason ?? "GPU engine counters unavailable.");
        bool wgcAvailable = runs.Any(r => r.WgcAvailable && r.WgcFrames.Count > 0);
        string wgcReason = wgcAvailable
            ? "Windows.Graphics.Capture Direct3D11CaptureFramePool.CreateFreeThreaded + Direct3D11CaptureFrame.SystemRelativeTime（交付帧/合成器节拍）+ staging texture 全帧像素哈希差分（内容变化节拍）；不修改目标进程；隐藏/无可见窗口运行不产生 WGC 帧。"
            : (runs.FirstOrDefault(r => r.WgcReason.Length > 0)?.WgcReason ?? "No WGC capture was available for these runs.");
        var report = new AggregateReport
        {
            ProbeVersion = "0.3.0",
            Mode = mode,
            GeneratedAtUtc = DateTimeOffset.UtcNow,
            Machine = Environment.MachineName,
            OperatingSystem = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            OsArchitecture = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(),
            ProcessorCount = Environment.ProcessorCount,
            Runs = runs,
            Wgc = new MissingMetric { Available = wgcAvailable, Reason = wgcReason },
            GpuCounters = new MissingMetric { Available = gpuAvailable, Reason = gpuReason },
            GpuFrameCost = new MissingMetric { Available = false, Reason = "GPU 硬件执行级单帧耗时未测（AwAUI 未暴露 GPU timestamp query）；报告提供 UI 帧工作耗时（Build/Paint/Layout/Raster/Total）与逐进程 GPU Engine 利用率。" },
        };
        File.WriteAllText(Path.Combine(outDir, "results.json"), JsonSerializer.Serialize(report, JsonOptions.Indented), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "report.html"), HtmlReport.Build(report), new UTF8Encoding(false));
        var csv = new List<string> { "run,pair,side,sample,timestamp_utc,sequence,app_cpu_percent,app_sample_ms,processes,memory_used_bytes,system_busy_percent,available_memory_bytes" };
        foreach (var run in runs)
        {
            var system = run.SystemSamples;
            foreach (var sample in run.Samples)
            {
                var sys = system.OrderBy(x => Math.Abs((x.TimestampUtc - sample.TimestampUtc).TotalMilliseconds)).FirstOrDefault();
                csv.Add(string.Join(',', ProbeCsv.Escape(run.Label), run.Pair?.ToString(CultureInfo.InvariantCulture) ?? "", ProbeCsv.Escape(run.Side ?? ""), sample.Number.ToString(CultureInfo.InvariantCulture), sample.TimestampUtc.ToString("O", CultureInfo.InvariantCulture), sample.Sequence.ToString(CultureInfo.InvariantCulture), sample.CpuPercent.ToString("0.###", CultureInfo.InvariantCulture), sample.SampleDurationMs.ToString("0.###", CultureInfo.InvariantCulture), sample.ProcessCount.ToString(CultureInfo.InvariantCulture), sample.MemoryUsedBytes.ToString(CultureInfo.InvariantCulture), sys?.BusyPercent.ToString("0.###", CultureInfo.InvariantCulture) ?? "", sys?.AvailableMemoryBytes.ToString(CultureInfo.InvariantCulture) ?? ""));
            }
        }
        File.WriteAllLines(Path.Combine(outDir, "samples.csv"), csv, new UTF8Encoding(false));
        var frameCsv = new List<string> { "run,pair,side,timestamp_utc,number,visible,rendered,build_ms,paint_ms,layout_ms,style_ms,raster_ms,total_ms,dropped_frames" };
        foreach (var run in runs)
            foreach (var f in run.Frames)
                frameCsv.Add(string.Join(',', ProbeCsv.Escape(run.Label), run.Pair?.ToString(CultureInfo.InvariantCulture) ?? "", ProbeCsv.Escape(run.Side ?? ""), f.TimestampUtc.ToString("O", CultureInfo.InvariantCulture), f.Number.ToString(CultureInfo.InvariantCulture), f.Visible ? "1" : "0", f.Rendered ? "1" : "0", f.BuildMs.ToString("0.###", CultureInfo.InvariantCulture), f.PaintMs.ToString("0.###", CultureInfo.InvariantCulture), f.LayoutMs.ToString("0.###", CultureInfo.InvariantCulture), f.StyleMs.ToString("0.###", CultureInfo.InvariantCulture), f.RasterMs.ToString("0.###", CultureInfo.InvariantCulture), f.TotalMs.ToString("0.###", CultureInfo.InvariantCulture), f.DroppedFrames.ToString(CultureInfo.InvariantCulture)));
        File.WriteAllLines(Path.Combine(outDir, "frames.csv"), frameCsv, new UTF8Encoding(false));
        var navCsv = new List<string> { "run,pair,side,id,page,timestamp_utc,dispatch_ms,render_ms,total_ms,rendered,timed_out" };
        foreach (var run in runs)
            foreach (var n in run.NavigationAcks)
                navCsv.Add(string.Join(',', ProbeCsv.Escape(run.Label), run.Pair?.ToString(CultureInfo.InvariantCulture) ?? "", ProbeCsv.Escape(run.Side ?? ""), n.Id.ToString(CultureInfo.InvariantCulture), ProbeCsv.Escape(n.Page), n.TimestampUtc.ToString("O", CultureInfo.InvariantCulture), n.DispatchMs.ToString("0.###", CultureInfo.InvariantCulture), n.RenderMs.ToString("0.###", CultureInfo.InvariantCulture), n.TotalMs.ToString("0.###", CultureInfo.InvariantCulture), n.Rendered ? "1" : "0", n.TimedOut ? "1" : "0"));
        File.WriteAllLines(Path.Combine(outDir, "navigation.csv"), navCsv, new UTF8Encoding(false));
        var wgcCsv = new List<string> { "run,pair,side,timestamp_utc,relative_ms,width,height,diff_available,changed,content_hash,nonzero_pixels" };
        foreach (var run in runs)
            foreach (var f in run.WgcFrames)
                wgcCsv.Add(string.Join(',', ProbeCsv.Escape(run.Label), run.Pair?.ToString(CultureInfo.InvariantCulture) ?? "", ProbeCsv.Escape(run.Side ?? ""), f.TimestampUtc.ToString("O", CultureInfo.InvariantCulture), f.RelativeMs.ToString("0.###", CultureInfo.InvariantCulture), f.Width.ToString(CultureInfo.InvariantCulture), f.Height.ToString(CultureInfo.InvariantCulture), f.DiffAvailable ? "1" : "0", f.Changed ? "1" : "0", f.ContentHash.ToString(CultureInfo.InvariantCulture), f.NonZeroPixels.ToString(CultureInfo.InvariantCulture)));
        File.WriteAllLines(Path.Combine(outDir, "wgc_frames.csv"), wgcCsv, new UTF8Encoding(false));
    }

    static string FindAwamExe()
    {
        string[] candidates =
        [
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Awam.App", "bin", "Release", "net10.0-windows", "Awam.exe")),
            Path.GetFullPath(Path.Combine("artifacts", "publish-aot", "Awam.exe")),
        ];
        return candidates.FirstOrDefault(File.Exists) ?? throw new FileNotFoundException("Specify --exe PATH or build/publish AWAM first.");
    }

    static string Sha256(string file) { using var stream = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(stream)); }
    static string Quote(string text) => "\"" + text.Replace("\"", "\\\"") + "\"";
    static void PrintHelp()
    {
        Console.WriteLine("""
            Awam.PerfProbe 0.3.0 (MITNC-1.0)
              collect [--exe PATH] [--out DIR] [--seconds N] [--warmup N] [--interval-ms N] [--demo] [--gpu] [--visible]
              stress  [--exe PATH] [--out DIR] [--seconds N] [--warmup N] [--cycle-ms N] [--app-interval-ms N] [--demo] [--gpu] [--visible]
              ab --base EXE --candidate EXE [--pairs N] [--seconds N] [--warmup N] [--out DIR] [--demo] [--gpu] [--visible]
              external --exe EXE [--args "..."] [--out DIR] [--seconds N] [--warmup N] [--interval-ms N] [--isolate-profile]
            Collects startup wall time, AWAM app snapshot stream (opt-in named-pipe adapter),
            target process-tree CPU/GPU/private bytes/working set/threads/handles, and system CPU/memory.
            --visible shows the test window and records AwAUI host frame metrics (FPS, frame interval P95,
            Build/Paint/Raster/Total ms) plus navigation dispatch/render latency; default hidden mode takes no focus.
            External WGC (Windows.Graphics.Capture) observes any visible target HWND frames/timing without injection;
            external runs launch arbitrary EXE (e.g. Argus) with process-tree/GPU/window/WGC metrics.
            'stress' cycles page navigation and sets AWAM sampling interval (500/1000/2000/5000 ms).
            GPU hardware execution-only frame cost remains unavailable (no GPU timestamp queries); marked missing.
            """);
    }
}
