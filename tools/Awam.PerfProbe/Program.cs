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
            (int)options.Number("--interval-ms", 1000, 250, 10000), options.Flag("--demo"), options.Flag("--gpu"));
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
                var run = RunScenario(path, side, Path.Combine(outDir, $"pair-{pair:00}-{side}"), seconds, warmup, interval, options.Flag("--demo"), options.Flag("--gpu"));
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
            (int)options.Number("--interval-ms", 1000, 250, 10000), options.Flag("--demo"), options.Flag("--gpu"), plan);
        WriteAggregateReport(outDir, [run], "stress");
        Console.WriteLine($"Stress complete: {run.StressCommandsSent} navigation commands sent, {run.StressAcks} acknowledged, {run.Samples.Count} app samples. Report: {Path.Combine(outDir, "report.html")}");
        return 0;
    }

    static RunResult RunScenario(string exe, string label, string outDir, double seconds, int warmup, int intervalMs, bool demo, bool gpu, StressPlan? stress = null)
    {
        if (!File.Exists(exe)) throw new FileNotFoundException("AWAM executable not found.", exe);
        Directory.CreateDirectory(outDir);
        string profile = Path.Combine(outDir, "profile");
        Directory.CreateDirectory(profile);
        string id = Guid.NewGuid().ToString("N");
        string pipeName = "awam-perf-" + Guid.NewGuid().ToString("N");
        string pref = "language=en\nlight=false\nreduceMotion=true\nautoUpdate=false\nallowPrerelease=false\nbackgroundLowPower=false\nstartHidden=false\ncloseToTray=false\n";
        File.WriteAllText(Path.Combine(profile, "preferences.txt"), pref, new UTF8Encoding(false));
        using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        string args = $"--perf-probe-pipe {Quote(pipeName)} --perf-probe-id {Quote(id)} --perf-probe-profile {Quote(profile)} {(demo ? "--perf-probe-demo" : "")} --no-history --software{(gpu ? " --gpu" : "")}";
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
                        else
                        {
                            string name = type == "scenario" ? GetString(root, "name") : "";
                            lock (pipeGate)
                            {
                                if (type == "scenario" && name.StartsWith("page:", StringComparison.Ordinal)) stressAcks++;
                                else if (type == "interval-ack") intervalAcks++;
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
        };
        using var tree = new ProcessTreeSampler(process.Id);
        SystemMetrics.Reset();
        var deadline = DateTimeOffset.UtcNow.AddSeconds(warmup + seconds);
        var nextTree = DateTimeOffset.MinValue;
        var nextNavigate = DateTimeOffset.UtcNow;
        int pageIndex = 0;
        if (stress is not null)
        {
            run.StressAppIntervalMs = stress.AppIntervalMs;
            try { writer.WriteLine("{\"command\":\"interval\",\"milliseconds\":" + stress.AppIntervalMs.ToString(CultureInfo.InvariantCulture) + "}"); } catch { }
        }
        while (DateTimeOffset.UtcNow < deadline && !process.HasExited)
        {
            if (DateTimeOffset.UtcNow >= nextTree)
            {
                var processes = tree.Sample();
                run.Metrics = processes;
                var system = SystemMetrics.Read();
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
                try { writer.WriteLine("{\"command\":\"navigate\",\"page\":\"" + page + "\"}"); run.StressCommandsSent++; } catch { }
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
        lock (pipeGate) allSamples = pipeSamples.ToArray();
        var warmupEnd = run.StartedAtUtc.AddSeconds(warmup);
        run.PipeSnapshots = pipeSnapshots;
        run.StressAcks = stressAcks;
        run.StressIntervalAcks = intervalAcks;
        run.PipeEvents = pipeEvents.ToArray();
        run.Samples = allSamples.Where(s => s.TimestampUtc >= warmupEnd).OrderBy(s => s.Sequence).ToList();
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

    static string GetString(JsonElement root, string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static long GetLong(JsonElement root, string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n) ? n : 0;
    static double GetDouble(JsonElement root, string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d) ? d : 0;

    static void WriteAggregateReport(string outDir, List<RunResult> runs, string mode)
    {
        Directory.CreateDirectory(outDir);
        var report = new AggregateReport
        {
            Mode = mode,
            GeneratedAtUtc = DateTimeOffset.UtcNow,
            Machine = Environment.MachineName,
            OperatingSystem = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            OsArchitecture = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(),
            ProcessorCount = Environment.ProcessorCount,
            Runs = runs,
            Wgc = new MissingMetric { Available = false, Reason = "WGC/D3D frame timing (FPS, frame P95, GPU frame cost) is not implemented in probe v1.0." },
            GpuCounters = new MissingMetric { Available = false, Reason = "Per-process GPU engine counters are not collected by this probe; app snapshot gpuPercent is AWAM's own sampler value." },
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
            Awam.PerfProbe 0.1.0 (MIT)
              collect [--exe PATH] [--out DIR] [--seconds N] [--warmup N] [--interval-ms N] [--demo] [--gpu]
              stress  [--exe PATH] [--out DIR] [--seconds N] [--warmup N] [--cycle-ms N] [--app-interval-ms N] [--demo] [--gpu]
              ab --base EXE --candidate EXE [--pairs N] [--seconds N] [--warmup N] [--out DIR] [--demo] [--gpu]
            Collects startup wall time, AWAM app snapshot stream (opt-in named-pipe adapter),
            target process-tree CPU/private bytes/working set/threads/handles, and system CPU/memory.
            'stress' cycles hidden-window page navigation and sets AWAM sampling interval (500/1000/2000/5000 ms).
            WGC/FPS/frame P95/GPU frame cost and per-process GPU engine counters are MISSING in v1.
            """);
    }
}
