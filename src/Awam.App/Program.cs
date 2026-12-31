using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI;
using AwAUI.Desktop;
using AwAUI.Graphics;
using AwAUI.Platform;
using AwAUI.Themes.Fluent;
using AwAUI.UI;

namespace Awam.App;

public static class Program
{
    static int s_errorHandlersRegistered;
    static long s_mainFrameTickMs;

    internal static long MainWindowFrameTickMs => Volatile.Read(ref s_mainFrameTickMs);
    // Tight cache budgets keep the visible steady-state working set low for a mostly-text monitor.
    internal const long RenderGpuResourceBudgetBytes = 8L << 20;
    internal const long RenderRasterImageBudgetBytes = 4L << 20;
    internal const long RenderGlyphBudgetBytes = 2L << 20;
    internal const long ImageRetainedDecodedBudgetBytes = 2L << 20;

    static void ConfigureLogCapture()
    {
        try
        {
            Directory.CreateDirectory(ErrorLog.StorageDirectory);
            Environment.SetEnvironmentVariable("AWAUI_WIN32_LOG", ErrorLog.Win32LogFilePath);
            ErrorLog.Record("app",
                $"Starting Awam {AwamStore.AppVersion} ({System.Runtime.InteropServices.RuntimeInformation.OSDescription}; " +
                $"{System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture})");
        }
        catch
        {
            // Local diagnostics must never prevent startup.
        }
    }

    public static int Main(string[] args)
    {
        RegisterProcessErrorHandlers();
        // Explicit opt-in local read-only MCP stdio server: never starts the UI or a network listener.
        if (Array.IndexOf(args, "--mcp") >= 0)
            return McpServer.RunStandardIo(AwamStore.AppVersion);
        if (Array.IndexOf(args, "--export-diagnostics") >= 0)
        {
            ConfigureLogCapture();
            int index = Array.IndexOf(args, "--export-diagnostics");
            string? output = index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal)
                ? args[index + 1] : null;
            return DiagnosticsReport.WriteBundle(output);
        }
        ConfigureLogCapture();
        // Apple Silicon uses Metal for animated charts. Keep ClearType and the low-memory
        // software backend on Windows; an explicit --software wins on every platform.
        bool appleSilicon = OperatingSystem.IsMacOS() &&
            System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64;
        bool preferGpu = (appleSilicon || Array.IndexOf(args, "--gpu") >= 0) && Array.IndexOf(args, "--software") < 0;
        string? perfProbePipe = OptionValue(args, "--perf-probe-pipe");
        string? perfProbeId = OptionValue(args, "--perf-probe-id");
        bool perfProbeDemo = Array.IndexOf(args, "--perf-probe-demo") >= 0;
        bool perfProbeVisible = Array.IndexOf(args, "--perf-probe-visible") >= 0;
        bool demo = perfProbePipe is null ? Array.IndexOf(args, "--demo") >= 0 : perfProbeDemo;
        bool noHistory = Array.IndexOf(args, "--no-history") >= 0 || perfProbePipe is not null;
        bool taskManagerLaunch = Array.IndexOf(args, TaskManagerReplacement.LaunchArgument) >= 0;
        using var singleInstance = perfProbeId is null
            ? SingleInstanceGuard.Acquire("Awam.SingleInstance.v1", taskManagerLaunch ? 1800 : 3000)
            : new SingleInstanceGuard("Awam.SingleInstance.PerfProbe." + perfProbeId);
        if (!singleInstance.IsOwner) return 0;
        bool forceVisibleLaunch = taskManagerLaunch || singleInstance.StaleOwnerRecovered || singleInstance.IsRecoveryInstance;
        string? profilePath = perfProbePipe is null ? null : OptionValue(args, "--perf-probe-profile");
        var preferences = UserPreferences.Load(profilePath is null ? null : Path.Combine(profilePath, "preferences.txt"));
        // Launched through the optional taskmgr.exe IFEO replacement (or recovered from a stale owner): show the
        // main window for this launch without mutating the persisted "start hidden" preference.
        if (perfProbePipe is not null && !perfProbeVisible) preferences.StartHidden = true;
        if (OptionValue(args, "--lang") is { } langText && Localizer.TryParseLanguage(langText, out var language))
        {
            preferences.Language = language;
            Loc.Set(language);
        }
        else
        {
            if (preferences.IsFirstRun) preferences.Language = Localizer.DetectSystemLanguage();
            Loc.Set(preferences.Language);
        }
        // Overlap immutable work (Fluent stylesheet parse, embedded icon decode, process-name catalog) with
        // store/hardware/sampler warmup. Lazy<T> + thread-safe catalog make concurrent access safe and reusable.
        _ = Task.Run(() =>
        {
            try
            {
                _ = FluentTheme.StyleSheet;
                _ = AppIcon.WindowBitmap;
                _ = AppIcon.Source;
                ProcessCatalog.Warm();
            }
            catch { }
        });
        var store = AwamStore.CreateDefault(demo, primeDemoSnapshot: demo, enablePersistence: !noHistory);
        store.AttachPreferences(preferences);
        using var perfProbe = perfProbePipe is null ? null : AwamPerfProbeBridge.Start(perfProbePipe, perfProbeId ?? "awam");
        perfProbe?.Attach(store);
        if (perfProbe is not null) store.Start();
        singleInstance.StartListening(ack => store.ShowMainWindow(ack));

