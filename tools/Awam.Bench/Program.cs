using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Awam.Core;

namespace Awam.Bench;

public static class Program
{
    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "all";
        if (mode is "live" or "all") LiveProbe();
        if (mode is "bench" or "all") RunBenchmarks();
        if (mode is "profile" or "all") RunProfile();
        return 0;
    }

    static void RunProfile()
    {
        Console.WriteLine("=== Allocation & timing profile (current process, single thread) ===");
        if (OperatingSystem.IsWindows())
        using (var pdh = new PdhTelemetry())
        {
            Thread.Sleep(300);
            for (int i = 0; i < 20; i++) pdh.Sample(i % 2 == 0); // warm up counters + code paths

            // Sampler cadence: the wildcard GPU query runs every 4th tick, core/disk/network every tick.
            // Timed back-to-back without sleeps to measure PDH/parse CPU cost rather than timer/scheduler noise.
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            long swTicks = 0;
            const int rounds = 40;
            for (int i = 0; i < rounds; i++)
            {
                long t0 = Stopwatch.GetTimestamp();
                pdh.Sample(i % 4 == 0);
                swTicks += Stopwatch.GetTimestamp() - t0;
            }
            long alloc = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
            double ms = swTicks * 1000.0 / Stopwatch.Frequency / rounds;
            Console.WriteLine($"PDH.Sample 1-in-4 GPU x{rounds}: {ms:0.00} ms/sample, {alloc / rounds:N0} B/sample allocated (gpu={pdh.HasGpu}, gpu%={pdh.GpuPercent:0.0}, gpu-procs={pdh.GpuProcessCount})");

            swTicks = 0;
            const int lightRounds = 40;
            for (int i = 0; i < lightRounds; i++)
            {
                long t0 = Stopwatch.GetTimestamp();
                pdh.Sample(false);
                swTicks += Stopwatch.GetTimestamp() - t0;
            }
            double lightMs = swTicks * 1000.0 / Stopwatch.Frequency / lightRounds;
            double lightCoreCollect = pdh.LastCoreCollectMs, lightCoreRead = pdh.LastCoreReadMs;

            swTicks = 0;
            const int heavyRounds = 40;
            for (int i = 0; i < heavyRounds; i++)
            {
                long t0 = Stopwatch.GetTimestamp();
                pdh.Sample(true);
                swTicks += Stopwatch.GetTimestamp() - t0;
            }
            double heavyMs = swTicks * 1000.0 / Stopwatch.Frequency / heavyRounds;
            Console.WriteLine($"   PDH core-only={lightMs:0.00} ms (collect={lightCoreCollect:0.00}, read={lightCoreRead:0.00}), GPU-heavy={heavyMs:0.00} ms");
            Console.WriteLine($"   PDH heavy breakdown: coreCollect={pdh.LastCoreCollectMs:0.00} coreRead={pdh.LastCoreReadMs:0.00} gpuCollect={pdh.LastGpuCollectMs:0.00} gpuRead={pdh.LastGpuReadMs:0.00}");
        }

        using (var sampler = SystemSamplerFactory.Create(false))
        {
            Thread.Sleep(300);
            sampler.Sample(DateTimeOffset.Now);
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            long swTicks = 0;
            const int rounds = 5;
            long processTotal = 0;
            SampleProfile last = default;
            for (int i = 0; i < rounds; i++)
            {
                Thread.Sleep(250);
                long t0 = Stopwatch.GetTimestamp();
                var snap = sampler.Sample(DateTimeOffset.Now);
                swTicks += Stopwatch.GetTimestamp() - t0;
                processTotal += snap.Processes.Length;
                if (sampler is WindowsSystemSampler win) last = win.LastProfile;
            }
            long alloc = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
            double ms = swTicks * 1000.0 / Stopwatch.Frequency / rounds;
            long avgProcesses = Math.Max(1, processTotal / rounds);
            Console.WriteLine($"{sampler.GetType().Name}.Sample x{rounds} (250 ms apart): {ms:0.00} ms/sample, {alloc / rounds:N0} B/sample allocated, avg-processes={avgProcesses}");
            if (sampler is WindowsSystemSampler) Console.WriteLine($"   last profile: total={last.TotalMs:0.00} mem={last.MemoryMs:0.00} cpu={last.CpuMs:0.00} pdh={last.PdhMs:0.00} procs={last.ProcessesMs:0.00} (ntquery={last.NtQueryMs:0.00} windows={last.WindowEnumMs:0.00} parseLoop={last.ParseLoopMs:0.00})");
        }
    }

    static void LiveProbe()
    {
        Console.WriteLine("=== Live sampler probe ===");
        using var sampler = SystemSamplerFactory.Create(false);
        if (sampler.IsDemo) throw new InvalidOperationException("Native sampler unavailable");
        var hw = SystemSamplerFactory.GetHardware(false, sampler);
        Console.WriteLine($"Hardware: {hw.CpuName} | {hw.PhysicalCores}C/{hw.LogicalCores}T | {hw.MemoryTotalBytes / 1073741824.0:0.0} GiB | GPU: {hw.GpuName} ({hw.GpuMemoryBytes / 1073741824.0:0.0} GiB) | disks: {hw.Disks.Length} | adapters: {hw.Adapters.Length} | admin={hw.IsAdministrator} | PDH={sampler is WindowsSystemSampler { PdhAvailable: true }}");
        MonitorSnapshot? last = null;
        for (int i = 0; i < 3; i++)
        {
            var s = sampler.Sample(DateTimeOffset.Now);
            last = s;
            Console.WriteLine($"[{i}] procs={s.TotalProcesses} rows={s.Processes.Length} threads={s.TotalThreads} handles={s.TotalHandles} cpu={s.CpuPercent:0.0}% cores={s.CpuPerCore.Length} mem={s.MemoryUsedBytes / 1073741824.0:0.0}/{s.MemoryTotalBytes / 1073741824.0:0.0}GiB ({s.MemoryPercent:0.0}%) diskR={s.DiskReadBytesPerSec / 1048576.0:0.0}MiB/s diskW={s.DiskWriteBytesPerSec / 1048576.0:0.0}MiB/s active={s.DiskActivePercent:0.0}% netR={s.NetRecvBytesPerSec / 1048576.0:0.00}MiB/s netS={s.NetSendBytesPerSec / 1048576.0:0.00}MiB/s gpu={s.GpuPercent:0.0}% ({s.GpuAvailable}) vram={s.GpuDedicatedBytes / 1048576.0:0}MiB parseTime={s.SampleDurationMs:0.0}ms");
            if (sampler is WindowsSystemSampler { LastProfile: var pr })
                Console.WriteLine($"   profile: total={pr.TotalMs:0.00}ms mem={pr.MemoryMs:0.00} cpu={pr.CpuMs:0.00} pdh={pr.PdhMs:0.00} procs={pr.ProcessesMs:0.00} (ntquery={pr.NtQueryMs:0.00} windows={pr.WindowEnumMs:0.00} parseLoop={pr.ParseLoopMs:0.00})");
            var top = s.Processes.OrderByDescending(p => p.CpuPercent).Take(3).Select(p => $"{p.FriendlyName}[{p.Pid}] {p.CpuPercent:0.00}% {p.WorkingSetBytes / 1048576.0:0}MiB");
            Console.WriteLine("   top: " + string.Join(" | ", top));
            Thread.Sleep(1000);
        }

        var swSvc = Stopwatch.StartNew();
        var services = ServiceCatalog.Load(out string? svcErr);
        swSvc.Stop();
        Console.WriteLine($"Services: {services.Length} (running {services.Count(x => x.IsRunning)}) in {swSvc.Elapsed.TotalMilliseconds:0.0} ms, error={svcErr ?? "none"}");
        var swStart = Stopwatch.StartNew();
        var startup = StartupCatalog.Load(out string? startErr);
        swStart.Stop();
        Console.WriteLine($"Startup: {startup.Length} entries in {swStart.Elapsed.TotalMilliseconds:0.0} ms, error={startErr ?? "none"}");
        var swConn = Stopwatch.StartNew();
        var conns = ConnectionCatalog.Load(last, out string? connErr);
        swConn.Stop();
        Console.WriteLine($"Connections: {conns.Length} (TCP {conns.Count(c => !c.IsUdp)}, UDP {conns.Count(c => c.IsUdp)}, listen {conns.Count(c => c.StateCode == 2)}, established {conns.Count(c => c.StateCode == 5)}) in {swConn.Elapsed.TotalMilliseconds:0.0} ms, error={connErr ?? "none"}");

        string tempFile = Path.Combine(Path.GetTempPath(), "awam-lock-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            File.WriteAllText(tempFile, "lock test");
            using (var stream = new FileStream(tempFile, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
            {
                var lockResult = FileLockService.FindHolderProcesses(tempFile);
                Console.WriteLine($"FileLocks: success={lockResult.Success} error={lockResult.Error ?? "none"} holders={string.Join(", ", lockResult.Holders.Select(h => $"{h.FriendlyName}[{h.Pid}]"))}");
            }
        }
        finally
        {
            try { File.Delete(tempFile); } catch { }
        }
    }

    static void RunBenchmarks()
    {
        Console.WriteLine("=== Core micro-benchmarks ===");
        Console.WriteLine($"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription} | {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture} | GC={System.Runtime.GCSettings.IsServerGC}");
        ProcessCatalog.Warm();

        // ---- History ring buffer append ----
        const int sampleCount = 100_000;
        var rng = new Random(42);
        var history = new HistoryStore(HistoryStore.DefaultCapacity);
        var samples = new HistorySample[sampleCount];
        for (int i = 0; i < sampleCount; i++)
            samples[i] = new HistorySample(i * 1000L, (float)(30 + 15 * Math.Sin(i * 0.01)), 42, 8, 3, 20, 2, 1);
        var sw = Stopwatch.StartNew();
        history.AppendMany(samples);
        sw.Stop();
        Console.WriteLine($"HistoryStore.AppendMany({sampleCount:N0}): {sw.Elapsed.TotalMilliseconds:0.0} ms => {sw.Elapsed.TotalMilliseconds * 1e6 / sampleCount:0.0} ns/sample (chunked values, lazy 30-day capacity={history.Capacity:N0})");

        // ---- History queries ----
        history.AppendMany(samples.AsSpan(0, 0));
        for (int round = 0; round < 3; round++)
        {
            sw.Restart();
            long check = 0;
            int iterations = 2000;
            for (int i = 0; i < iterations; i++) { var f = history.Query(TimeSpan.FromSeconds(60), 240); check += f.BucketCount; }
            sw.Stop();
            if (round == 2) Console.WriteLine($"HistoryStore.Query(60s window, 240 buckets): {sw.Elapsed.TotalMilliseconds * 1e6 / iterations:0} ns/query (checksum {check})");
        }

        // ---- Dense 24 h query (30-day ring, 100k dense samples cover ~27.8 h) ----
        sw.Restart();
        long denseCheck = 23;
        for (int i = 0; i < 100; i++) denseCheck += history.Query(TimeSpan.FromHours(24), 320).SamplesInRange;
        sw.Stop();
        Console.WriteLine($"HistoryStore.Query(24 h window, 320 buckets, {sampleCount:N0} samples, {denseCheck / 100} in range): {sw.Elapsed.TotalMilliseconds / 100.0:0.00} ms/query");

        // ---- Process view logic on 640 synthetic processes ----
        var processes = new ProcessInfo[640];
        for (int i = 0; i < processes.Length; i++)
        {
            int parent = i == 0 ? 0 : i % 7 == 0 ? 0 : i % 7 == 1 ? (i / 7) * 7 : i - 1;
            var category = i % 7 == 0 ? ProcessCategory.Application : i % 17 == 0 ? ProcessCategory.System : ProcessCategory.Background;
            string name = i % 7 == 0 ? "chrome" : i % 11 == 0 ? "svchost" : i % 13 == 0 ? "explorer" : "worker";
            var meta = ProcessCatalog.Get(name);
            processes[i] = new ProcessInfo(1000 + i, Math.Max(0, parent), 1, name, meta, category, rng.NextDouble() * 4, rng.Next(10, 2000) * 1048576L, 0, rng.NextDouble() * 1048576, 0, rng.Next(2, 80), rng.Next(10, 2000), 0x20, 0);
        }
        var snap = new MonitorSnapshot
        {
            Timestamp = DateTimeOffset.Now, IsEmpty = false, Processes = processes, MemoryTotalBytes = 34359738368, TotalProcesses = processes.Length,
            CpuPerCore = new float[20], CpuPercent = 42,
        };
        for (int round = 0; round < 3; round++)
        {
            sw.Restart();
            long rows = 0;
            const int viewIterations = 2000;
            for (int i = 0; i < viewIterations; i++) rows += ProcessViewLogic.BuildRows(snap, ProcessViewMode.List, null, ProcessSortColumn.Cpu, true, static _ => false).Count;
            sw.Stop();
            if (round == 2) Console.WriteLine($"ProcessViewLogic(List, sort CPU, 640 rows, 4 columns): {sw.Elapsed.TotalMilliseconds * 1e6 / viewIterations:0} ns/call (checksum {rows})");
        }
        for (int round = 0; round < 3; round++)
        {
            sw.Restart();
            long rows = 0;
            const int viewIterations = 500;
            for (int i = 0; i < viewIterations; i++) rows += ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, "chrome", ProcessSortColumn.Cpu, true, static _ => false).Count;
            sw.Stop();
            if (round == 2) Console.WriteLine($"ProcessViewLogic(Apps, filter+\"chrome\", sort CPU, 640 rows): {sw.Elapsed.TotalMilliseconds * 1e6 / viewIterations:0} ns/call (rows/call={rows / viewIterations})");
        }

        // ---- Demo snapshot factory ----
        for (int i = 0; i < 20; i++) _ = DemoSnapshotFactory.Create(i, DateTimeOffset.UnixEpoch.AddSeconds(i));
        long before = GC.GetAllocatedBytesForCurrentThread();
        sw.Restart();
        for (int i = 0; i < 1000; i++) _ = DemoSnapshotFactory.Create(i, DateTimeOffset.UnixEpoch.AddSeconds(i));
        sw.Stop();
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"DemoSnapshotFactory.Create: {sw.Elapsed.TotalMilliseconds * 1e6 / 1000:0} ns/frame, ~{alloc / 1000:N0} B/frame allocated");

        // ---- Demo seeding (24 h @5s + 64 s @1s) ----
        sw.Restart();
        var now = DateTimeOffset.Now;
        var engine = new MonitorEngine(new DemoSystemSampler(now, initialTick: 17331), new HistoryStore(capacity: 100_000, topCapacity: 100_000));
        DemoHistorySeeder.Seed(engine, now.AddSeconds(-64), TimeSpan.FromHours(24).Subtract(TimeSpan.FromSeconds(64)), TimeSpan.FromSeconds(5), initialTick: 0);
        DemoHistorySeeder.Seed(engine, now, TimeSpan.FromSeconds(64), TimeSpan.FromSeconds(1), initialTick: 17331 - 64);
        sw.Stop();
        Console.WriteLine($"Demo history seed (24 h + dense tail): {sw.Elapsed.TotalMilliseconds:0.0} ms for {engine.History.Count:N0} samples, buffer ~{engine.History.EstimatedBytes / 1024.0:0.0} KiB");

        // ---- Timed headless component UI interaction check ----
        var viewRows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, null, ProcessSortColumn.Name, false, static _ => false);
        Console.WriteLine($"View rows for 640 synthetic processes in Apps mode (Name asc): {viewRows.Count} rows (groups + processes)");
    }
}