        var builder = AwAppBuilder.Create().UsePlatformDetect();
        if (preferGpu) builder.UseGpuRenderer(true); else builder.UseSoftwareRenderer();
        var hosts = new List<UIHost>(2);
        RenderBackend? mainRenderer = null;
        builder
            // Bounded render caches for a long-running, mostly-text monitor (AwAUI perf guide §8): the GPU budget
            // is separate from the glyph and image caches used by software rendering.
            .UseRenderCacheOptions(static cache =>
            {
                cache.MaxGpuResourceBytes = RenderGpuResourceBudgetBytes;
                cache.MaxRasterImageCacheBytes = RenderRasterImageBudgetBytes;
                cache.MaxGlyphCacheBytes = RenderGlyphBudgetBytes;
            })
            .UseDefaultTextEngine().ConfigureHost((host, ctx) =>
            {
                host.UseFluentTheme();
                host.Root.Images.MaxRetainedDecodedBytes = ImageRetainedDecodedBudgetBytes;
                host.Root.Diagnostic += d =>
                {
                    if (d.Severity == DiagnosticSeverity.Error) ErrorLog.Record("ui", d.Code + ": " + d.Message);
                };
                host.Root.UnhandledError += e =>
                    ErrorLog.Record("ui", "Unhandled UI error (" + e.Phase + "): " + e, e.Exception);
                // Drop idle renderer pools after the first complete frame of a new page.
                if (host.TopLevel == store.HostWindow)
                {
                    var lastPage = store.Page.Peek();
                    host.FrameCompleted += h =>
                    {
                        Volatile.Write(ref s_mainFrameTickMs, Environment.TickCount64);
                        if (!h.LastFrame.Rendered || lastPage == store.Page.Peek()) return;
                        lastPage = store.Page.Peek();
                        ctx.Renderer.TrimMemory(false);
                    };
                }
                ArcDesign.Attach(host.Root, store);
                Reactive.DefaultDispatcher = ctx.Platform.Dispatcher;
                store.AttachPlatform(ctx.Platform);
                if (host.TopLevel == store.HostWindow) store.BeginUpdateStatusWatch();
                perfProbe?.AttachHost(host);
                hosts.Add(host);
                host.Closed += closed => hosts.Remove(closed);
                if (host.TopLevel is { } window && window == store.HostWindow)
                {
                    mainRenderer = ctx.Renderer;
                    if (store.StartHidden.Peek() && !forceVisibleLaunch) ctx.Platform.Dispatcher.Post(store.ApplyStartupVisibility);
                }
            });
        store.TrimRenderMemory = aggressive =>
        {
            for (int i = 0; i < hosts.Count; i++)
            {
                var host = hosts[i];
                try
                {
                    host.TrimMemory(aggressive);
                    if (aggressive && OperatingSystem.IsMacOS() && host.TopLevel == store.HostWindow &&
                        mainRenderer is not null && (mainRenderer.Capabilities & BackendCapabilities.Gpu) != 0)
                        MacMetalMemory.ReleaseSpareDrawable(host);
                }
                catch { /* host may be closing */ }
            }
        };

        bool startHidden = (perfProbe is not null && !perfProbeVisible) ||
            (store.StartHidden.Peek() && !forceVisibleLaunch);
        return builder.RunApplication(new AwamDesktopApplication(store, probeStartHidden: perfProbe is not null && !perfProbeVisible, probeVisible: perfProbe is not null && perfProbeVisible, startHidden: startHidden), args);
    }

    static void RegisterProcessErrorHandlers()
    {
        if (Interlocked.Exchange(ref s_errorHandlersRegistered, 1) == 1) return;
        // Local-only crash/unobserved-task observability: records to ErrorLog (memory + local file) and never
        // writes to stdout, so --mcp stdio JSON-RPC output stays clean.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            try
            {
                string message = e.IsTerminating ? "Unhandled exception (terminating)" : "Unhandled exception";
                if (e.ExceptionObject is Exception ex)
                    ErrorLog.Record("unhandled", message, ex);
                else
                    ErrorLog.Record("unhandled", message + ": " + (e.ExceptionObject?.ToString() ?? "unknown"));
            }
            catch
            {
                // Error logging must never interfere with process shutdown.
            }
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            try
            {
                e.SetObserved();
                ErrorLog.Record("unhandled", "Unobserved task exception", e.Exception);
            }
            catch
            {
                try { e.SetObserved(); } catch { }
            }
        };
    }

    static string? OptionValue(string[] args, string flag)
    {
        int index = Array.IndexOf(args, flag);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}

/// <summary>Opt-in named-pipe instrumentation used by the open-source Awam.PerfProbe tool.</summary>
internal sealed class AwamPerfProbeBridge : IDisposable
{
    readonly NamedPipeClientStream _pipe;
    readonly StreamWriter _writer;
    readonly Thread _thread;
    readonly object _writeGate = new();
    readonly object _frameGate = new();
    readonly FrameRecord[] _frameRing = new FrameRecord[4096];
    readonly object _navGate = new();
    readonly List<PendingNav> _pendingNavs = new();
    int _frameHead, _frameCount;
    Timer? _pollTimer;
    AwamStore? _store;
    long _lastSequence;
    volatile bool _stopping;
    bool _disposed;
    bool _sawEngineSample;

    AwamPerfProbeBridge(string pipeName, string identifier)
    {
        _pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.WriteThrough);
        _pipe.Connect(30_000);
        _writer = new StreamWriter(_pipe, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
        WriteReady(identifier);
        _thread = new Thread(Loop) { IsBackground = true, Name = "Awam.PerfProbe" };
        _thread.Start();
    }

    public static AwamPerfProbeBridge Start(string pipeName, string identifier) => new(pipeName, identifier);

    public void Attach(AwamStore store)
    {
        _store = store;
        WriteStatus(store.IsDemo.Peek() ? "demo" : "live", store.Paused.Peek(), store.IntervalMs.Peek());
        // Poll the engine's latest snapshot instead of blocking the sampling thread on pipe I/O. This also keeps
        // telemetry flowing if a UI subscriber on SnapshotProduced throws.
        _pollTimer = new Timer(_ => Poll(), null, 50, 50);
    }

    public void AttachHost(UIHost host)
    {
        host.FrameCompleted += OnFrameCompleted;
    }

    void OnFrameCompleted(UIHost host)
    {
        try
        {
            HostFrameStatistics stats = host.LastFrame;
            FrameTimings pipeline = stats.Pipeline;
            var record = new FrameRecord
            {
                Timestamp = DateTimeOffset.UtcNow,
                Ticks = Stopwatch.GetTimestamp(),
                Number = stats.Frame,
                Visible = _store?.HostWindow?.IsVisible == true,
                Rendered = stats.Rendered,
                BuildMs = stats.BuildMs,
                RasterMs = stats.RasterMs,
                TotalMs = stats.TotalMs,
                PaintMs = pipeline.PaintMs,
                LayoutMs = pipeline.LayoutMs,
                StyleMs = pipeline.StyleMs,
                DroppedFrames = host.DroppedFrames,
            };
            lock (_frameGate)
            {
                _frameRing[_frameHead] = record;
                _frameHead = (_frameHead + 1) % _frameRing.Length;
                if (_frameCount < _frameRing.Length) _frameCount++;
            }
        }
        catch { }
    }

    void Poll()
    {
        if (_stopping || _disposed || _store is null) return;
        try
        {
            MonitorSnapshot? snapshot = _store.Engine.LastSnapshot;
            if (snapshot is not null)
            {
                long previous = Interlocked.Exchange(ref _lastSequence, snapshot.Sequence);
                if (previous != snapshot.Sequence)
                {
                    _sawEngineSample = true;
                    WriteSnapshot(snapshot);
                }
            }
        }
        catch (Exception ex) { try { WriteDiagnostic("poll error: " + ex.Message); } catch { } }
        try { DrainFramesAndNavigation(); }
        catch (Exception ex) { try { WriteDiagnostic("frame poll error: " + ex.Message); } catch { } }
    }

    void DrainFramesAndNavigation()
    {
        FrameRecord[] frames;
        lock (_frameGate)
        {
            if (_frameCount == 0) frames = [];
            else
            {
                frames = new FrameRecord[_frameCount];
                int start = _frameCount == _frameRing.Length ? _frameHead : (_frameHead - _frameCount + _frameRing.Length) % _frameRing.Length;
                for (int i = 0; i < _frameCount; i++) frames[i] = _frameRing[(start + i) % _frameRing.Length];
                _frameHead = 0;
                _frameCount = 0;
            }
        }
        foreach (var frame in frames) WriteFrame(frame);

        long now = Stopwatch.GetTimestamp();
        var acks = new List<(PendingNav Nav, bool Rendered, bool TimedOut, long FrameTicks)>();
        lock (_navGate)
        {
            for (int i = _pendingNavs.Count - 1; i >= 0; i--)
            {
                PendingNav nav = _pendingNavs[i];
                if (nav.AppliedTicks == 0)
                {
                    if ((now - nav.RequestTicks) * 1000.0 / Stopwatch.Frequency > 5000)
                    {
                        acks.Add((nav, false, true, now));
                        _pendingNavs.RemoveAt(i);
                    }
                    continue;
                }
                if (!nav.Visible)
                {
                    acks.Add((nav, false, false, nav.AppliedTicks));
                    _pendingNavs.RemoveAt(i);
                    continue;
                }
                long best = 0;
                foreach (var frame in frames)
                {
                    if (!frame.Visible || !frame.Rendered || frame.Ticks < nav.AppliedTicks) continue;
                    if (best == 0 || frame.Ticks < best) best = frame.Ticks;
                }
                if (best != 0)
                {
                    acks.Add((nav, true, false, best));
                    _pendingNavs.RemoveAt(i);
                }
                else if ((now - nav.RequestTicks) * 1000.0 / Stopwatch.Frequency > 5000)
                {
                    acks.Add((nav, false, true, nav.AppliedTicks));
                    _pendingNavs.RemoveAt(i);
                }
            }
        }
        foreach (var ack in acks) WriteNavigateAck(ack.Nav, ack.Rendered, ack.TimedOut, ack.FrameTicks);
    }

    void Loop()
    {
        try
        {
            using var reader = new StreamReader(_pipe, Encoding.UTF8, false, 1024, leaveOpen: true);
            while (!_stopping && _pipe.IsConnected)
            {
                string? line = reader.ReadLine();
                if (line is null) break;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    string? command = doc.RootElement.TryGetProperty("command", out var value) ? value.GetString() : null;
                    if (command == "ping") WriteSimpleTimestamp("pong");
                    else if (command == "status")
                    {
                        WriteStatus(_store?.IsDemo.Peek() == true ? "demo" : "live", _store?.Paused.Peek() == true,
                            _store?.IntervalMs.Peek() ?? 0);
                        string? engineError = _store?.Engine.LastError;
                        if (!_sawEngineSample || !string.IsNullOrEmpty(engineError))
                            WriteDiagnostic((!_sawEngineSample ? "no engine snapshot produced yet; " : "engine error: ") + (engineError ?? "none") + $"; lastSequence={Volatile.Read(ref _lastSequence)}");
                    }
                    else if (command == "scenario" && doc.RootElement.TryGetProperty("name", out var nameValue))
                    {
                        string name = nameValue.GetString() ?? "unknown";
                        WriteScenario(name);
                    }
                    else if (command == "navigate" && doc.RootElement.TryGetProperty("page", out var pageValue))
                    {
                        string? pageName = pageValue.GetString();
                        long navId = doc.RootElement.TryGetProperty("id", out var idValue) && idValue.TryGetInt64(out long parsedId) ? parsedId : 0;
                        if (Enum.TryParse<AwamPage>(pageName, ignoreCase: true, out var page))
                        {
                            var store = _store;
                            var nav = new PendingNav { Id = navId, Page = page.ToString(), RequestTicks = Stopwatch.GetTimestamp() };
                            lock (_navGate) _pendingNavs.Add(nav);
                            if (store is null)
                            {
                                nav.AppliedTicks = Stopwatch.GetTimestamp();
                                nav.Visible = false;
                                WriteScenario("page:" + page);
                            }
                            else
                            {
                                // AwamStore state updates are thread-safe (the monitor engine already publishes
                                // snapshots from a background thread). Apply the navigation directly so a hidden or
                                // background window cannot starve posted work and skew navigation latency.
                                try
                                {
                                    nav.Visible = store.HostWindow?.IsVisible == true;
                                    nav.AppliedTicks = Stopwatch.GetTimestamp();
                                    store.Navigate(page);
                                    WriteScenario("page:" + page);
                                }
                                catch
                                {
                                    nav.Visible = false;
                                    nav.AppliedTicks = Stopwatch.GetTimestamp();
                                }
                            }
                        }
                    }
                    else if (command == "interval" && doc.RootElement.TryGetProperty("milliseconds", out var intervalValue))
                    {
                        int requested = intervalValue.GetInt32();
                        var store = _store;
                        if (store is not null && Array.IndexOf(AwamStore.IntervalOptions, requested) >= 0)
                        {
                            void ApplyInterval()
                            {
                                try { store.SetInterval(requested); WriteIntervalAck(requested, "applied"); } catch { }
                            }
                            if (store.Dispatcher is { } dispatcher && !dispatcher.CheckAccess()) dispatcher.Post(ApplyInterval);
                            else ApplyInterval();
                        }
                        else WriteIntervalAck(requested, "unsupported; allowed 500/1000/2000/5000 ms");
                    }
                    else if (command == "stop")
                    {
                        try { _store?.ExitFromTray(); } catch { }
                        break;
                    }
                }
                catch { }
            }
        }
        catch (Exception ex) { try { WriteDiagnostic("loop error: " + ex.Message); } catch { } }
        _stopping = true;
    }

    void WriteSnapshot(MonitorSnapshot snapshot) => WriteJson(writer =>
    {
        writer.WriteString("type", "snapshot");
        writer.WriteString("timestampUtc", snapshot.Timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        writer.WriteNumber("sequence", snapshot.Sequence);
        writer.WriteString("source", snapshot.IsDemo ? "demo" : "live");
        writer.WriteNumber("totalProcesses", snapshot.TotalProcesses);
        writer.WriteNumber("totalThreads", snapshot.TotalThreads);
        writer.WriteNumber("cpuPercent", snapshot.CpuPercent);
        writer.WriteNumber("memoryUsedBytes", snapshot.MemoryUsedBytes);
        writer.WriteNumber("memoryTotalBytes", snapshot.MemoryTotalBytes);
        writer.WriteNumber("privateCommitBytes", snapshot.CommitUsedBytes);
        writer.WriteNumber("diskReadBytesPerSec", snapshot.DiskReadBytesPerSec);
        writer.WriteNumber("diskWriteBytesPerSec", snapshot.DiskWriteBytesPerSec);
        writer.WriteNumber("netRecvBytesPerSec", snapshot.NetRecvBytesPerSec);
        writer.WriteNumber("netSendBytesPerSec", snapshot.NetSendBytesPerSec);
        if (snapshot.GpuAvailable) writer.WriteNumber("gpuPercent", snapshot.GpuPercent); else writer.WriteNull("gpuPercent");
        writer.WriteNumber("sampleDurationMs", snapshot.SampleDurationMs);
        writer.WriteBoolean("empty", snapshot.IsEmpty);
    });

    void WriteReady(string identifier) => WriteJson(writer =>
    {
        writer.WriteString("type", "ready"); writer.WriteString("identifier", identifier);
        writer.WriteNumber("pid", Environment.ProcessId); writer.WriteString("startedUtc", DateTimeOffset.UtcNow);
    });

    void WriteStatus(string source, bool paused, int intervalMs) => WriteJson(writer =>
    {
        writer.WriteString("type", "status"); writer.WriteString("source", source);
        writer.WriteBoolean("paused", paused); writer.WriteNumber("intervalMs", intervalMs);
    });

    void WriteSimpleTimestamp(string type) => WriteJson(writer =>
    {
        writer.WriteString("type", type); writer.WriteString("utc", DateTimeOffset.UtcNow);
    });

    void WriteScenario(string name) => WriteJson(writer =>
    {
        writer.WriteString("type", "scenario"); writer.WriteString("name", name);
        writer.WriteString("utc", DateTimeOffset.UtcNow); writer.WriteNumber("sampleSequence", Volatile.Read(ref _lastSequence));
    });

    void WriteDiagnostic(string message) => WriteJson(writer =>
    {
        writer.WriteString("type", "diagnostic"); writer.WriteString("message", message);
        writer.WriteString("utc", DateTimeOffset.UtcNow);
    });

    void WriteIntervalAck(int interval, string note) => WriteJson(writer =>
    {
        writer.WriteString("type", "interval-ack"); writer.WriteNumber("milliseconds", interval);
        writer.WriteString("note", note);
    });

    void WriteFrame(FrameRecord frame) => WriteJson(writer =>
    {
        writer.WriteString("type", "frame");
        writer.WriteString("timestampUtc", frame.Timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        writer.WriteNumber("number", frame.Number);
        writer.WriteBoolean("visible", frame.Visible);
        writer.WriteBoolean("rendered", frame.Rendered);
        writer.WriteNumber("buildMs", frame.BuildMs);
        writer.WriteNumber("paintMs", frame.PaintMs);
        writer.WriteNumber("layoutMs", frame.LayoutMs);
        writer.WriteNumber("styleMs", frame.StyleMs);
        writer.WriteNumber("rasterMs", frame.RasterMs);
        writer.WriteNumber("totalMs", frame.TotalMs);
        writer.WriteNumber("droppedFrames", frame.DroppedFrames);
    });

    void WriteNavigateAck(PendingNav nav, bool rendered, bool timedOut, long frameTicks)
    {
        double dispatchMs = nav.AppliedTicks > 0 ? Math.Max(0, (nav.AppliedTicks - nav.RequestTicks) * 1000.0 / Stopwatch.Frequency) : 0;
        double renderMs = rendered && frameTicks >= nav.AppliedTicks ? Math.Max(0, (frameTicks - nav.AppliedTicks) * 1000.0 / Stopwatch.Frequency) : 0;
        double totalMs = rendered ? Math.Max(0, (frameTicks - nav.RequestTicks) * 1000.0 / Stopwatch.Frequency) : dispatchMs;
        WriteJson(writer =>
        {
            writer.WriteString("type", "navigate-ack");
            writer.WriteNumber("id", nav.Id);
            writer.WriteString("page", nav.Page);
            writer.WriteString("utc", DateTimeOffset.UtcNow.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            writer.WriteNumber("dispatchMs", dispatchMs);
            writer.WriteNumber("renderMs", renderMs);
            writer.WriteNumber("totalMs", totalMs);
            writer.WriteBoolean("rendered", rendered);
            writer.WriteBoolean("timedOut", timedOut);
            writer.WriteBoolean("visible", nav.Visible);
        });
    }

    struct FrameRecord
    {
        public DateTimeOffset Timestamp;
        public long Ticks;
        public long Number;
        public bool Visible;
        public bool Rendered;
        public double BuildMs;
        public double RasterMs;
        public double TotalMs;
        public double PaintMs;
        public double LayoutMs;
        public double StyleMs;
        public long DroppedFrames;
    }

    sealed class PendingNav
    {
        long _appliedTicks;
        public long Id;
        public string Page = "";
        public long RequestTicks;
        public long AppliedTicks { get => Volatile.Read(ref _appliedTicks); set => Volatile.Write(ref _appliedTicks, value); }
        public volatile bool Visible;
    }

    void WriteJson(Action<Utf8JsonWriter> write)
    {
        if (_stopping || _disposed) return;
        try
        {
            using var stream = new MemoryStream(512);
            using (var writer = new Utf8JsonWriter(stream)) { writer.WriteStartObject(); write(writer); writer.WriteEndObject(); writer.Flush(); }
            string line = Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
            lock (_writeGate) _writer.WriteLine(line);
        }
        catch (Exception ex) { try { Console.Error.WriteLine("[perf-probe WriteJson] " + ex); } catch { } }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stopping = true;
        try { _pollTimer?.Dispose(); } catch { }
        try { _pipe.Dispose(); } catch { }
        if (_thread.IsAlive) _thread.Join(500);
    }
}

public sealed class AwamDesktopApplication : Application
{
    readonly AwamStore _store;
    readonly bool _autoStart;
    readonly bool _probeStartHidden;
    readonly bool _probeVisible;
    readonly bool _startHidden;
    TrayCardHost? _cardHost;
    TrayMenuHost? _trayMenuHost;
    DesktopWidgetHost? _desktopWidgetHost;
    PluginPetHost? _pluginPetHost;
    Timer? _renderWatchdogTimer;
    RenderStallWatchdog? _renderWatchdog;

    public AwamDesktopApplication(AwamStore store, bool autoStart = true, bool probeStartHidden = false, bool probeVisible = false, bool startHidden = false)
    {
        _store = store;
        _autoStart = autoStart;
        _probeStartHidden = probeStartHidden;
        _probeVisible = probeVisible;
        _startHidden = startHidden;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        switch (Lifetime)
        {
            case DesktopApplicationLifetime desktop:
                // Manual without Position lets AwAUI center the window on the monitor using its actual DPI-aware
                // working area (its CenterScreen path double-applies DPI scaling and can go off-screen at 125%).
                // Taller default workspace (1280x840 logical): shows the overview strip and more process rows,
                // while remaining comfortable on 1440p/1080p displays at 125%/150% scaling.
                var window = new Window(new WindowOptions
                {
                    Title = Loc.T("Awam · Awa Task Manager"),
                    Size = new Size(1280, 840),
                    MinWidth = 920,
                    MinHeight = 640,
                    Icon = AppIcon.WindowBitmap,
                    Decorations = WindowDecorations.None,
                    StartupLocation = WindowStartupLocation.Manual,
                    TextAntialiasing = TextAntialiasingMode.Auto,
                });
                _store.HostWindow = window;
                window.Opened += w =>
                {
                    if (_probeStartHidden)
                    {
                        try { w.Hide(); } catch { }
                    }
                    else if (_probeVisible)
                    {
                        try { w.Topmost = true; w.Activate(); w.BringToFront(); } catch { }
                    }
                };
                window.Topmost = _store.IsTopmost.Peek();
                _cardHost = new TrayCardHost(_store);
                _store.AttachTrayCardHost(_cardHost);
                _trayMenuHost = new TrayMenuHost(_store);
                _store.AttachTrayMenuHost(_trayMenuHost);
                _desktopWidgetHost = new DesktopWidgetHost(_store);
                _store.AttachDesktopWidgetHost(_desktopWidgetHost);
                _pluginPetHost = new PluginPetHost(_store);
                _store.AttachPluginPetHost(_pluginPetHost);
                _store.IsMaximized.Value = window.WindowState == WindowState.Maximized;
                window.Opened += w =>
                {
                    MacWindowCorners.Apply(w, MacWindowCorners.MainWindowRadius);
                    _desktopWidgetHost?.ApplyVisibility();
                    _pluginPetHost?.ApplyVisibility();
                };
                window.StateChanged += w =>
                {
                    MacWindowCorners.Apply(w, MacWindowCorners.MainWindowRadius);
                    _store.IsMaximized.Value = w.WindowState == WindowState.Maximized;
                    _store.SetMainWindowBackground(!w.IsVisible || w.WindowState == WindowState.Minimized || !w.IsActive);
                    // Minimized: charts stop, render caches and resident pages are released; restored: tickers resume.
                    if (w.WindowState == WindowState.Minimized)
                    {
                        _store.TrimRenderMemory?.Invoke(true);
                        var minimizedHost = w.Host;
                        if (minimizedHost is not null)
                        {
                            void TrimMinimized()
                            {
                                try { minimizedHost.TrimMemory(true); } catch { }
                                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                                GC.WaitForPendingFinalizers();
                                WorkingSetTrim.TrimCurrent();
                            }
                            if (minimizedHost.Dispatcher is { } minimizedDispatcher) minimizedDispatcher.Post(TrimMinimized);
                            else TrimMinimized();
                        }
                    }
                    else ChartMotionTicker.WakeAll();
                };
                window.Activated += _ =>
                {
                    if (window.IsVisible) MacDock.SetMenuBarOnly(false);
                    _store.SetMainWindowBackground(false);
                    ChartMotionTicker.WakeAll();
                    // A software-rendered window can miss the last paint wake-up while the app was covered; make
                    // activation always mark the window dirty once so live data appears immediately.
                    WindowRepaint.Invalidate(window);
                };
                window.Deactivated += w =>
                {
                    // Visible but inactive (covered by another window) uses the same low-power sampling cadence
                    // as minimized/background operation; activation immediately restores the normal interval.
                    if (w.IsVisible && w.WindowState != WindowState.Minimized)
                        _store.SetMainWindowBackground(true);
                };
                window.ClosingRequested += e =>
                {
                    if (e.Reason == WindowCloseReason.UserClosing && _store.TryBackgroundOnClose())
                    {
                        e.Cancel = true;
                        return;
                    }
                    _store.HideTrayCard();
                    _cardHost?.CloseWindow();
                    _trayMenuHost?.CloseWindow();
                };
                window.Closed += _ =>
                {
                    if (Lifetime is DesktopApplicationLifetime desktopLifetime)
                        desktopLifetime.Shutdown(0);
                };
                if (_autoStart) _store.Start();
                var contentHost = new MainWindowContentHost(_store, active: !_startHidden, autoStart: false);
                _store.PrepareMainWindowContent = () => contentHost.SetActive(true);
                _store.OnMainWindowHidden = () =>
                {
                    if (!contentHost.IsActive) return;
                    contentHost.SetActive(false);
                    var host = window.Host;
                    if (host is null) return;
                    void Release()
                    {
                        try { host.RunFrame(); } catch { }
                        try { host.TrimMemory(true); } catch { }
                        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                        GC.WaitForPendingFinalizers();
                        WorkingSetTrim.TrimCurrent();
                    }
                    if (host.Dispatcher is { } dispatcher) dispatcher.Post(Release);
                    else Release();
                };
                window.Content = contentHost;
                desktop.MainWindow = window;
                StartRenderWatchdog(window);
                break;
            case SingleViewApplicationLifetime singleView:
                singleView.MainView = new AwamApp(_store, autoStart: _autoStart);
                break;
        }
    }

    void StartRenderWatchdog(Window window)
    {
        _renderWatchdog = new RenderStallWatchdog(
            () => Environment.TickCount64,
            () => _store.LastSnapshotTickMs,
            () => Program.MainWindowFrameTickMs,
            () => !window.IsClosed && window.Host is not null && window.IsVisible && window.WindowState != WindowState.Minimized,
            () =>
            {
                var dispatcher = window.Host?.Dispatcher ?? _store.Dispatcher;
                if (dispatcher is null) return;
                if (dispatcher.CheckAccess()) WindowRepaint.Force(window);
                else dispatcher.Post(() => WindowRepaint.Force(window));
            },
            message => ErrorLog.Record("render", message));
        _renderWatchdogTimer = new Timer(_ =>
        {
            try { _renderWatchdog?.Check(); } catch { }
        }, null, 1000, 1000);
    }

    public override void OnExit(int exitCode)
    {
        try { _renderWatchdogTimer?.Dispose(); } catch { }
        _renderWatchdogTimer = null;
        _renderWatchdog = null;
        _store.PrepareMainWindowContent = null;
        _store.OnMainWindowHidden = null;
        if (_cardHost is not null)
        {
            _store.DetachTrayCardHost(_cardHost);
            _cardHost.CloseWindow();
        }
        if (_trayMenuHost is not null)
        {
            _store.DetachTrayMenuHost(_trayMenuHost);
            _trayMenuHost.CloseWindow();
        }
        if (_desktopWidgetHost is not null)
        {
            _store.DetachDesktopWidgetHost(_desktopWidgetHost);
            _desktopWidgetHost.CloseWindow();
        }
        if (_pluginPetHost is not null)
        {
            _store.DetachPluginPetHost(_pluginPetHost);
            _pluginPetHost.CloseWindow();
        }
        _store.Dispose();
        base.OnExit(exitCode);
    }
}
