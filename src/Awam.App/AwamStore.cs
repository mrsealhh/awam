using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.Css;
using AwAUI.Platform;
using AwAUI.Threading;
using AwAUI.UI;

namespace Awam.App;

using RecoveryAction = Awam.Core.ServiceCatalog.RecoveryAction;

public enum NoticeKind
{
    Info,
    Success,
    Error,
}

public sealed record PendingAction(
    string Title,
    string Message,
    string ConfirmLabel,
    bool Destructive,
    Func<Task> Execute);

/// <summary>Open context-menu request anchored at pointer coordinates in the logical client area.</summary>
public sealed record ContextMenuRequest(double X, double Y, ProcessRow Row);

public enum ServiceActionKind
{
    Start,
    Stop,
    Restart,
}

public sealed record ServiceContextMenuRequest(double X, double Y, ServiceInfo Service);
public sealed record StartupContextMenuRequest(double X, double Y, StartupItem Item);
public sealed record ConnectionContextMenuRequest(double X, double Y, ConnectionInfo Connection);

/// <summary>Editable recovery policy fields for the services advanced recovery dialog.</summary>
public sealed record ServiceRecoveryDraft(
    ServiceInfo Service,
    int[] ActionTypes,
    string[] Delays,
    string ResetMinutes,
    string Command,
    string RebootMessage,
    bool NonCrash)
{
    public static ServiceRecoveryDraft FromConfig(ServiceInfo service, ServiceRecoveryConfig config)
    {
        int[] types = new int[3];
        string[] delays = ["0", "0", "0"];
        for (int i = 0; i < Math.Min(3, config.Actions.Length); i++)
        {
            types[i] = (int)config.Actions[i].Type;
            delays[i] = (config.Actions[i].Delay / 1000.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }
        string reset = (config.ResetPeriodSeconds / 60.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        return new ServiceRecoveryDraft(service, types, delays, reset, config.FailureCommand, config.RebootMessage, config.NonCrashFailures);
    }

    public static ServiceRecoveryDraft FromPreset(ServiceInfo service, ServiceRecoveryPreset preset) =>
        FromConfig(service, ServiceRecoveryConfig.FromPreset(preset));

    public ServiceRecoveryConfig? TryBuildConfig(out string? error)
    {
        error = null;
        var actions = new RecoveryAction[3];
        for (int i = 0; i < 3; i++)
        {
            int type = ActionTypes[i];
            if (type is < 0 or > 3)
            {
                error = Localizer.T("不支持的恢复操作类型。");
                return null;
            }
            string delayText = (Delays[i] ?? "").Trim();
            if (!double.TryParse(delayText, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double seconds) ||
                double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0 || seconds > 4_000_000)
            {
                error = Localizer.T("请输入有效的延迟秒数（0 或更大）。");
                return null;
            }
            actions[i] = new RecoveryAction((uint)type, (uint)Math.Round(seconds * 1000.0));
        }
        string resetText = (ResetMinutes ?? "").Trim();
        if (!double.TryParse(resetText, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double minutes) ||
            double.IsNaN(minutes) || double.IsInfinity(minutes) || minutes < 0 || minutes > 70_000_000)
        {
            error = Localizer.T("请输入有效的重置周期分钟数。");
            return null;
        }
        uint resetSeconds = (uint)Math.Round(minutes * 60.0);
        string command = (Command ?? "").Trim();
        string message = (RebootMessage ?? "").Trim();
        if (command.Length > 1024 || message.Length > 1024)
        {
            error = Localizer.T("失败命令或重启消息过长。");
            return null;
        }
        return new ServiceRecoveryConfig(resetSeconds, actions, command, message, NonCrash);
    }
}

/// <summary>On-demand handle inspection state for the selected process (never populated by periodic sampling).</summary>
public sealed record ProcessHandlesInspection(bool Loading, ProcessHandleSnapshot? Result, string? Error)
{
    public static readonly ProcessHandlesInspection Idle = new(false, null, null);
}

/// <summary>On-demand ports and opened/scanned files state for the selected process (or application cluster).</summary>
public sealed record ProcessActivityInspection(bool Loading, ProcessActivitySnapshot? Result, string? Error)
{
    public static readonly ProcessActivityInspection Idle = new(false, null, null);
}

/// <summary>On-demand SHA-256/Authenticode fingerprint state for the selected process.</summary>
public sealed record ProcessFingerprintInspection(bool Loading, ProcessFingerprint? Result, string? Error)
{
    public static readonly ProcessFingerprintInspection Idle = new(false, null, null);
}

/// <summary>
/// UI-facing application state. Discrete structural state lives in AwAUI <see cref="State{T}"/>; monitoring goes through
/// a single immutable <see cref="MonitorSnapshot"/> state so every component that reads it updates once per sample.
/// </summary>
public sealed class AwamStore : IDisposable
{
    public static readonly int[] IntervalOptions = [500, 1000, 2000, 5000];
    public const int DemoInitialTick = 17331; // 24 h at 5 s + a dense 64 s tail at 1 s
    static readonly AwamPage[] s_navPages =
    [
        AwamPage.Processes, AwamPage.Performance, AwamPage.Services, AwamPage.Startup,
        AwamPage.Connections, AwamPage.History, AwamPage.Files,
    ];
    static readonly AwamPage[] s_shortcutPages =
    [
        AwamPage.Processes, AwamPage.Performance, AwamPage.Services, AwamPage.Startup,
        AwamPage.Connections, AwamPage.History, AwamPage.Files, AwamPage.Favorites, AwamPage.Settings,
    ];

    readonly HashSet<string> _collapsedGroups = [with(StringComparer.Ordinal), "group:sys"];
    readonly HashSet<string> _expandedAppGroups = [with(StringComparer.Ordinal)];
    readonly HashSet<int> _selectedPids = [with(capacity: 16)];
    int _selectionAnchorPid;
    readonly List<ProcessRule> _rules = [with(capacity: 4)];
    readonly List<string> _favorites = [with(capacity: 4)];
    readonly HashSet<string> _favoriteExpanded = [with(StringComparer.OrdinalIgnoreCase)];
    readonly HashSet<(int Pid, long CreateTime)> _ruleApplied = [with(capacity: 64)];
    readonly object _engineGate = new();
    readonly object _snapshotGate = new();
    readonly object _watchdogGate = new();
    readonly LeakTracker _leakTracker = new();
    MonitorSnapshot? _pendingUiSnapshot;
    int _uiSnapshotQueued;
    Thread? _watchdogThread;
    ManualResetEventSlim? _watchdogStop;
    long _sampleStallTimeoutTicks;
    int _sampleStallRecoveries;
    internal Func<IMonitorSampler>? SamplerRecoveryFactory { get; set; }
    HistoryJournal? _journal;
    Timer? _noticeTimer;
    int _noticeVersion;
    bool _running;
    bool _disposed;
    bool _platformAttached;
    bool _pendingShowWindow;
    bool _exitRequestedByTray;
    int _iconRefreshQueued;
    IDispatcher? _dispatcher;
    sealed class HostTypography
    {
        public WeakReference<UIHost> Ref { get; }
        public StyleSheet? Sheet { get; set; }
        public HostTypography(UIHost host) => Ref = new WeakReference<UIHost>(host);
    }
    readonly List<HostTypography> _uiHosts = new(2);
    TrayStatus? _tray;
    public IDispatcher? Dispatcher => _dispatcher;
    LeakFinding? _demoLeak;
    HardwareInfo _hardware;
    int _hardwareLoadVersion;
    GlobalKeyboardShortcut? _globalShortcut;
    IDesktopWidgetHost? _desktopWidgetHost;
    public double DesktopWidgetX { get; private set; } = double.NaN;
    public double DesktopWidgetY { get; private set; } = double.NaN;
    IPluginPetHost? _pluginPetHost;
    readonly PerformanceThresholdMonitor _pluginThresholdMonitor = new();
    int _pluginAnalyzingFlag;
    int _pluginRunVersion;
    Timer? _pluginPetReactionTimer;
    Timer? _pluginPetBubbleTimer;
    int _pluginPetBubbleVersion;
    bool _pluginPetHovered;
    long _lastSnapshotTickMs;
    /// <summary>Environment.TickCount64 of the last non-empty snapshot published to the UI store (0 before first live sample).</summary>
    internal long LastSnapshotTickMs => Volatile.Read(ref _lastSnapshotTickMs);
    int _pluginPetReactionVersion;
    int _pluginPetReactionIndex;
    int _pluginPetAnticIndex;
    /// <summary>Optional AI transport override used by tests to complete analyses without network access.</summary>
    internal Func<PluginAiConfig, MonitorSnapshot, PerformanceTrigger?, Task<PluginAiResponse>>? PluginAnalysisRunner { get; set; }
    public double PluginPetX { get; private set; } = double.NaN;
    public double PluginPetY { get; private set; } = double.NaN;

    public AwamStore(MonitorEngine engine, HardwareInfo hardware, bool primeSnapshot = false, HistoryJournal? journal = null)
    {
        Engine = engine;
        _hardware = hardware;
        HardwareReady = true;
        _journal = journal;
        IsDemo = new State<bool>(engine.Sampler.IsDemo);
        // Real mode restores retained disk-backed history before the first snapshot is published, so sparklines,
        // performance charts and the history page immediately continue from the previous session.
        if (_journal is not null && !engine.Sampler.IsDemo && engine.History.Count == 0)
            _journal.Load(engine.History, DateTimeOffset.Now, HistoryJournal.DefaultMemoryWindow);
        MonitorSnapshot initial = MonitorSnapshot.Empty;
        if (primeSnapshot) initial = engine.SampleOnce();
        if (initial.IsDemo) _demoLeak = BuildDemoLeak(initial);
        if (initial.IsDemo && engine.History.Count > 0)
            DeviceHistory.SeedDemo(engine.History.Query(TimeSpan.FromSeconds(60), 60));
        Snapshot = new State<MonitorSnapshot>(initial);
        if (!initial.IsEmpty) Volatile.Write(ref _lastSnapshotTickMs, Environment.TickCount64);
        engine.SnapshotProduced += OnEngineSnapshot;
        ProcessIcons.OnResolved = ScheduleIconRefresh;
    }

    /// <summary>Wires the desktop platform's tray icon service and UI dispatcher once the host window is ready.</summary>
    public void AttachPlatform(PlatformBackend platform)
    {
        if (_platformAttached || _disposed) return;
        _platformAttached = true;
        AttachDispatcher(platform.Dispatcher);
        if (IsPluginPetActive && PluginPetBubbleVisible.Peek())
            SchedulePluginPetBubbleHide(5200);
        ITraySurface? surface = null;
        try
        {
            bool isWin32 = OperatingSystem.IsWindows() && platform.GetType().Name.Contains("Win32", StringComparison.OrdinalIgnoreCase);
            if (isWin32)
            {
                var winTray = new WindowsTraySurface();
                winTray.MenuRequested = (x, y) => ShowTrayMenuAt(x, y);
                surface = winTray;
            }
            else if (platform.GetService<TrayIconProvider>() is { } provider)
            {
                surface = new AwAuiTraySurface(provider.Create(),
                    HostWindow is not null && _trayCardHost is not null
                        ? action => platform.Dispatcher.Post(action) : null);
            }
            if (surface is not null) AttachTraySurface(surface);
            ApplyGlobalHotkeys();
        }
        catch
        {
            surface?.Dispose();
            _tray?.Dispose();
            _tray = null;
        }
        if (_pendingShowWindow)
        {
            _pendingShowWindow = false;
            ShowMainWindow();
        }
    }

    /// <summary>Attaches the store's UI dispatcher (platform attachment or deterministic UI tests).</summary>
    internal void AttachDispatcher(IDispatcher dispatcher)
    {
        if (_disposed) return;
        _dispatcher = dispatcher;
    }

    /// <summary>Attaches an already-created tray surface (used by platform attachment and hover-card tests).</summary>
    public void AttachTraySurface(ITraySurface surface)
    {
        if (_disposed || _tray is not null)
        {
            surface.Dispose();
            return;
        }
        _tray = new TrayStatus(this, surface, _dispatcher);
        _tray.Update(Snapshot.Peek());
        _tray.RefreshState(Paused.Peek());
    }

    public State<bool> TrayCardVisible { get; } = new(false);
    ITrayCardHost? _trayCardHost;

    public void AttachTrayCardHost(ITrayCardHost host) => _trayCardHost = host;
    public void DetachTrayCardHost(ITrayCardHost host)
    {
        if (ReferenceEquals(_trayCardHost, host)) _trayCardHost = null;
    }

    public void AttachDesktopWidgetHost(IDesktopWidgetHost host) => _desktopWidgetHost = host;
    public void DetachDesktopWidgetHost(IDesktopWidgetHost host)
    {
        if (ReferenceEquals(_desktopWidgetHost, host)) _desktopWidgetHost = null;
    }

    public void AttachPluginPetHost(IPluginPetHost host) => _pluginPetHost = host;
    public void DetachPluginPetHost(IPluginPetHost host)
    {
        if (ReferenceEquals(_pluginPetHost, host)) _pluginPetHost = null;
    }

    // ---- Modern card-style tray right-click menu ------------------------------------------------------------
    public State<IReadOnlyList<TrayMenuItemModel>> TrayMenuItems { get; } = new(Array.Empty<TrayMenuItemModel>());
    public State<bool> TrayMenuOpen { get; } = new(false);
    ITrayMenuHost? _trayMenuHost;

    public void AttachTrayMenuHost(ITrayMenuHost host) => _trayMenuHost = host;
    public void DetachTrayMenuHost(ITrayMenuHost host)
    {
        if (ReferenceEquals(_trayMenuHost, host)) _trayMenuHost = null;
    }

    public void ShowTrayMenuAt(int screenX, int screenY)
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.Post(() => ShowTrayMenuAt(screenX, screenY));
            return;
        }
        if (TrayMenuItems.Peek().Count == 0) return;
        TrayMenuOpen.Value = true;
        try { _trayMenuHost?.ShowAt(screenX, screenY); }
        catch { HideTrayMenu(); }
    }

    public void CloseTrayMenu() => HideTrayMenu();

    public void HideTrayMenu()
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.Post(HideTrayMenu);
            return;
        }
        if (!TrayMenuOpen.Peek()) return;
        TrayMenuOpen.Value = false;
        try { _trayMenuHost?.Hide(); }
        catch { }
    }

    public void ActivateTrayMenuItem(int index)
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.Post(() => ActivateTrayMenuItem(index));
            return;
        }
        var items = TrayMenuItems.Peek();
        if (index < 0 || index >= items.Count) return;
        var item = items[index];
        if (item.IsSeparator || !item.IsEnabled || item.Action is not { } action) return;
        CloseTrayMenu();
        action();
    }

    public void ShowTrayCard(TrayAnchor anchor)
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            var copy = anchor;
            _dispatcher.Post(() => ShowTrayCard(copy));
            return;
        }
        TrayCardVisible.Value = true;
        try { _trayCardHost?.ShowAt(anchor); }
        catch
        {
            HideTrayCard();
            return;
        }
        UpdateRunningInterval();
        ChartMotionTicker.WakeAll();
    }

    public void HideTrayCard()
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.Post(HideTrayCard);
            return;
        }
        if (!TrayCardVisible.Peek()) return;
        TrayCardVisible.Value = false;
        try { _trayCardHost?.Hide(); } catch { }
        UpdateRunningInterval();
    }

    public TrayStatus? Tray => _tray;
    public int ShowWindowRequests { get; private set; }
    public bool ExitRequestedByTray => _exitRequestedByTray;

    // Custom caption buttons can bypass the native UserClosing event.
    public bool TryBackgroundOnClose()
    {
        if (_disposed || _exitRequestedByTray || !CloseToTray.Peek() ||
            HostWindow is not { IsClosed: false } window) return false;

        HideTrayCard();
        if (_tray is null)
        {
            // Keep a visible restore target when no tray provider is available.
            window.Minimize();
        }
        else
        {
            HideMainWindow(window);
        }
        return true;
    }

    /// <summary>Restores, activates and brings the main window to the foreground (tray click / second launch).</summary>
    public void ShowMainWindow(Action? onShown = null)
    {
        if (_disposed)
        {
            onShown?.Invoke();
            return;
        }
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.Post(() => ShowMainWindow(onShown));
            return;
        }
        if (_dispatcher is null && HostWindow is not null)
        {
            _pendingShowWindow = true;
            onShown?.Invoke();
            return;
        }
        try
        {
            PrepareMainWindowContent?.Invoke();
            if (TrayCardVisible.Peek()) HideTrayCard();
            if (TrayMenuOpen.Peek()) HideTrayMenu();
            ShowWindowRequests++;
            try
            {
                if (HostWindow is { IsClosed: false } window)
                {
                    MacDock.SetMenuBarOnly(false);
                    window.BringToFront();
                    window.Host?.RequestFrame();
                    SetMainWindowBackground(false);
                }
                ChartMotionTicker.WakeAll();
            }
            catch
            {
                // Window may be in the middle of closing.
            }
        }
        finally
        {
            onShown?.Invoke();
        }
    }

    /// <summary>Ctrl+Alt+Esc global hotkey: hide the main window when visible, otherwise restore and activate it.</summary>
    public void ToggleMainWindowVisibility()
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.Post(ToggleMainWindowVisibility);
            return;
        }
        try
        {
            if (HostWindow is { IsClosed: false } window && window.IsVisible && window.WindowState != WindowState.Minimized)
            {
                HideTrayCard();
                HideMainWindow(window);
            }
            else
            {
                ShowMainWindow();
            }
        }
        catch
        {
            // Window may be in the middle of closing.
        }
    }

    public void ShowSettingsFromTray()
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.Post(ShowSettingsFromTray);
            return;
        }
        Page.Value = AwamPage.Settings;
        ContextMenu.Value = null;
        if (UpdateDialogOpen.Peek()) UpdateDialogOpen.Value = false;
        ShowMainWindow();
    }

    public void ExitFromTray()
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.Post(ExitFromTray);
            return;
        }
        _exitRequestedByTray = true;
        try { Application.Current?.Lifetime?.Shutdown(0); } catch { }
    }

    void ScheduleIconRefresh()
    {
        if (_disposed) return;
        if (Interlocked.Exchange(ref _iconRefreshQueued, 1) == 1) return;
        _ = Task.Delay(110).ContinueWith(_ =>
        {
            Interlocked.Exchange(ref _iconRefreshQueued, 0);
            if (_disposed) return;
            void Bump()
            {
                if (!_disposed) LayoutVersion.Update(v => v + 1);
            }
            var dispatcher = _dispatcher;
            if (dispatcher is not null && !dispatcher.CheckAccess()) dispatcher.Post(Bump);
            else Bump();
        }, TaskScheduler.Default);
    }

    public HistoryJournal? Journal => _journal;
    public bool HistoryPersistenceEnabled => _journal is not null && !IsDemo.Peek();
    public string? HistoryDirectory => _journal?.DirectoryPath;
    public string? HistoryPersistenceError => _journal?.LastError;

    /// <summary>Forces pending real samples to disk (used by diagnostics/tests and on shutdown).</summary>
    public void FlushHistory() => _journal?.Flush();

    Window? _hostWindow;
    /// <summary>Assigned by the desktop application after the main Window is created; null in headless single-view sessions.</summary>
    public Window? HostWindow
    {
        get => _hostWindow;
        set
        {
            _hostWindow = value;
            ApplyMicaBackdrop();
        }
    }

    /// <summary>Curve animation pauses while hidden to the tray or minimized, avoiding background repaint work.</summary>
    public bool IsWindowVisibleForAnimation => HostWindow is not { } window || (window.IsVisible && window.WindowState != WindowState.Minimized);

    public MonitorEngine Engine { get; private set; }
    /// <summary>Latest known hardware metadata. Thread-safe read: returns the placeholder until background discovery finishes.</summary>
    public HardwareInfo Hardware => Volatile.Read(ref _hardware);
    public bool HardwareReady { get; private set; }
    /// <summary>Bumped when background hardware discovery swaps in real values; UI components subscribe via this state.</summary>
    public State<int> HardwareVersion { get; } = new(0);
    public HistoryStore History => Engine.History;
    public CoreUsageHistory CoreHistory => Engine.CoreHistory;
    public bool IsRunning => _running;

    /// <summary>Element ref of the header search input, used by the Ctrl+F shortcut.</summary>
    public Ref<Element> SearchInputRef { get; } = new();

    public State<MonitorSnapshot> Snapshot { get; }
    public State<AwamPage> Page { get; } = new(AwamPage.Processes);
    public State<string?> DroppedFilePath { get; } = new((string?)null);
    public State<bool> RunTaskOpen { get; } = new(false);
    public State<string> RunTaskCommand { get; } = new(string.Empty);
    public State<bool> RunTaskAsAdmin { get; } = new(false);
    public State<RunTaskIdentity> SelectedRunTaskIdentity { get; } = new(RunTaskIdentity.Standard);
    public State<bool> RunTaskBusy { get; } = new(false);
    public State<bool> ShortcutHelpOpen { get; } = new(false);
    public State<bool> OnboardingOpen { get; } = new(false);
    public Ref<Element> RunTaskInputRef { get; } = new();
    public State<bool> ServiceRecoveryMenuOpen { get; } = new(false);
    public State<bool> ServiceRecoveryDialogOpen { get; } = new(false);
    public State<ServiceRecoveryDraft?> ServiceRecoveryDraftState { get; } = new((ServiceRecoveryDraft?)null);
    public State<bool> ServiceRecoveryDialogBusy { get; } = new(false);
    public State<ProcessViewMode> ViewMode { get; } = new(ProcessViewMode.Applications);
    public State<string> Query { get; } = new(string.Empty);
    public State<ProcessSortColumn> SortColumn { get; } = new(ProcessSortColumn.Name);
    public State<bool> SortDescending { get; } = new(false);
    public State<int> SelectedPid { get; } = new(0);
    public State<int> SelectionVersion { get; } = new(0);
    public const int DetailTabOverview = 0;
    public const int DetailTabActivity = 1;
    public const int DetailTabHandles = 2;
    public const int DetailTabFingerprint = 3;
    /// <summary>Detail-pane tab: overview, ports/files activity, handles, fingerprint. Resets whenever selection changes.</summary>
    public State<int> DetailTab { get; } = new(DetailTabOverview);
    public State<ProcessActivityInspection> DetailActivity { get; } = new(ProcessActivityInspection.Idle);
    public State<ProcessHandlesInspection> DetailHandles { get; } = new(ProcessHandlesInspection.Idle);
    public State<ProcessFingerprintInspection> DetailFingerprint { get; } = new(ProcessFingerprintInspection.Idle);
    int _detailRequestVersion;
    public State<int> RulesVersion { get; } = new(0);
    public IReadOnlyList<ProcessRule> Rules => _rules;
    public State<int> FavoritesVersion { get; } = new(0);
    public IReadOnlyList<string> Favorites => _favorites;
    public int SelectedCount => _selectedPids.Count;
    public bool IsProcessSelected(int pid) => _selectedPids.Contains(pid);
    public State<int> LayoutVersion { get; } = new(0);
    public State<int> PerformanceDevice { get; } = new(1);
    public State<string?> PerformanceSubDevice { get; } = new((string?)null);
    public DeviceHistoryStore DeviceHistory { get; } = new();

    bool _vendorGpuTelemetryRequested;

    void EnableVendorGpuTelemetryIfNeeded()
    {
        if (_vendorGpuTelemetryRequested || IsDemo.Peek()) return;
        if (Page.Peek() != AwamPage.Performance || PerformanceDevice.Peek() != 5) return;
        _vendorGpuTelemetryRequested = true;
        ApplyVendorGpuTelemetryToEngine();
    }

    void ApplyVendorGpuTelemetryToEngine()
    {
        if (!_vendorGpuTelemetryRequested || IsDemo.Peek()) return;
        var sampler = Engine.Sampler;
        if (sampler is DeferredSystemSampler deferred) deferred.SetVendorGpuTelemetry(true);
        else if (sampler is WindowsSystemSampler windows) windows.SetVendorGpuTelemetry(true);
    }

    public void SelectPerformanceDevice(int device, string? subKey = null)
    {
        Reactive.Batch(() =>
        {
            PerformanceDevice.Value = Math.Clamp(device, 1, 5);
            PerformanceSubDevice.Value = subKey;
        });
        EnableVendorGpuTelemetryIfNeeded();
    }
    /// <summary>CPU device page: per-core small multiples (true) or the single total-utilisation chart (false).</summary>
    public State<bool> PerformanceShowCores { get; } = new(true);
    /// <summary>Windows Task Manager style Performance page (false = Awam modern cards).</summary>
    public State<bool> PerformanceClassic { get; } = new(false);
    public void SetPerformanceClassic(bool enabled)
    {
        if (PerformanceClassic.Peek() == enabled) return;
        PerformanceClassic.Value = enabled;
        SavePreferences();
    }
    public State<bool> ShowHardwarePanel { get; } = new(true);
    public void ToggleHardwarePanel() => ShowHardwarePanel.Value = !ShowHardwarePanel.Peek();
    /// <summary>Process page top overview strip (CPU/memory/disk/network/GPU). Default: shown.</summary>
    public State<bool> ShowProcessOverview { get; } = new(true);
    public void SetShowProcessOverview(bool enabled)
    {
        if (ShowProcessOverview.Peek() == enabled) return;
        ShowProcessOverview.Value = enabled;
        SavePreferences();
    }
    public State<bool> ReduceMotion { get; } = new(false);
    public State<double> FontScale { get; } = new(1.0);
    public State<bool> IsLight { get; } = new(true);
    public State<AppTheme> Theme { get; } = new(AppTheme.ClassicLight);
    public State<AppBackgroundStyle> BackgroundStyle { get; } = new(AppBackgroundStyle.Auto);
    public State<string> BackgroundColor { get; } = new(string.Empty);
    public State<string> BackgroundImagePath { get; } = new(string.Empty);
    public State<double> GlassOpacity { get; } = new(0.58);
    public State<double> GlassBlur { get; } = new(22);
    public State<double> BackgroundDim { get; } = new(0.12);
    public State<bool> FollowSystemAccent { get; } = new(false);
    public State<bool> UseMicaBackdrop { get; } = new(false);
    public State<bool> GlobalHotkeyShowHideEnabled { get; } = new(true);
    public State<bool> GlobalHotkeyQuickOpenEnabled { get; } = new(true);
    public State<string> GlobalHotkeyShowHide { get; } = new("Ctrl+Alt+Esc");
    public State<string> GlobalHotkeyQuickOpen { get; } = new("Shift+Space");
    public State<string> GlobalHotkeyShowHideDraft { get; } = new("Ctrl+Alt+Esc");
    public State<string> GlobalHotkeyQuickOpenDraft { get; } = new("Shift+Space");
    public State<bool> ShowDesktopWidget { get; } = new(false);
    // ---- Optional plugin mode (route exploration; disabled by default) ----
    public State<bool> PluginModeEnabled { get; } = new(false);
    public State<bool> PluginPetEnabled { get; } = new(false);
    public State<bool> PluginThemeTransparencyEnabled { get; } = new(false);
    public State<bool> PluginAiAutoAnalyze { get; } = new(true);
    public State<string> PluginAiEndpoint { get; } = new(PluginAiConfig.DefaultEndpoint);
    public State<string> PluginAiApiKey { get; } = new(string.Empty);
    public State<string> PluginAiModel { get; } = new(PluginAiConfig.DefaultModel);
    public State<double> PluginAiCpuThreshold { get; } = new(PluginAiConfig.DefaultCpuThreshold);
    public State<double> PluginAiMemoryThreshold { get; } = new(PluginAiConfig.DefaultMemoryThreshold);
    public State<int> PluginAiCooldownSeconds { get; } = new(PluginAiConfig.DefaultCooldownSeconds);
    public State<double> PluginThemeBackgroundOpacity { get; } = new(PluginAiConfig.DefaultBackgroundOpacity);
    public State<string> PluginPetCustomPath { get; } = new(string.Empty);
    public State<bool> PluginAnalysisBusy { get; } = new(false);
    public State<PluginAnalysisRecord?> PluginLatestAnalysis { get; } = new((PluginAnalysisRecord?)null);
    public State<string?> PluginPetSpeech { get; } = new((string?)null);
    public State<bool> PluginPetBubbleVisible { get; } = new(true);
    public State<bool> PluginPetUnread { get; } = new(false);
    public State<PluginPetViewKind> PluginPetPose { get; } = new(PluginPetViewKind.Front);
    public State<PluginPetMood> PluginPetMoodState { get; } = new(PluginPetMood.Idle);
    public State<int> PluginPetLean { get; } = new(0);
    public State<bool> PluginPetDragging { get; } = new(false);
    public State<bool> PluginPetPlaying { get; } = new(false);
    public State<string?> PluginPetReaction { get; } = new((string?)null);
    public State<bool> PluginPetMenuOpen { get; } = new(false);
    public State<bool> PluginPetSessionDismissed { get; } = new(false);
    public State<bool> PluginAnalysisOpen { get; } = new(false);
    public State<string?> PluginAiStatus { get; } = new((string?)null);
    public State<int> PluginVersion { get; } = new(0);
    public bool IsPluginPetActive => !_disposed && PluginModeEnabled.Peek() && PluginPetEnabled.Peek() && !PluginPetSessionDismissed.Peek();
    public bool IsPluginBackgroundActive => !_disposed && PluginModeEnabled.Peek() && PluginThemeTransparencyEnabled.Peek();
    public State<bool> Paused { get; } = new(false);
    public State<int> IntervalMs { get; } = new(1000);
    public State<bool> IsDemo { get; }
    public State<string?> NoticeText { get; } = new((string?)null);
    public State<NoticeKind> NoticeKindState { get; } = new(NoticeKind.Info);
    public State<PendingAction?> Pending { get; } = new((PendingAction?)null);
    public State<ContextMenuRequest?> ContextMenu { get; } = new((ContextMenuRequest?)null);
    public State<bool> ContextPriorityOpen { get; } = new(false);
    public State<bool> ContextRulePriorityOpen { get; } = new(false);
    public State<ServiceContextMenuRequest?> ServiceContextMenu { get; } = new((ServiceContextMenuRequest?)null);
    public State<StartupContextMenuRequest?> StartupContextMenu { get; } = new((StartupContextMenuRequest?)null);
    public State<ConnectionContextMenuRequest?> ConnectionContextMenu { get; } = new((ConnectionContextMenuRequest?)null);
    public State<int> ServiceReloadVersion { get; } = new(0);
    public State<int> StartupReloadVersion { get; } = new(0);
    public State<string> SelectedServiceName { get; } = new(string.Empty);
    public const string AppVersion = "0.26.2";
    public State<bool> IsMaximized { get; } = new(false);
    public State<bool> IsTopmost { get; } = new(false);

    /// <summary>Toggles the main window always-on-top state (title bar pin button).</summary>
    public void ToggleTopmost()
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.Post(ToggleTopmost);
            return;
        }
        bool next = !IsTopmost.Peek();
        IsTopmost.Value = next;
        try
        {
            if (HostWindow is { IsClosed: false } window) window.Topmost = next;
        }
        catch
        {
            // Window may be closing or headless.
        }
    }
    public State<ProcessTableLayout> TableLayout { get; } = new(ProcessTableLayout.Default);
    readonly Dictionary<string, DataTableLayoutState> _dataTables = new(StringComparer.Ordinal);
    DataTableLayoutState? _activeDataTable;

    public DataTableLayoutState GetDataTable(string key, Func<DataTableLayout> defaults)
    {
        if (!_dataTables.TryGetValue(key, out var state))
        {
            string? saved = null;
            if (_preferences is not null) _preferences.ColumnLayouts.TryGetValue(key, out saved);
            state = new DataTableLayoutState(key, defaults(), saved);
            _dataTables[key] = state;
        }
        return state;
    }

    public DataTableLayoutState? FindDataTable(string key) => _dataTables.TryGetValue(key, out var state) ? state : null;

    public void BeginDataTableInteraction(DataTableLayoutState state) => _activeDataTable = state;

    public void UpdateDataTableDrag(double x)
    {
        if (_activeDataTable is not { } state) return;
        state.UpdateHeaderDrag(x);
        state.UpdateColumnResize(x);
    }

    public void EndDataTableInteractions()
    {
        if (_activeDataTable is not { } state) return;
        state.EndHeaderDrag();
        state.EndColumnResize();
        _activeDataTable = null;
        SavePreferences();
    }
    public State<UpdateRelease?> AvailableUpdate { get; } = new((UpdateRelease?)null);
    public State<bool> UpdateDialogOpen { get; } = new(false);
    public State<bool> UpdateChecking { get; } = new(false);
    public State<bool> UpdateDownloading { get; } = new(false);
    public State<double> UpdateDownloadProgress { get; } = new(0);
    public State<string?> UpdateDownloadPath { get; } = new((string?)null);
    public State<string?> UpdateSecurityNote { get; } = new((string?)null);
    public State<string?> UpdateError { get; } = new((string?)null);
    public State<string?> UpdateStatus { get; } = new((string?)null);
    public State<bool> UpdateAutoUpdate { get; } = new(true);
    public State<bool> UpdateAllowPrerelease { get; } = new(true);
    public State<bool> BackgroundLowPower { get; } = new(true);
    public State<bool> StartHidden { get; } = new(false);
    public State<bool> StartAtLogin { get; } = new(false);
    public State<bool> CloseToTray { get; } = new(true);
    UserPreferences? _preferences;
    string? _preferencesSaveError;
    int _updateCheckingFlag;
    int _updateDownloadingFlag;
    int _updateApplyingFlag;
    int _updateStatusWatchFlag;

    ProcessSortColumn? _headerDragColumn;
    double _headerDragStartX;
    int _headerDragStartIndex;
    double _headerDragAverageWidth;
    bool _suppressSortClick;
    ProcessSortColumn? _resizeColumn;
    double _resizeStartX;
    double _resizeStartWidth;

    public bool IsDraggingColumn => _headerDragColumn is not null;
    public bool IsResizingColumn => _resizeColumn is not null;

    public void BeginHeaderDrag(ProcessSortColumn column, double x)
    {
        _suppressSortClick = false;
        _headerDragColumn = column;
        _headerDragStartX = x;
        var layout = TableLayout.Peek();
        _headerDragStartIndex = 0;
        for (int i = 0; i < layout.Order.Count; i++)
            if (layout.Order[i] == column) { _headerDragStartIndex = i; break; }
        double sum = 0;
        for (int i = 0; i < layout.Order.Count; i++) sum += layout.Width(layout.Order[i]);
        _headerDragAverageWidth = Math.Max(50, sum / Math.Max(1, layout.Order.Count));
    }

    public void UpdateHeaderDrag(double x)
    {
        if (_headerDragColumn is not { } column) return;
        var layout = TableLayout.Peek();
        int currentIndex = 0;
        for (int i = 0; i < layout.Order.Count; i++) if (layout.Order[i] == column) { currentIndex = i; break; }
        double delta = x - _headerDragStartX;
        int offset = (int)Math.Round(delta / _headerDragAverageWidth);
        int target = Math.Clamp(_headerDragStartIndex + offset, 0, layout.Order.Count - 1);
        if (target != currentIndex)
        {
            TableLayout.Value = layout.MoveTo(column, target);
            _suppressSortClick = true;
            LayoutVersion.Value = LayoutVersion.Peek() + 1;
        }
    }

    public void EndHeaderDrag()
    {
        if (_headerDragColumn is null) return;
        _headerDragColumn = null;
        SavePreferences();
    }

    public bool ConsumeSortSuppression()
    {
        bool suppressed = _suppressSortClick;
        _suppressSortClick = false;
        return suppressed;
    }

    public void BeginColumnResize(ProcessSortColumn column, double x, double? renderedNameWidth = null,
        IReadOnlyDictionary<ProcessSortColumn, double>? renderedWidths = null)
    {
        var layout = TableLayout.Peek();
        if (layout.NameFlexible && renderedWidths is { Count: > 0 })
        {
            layout = layout.FreezeRendered(renderedWidths);
            TableLayout.Value = layout;
        }
        else if (layout.NameFlexible && renderedNameWidth is > 0)
        {
            layout = layout.FreezeName(renderedNameWidth.Value);
            TableLayout.Value = layout;
        }
        _resizeColumn = column;
        _resizeStartX = x;
        _resizeStartWidth = layout.Width(column);
        if (layout.NameFlexible) _resizeStartWidth = layout.Width(column);
    }

    public void UpdateColumnResize(double x)
    {
        if (_resizeColumn is not { } column) return;
        double width = _resizeStartWidth + (x - _resizeStartX);
        var layout = TableLayout.Peek().WithWidth(column, width);
        if (Math.Abs(layout.Width(column) - TableLayout.Peek().Width(column)) < 0.1) return;
        TableLayout.Value = layout;
        LayoutVersion.Value = LayoutVersion.Peek() + 1;
    }

    public void EndColumnResize()
    {
        if (_resizeColumn is null) return;
        _resizeColumn = null;
        SavePreferences();
    }

    /// <summary>Shows or hides an optional process-table column (column picker).</summary>
    public void SetColumnVisible(ProcessSortColumn column, bool visible)
    {
        var next = TableLayout.Peek().WithVisible(column, visible);
        if (ReferenceEquals(next, TableLayout.Peek())) return;
        Reactive.Batch(() =>
        {
            TableLayout.Value = next;
            LayoutVersion.Value = LayoutVersion.Peek() + 1;
        });
        SavePreferences();
    }

    /// <summary>Which dropdown is open: <see cref="MoreMenuId"/>, <see cref="ColumnsMenuId"/>, <see cref="FooterIntervalMenuId"/> or null.</summary>
    public State<string?> OpenMenu { get; } = new((string?)null);
    public const string MoreMenuId = "more";
    public const string ColumnsMenuId = "columns";
    public const string FooterIntervalMenuId = "footer-interval";

    public void ToggleMenu(string id) => OpenMenu.Value = OpenMenu.Peek() == id ? null : id;

    public void CloseMenu()
    {
        if (OpenMenu.Peek() is not null) OpenMenu.Value = null;
    }

    public void ResetTableLayout()
    {
        Reactive.Batch(() =>
        {
            TableLayout.Value = ProcessTableLayout.Default;
            LayoutVersion.Value = LayoutVersion.Peek() + 1;
        });
        SavePreferences();
    }

    public ChartPalette Palette => IsLight.Value ? ChartPalette.Light : ChartPalette.Dark;
    public AppLanguage Language => Loc.Current;

    /// <summary>Theme currently rendered. Honors direct IsLight changes (tests/legacy) by flipping brightness within the family.</summary>
    public AppTheme ActiveTheme
    {
        get
        {
            var theme = Theme.Value;
            return theme.IsLightTheme() == IsLight.Value ? theme : ThemeCatalog.ToggleBrightness(theme);
        }
    }

    public void AttachPreferences(UserPreferences preferences)
    {
        _preferences = preferences;
        Loc.Set(preferences.Language);
        Theme.Value = preferences.Theme;
        IsLight.Value = preferences.Theme.IsLightTheme();
        FollowSystemAccent.Value = preferences.FollowSystemAccent;
        UseMicaBackdrop.Value = preferences.UseMicaBackdrop;
        string showChord = HotkeyChordParser.TryParse(preferences.GlobalHotkeyShowHide, out var parsedShow)
            ? parsedShow.Display : "Ctrl+Alt+Esc";
        string quickChord = HotkeyChordParser.TryParse(preferences.GlobalHotkeyQuickOpen, out var parsedQuick)
            ? parsedQuick.Display : "Shift+Space";
        GlobalHotkeyShowHide.Value = showChord;
        GlobalHotkeyShowHideDraft.Value = showChord;
        GlobalHotkeyQuickOpen.Value = quickChord;
        GlobalHotkeyQuickOpenDraft.Value = quickChord;
        GlobalHotkeyShowHideEnabled.Value = preferences.GlobalHotkeyShowHideEnabled;
        GlobalHotkeyQuickOpenEnabled.Value = preferences.GlobalHotkeyQuickOpenEnabled;
        BackgroundStyle.Value = preferences.BackgroundStyle;
        BackgroundColor.Value = preferences.BackgroundColor;
        BackgroundImagePath.Value = preferences.BackgroundImagePath;
        GlassOpacity.Value = preferences.GlassOpacity;
        GlassBlur.Value = preferences.GlassBlur;
        BackgroundDim.Value = preferences.BackgroundDim;
        ShowDesktopWidget.Value = preferences.ShowDesktopWidget;
        DesktopWidgetX = double.IsFinite(preferences.DesktopWidgetX) ? preferences.DesktopWidgetX : double.NaN;
        DesktopWidgetY = double.IsFinite(preferences.DesktopWidgetY) ? preferences.DesktopWidgetY : double.NaN;
        PluginModeEnabled.Value = preferences.PluginModeEnabled;
        PluginPetEnabled.Value = preferences.PluginPetEnabled;
        PluginThemeTransparencyEnabled.Value = preferences.PluginThemeTransparencyEnabled;
        PluginAiAutoAnalyze.Value = preferences.PluginAiAutoAnalyze;
        PluginAiEndpoint.Value = PluginAiConfig.Normalize(preferences.PluginAiEndpoint, null, null).Endpoint;
        PluginAiApiKey.Value = PluginAiConfig.Normalize(null, preferences.PluginAiApiKey, null).ApiKey;
        PluginAiModel.Value = PluginAiConfig.Normalize(null, null, preferences.PluginAiModel).Model;
        PluginAiCpuThreshold.Value = Math.Clamp(preferences.PluginAiCpuThreshold, 30, 99);
        PluginAiMemoryThreshold.Value = Math.Clamp(preferences.PluginAiMemoryThreshold, 30, 99);
        PluginAiCooldownSeconds.Value = Math.Clamp(preferences.PluginAiCooldownSeconds, 10, 600);
        PluginThemeBackgroundOpacity.Value = Math.Clamp(preferences.PluginThemeBackgroundOpacity, 0.05, 1.0);
        PluginPetX = double.IsFinite(preferences.PluginPetX) ? preferences.PluginPetX : double.NaN;
        PluginPetY = double.IsFinite(preferences.PluginPetY) ? preferences.PluginPetY : double.NaN;
        PluginPetCustomPath.Value = preferences.PluginPetCustomPath ?? string.Empty;
        PluginLatestAnalysis.Value = null;
        PluginAnalysisBusy.Value = false;
        PluginAnalysisOpen.Value = false;
        PluginPetUnread.Value = false;
        PluginPetPose.Value = PluginPetViewKind.Front;
        PluginPetMoodState.Value = PluginPetMood.Idle;
        PluginPetLean.Value = 0;
        PluginPetDragging.Value = false;
        PluginPetPlaying.Value = false;
        PluginPetMenuOpen.Value = false;
        PluginPetSessionDismissed.Value = false;
        _pluginPetHovered = false;
        HidePluginPetBubble();
        ClearPluginPetReaction();
        _pluginThresholdMonitor.Reset();
        Interlocked.Exchange(ref _pluginAnalyzingFlag, 0);
        Interlocked.Increment(ref _pluginRunVersion);
        if (preferences.PluginModeEnabled && preferences.PluginPetEnabled)
            ShowPluginPetSpeech(Loc.T("主人好～我会在桌面自由游动，点我就能打开主页面，点气泡查看分析报告哦～"), 5200);
        else
        {
            PluginPetSpeech.Value = null;
            PluginPetBubbleVisible.Value = false;
        }
        PluginVersion.Value = PluginVersion.Peek() + 1;
        ReduceMotion.Value = preferences.ReduceMotion;
        ShowProcessOverview.Value = preferences.ShowProcessOverview;
        PerformanceClassic.Value = preferences.PerformanceClassic;
        FontScale.Value = Math.Clamp(Math.Round(preferences.FontScale, 2), 0.85, 1.4);
        ApplyFontScaleToHosts(FontScale.Value);
        UpdateAutoUpdate.Value = preferences.AutoUpdate;
        UpdateAllowPrerelease.Value = preferences.AllowPrerelease;
        CloseToTray.Value = preferences.CloseToTray;
        StartHidden.Value = preferences.StartHidden;
        BackgroundLowPower.Value = preferences.BackgroundLowPower;
        try { StartAtLogin.Value = LoginStartup.IsEnabled(); }
        catch (Exception ex) { Notify(Loc.F("读取登录项失败：{0}", ex.Message), NoticeKind.Error); }
        _rules.Clear();
        _rules.AddRange(preferences.Rules);
        _ruleApplied.Clear();
        RulesVersion.Value = RulesVersion.Peek() + 1;
        _favorites.Clear();
        _favoriteExpanded.Clear();
        for (int i = 0; i < preferences.Favorites.Count; i++)
        {
            string key = ProcessRule.NormalizeImage(preferences.Favorites[i]);
            if (key.Length > 0 && IndexOfFavorite(key) < 0) _favorites.Add(key);
        }
        FavoritesVersion.Value = FavoritesVersion.Peek() + 1;
        if (preferences.ColumnLayouts.TryGetValue("process", out string? processLayoutText) &&
            ProcessTableLayout.TryParse(processLayoutText, out var restoredProcessLayout))
        {
            // Upgrade the old 8-column default layout to the new compact default; keep genuine user customizations.
            TableLayout.Value = ProcessTableLayout.IsLegacyDefault(restoredProcessLayout) ? ProcessTableLayout.Default : restoredProcessLayout;
            LayoutVersion.Value = LayoutVersion.Peek() + 1;
        }
        OnboardingOpen.Value = !preferences.OnboardingSeen;
        ShortcutHelpOpen.Value = false;
        ApplyMicaBackdrop();
        ApplyGlobalHotkeys();
    }

    void SavePreferences()
    {
        if (_preferences is null) return;
        _preferences.Language = Loc.Current;
        _preferences.Theme = ActiveTheme;
        _preferences.IsLight = IsLight.Peek();
        _preferences.BackgroundStyle = BackgroundStyle.Peek();
        _preferences.BackgroundColor = BackgroundColor.Peek();
        _preferences.BackgroundImagePath = BackgroundImagePath.Peek();
        _preferences.GlassOpacity = GlassOpacity.Peek();
        _preferences.GlassBlur = GlassBlur.Peek();
        _preferences.BackgroundDim = BackgroundDim.Peek();
        _preferences.ShowDesktopWidget = ShowDesktopWidget.Peek();
        _preferences.DesktopWidgetX = DesktopWidgetX;
        _preferences.DesktopWidgetY = DesktopWidgetY;
        _preferences.PluginModeEnabled = PluginModeEnabled.Peek();
        _preferences.PluginPetEnabled = PluginPetEnabled.Peek();
        _preferences.PluginThemeTransparencyEnabled = PluginThemeTransparencyEnabled.Peek();
        _preferences.PluginAiAutoAnalyze = PluginAiAutoAnalyze.Peek();
        _preferences.PluginAiEndpoint = PluginAiConfig.Normalize(PluginAiEndpoint.Peek(), null, null).Endpoint;
        _preferences.PluginAiApiKey = PluginAiConfig.Normalize(null, PluginAiApiKey.Peek(), null).ApiKey;
        _preferences.PluginAiModel = PluginAiConfig.Normalize(null, null, PluginAiModel.Peek()).Model;
        _preferences.PluginAiCpuThreshold = PluginAiCpuThreshold.Peek();
        _preferences.PluginAiMemoryThreshold = PluginAiMemoryThreshold.Peek();
        _preferences.PluginAiCooldownSeconds = PluginAiCooldownSeconds.Peek();
        _preferences.PluginPetX = PluginPetX;
        _preferences.PluginPetY = PluginPetY;
        _preferences.PluginPetCustomPath = PluginPetCustomPath.Peek();
        _preferences.PluginThemeBackgroundOpacity = PluginThemeBackgroundOpacity.Peek();
        _preferences.ReduceMotion = ReduceMotion.Peek();
        _preferences.ShowProcessOverview = ShowProcessOverview.Peek();
        _preferences.PerformanceClassic = PerformanceClassic.Peek();
        _preferences.FontScale = FontScale.Peek();
        _preferences.AutoUpdate = UpdateAutoUpdate.Peek();
        _preferences.AllowPrerelease = UpdateAllowPrerelease.Peek();
        _preferences.CloseToTray = CloseToTray.Peek();
        _preferences.StartHidden = StartHidden.Peek();
        _preferences.BackgroundLowPower = BackgroundLowPower.Peek();
        _preferences.FollowSystemAccent = FollowSystemAccent.Peek();
        _preferences.UseMicaBackdrop = UseMicaBackdrop.Peek();
        _preferences.GlobalHotkeyShowHideEnabled = GlobalHotkeyShowHideEnabled.Peek();
        _preferences.GlobalHotkeyQuickOpenEnabled = GlobalHotkeyQuickOpenEnabled.Peek();
        _preferences.GlobalHotkeyShowHide = GlobalHotkeyShowHide.Peek();
        _preferences.GlobalHotkeyQuickOpen = GlobalHotkeyQuickOpen.Peek();
        _preferences.Rules.Clear();
        _preferences.Rules.AddRange(_rules);
        _preferences.Favorites.Clear();
        _preferences.Favorites.AddRange(_favorites);
        _preferences.ColumnLayouts["process"] = TableLayout.Peek().Serialize();
        foreach (var table in _dataTables.Values)
            _preferences.ColumnLayouts[table.Key] = table.Layout.Peek().Serialize();
        _preferences.Save();
        if (!string.IsNullOrEmpty(_preferences.LastSaveError))
        {
            if (!string.Equals(_preferencesSaveError, _preferences.LastSaveError, StringComparison.Ordinal))
            {
                _preferencesSaveError = _preferences.LastSaveError;
                Notify(Loc.F("保存设置失败：{0}", _preferences.LastSaveError), NoticeKind.Error);
            }
        }
        else
        {
            _preferencesSaveError = null;
        }
    }

    public void SetLanguage(AppLanguage language)
    {
        if (Loc.Current == language) return;
        Loc.Set(language);
        SavePreferences();
        ContextMenu.Value = null;
        LayoutVersion.Value = LayoutVersion.Peek() + 1;
        _tray?.RefreshState(Paused.Peek());
        Notify(Loc.F("界面语言已切换为 {0}。", Localizer.LanguageName(language)), NoticeKind.Success);
    }

    public void CycleLanguage()
    {
        var next = Loc.Current switch
        {
            AppLanguage.ZhHans => AppLanguage.English,
            AppLanguage.English => AppLanguage.Korean,
            _ => AppLanguage.ZhHans,
        };
        SetLanguage(next);
    }

    bool _mainWindowInBackground;

    public void SetMainWindowBackground(bool background)
    {
        if (_mainWindowInBackground == background) return;
        _mainWindowInBackground = background;
        UpdateRunningInterval();
    }

    public void SetBackgroundLowPower(bool enabled)
    {
        BackgroundLowPower.Value = enabled;
        UpdateRunningInterval();
        SavePreferences();
    }

    void UpdateRunningInterval()
    {
        lock (_engineGate)
        {
            var previous = Engine.Interval;
            ApplySamplingInterval();
            if (!_running || previous == Engine.Interval) return;
            Engine.Stop();
            Engine.IsPaused = Paused.Peek();
            Engine.ResetProgressClock();
            Engine.Start();
        }
    }

    void ApplySamplingInterval()
    {
        int requested = IntervalMs.Peek();
        int effective = _mainWindowInBackground && !TrayCardVisible.Peek() && BackgroundLowPower.Peek()
            ? Math.Max(5000, requested) : requested;
        Engine.Interval = TimeSpan.FromMilliseconds(effective);
    }

    public void SetStartHidden(bool enabled)
    {
        StartHidden.Value = enabled;
        SavePreferences();
    }

    public void SetStartAtLogin(bool enabled)
    {
        if (_preferences is null || enabled == StartAtLogin.Peek()) return;
        try
        {
            LoginStartup.SetEnabled(enabled);
            StartAtLogin.Value = enabled;
        }
        catch (Exception ex) { Notify(Loc.F("更新登录项失败：{0}", ex.Message), NoticeKind.Error); }
    }

    public void ApplyStartupVisibility()
    {
        if (!StartHidden.Peek() || _tray is null || ShowWindowRequests != 0) return;
        if (HostWindow is not { IsClosed: false } window) return;
        HideMainWindow(window);
    }

    void HideMainWindow(Window window)
    {
        window.Hide();
        if (_tray is not null) MacDock.SetMenuBarOnly(true);
        SetMainWindowBackground(true);
        TrimRenderMemory?.Invoke(true);
        OnMainWindowHidden?.Invoke();
    }

    public void SetCloseToTray(bool enabled)
    {
        if (CloseToTray.Peek() == enabled) return;
        CloseToTray.Value = enabled;
        SavePreferences();
        Notify(enabled ? Loc.T("关闭主窗口时将最小化到系统托盘，采样继续运行。") : Loc.T("关闭主窗口时将直接退出 Awam。"), NoticeKind.Info);
    }

    public static AwamStore CreateDefault(bool demo, bool primeDemoSnapshot = false, bool enablePersistence = false, HistoryJournal? journal = null)
    {
        journal ??= enablePersistence ? new HistoryJournal() : null;
        if (demo)
        {
            var engine = CreateDemoEngine();
            // Demo snapshots are never enqueued to the journal; the journal instance (if any) is retained so switching
            // to live monitoring later can restore disk-backed history.
            return new AwamStore(engine, DemoSnapshotFactory.DemoHardware, primeSnapshot: primeDemoSnapshot, journal: journal);
        }
        // Live startup: never construct the native sampler (PDH counter discovery + prime sample) or collect
        // hardware on the UI thread. Both are deferred to background work; the UI paints an empty/loading state
        // first and publishes the first real snapshot when it is ready.
        var hardwareTask = Task.Run(SystemSamplerFactory.CollectHardware);
        var deferred = SystemSamplerFactory.CreateDeferred(false, () => hardwareTask.GetAwaiter().GetResult());
        if (deferred is DeferredSystemSampler deferredLive) deferredLive.StartWarmup(); // overlap PDH discovery/prime with UI + framework startup
        var nativeEngine = new MonitorEngine(deferred, new HistoryStore(capacity: HistoryStore.DefaultMemoryCapacity));
        var store = new AwamStore(nativeEngine, SystemSamplerFactory.CreatePlaceholderHardware(), primeSnapshot: false, journal: journal);
        store.HardwareReady = false;
        store.BeginHardwareLoad(hardwareTask);
        return store;
    }

    void BeginHardwareLoad(Task<HardwareInfo> hardwareTask)
    {
        int version = ++_hardwareLoadVersion;
        _ = ApplyHardwareWhenReadyAsync(hardwareTask, version);
    }

    async Task ApplyHardwareWhenReadyAsync(Task<HardwareInfo> hardwareTask, int version)
    {
        HardwareInfo hardware;
        try { hardware = await hardwareTask.ConfigureAwait(false); }
        catch { hardware = SystemSamplerFactory.CreatePlaceholderHardware(); }
        void Complete()
        {
            if (_disposed || version != _hardwareLoadVersion) return;
            Volatile.Write(ref _hardware, hardware);
            HardwareReady = true;
            HardwareVersion.Value = HardwareVersion.Peek() + 1;
        }
        var dispatcher = _dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess()) dispatcher.Post(Complete);
        else Complete();
    }

    static MonitorEngine CreateDemoEngine()
    {
        var now = DateTimeOffset.Now;
        var sampler = new DemoSystemSampler(now, initialTick: DemoInitialTick);
        var engine = new MonitorEngine(sampler, new HistoryStore(capacity: HistoryStore.DefaultMemoryCapacity));
        // 24 h overview at 5 s cadence, followed by a dense 64 s tail at 1 s cadence so the 60 s sparklines and
        // performance charts are fully populated the moment demo mode opens.
        const int recentCount = 64;
        const long recentInitialTick = DemoInitialTick - recentCount;
        // Seeder timestamps end at anchor - step. Coarse block ends at now-69s; the dense tail covers
        // now-64s .. now-1s at 1 s cadence, and the first live sample lands at now.
        DemoHistorySeeder.Seed(engine, now.AddSeconds(-64), TimeSpan.FromHours(24).Subtract(TimeSpan.FromSeconds(64)), TimeSpan.FromSeconds(5), initialTick: 0);
        DemoHistorySeeder.Seed(engine, now, TimeSpan.FromSeconds(64), TimeSpan.FromSeconds(1), initialTick: recentInitialTick);
        return engine;
    }

    void OnEngineSnapshot(MonitorSnapshot snapshot)
    {
        if (_disposed) return;
        var dispatcher = _dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            // Never touch the reactive UI graph (or append device history read by the UI) from the sampling
            // thread. Keep only the freshest pending sample so a busy UI never accumulates a backlog.
            Interlocked.Exchange(ref _pendingUiSnapshot, snapshot);
            if (Interlocked.CompareExchange(ref _uiSnapshotQueued, 1, 0) == 0)
            {
                try { dispatcher.Post(DrainPendingUiSnapshots); }
                catch { Interlocked.Exchange(ref _uiSnapshotQueued, 0); }
            }
            return;
        }
        ProcessSnapshot(snapshot);
    }

    void DrainPendingUiSnapshots()
    {
        while (!_disposed)
        {
            var snapshot = Interlocked.Exchange(ref _pendingUiSnapshot, null);
            if (snapshot is not null) ProcessSnapshot(snapshot);
            Interlocked.Exchange(ref _uiSnapshotQueued, 0);
            if (Volatile.Read(ref _pendingUiSnapshot) is null) return;
            if (Interlocked.CompareExchange(ref _uiSnapshotQueued, 1, 0) != 0) return;
        }
    }

    void ProcessSnapshot(MonitorSnapshot snapshot)
    {
        lock (_snapshotGate)
        {
            if (_disposed) return;
            try
            {
                if (snapshot.IsDemo)
                {
                    _demoLeak = BuildDemoLeak(snapshot);
                }
                else
                {
                    _demoLeak = null;
                    _leakTracker.Observe(snapshot);
                }
                DeviceHistory.Append(snapshot);
                // One reactive transaction per sample: the snapshot and any pruned selection notify subscribers once.
                _publishing = snapshot;
                try { Reactive.Batch(_publishSnapshot ??= PublishSnapshot); }
                finally { _publishing = null; }
                if (!snapshot.IsEmpty) Volatile.Write(ref _lastSnapshotTickMs, Environment.TickCount64);
                ApplyProcessRules(snapshot);
                _journal?.Enqueue(snapshot);
                _tray?.Update(snapshot);
                if (!snapshot.IsEmpty) EvaluatePluginThresholds(snapshot, Environment.TickCount64);
            }
            catch (Exception ex)
            {
                // A malformed/extreme sample must never kill the UI callback or sampling loop.
                ErrorLog.Record("sample", "ProcessSnapshot failed: " + ex.Message, ex);
            }
        }
    }

    MonitorSnapshot? _publishing;
    Action? _publishSnapshot; // cached delegate: no per-sample closure allocation

    void PublishSnapshot()
    {
        if (_publishing is not { } snapshot) return;
        Snapshot.Value = snapshot;
        PruneSelection(snapshot);
    }

    static LeakFinding? BuildDemoLeak(MonitorSnapshot snapshot)
    {
        // Demo data is synthetic: simulate one deterministic suspected commit-memory leak so the leak badge,
        // detail explanation and menu can be validated without waiting ten real minutes.
        var teams = snapshot.FindProcess(15420);
        if (teams is not { } p || p.CommitBytes <= 0) return null;
        long baseline = (long)(p.CommitBytes * 0.68);
        return new LeakFinding(LeakKind.Memory, p.Pid, p.CreateTime100ns, p.FriendlyName,
            baseline, p.CommitBytes, p.CommitBytes - baseline, 35 * 60_000L, Simulated: true);
    }

    public LeakFinding? GetLeak(ProcessInfo process)
    {
        if (IsDemo.Peek())
            return _demoLeak is { } simulated && simulated.Matches(process) ? simulated : null;
        return _leakTracker.Find(process);
    }

    public LeakFinding[] LeakFindings => IsDemo.Peek()
        ? (_demoLeak is { } simulated ? [simulated] : [])
        : _leakTracker.Findings;

    /// <summary>Starts background sampling. Call from the root component's OnMount.</summary>
    public void Start()
    {
        lock (_engineGate)
        {
            if (_running || _disposed) return;
            _running = true;
            Engine.IsPaused = Paused.Peek();
            Engine.ResetProgressClock();
            Engine.Start();
            StartSampleWatchdog();
        }
        if (OperatingSystem.IsWindows() && _preferences is not null && UpdateAutoUpdate.Peek())
            _ = CheckForUpdatesAsync(silent: true);
    }

    public void RefreshNow()
    {
        if (_disposed) return;
        _ = Task.Run(() =>
        {
            try
            {
                var snap = Engine.SampleOnce();
                OnEngineSnapshot(snap);
            }
            catch (Exception ex)
            {
                Notify(Loc.F("刷新失败：{0}", ex.Message), NoticeKind.Error);
            }
        });
    }

    void RefreshAfterAction(int[]? waitForPids = null)
    {
        if (_disposed) return;
        // Dedicated background thread (not ThreadPool) so a busy UI/test host cannot starve the post-action
        // snapshot refresh and leave a just-ended process row on screen.
        var thread = new Thread(() =>
        {
            try
            {
                Thread.Sleep(120);
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    if (_disposed) return;
                    var snap = Engine.SampleOnce();
                    OnEngineSnapshot(snap);
                    if (waitForPids is null || waitForPids.Length == 0) break;
                    bool present = false;
                    for (int i = 0; i < waitForPids.Length; i++)
                    {
                        if (snap.FindProcess(waitForPids[i]) is not null)
                        {
                            present = true;
                            break;
                        }
                    }
                    if (!present) break;
                    Thread.Sleep(250);
                }
            }
            catch { }
        })
        {
            IsBackground = true,
            Name = "Awam.RefreshAfterAction",
        };
        thread.Start();
    }

    /// <summary>Test/tuning override for the stall watchdog threshold; null uses the interval-derived default.</summary>
    internal TimeSpan? SampleStallTimeoutOverride
    {
        get
        {
            long ticks = Volatile.Read(ref _sampleStallTimeoutTicks);
            return ticks > 0 ? TimeSpan.FromTicks(ticks) : null;
        }
        set => Volatile.Write(ref _sampleStallTimeoutTicks, value is { } v && v > TimeSpan.Zero ? v.Ticks : 0);
    }

    internal int SampleStallRecoveries => Volatile.Read(ref _sampleStallRecoveries);
    internal MonitorSnapshot? PendingUiSnapshot => Volatile.Read(ref _pendingUiSnapshot);

    void StartSampleWatchdog()
    {
        lock (_watchdogGate)
        {
            if (_disposed || _watchdogThread is { IsAlive: true }) return;
            var stop = new ManualResetEventSlim(false);
            _watchdogStop = stop;
            _watchdogThread = new Thread(WatchdogLoop)
            {
                IsBackground = true,
                Name = "Awam.SampleWatchdog",
                Priority = ThreadPriority.BelowNormal,
            };
            _watchdogThread.Start(stop);
        }
    }

    void StopSampleWatchdog()
    {
        Thread? thread;
        ManualResetEventSlim? stop;
        lock (_watchdogGate)
        {
            thread = _watchdogThread;
            stop = _watchdogStop;
            _watchdogThread = null;
            _watchdogStop = null;
        }
        try { stop?.Set(); } catch { }
        if (thread is not null && thread != Thread.CurrentThread && thread.IsAlive)
        {
            try { thread.Join(1500); } catch { }
        }
        try { stop?.Dispose(); } catch { }
    }

    void WatchdogLoop(object? state)
    {
        var stop = (ManualResetEventSlim)state!;
        while (!stop.IsSet)
        {
            if (stop.Wait(400)) return;
            if (_disposed) return;
            try { CheckSampleStall(); }
            catch (Exception ex) { ErrorLog.Record("sample", "Sample watchdog failed: " + ex.Message, ex); }
        }
    }

    void CheckSampleStall()
    {
        lock (_engineGate)
        {
            if (_disposed || !_running) return;
            var engine = Engine;
            if (Paused.Peek() || engine.IsPaused)
            {
                engine.ResetProgressClock();
                return;
            }
            var timeout = SampleStallTimeoutOverride ??
                TimeSpan.FromMilliseconds(Math.Max(20_000, engine.Interval.TotalMilliseconds * 4 + 5_000));
            long elapsedTicks = Stopwatch.GetTimestamp() - engine.LastProgressTicks;
            if (elapsedTicks < 0)
            {
                engine.ResetProgressClock();
                return;
            }
            if (elapsedTicks < timeout.TotalSeconds * Stopwatch.Frequency) return;
            RecoverStalledEngineLocked(engine, TimeSpan.FromSeconds(elapsedTicks / (double)Stopwatch.Frequency));
        }
    }

    void RecoverStalledEngineLocked(MonitorEngine stalled, TimeSpan elapsed)
    {
        int recovery = Interlocked.Increment(ref _sampleStallRecoveries);
        ErrorLog.Record("sample", string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Sampling stalled for {elapsed.TotalSeconds:0.0}s; rebuilding sampler ({recovery})."));
        stalled.SnapshotProduced -= OnEngineSnapshot;
        try { stalled.Stop(); } catch { }
        // Never Dispose a stalled engine here: its sampler may still be blocked holding its own gate/native
        // buffers. Abandon it, keep shared history, and let the old thread unwind on its own.
        bool demo = stalled.Sampler.IsDemo || IsDemo.Peek();
        MonitorEngine replacement;
        if (demo)
        {
            long nextTick = Math.Min(int.MaxValue, (long)DemoInitialTick + stalled.SampleCount);
            var sampler = new DemoSystemSampler(DateTimeOffset.Now, initialTick: (int)nextTick);
            replacement = new MonitorEngine(sampler, stalled.History, stalled.CoreHistory);
        }
        else
        {
            var sampler = SamplerRecoveryFactory is { } factory ? factory() : SystemSamplerFactory.CreateDeferred(false);
            if (sampler is DeferredSystemSampler deferred) deferred.StartWarmup();
            replacement = new MonitorEngine(sampler, stalled.History, stalled.CoreHistory);
        }
        replacement.Interval = stalled.Interval;
        replacement.IsPaused = Paused.Peek();
        replacement.SnapshotProduced += OnEngineSnapshot;
        Engine = replacement;
        ApplyVendorGpuTelemetryToEngine();
        replacement.ResetProgressClock();
        if (_running) replacement.Start();
    }

    void NotifyProcessAlreadyGone() => Notify(Loc.T("进程已经退出，已从列表移除。"), NoticeKind.Info);

    public void SetPaused(bool paused)
    {
        Paused.Value = paused;
        Engine.IsPaused = paused;
        if (!paused) Engine.ResetProgressClock();
        _tray?.RefreshState(paused);
        Notify(paused ? Loc.T("已暂停采样，界面保留最后一帧数据。") : Loc.T("已恢复采样。"), NoticeKind.Info);
    }

    public void SetInterval(int intervalMs)
    {
        if (Array.IndexOf(IntervalOptions, intervalMs) < 0) return;
        IntervalMs.Value = intervalMs;
        UpdateRunningInterval();
        Engine.ResetProgressClock();
        Notify(Loc.F("采样间隔已设为 {0}。", FormatInterval(intervalMs)), NoticeKind.Info);
    }

    public static string FormatInterval(int ms) => ms < 1000 ? Loc.F("{0} 毫秒", ms) : Loc.F("{0} 秒", ms / 1000);

    public void SwitchDemo(bool demo)
    {
        if (IsDemo.Value == demo || _disposed) return;
        int restoredSamples = 0;
        lock (_engineGate)
        {
            bool wasRunning = _running;
            Engine.Stop();
            Engine.SnapshotProduced -= OnEngineSnapshot;
            _running = false;
            Interlocked.Exchange(ref _pendingUiSnapshot, null);
            _journal?.Flush(); // persist pending real samples before swapping the engine
            _leakTracker.Reset();
            _demoLeak = null;
            ContextMenu.Value = null;
            Engine.Dispose();

            if (demo)
            {
                Engine = CreateDemoEngine();
                ++_hardwareLoadVersion; // invalidate any in-flight live hardware discovery
                Volatile.Write(ref _hardware, DemoSnapshotFactory.DemoHardware);
                HardwareReady = true;
            }
            else
            {
                var hardwareTask = Task.Run(SystemSamplerFactory.CollectHardware);
                var native = SystemSamplerFactory.CreateDeferred(false, () => hardwareTask.GetAwaiter().GetResult());
                if (native is DeferredSystemSampler deferredLive) deferredLive.StartWarmup();
                var liveEngine = new MonitorEngine(native);
                if (_journal is not null && liveEngine.History.Count == 0)
                    _journal.Load(liveEngine.History, DateTimeOffset.Now, HistoryJournal.DefaultMemoryWindow);
                restoredSamples = liveEngine.History.Count;
                Engine = liveEngine;
                ApplyVendorGpuTelemetryToEngine();
                Volatile.Write(ref _hardware, SystemSamplerFactory.CreatePlaceholderHardware());
                HardwareReady = false;
                BeginHardwareLoad(hardwareTask);
            }
            HardwareVersion.Value = HardwareVersion.Peek() + 1;
            ApplySamplingInterval();
            Engine.IsPaused = Paused.Peek();
            Engine.ResetProgressClock();
            Engine.SnapshotProduced += OnEngineSnapshot;
            IsDemo.Value = demo;
            DeviceHistory.Clear();
            if (demo && Engine.History.Count > 0)
                DeviceHistory.SeedDemo(Engine.History.Query(TimeSpan.FromSeconds(60), 60));
            PerformanceSubDevice.Value = null;

            if (demo)
            {
                var demoSnapshot = Engine.SampleOnce();
                _demoLeak = BuildDemoLeak(demoSnapshot);
                Snapshot.Value = demoSnapshot;
            }
            else
            {
                Snapshot.Value = MonitorSnapshot.Empty;
                // First live snapshot is produced asynchronously by the background engine loop once the
                // deferred sampler and hardware discovery finish; never block the UI thread here.
            }
            _selectedPids.Clear();
            _selectionAnchorPid = 0;
            _ruleApplied.Clear();
            SelectedPid.Value = 0;
            ResetDetailInspection();
            SelectionVersion.Value = SelectionVersion.Peek() + 1;
            LayoutVersion.Value = LayoutVersion.Peek() + 1;
            _tray?.Update(Snapshot.Peek());
            if (wasRunning)
            {
                _running = true;
                Engine.ResetProgressClock();
                Engine.Start();
                StartSampleWatchdog();
            }
        }
        Notify(demo
            ? Loc.T("已切换到演示数据源，历史缓冲已载入 24 小时合成样本（演示历史不写入磁盘）。")
            : restoredSamples > 0
                ? Loc.F("已切换到实时系统采样，已从本机历史日志恢复 {0} 个真实样本。", Formatting.Count(restoredSamples))
                : Loc.T("已切换到实时系统采样，历史缓冲从当前时刻开始记录并将在后台分批写入本机日志。"),
            NoticeKind.Info);
    }

    public void SetReduceMotion(bool reduce)
    {
        ReduceMotion.Value = reduce;
        ArcDesign.Apply(this);
        SavePreferences();
    }

    /// <summary>Registers a root UI host so font-scale changes apply immediately to all open windows.</summary>
    public void RegisterHost(UIHost? host)
    {
        if (host is null || _disposed) return;
        HostTypography? existing = null;
        lock (_uiHosts)
        {
            for (int i = _uiHosts.Count - 1; i >= 0; i--)
            {
                if (!_uiHosts[i].Ref.TryGetTarget(out var current) || current is null) _uiHosts.RemoveAt(i);
                else if (ReferenceEquals(current, host)) { existing = _uiHosts[i]; break; }
            }
            if (existing is null)
            {
                existing = new HostTypography(host);
                _uiHosts.Add(existing);
            }
        }
        ApplyFontScaleToHost(host, existing, FontScale.Peek());
    }

    static void ApplyFontScaleToHost(UIHost host, HostTypography entry, double scale)
    {
        try
        {
            if (entry.Sheet is not null)
            {
                host.RemoveStyleSheet(entry.Sheet);
                entry.Sheet = null;
            }
            if (Math.Abs(scale - 1.0) >= 0.005)
            {
                var sheet = AppStyles.StyleSheetFor(scale);
                host.AddStyleSheet(sheet);
                entry.Sheet = sheet;
            }
        }
        catch { }
    }

    void ApplyFontScaleToHosts(double scale)
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.Post(() => ApplyFontScaleToHosts(scale));
            return;
        }
        lock (_uiHosts)
        {
            for (int i = _uiHosts.Count - 1; i >= 0; i--)
            {
                var entry = _uiHosts[i];
                if (!entry.Ref.TryGetTarget(out var host) || host is null)
                {
                    _uiHosts.RemoveAt(i);
                    continue;
                }
                ApplyFontScaleToHost(host, entry, scale);
            }
        }
    }

    public void SetFontScale(double scale)
    {
        if (double.IsNaN(scale) || double.IsInfinity(scale)) return;
        scale = Math.Clamp(Math.Round(scale, 2), 0.85, 1.4);
        if (Math.Abs(FontScale.Peek() - scale) < 0.001) return;
        FontScale.Value = scale;
        ApplyFontScaleToHosts(scale);
        SavePreferences();
    }

    public void ToggleTheme()
    {
        var next = ThemeCatalog.ToggleBrightness(ActiveTheme);
        Reactive.Batch(() =>
        {
            Theme.Value = next;
            IsLight.Value = next.IsLightTheme();
        });
        ArcDesign.Apply(this);
        SavePreferences();
    }

    public void SetTheme(AppTheme theme)
    {
        if (!Enum.IsDefined(theme)) return;
        var active = ActiveTheme;
        if (active == theme) return;
        Reactive.Batch(() =>
        {
            Theme.Value = theme;
            IsLight.Value = theme.IsLightTheme();
        });
        ArcDesign.Apply(this);
        SavePreferences();
    }

    public void CycleTheme()
    {
        var all = ThemeCatalog.AllThemes;
        int index = Array.IndexOf(all, ActiveTheme);
        SetTheme(all[(index + 1) % all.Length]);
    }

    public void SetBackgroundStyle(AppBackgroundStyle style)
    {
        if (!Enum.IsDefined(style)) return;
        BackgroundStyle.Value = style;
        SavePreferences();
    }

    public void SetBackgroundColor(string? color)
    {
        string normalized = ThemeCatalog.TryNormalizeHexColor(color, out var hex) ? hex : string.Empty;
        if (BackgroundColor.Value == normalized) return;
        BackgroundColor.Value = normalized;
        SavePreferences();
    }

    public void SetBackgroundImagePath(string? path)
    {
        string value = (path ?? string.Empty).Trim().Trim('"');
        if (BackgroundImagePath.Value == value) return;
        BackgroundImagePath.Value = value;
        if (value.Length > 0 && BackgroundStyle.Peek() != AppBackgroundStyle.Image)
            BackgroundStyle.Value = AppBackgroundStyle.Image;
        SavePreferences();
    }

    public void SetGlassOpacity(double opacity)
    {
        double value = Math.Round(Math.Clamp(opacity, 0.25, 0.92), 2);
        if (Math.Abs(GlassOpacity.Value - value) < 0.0001) return;
        GlassOpacity.Value = value;
        SavePreferences();
    }

    public void SetGlassBlur(double blur)
    {
        double value = Math.Round(Math.Clamp(blur, 0, 48), 1);
        if (Math.Abs(GlassBlur.Value - value) < 0.0001) return;
        GlassBlur.Value = value;
        SavePreferences();
    }

    public void SetBackgroundDim(double dim)
    {
        double value = Math.Round(Math.Clamp(dim, 0, 0.85), 2);
        if (Math.Abs(BackgroundDim.Value - value) < 0.0001) return;
        BackgroundDim.Value = value;
        SavePreferences();
    }

    public void ResetGlassSettings()
    {
        Reactive.Batch(() =>
        {
            BackgroundStyle.Value = AppBackgroundStyle.Auto;
            BackgroundColor.Value = string.Empty;
            BackgroundImagePath.Value = string.Empty;
            GlassOpacity.Value = 0.58;
            GlassBlur.Value = 22;
            BackgroundDim.Value = 0.12;
        });
        SavePreferences();
    }

    public void SetFollowSystemAccent(bool enabled)
    {
        if (FollowSystemAccent.Peek() == enabled) return;
        if (enabled)
        {
            if (!OperatingSystem.IsWindows())
            {
                Notify(Loc.T("跟随系统强调色仅在 Windows 可用。"), NoticeKind.Error);
                return;
            }
            if (!SystemAppearance.TryGetAccentColor(out _))
            {
                Notify(Loc.T("无法读取 Windows 强调色，已保持主题默认强调色。"), NoticeKind.Error);
                return;
            }
        }
        FollowSystemAccent.Value = enabled;
        SavePreferences();
        Notify(enabled ? Loc.T("已跟随 Windows 个性化强调色。") : Loc.T("已恢复主题默认强调色。"), enabled ? NoticeKind.Success : NoticeKind.Info);
    }

    public void SetUseMicaBackdrop(bool enabled)
    {
        if (UseMicaBackdrop.Peek() == enabled) return;
        if (enabled)
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
            {
                Notify(Loc.T("Mica 背景材质需要 Windows 11 22H2 或更新版本。"), NoticeKind.Error);
                return;
            }
            if (HostWindow is not { } window || !window.Capabilities.HasFlag(WindowCapabilities.SystemBackdrop))
            {
                Notify(Loc.T("当前窗口或图形后端不支持 Mica 背景材质。"), NoticeKind.Error);
                return;
            }
        }
        UseMicaBackdrop.Value = enabled;
        ApplyMicaBackdrop();
        if (UseMicaBackdrop.Peek() != enabled)
        {
            Notify(Loc.T("启用 Mica 背景材质失败。"), NoticeKind.Error);
            return;
        }
        SavePreferences();
        Notify(enabled ? Loc.T("已启用 Mica 背景材质：标题栏、导航与页脚透出系统材质，卡片保持可读。") : Loc.T("已关闭 Mica 背景材质。"), enabled ? NoticeKind.Success : NoticeKind.Info);
    }

    void ApplyMicaBackdrop()
    {
        if (HostWindow is not { IsClosed: false } window) return;
        try
        {
            if (UseMicaBackdrop.Peek())
            {
                if (!window.Capabilities.HasFlag(WindowCapabilities.SystemBackdrop))
                {
                    UseMicaBackdrop.Value = false;
                    return;
                }
                window.Backdrop = WindowBackdrop.Mica;
                if (window.Backdrop != WindowBackdrop.Mica) UseMicaBackdrop.Value = false;
            }
            else if (window.Backdrop != WindowBackdrop.None)
            {
                window.Backdrop = WindowBackdrop.None;
            }
        }
        catch
        {
            if (UseMicaBackdrop.Peek()) UseMicaBackdrop.Value = false;
        }
    }

    /// <summary>Applies the configured Windows show/hide and double-tap quick-open shortcuts. Returns false on registration failure.</summary>
    public bool ApplyGlobalHotkeys()
    {
        if (_disposed) return true;
        if (!OperatingSystem.IsWindows() || !_platformAttached) return true;
        bool ok = true;
        if (_tray?.Surface is IConfigurableHotkeySurface configurable)
        {
            if (GlobalHotkeyShowHideEnabled.Peek() &&
                HotkeyChordParser.TryParse(GlobalHotkeyShowHide.Peek(), out var show))
            {
                ok &= configurable.ConfigureHotkey(show.Modifiers, show.VirtualKey);
            }
            else
            {
                configurable.ConfigureHotkey(0, 0);
            }
        }

        HotkeyChord quick = default;
        bool quickEnabled = GlobalHotkeyQuickOpenEnabled.Peek() &&
            HotkeyChordParser.TryParse(GlobalHotkeyQuickOpen.Peek(), out quick);
        if (!quickEnabled)
        {
            _globalShortcut?.Dispose();
            _globalShortcut = null;
        }
        else if (_globalShortcut is null || _globalShortcut.Modifiers != quick.Modifiers || _globalShortcut.VirtualKey != quick.VirtualKey)
        {
            try
            {
                _globalShortcut?.Dispose();
                _globalShortcut = null;
                _globalShortcut = new GlobalKeyboardShortcut(() =>
                {
                    var dispatcher = _dispatcher;
                    if (dispatcher is not null && !dispatcher.CheckAccess()) dispatcher.Post(() => ShowMainWindow());
                    else ShowMainWindow();
                }, quick.Modifiers, quick.VirtualKey);
                if (!_globalShortcut.IsInstalled) ok = false;
            }
            catch
            {
                _globalShortcut?.Dispose();
                _globalShortcut = null;
                ok = false;
            }
        }
        return ok;
    }

    public bool ApplyGlobalHotkeyShowHide()
    {
        if (!HotkeyChordParser.TryParse(GlobalHotkeyShowHideDraft.Peek(), out var chord))
        {
            Notify(Loc.T("热键格式无效：示例 Ctrl+Alt+Esc 或 Ctrl+Shift+F12。"), NoticeKind.Error);
            return false;
        }
        if (!OperatingSystem.IsWindows())
        {
            Notify(Loc.T("自定义全局热键仅在 Windows 可用。"), NoticeKind.Error);
            return false;
        }
        string oldChord = GlobalHotkeyShowHide.Peek();
        string oldDraft = GlobalHotkeyShowHideDraft.Peek();
        bool oldEnabled = GlobalHotkeyShowHideEnabled.Peek();
        Reactive.Batch(() =>
        {
            GlobalHotkeyShowHide.Value = chord.Display;
            GlobalHotkeyShowHideDraft.Value = chord.Display;
        });
        if (!ApplyGlobalHotkeys())
        {
            Reactive.Batch(() =>
            {
                GlobalHotkeyShowHide.Value = oldChord;
                GlobalHotkeyShowHideDraft.Value = oldDraft;
                GlobalHotkeyShowHideEnabled.Value = oldEnabled;
            });
            ApplyGlobalHotkeys();
            Notify(Loc.T("全局显示/隐藏热键注册失败，可能已被其他程序占用。"), NoticeKind.Error);
            return false;
        }
        SavePreferences();
        Notify(Loc.F("全局显示/隐藏热键已设为 {0}。", chord.Display), NoticeKind.Success);
        return true;
    }

    public bool ApplyGlobalHotkeyQuickOpen()
    {
        if (!HotkeyChordParser.TryParse(GlobalHotkeyQuickOpenDraft.Peek(), out var chord))
        {
            Notify(Loc.T("热键格式无效：示例 Shift+Space 或 Ctrl+Alt+Space。"), NoticeKind.Error);
            return false;
        }
        if (!OperatingSystem.IsWindows())
        {
            Notify(Loc.T("自定义全局热键仅在 Windows 可用。"), NoticeKind.Error);
            return false;
        }
        string oldChord = GlobalHotkeyQuickOpen.Peek();
        string oldDraft = GlobalHotkeyQuickOpenDraft.Peek();
        bool oldEnabled = GlobalHotkeyQuickOpenEnabled.Peek();
        Reactive.Batch(() =>
        {
            GlobalHotkeyQuickOpen.Value = chord.Display;
            GlobalHotkeyQuickOpenDraft.Value = chord.Display;
        });
        if (!ApplyGlobalHotkeys())
        {
            Reactive.Batch(() =>
            {
                GlobalHotkeyQuickOpen.Value = oldChord;
                GlobalHotkeyQuickOpenDraft.Value = oldDraft;
                GlobalHotkeyQuickOpenEnabled.Value = oldEnabled;
            });
            ApplyGlobalHotkeys();
            Notify(Loc.T("双击全局热键注册失败，可能被系统或其他程序占用。"), NoticeKind.Error);
            return false;
        }
        SavePreferences();
        Notify(Loc.F("双击快速呼出热键已设为 {0}（连按两次）。", chord.Display), NoticeKind.Success);
        return true;
    }

    public void ToggleGlobalHotkeyShowHide()
    {
        if (!OperatingSystem.IsWindows())
        {
            Notify(Loc.T("自定义全局热键仅在 Windows 可用。"), NoticeKind.Error);
            return;
        }
        bool next = !GlobalHotkeyShowHideEnabled.Peek();
        GlobalHotkeyShowHideEnabled.Value = next;
        if (!ApplyGlobalHotkeys())
        {
            GlobalHotkeyShowHideEnabled.Value = !next;
            ApplyGlobalHotkeys();
            Notify(Loc.T("全局显示/隐藏热键注册失败，可能已被其他程序占用。"), NoticeKind.Error);
            return;
        }
        SavePreferences();
        Notify(next ? Loc.F("已启用全局显示/隐藏热键 {0}。", GlobalHotkeyShowHide.Peek()) : Loc.T("已停用全局显示/隐藏热键。"), next ? NoticeKind.Success : NoticeKind.Info);
    }

    public void ToggleGlobalHotkeyQuickOpen()
    {
        if (!OperatingSystem.IsWindows())
        {
            Notify(Loc.T("自定义全局热键仅在 Windows 可用。"), NoticeKind.Error);
            return;
        }
        bool next = !GlobalHotkeyQuickOpenEnabled.Peek();
        GlobalHotkeyQuickOpenEnabled.Value = next;
        if (!ApplyGlobalHotkeys())
        {
            GlobalHotkeyQuickOpenEnabled.Value = !next;
            ApplyGlobalHotkeys();
            Notify(Loc.T("双击全局热键注册失败，可能被系统或其他程序占用。"), NoticeKind.Error);
            return;
        }
        SavePreferences();
        Notify(next ? Loc.F("已启用双击快速呼出热键 {0}。", GlobalHotkeyQuickOpen.Peek()) : Loc.T("已停用双击快速呼出热键。"), next ? NoticeKind.Success : NoticeKind.Info);
    }

    // ---- Optional always-on desktop widget (reuses the compact trend card) --------------------------------
    public void SetShowDesktopWidget(bool enabled)
    {
        if (ShowDesktopWidget.Peek() == enabled) return;
        ShowDesktopWidget.Value = enabled;
        SavePreferences();
        _desktopWidgetHost?.ApplyVisibility();
        Notify(enabled ? Loc.T("已开启桌面常驻卡片，默认位于屏幕右上角，可按住卡片拖动位置。") : Loc.T("已关闭桌面常驻卡片。"),
            enabled ? NoticeKind.Success : NoticeKind.Info);
    }

    public void SaveDesktopWidgetPosition(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) return;
        if (Math.Abs(DesktopWidgetX - x) < 0.5 && Math.Abs(DesktopWidgetY - y) < 0.5) return;
        DesktopWidgetX = x;
        DesktopWidgetY = y;
        SavePreferences();
    }

    public void ResetDesktopWidgetPosition()
    {
        DesktopWidgetX = double.NaN;
        DesktopWidgetY = double.NaN;
        SavePreferences();
        _desktopWidgetHost?.ResetPosition();
        Notify(Loc.T("桌面常驻卡片已回到屏幕右上角。"), NoticeKind.Success);
    }

    // ---- Plugin mode (route exploration) ------------------------------------------------------------------
    public bool PluginAutoAnalysisConfigured
    {
        get
        {
            var config = PluginAiConfig.Normalize(PluginAiEndpoint.Peek(), PluginAiApiKey.Peek(), PluginAiModel.Peek());
            return config.TryValidate(out _);
        }
    }

    /// <summary>Asks for confirmation (warning about possible performance overhead) before enabling plugin mode.</summary>
    public void RequestPluginMode(bool enabled)
    {
        if (_disposed) return;
        if (!enabled)
        {
            SetPluginModeEnabled(false);
            return;
        }
        if (PluginModeEnabled.Peek()) return;
        RequestConfirm(
            Loc.T("启用配件模式"),
            Loc.T("配件模式用于路线探索：启用后桌面宠物窗口、后台 AI 网络请求以及自定义透明背景层可能带来额外性能损耗。是否仍要启用？"),
            Loc.T("仍然启用"),
            false,
            () => { SetPluginModeEnabled(true); return Task.CompletedTask; });
    }

    public void SetPluginModeEnabled(bool enabled)
    {
        if (_disposed || PluginModeEnabled.Peek() == enabled) return;
        PluginModeEnabled.Value = enabled;
        if (enabled && PluginPetEnabled.Peek())
            ShowPluginPetSpeech(Loc.T("主人好～我会在桌面自由游动，点我就能打开主页面，点气泡查看分析报告哦～"), 5200);
        SavePreferences();
        UpdatePluginRuntimeState();
        Notify(enabled
            ? Loc.T("配件模式已启用：如出现卡顿或额外资源占用，可随时关闭配件模式。")
            : Loc.T("配件模式已关闭，所有配件已暂停。"), NoticeKind.Info);
    }

    public void SetPluginPetEnabled(bool enabled)
    {
        if (_disposed) return;
        if (!PluginModeEnabled.Peek() && enabled)
        {
            Notify(Loc.T("请先启用配件模式，再启用看板娘桌宠。"), NoticeKind.Info);
            return;
        }
        if (PluginPetEnabled.Peek() == enabled) return;
        if (enabled) PluginPetSessionDismissed.Value = false;
        PluginPetEnabled.Value = enabled;
        if (enabled)
        {
            ShowPluginPetSpeech(Loc.T("主人好～我会在桌面自由游动，点我就能打开主页面，点气泡查看分析报告哦～"), 5200);
            PluginAiStatus.Value = PluginAutoAnalysisConfigured ? null : Loc.T("AI 配置尚未填写完整，可点击气泡打开配件页完成配置。");
        }
        else
        {
            PluginPetSpeech.Value = null;
            HidePluginPetBubble();
            PluginAnalysisOpen.Value = false;
            PluginPetUnread.Value = false;
            PluginPetMenuOpen.Value = false;
            ClearPluginPetReaction();
            PluginPetPlaying.Value = false;
        }
        SavePreferences();
        UpdatePluginRuntimeState();
        Notify(enabled
            ? Loc.T("看板娘桌宠已上线，默认位于屏幕右下角，可拖动调整位置。")
            : Loc.T("看板娘桌宠已隐藏。"), enabled ? NoticeKind.Success : NoticeKind.Info);
    }

    public void SetPluginAiAutoAnalyze(bool enabled)
    {
        if (_disposed || PluginAiAutoAnalyze.Peek() == enabled) return;
        PluginAiAutoAnalyze.Value = enabled;
        _pluginThresholdMonitor.Reset();
        SavePreferences();
        PluginAiStatus.Value = enabled ? Loc.T("自动分析已开启：性能指标超过阈值时会后台静默分析。") : Loc.T("自动分析已暂停，仍可手动点击“立即分析”。");
    }

    public bool SavePluginAiConfig(string? endpoint, string? apiKey, string? model)
    {
        var config = PluginAiConfig.Normalize(endpoint, apiKey, model);
        if (!config.TryValidate(out string? error))
        {
            string message = Loc.F("AI 配置无效：{0}", error ?? Loc.T("请检查配置"));
            PluginAiStatus.Value = message;
            Notify(message, NoticeKind.Error);
            return false;
        }
        PluginAiEndpoint.Value = config.Endpoint;
        PluginAiApiKey.Value = config.ApiKey;
        PluginAiModel.Value = config.Model;
        string savedMessage = Loc.T("AI 配置已保存：性能指标超过阈值时将后台静默分析并通知主人。");
        PluginAiStatus.Value = savedMessage;
        SavePreferences();
        Notify(savedMessage, NoticeKind.Success);
        return true;
    }

    public void SetPluginAiCpuThreshold(double percent)
    {
        double value = Math.Round(Math.Clamp(percent, 30, 99), 1);
        if (Math.Abs(PluginAiCpuThreshold.Peek() - value) < 0.0001) return;
        PluginAiCpuThreshold.Value = value;
        _pluginThresholdMonitor.Reset();
        SavePreferences();
    }

    public void SetPluginAiMemoryThreshold(double percent)
    {
        double value = Math.Round(Math.Clamp(percent, 30, 99), 1);
        if (Math.Abs(PluginAiMemoryThreshold.Peek() - value) < 0.0001) return;
        PluginAiMemoryThreshold.Value = value;
        _pluginThresholdMonitor.Reset();
        SavePreferences();
    }

    public void SetPluginAiCooldownSeconds(int seconds)
    {
        int value = Math.Clamp(seconds, 10, 600);
        if (PluginAiCooldownSeconds.Peek() == value) return;
        PluginAiCooldownSeconds.Value = value;
        SavePreferences();
    }

    public void ManualPluginAnalysis()
    {
        if (_disposed) return;
        if (!IsPluginPetActive)
        {
            Notify(Loc.T("请先启用配件模式和看板娘桌宠，再让看板娘分析。"), NoticeKind.Info);
            return;
        }
        StartPluginAnalysis(null, automatic: false);
    }

    internal bool EvaluatePluginThresholds(MonitorSnapshot snapshot, long nowMs)
    {
        if (_disposed || snapshot.IsEmpty || !IsPluginPetActive || !PluginAiAutoAnalyze.Peek()) return false;
        var trigger = _pluginThresholdMonitor.Observe(snapshot.CpuPercent, snapshot.MemoryPercent,
            PluginAiCpuThreshold.Peek(), PluginAiMemoryThreshold.Peek(), nowMs, PluginAiCooldownSeconds.Peek());
        if (trigger is null) return false;
        var dispatcher = _dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
            dispatcher.Post(() => StartPluginAnalysis(trigger, automatic: true));
        else
            StartPluginAnalysis(trigger, automatic: true);
        return true;
    }

    void StartPluginAnalysis(PerformanceTrigger? trigger, bool automatic)
    {
        if (_disposed) return;
        if (!IsPluginPetActive)
        {
            if (!automatic) Notify(Loc.T("请先启用配件模式和看板娘桌宠，再让看板娘分析。"), NoticeKind.Info);
            return;
        }
        if (Interlocked.Exchange(ref _pluginAnalyzingFlag, 1) == 1)
        {
            if (!automatic) Notify(Loc.T("看板娘正在分析中，请稍候。"), NoticeKind.Info);
            return;
        }
        var config = PluginAiConfig.Normalize(PluginAiEndpoint.Peek(), PluginAiApiKey.Peek(), PluginAiModel.Peek());
        if (!config.TryValidate(out string? validationError))
        {
            Interlocked.Exchange(ref _pluginAnalyzingFlag, 0);
            string message = Loc.F("AI 配置不可用：{0}", validationError ?? Loc.T("请检查配置"));
            PluginAiStatus.Value = message;
            if (IsPluginPetActive) ShowPluginPetSpeech(Loc.T("请先点击气泡，在配件页填写 AI 配置哦～"), 6000);
            if (!automatic) Notify(message, NoticeKind.Error);
            return;
        }
        var snapshot = Snapshot.Peek();
        if (snapshot.IsEmpty)
        {
            Interlocked.Exchange(ref _pluginAnalyzingFlag, 0);
            if (!automatic) Notify(Loc.T("当前还没有可分析的性能快照，请稍候再试。"), NoticeKind.Info);
            return;
        }
        int generation = Interlocked.Increment(ref _pluginRunVersion);
        PluginAnalysisBusy.Value = true;
        PluginAiStatus.Value = trigger is null
            ? Loc.T("正在后台分析当前性能快照…")
            : Loc.F("指标已超过阈值（{0}），正在后台静默分析…", PluginAiText.DescribeTrigger(trigger));
        if (IsPluginPetActive) ShowPluginPetSpeech(Loc.T("让我悄悄看一眼性能数据…"), 5000);
        _ = RunPluginAnalysisAsync(generation, config, snapshot, trigger, automatic);
    }

    async Task RunPluginAnalysisAsync(int generation, PluginAiConfig config, MonitorSnapshot snapshot, PerformanceTrigger? trigger, bool automatic)
    {
        PluginAiResponse result;
        try
        {
            var runner = PluginAnalysisRunner;
            result = runner is not null
                ? await runner(config, snapshot, trigger).ConfigureAwait(false)
                : await PluginAiClient.AnalyzeAsync(config, snapshot, trigger, Loc.Current).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            result = PluginAiResponse.Fail(ex.Message, config.Model);
        }
        void Finish()
        {
            if (_disposed || generation != Volatile.Read(ref _pluginRunVersion)) return;
            Interlocked.Exchange(ref _pluginAnalyzingFlag, 0);
            PluginAnalysisBusy.Value = false;
            if (result.Success)
            {
                string content = result.Content.Trim();
                var record = new PluginAnalysisRecord(
                    content,
                    trigger is null ? Loc.T("手动分析") : PluginAiText.DescribeTrigger(trigger),
                    config.Model,
                    DateTimeOffset.Now,
                    automatic);
                PluginLatestAnalysis.Value = record;
                PluginPetUnread.Value = true;
                PluginAnalysisOpen.Value = false;
                string preview = PluginAiText.Shorten(content, 72);
                ShowPluginPetSpeech(Loc.F("主人，{0}", preview), 6500);
                PluginAiStatus.Value = Loc.F("分析完成 · {0}", record.Timestamp.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
                Notify(Loc.F("看板娘发来分析结果：{0}", preview), NoticeKind.Success);
            }
            else
            {
                string error = result.Error ?? Loc.T("未知错误");
                PluginAiStatus.Value = Loc.F("分析失败：{0}", error);
                if (IsPluginPetActive) ShowPluginPetSpeech(Loc.F("分析没成功：{0}", PluginAiText.Shorten(error, 56)), 5200);
                if (!automatic) Notify(Loc.F("AI 分析失败：{0}", error), NoticeKind.Error);
            }
            PluginVersion.Value = PluginVersion.Peek() + 1;
        }
        var dispatcher = _dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess()) dispatcher.Post(Finish);
        else Finish();
    }

    public void OpenPluginAnalysis()
    {
        if (_disposed) return;
        HidePluginPetBubble();
        if (PluginPetUnread.Peek()) PluginPetUnread.Value = false;
        if (PluginLatestAnalysis.Peek() is null)
        {
            PluginAnalysisOpen.Value = false;
            Page.Value = AwamPage.Plugins;
            ShowMainWindow();
            return;
        }
        PluginAnalysisOpen.Value = true;
        ShowMainWindow();
    }

    public void ClosePluginAnalysis()
    {
        if (!PluginAnalysisOpen.Peek()) return;
        PluginAnalysisOpen.Value = false;
    }

    public void InteractWithPet()
    {
        if (_disposed) return;
        HidePluginPetBubble();
        if (PluginLatestAnalysis.Peek() is not null)
        {
            OpenPluginAnalysis();
            return;
        }
        PluginAnalysisOpen.Value = false;
        Page.Value = AwamPage.Plugins;
        ShowMainWindow();
    }

    /// <summary>Updates the pet speech bubble text and starts its auto-hide countdown.</summary>
    public void ShowPluginPetSpeech(string? text, int autoHideMs = 5200)
    {
        if (_disposed) return;
        PluginPetSpeech.Value = text;
        PluginPetBubbleVisible.Value = true;
        SchedulePluginPetBubbleHide(autoHideMs);
    }

    void SchedulePluginPetBubbleHide(int autoHideMs)
    {
        int version = Interlocked.Increment(ref _pluginPetBubbleVersion);
        _pluginPetBubbleTimer?.Dispose();
        _pluginPetBubbleTimer = null;
        var dispatcher = _dispatcher;
        if (autoHideMs <= 0 || dispatcher is null) return;
        _pluginPetBubbleTimer = new Timer(_ =>
        {
            if (_disposed || version != Volatile.Read(ref _pluginPetBubbleVersion)) return;
            void Hide()
            {
                if (!_disposed && version == Volatile.Read(ref _pluginPetBubbleVersion))
                    PluginPetBubbleVisible.Value = false;
            }
            if (dispatcher.CheckAccess()) Hide();
            else dispatcher.Post(Hide);
        }, null, autoHideMs, Timeout.Infinite);
    }

    /// <summary>Immediately hides the speech bubble while keeping the latest text for hover reminders.</summary>
    public void HidePluginPetBubble()
    {
        Interlocked.Increment(ref _pluginPetBubbleVersion);
        _pluginPetBubbleTimer?.Dispose();
        _pluginPetBubbleTimer = null;
        if (PluginPetBubbleVisible.Peek()) PluginPetBubbleVisible.Value = false;
    }

    /// <summary>Hovering the pet temporarily reveals its latest speech bubble / report hint.</summary>
    public void SetPluginPetHovered(bool hovered)
    {
        if (_disposed || _pluginPetHovered == hovered) return;
        _pluginPetHovered = hovered;
        if (hovered && IsPluginPetActive && !PluginPetBubbleVisible.Peek() && !PluginPetUnread.Peek())
            ShowPluginPetSpeech(PluginPetSpeech.Peek() ?? Loc.T("主人好～我会在桌面自由游动，点我就能打开主页面，点气泡查看分析报告哦～"), 3200);
    }

    /// <summary>Dragging state shown by the pet view so the "suspended" animation plays while the user carries it.</summary>
    public void SetPluginPetDragging(bool dragging)
    {
        if (_disposed) return;
        if (PluginPetDragging.Peek() != dragging) PluginPetDragging.Value = dragging;
    }

    /// <summary>Cursor proximity reaction: -1 leans left, +1 leans right, 0 stays centered.</summary>
    public void SetPluginPetLean(int lean)
    {
        if (_disposed) return;
        int value = Math.Clamp(lean, -1, 1);
        if (PluginPetLean.Peek() != value) PluginPetLean.Value = value;
    }

    /// <summary>Roaming pose pushed by the desktop pet host only when the three-view sprite, mood or playfulness changes.</summary>
    public void SetPluginPetMotion(PluginPetViewKind pose, bool playing, PluginPetMood mood = PluginPetMood.Idle)
    {
        if (_disposed) return;
        if (PluginPetPose.Peek() != pose) PluginPetPose.Value = pose;
        if (PluginPetMoodState.Peek() != mood) PluginPetMoodState.Value = mood;
        if (PluginPetPlaying.Peek() != playing) PluginPetPlaying.Value = playing;
    }

    public void OpenPluginPetMenu()
    {
        if (_disposed || !IsPluginPetActive) return;
        PluginPetMenuOpen.Value = true;
    }

    public void ClosePluginPetMenu()
    {
        if (PluginPetMenuOpen.Peek()) PluginPetMenuOpen.Value = false;
    }

    public void OpenMainFromPetMenu()
    {
        ClosePluginPetMenu();
        Navigate(AwamPage.Processes);
        ShowMainWindow();
    }

    public void OpenPluginSettingsFromPetMenu()
    {
        ClosePluginPetMenu();
        Navigate(AwamPage.Plugins);
        ShowMainWindow();
    }

    /// <summary>Right-click "exit this session": hides the pet until reopened from the Plugins page or app restart.</summary>
    public void DismissPluginPetForSession()
    {
        if (_disposed) return;
        PluginPetMenuOpen.Value = false;
        if (!IsPluginPetActive) return;
        PluginPetSessionDismissed.Value = true;
        UpdatePluginRuntimeState();
        Notify(Loc.T("桌宠已在本次运行中退出；可在「配件与扩展」中重新打开。"), NoticeKind.Info);
    }

    /// <summary>Right-click "close pet": disables the pet plugin; the Plugins page can reopen it.</summary>
    public void ClosePluginPetFromMenu()
    {
        if (_disposed) return;
        PluginPetMenuOpen.Value = false;
        if (!PluginPetEnabled.Peek()) return;
        SetPluginPetEnabled(false);
    }

    /// <summary>Reopens the desktop pet from the Plugins page after session exit or closing.</summary>
    public void ReopenPluginPet()
    {
        if (_disposed) return;
        if (!PluginModeEnabled.Peek())
        {
            Notify(Loc.T("请先启用配件模式，再重新打开桌宠。"), NoticeKind.Info);
            return;
        }
        bool changed = false;
        if (PluginPetSessionDismissed.Peek())
        {
            PluginPetSessionDismissed.Value = false;
            changed = true;
        }
        if (!PluginPetEnabled.Peek())
        {
            PluginPetEnabled.Value = true;
            changed = true;
            SavePreferences();
        }
        if (!changed)
        {
            ClosePluginPetMenu();
            return;
        }
        ShowPluginPetSpeech(Loc.T("主人好～我又回来啦！"), 5200);
        PluginPetMenuOpen.Value = false;
        UpdatePluginRuntimeState();
        Notify(Loc.T("桌宠已重新打开。"), NoticeKind.Success);
    }

    /// <summary>Playful wandering line shown only when no unread AI report or analysis is in progress.</summary>
    public void OnPluginPetAntic()
    {
        if (_disposed || !IsPluginPetActive || PluginAnalysisBusy.Peek() || PluginPetUnread.Peek() || PluginAnalysisOpen.Peek())
            return;
        string[] lines =
        [
            Loc.T("咕噜咕噜～游来游去好开心！"),
            Loc.T("噗噜噗噜～抓个泡泡玩！"),
            Loc.T("摆摆尾巴～巡视一下桌面！"),
            Loc.T("咕嘟！主人要记得休息哦～"),
        ];
        int index = Math.Abs(Interlocked.Increment(ref _pluginPetAnticIndex)) % lines.Length;
        ShowPluginPetSpeech(lines[index], 4200);
    }

    /// <summary>Clicking the big fat fish reacts with bubbles/happy face and opens the main Process page.</summary>
    public void PokePluginPet()
    {
        if (_disposed || !IsPluginPetActive) return;
        PluginPetMenuOpen.Value = false;
        string[] lines =
        [
            Loc.T("咕噜咕噜～主人点到我啦！"),
            Loc.T("噗噜噗噜～这就打开主页面！"),
            Loc.T("咕嘟！大肥鱼来陪你啦～"),
            Loc.T("扑通！一起看系统状态吧～"),
        ];
        int index = Math.Abs(Interlocked.Increment(ref _pluginPetReactionIndex)) % lines.Length;
        ShowPluginPetSpeech(lines[index], 4200);
        PluginPetReaction.Value = "poke";
        int version = Interlocked.Increment(ref _pluginPetReactionVersion);
        _pluginPetReactionTimer?.Dispose();
        _pluginPetReactionTimer = new Timer(_ =>
        {
            if (version != Volatile.Read(ref _pluginPetReactionVersion) || _disposed) return;
            void Clear()
            {
                if (!_disposed && version == Volatile.Read(ref _pluginPetReactionVersion))
                    PluginPetReaction.Value = null;
            }
            var dispatcher = _dispatcher;
            if (dispatcher is not null)
            {
                if (dispatcher.CheckAccess()) Clear();
                else dispatcher.Post(Clear);
            }
        }, null, 2200, Timeout.Infinite);
        Navigate(AwamPage.Processes);
        ShowMainWindow();
    }

    public void ClearPluginPetReaction()
    {
        Interlocked.Increment(ref _pluginPetReactionVersion);
        _pluginPetReactionTimer?.Dispose();
        _pluginPetReactionTimer = null;
        if (PluginPetReaction.Peek() is not null) PluginPetReaction.Value = null;
    }

    public void SetPluginThemeTransparencyEnabled(bool enabled)
    {
        if (_disposed) return;
        if (!PluginModeEnabled.Peek() && enabled)
        {
            Notify(Loc.T("请先启用配件模式，再启用自定义主题背景透明度。"), NoticeKind.Info);
            return;
        }
        if (PluginThemeTransparencyEnabled.Peek() == enabled) return;
        PluginThemeTransparencyEnabled.Value = enabled;
        SavePreferences();
        UpdatePluginRuntimeState();
        Notify(enabled
            ? Loc.T("已启用自定义主题背景透明度：经典与玻璃主题都会显示可调透明度的背景层。")
            : Loc.T("已关闭自定义主题背景透明度，恢复主题默认背景。"), NoticeKind.Info);
    }

    public void SetPluginThemeBackgroundOpacity(double opacity)
    {
        double value = Math.Round(Math.Clamp(opacity, 0.05, 1.0), 2);
        if (Math.Abs(PluginThemeBackgroundOpacity.Peek() - value) < 0.0001) return;
        PluginThemeBackgroundOpacity.Value = value;
        SavePreferences();
    }

    public void SavePluginPetPosition(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) return;
        if (Math.Abs(PluginPetX - x) < 0.5 && Math.Abs(PluginPetY - y) < 0.5) return;
        PluginPetX = x;
        PluginPetY = y;
        SavePreferences();
    }

    public void ResetPluginPetPosition()
    {
        PluginPetX = double.NaN;
        PluginPetY = double.NaN;
        SavePreferences();
        _pluginPetHost?.ResetPosition();
        Notify(Loc.T("看板娘桌宠已回到屏幕右下角默认位置。"), NoticeKind.Success);
    }

    /// <summary>Imports a custom pet appearance file (plus optional per-state sibling clips) into local app data.</summary>
    public bool ImportPluginPetCustom(string sourcePath)
    {
        if (_disposed) return false;
        if (!PluginPetCustomPets.TryImport(sourcePath, out string directory, out string error))
        {
            Notify(Loc.F("导入自定义桌宠形象失败：{0}", error), NoticeKind.Error);
            return false;
        }
        PluginPetCustomPath.Value = directory;
        SavePreferences();
        UpdatePluginRuntimeState();
        Notify(Loc.F("已导入自定义桌宠形象：{0}", PluginPetCustomPets.DisplayName(directory) ?? Loc.T("自定义形象")), NoticeKind.Success);
        return true;
    }

    /// <summary>Removes the imported custom appearance and restores the embedded default animations.</summary>
    public void ClearPluginPetCustom()
    {
        if (_disposed) return;
        if (string.IsNullOrWhiteSpace(PluginPetCustomPath.Peek())) return;
        PluginPetCustomPets.DeleteSaved(PluginPetCustomPath.Peek());
        PluginPetCustomPath.Value = string.Empty;
        SavePreferences();
        UpdatePluginRuntimeState();
        Notify(Loc.T("已恢复默认桌宠形象。"), NoticeKind.Info);
    }

    void UpdatePluginRuntimeState()
    {
        if (_disposed) return;
        if (!IsPluginPetActive)
        {
            Interlocked.Increment(ref _pluginRunVersion);
            Interlocked.Exchange(ref _pluginAnalyzingFlag, 0);
            if (PluginAnalysisBusy.Peek()) PluginAnalysisBusy.Value = false;
            PluginAnalysisOpen.Value = false;
            ClearPluginPetReaction();
            if (PluginPetPlaying.Peek()) PluginPetPlaying.Value = false;
            if (PluginPetPose.Peek() != PluginPetViewKind.Front) PluginPetPose.Value = PluginPetViewKind.Front;
            if (PluginPetMoodState.Peek() != PluginPetMood.Idle) PluginPetMoodState.Value = PluginPetMood.Idle;
            if (PluginPetLean.Peek() != 0) PluginPetLean.Value = 0;
            if (PluginPetDragging.Peek()) PluginPetDragging.Value = false;
            if (PluginPetMenuOpen.Peek()) PluginPetMenuOpen.Value = false;
            _pluginPetHovered = false;
            HidePluginPetBubble();
            if (!PluginPetEnabled.Peek()) PluginPetUnread.Value = false;
        }
        PluginVersion.Value = PluginVersion.Peek() + 1;
        _pluginPetHost?.ApplyVisibility();
    }

    public void Navigate(AwamPage page)
    {
        var previous = Page.Peek();
        Reactive.Batch(() =>
        {
            CloseMenu();
            ServiceContextMenu.Value = null;
            ServiceRecoveryMenuOpen.Value = false;
            StartupContextMenu.Value = null;
            ConnectionContextMenu.Value = null;
            Page.Value = page;
        });
        // Leaving a chart-heavy page releases its retained layers / cached textures (AwAUI perf guide §8).
        if (previous != page && previous is AwamPage.Performance or AwamPage.History)
            TrimRenderMemory?.Invoke(false);
        EnableVendorGpuTelemetryIfNeeded();
    }

    /// <summary>Opens the Files page for the first dropped file/folder and requests a Restart Manager scan.</summary>
    public void AcceptDroppedPaths(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        string first = paths[0];
        if (string.IsNullOrWhiteSpace(first)) return;
        Reactive.Batch(() =>
        {
            CloseMenu();
            ServiceContextMenu.Value = null;
            ServiceRecoveryMenuOpen.Value = false;
            StartupContextMenu.Value = null;
            ConnectionContextMenu.Value = null;
            Page.Value = AwamPage.Files;
            DroppedFilePath.Value = first;
        });
        if (paths.Count > 1)
            Notify(Loc.F("一次拖入 {0} 项，已分析第一个路径：{1}", paths.Count, first), NoticeKind.Info);
    }

    public void OpenRunTaskDialog()
    {
        if (RunTaskBusy.Peek()) return;
        Reactive.Batch(() =>
        {
            CloseMenu();
            ContextMenu.Value = null;
            ServiceContextMenu.Value = null;
            StartupContextMenu.Value = null;
            ConnectionContextMenu.Value = null;
            RunTaskOpen.Value = true;
        });
    }

    public void CloseRunTaskDialog()
    {
        if (RunTaskBusy.Peek()) return;
        RunTaskOpen.Value = false;
    }

    public void ToggleRunTaskAdmin()
    {
        bool next = !RunTaskAsAdmin.Peek();
        RunTaskAsAdmin.Value = next;
        SelectedRunTaskIdentity.Value = next ? RunTaskIdentity.Administrator : RunTaskIdentity.Standard;
    }

    public void SetRunTaskIdentity(RunTaskIdentity identity)
    {
        SelectedRunTaskIdentity.Value = identity;
        RunTaskAsAdmin.Value = identity == RunTaskIdentity.Administrator;
    }

    public void RequestRunTask()
    {
        if (RunTaskBusy.Peek()) return;
        string command = RunTaskCommand.Peek().Trim();
        if (command.Length == 0)
        {
            Notify(Loc.T("请输入要运行的程序或命令。"), NoticeKind.Error);
            return;
        }
        if (IsDemo.Peek())
        {
            Notify(Loc.T("演示数据模式不会启动新任务。"), NoticeKind.Info);
            return;
        }
        _ = ExecuteRunTaskAsync(command, SelectedRunTaskIdentity.Peek());
    }

    async Task ExecuteRunTaskAsync(string command, RunTaskIdentity identity)
    {
        RunTaskBusy.Value = true;
        string? error = await Task.Run(() => ProcessActions.RunNewTask(command, identity)).ConfigureAwait(true);
        RunTaskBusy.Value = false;
        if (error is null)
        {
            RunTaskOpen.Value = false;
            RunTaskCommand.Value = string.Empty;
            RunTaskAsAdmin.Value = false;
            SelectedRunTaskIdentity.Value = RunTaskIdentity.Standard;
            string notice = identity switch
            {
                RunTaskIdentity.Standard => Loc.F("已启动：{0}", command),
                RunTaskIdentity.Administrator => Loc.F("已以管理员身份启动：{0}", command),
                _ => Loc.F("已以 {0} 身份启动：{1}", RunTaskIdentityInfo.Label(identity), command),
            };
            Notify(notice, NoticeKind.Success);
            RefreshAfterAction();
        }
        else
        {
            Notify(error, NoticeKind.Error);
        }
    }

    /// <summary>Host render-cache trim hook (UIHost.TrimMemory), wired by Program. aggressive=true when hidden.</summary>
    public Action<bool>? TrimRenderMemory { get; set; }

    /// <summary>Called on the UI thread by ShowMainWindow so the desktop host can mount its content lazily.</summary>
    public Action? PrepareMainWindowContent { get; set; }

    /// <summary>Called on the UI thread after the main window is hidden to the tray so its view tree can be released.</summary>
    public Action? OnMainWindowHidden { get; set; }

    public void CyclePage(int delta)
    {
        int current = Array.IndexOf(s_navPages, Page.Peek());
        int next = current < 0
            ? (delta >= 0 ? 0 : s_navPages.Length - 1)
            : ((current + delta) % s_navPages.Length + s_navPages.Length) % s_navPages.Length;
        Navigate(s_navPages[next]);
    }

    public void FocusSearch() => SearchInputRef.Current?.Focus();

    public void ToggleShortcutHelp() => ShortcutHelpOpen.Value = !ShortcutHelpOpen.Peek();

    public void CloseShortcutHelp()
    {
        if (ShortcutHelpOpen.Peek()) ShortcutHelpOpen.Value = false;
    }

    /// <summary>Marks the first-run onboarding card as seen (also used by "skip" and Escape) and persists it.</summary>
    public void DismissOnboarding()
    {
        if (OnboardingOpen.Peek()) OnboardingOpen.Value = false;
        if (_preferences is not null && !_preferences.OnboardingSeen)
        {
            _preferences.OnboardingSeen = true;
            SavePreferences();
        }
    }

    /// <summary>Selects every process currently represented by a non-group row on the Processes or Favorites page.</summary>
    public void SelectAllVisibleProcesses()
    {
        if (_disposed) return;
        var page = Page.Peek();
        if (page is not (AwamPage.Processes or AwamPage.Favorites)) return;
        var snap = Snapshot.Peek();
        List<ProcessRow> rows = page == AwamPage.Favorites
            ? ProcessViewLogic.BuildFavoriteRows(snap, Favorites, SortColumn.Peek(), SortDescending.Peek(),
                key => !IsFavoriteGroupExpanded(key), GetLeak)
            : ProcessViewLogic.BuildRows(snap, ViewMode.Peek(), Query.Peek(), SortColumn.Peek(), SortDescending.Peek(),
                IsCollapsed, GetLeak);
        var pids = new HashSet<int>();
        int firstPid = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.IsGroup) continue;
            int pid = row.Process.Pid;
            if (pid == 0) continue;
            if (pids.Add(pid) && firstPid == 0) firstPid = pid;
        }
        Reactive.Batch(() =>
        {
            _selectedPids.Clear();
            foreach (int pid in pids) _selectedPids.Add(pid);
            _selectionAnchorPid = firstPid;
            SelectedPid.Value = firstPid;
            ResetDetailInspection();
            SelectionVersion.Value = SelectionVersion.Peek() + 1;
        });
    }

    bool RequestKillForSelectionShortcut()
    {
        if (_selectedPids.Count > 1) { RequestKillSelected(); return true; }
        if (SelectedPid.Peek() is int pid && pid != 0 && Snapshot.Peek().FindProcess(pid) is { } proc)
        {
            RequestKill(proc, false);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Process-level keyboard shortcuts (active while the Awam window has focus). Global Ctrl+Alt+Esc and
    /// Shift+Space+Space are registered separately on Windows. Returns true when the key was consumed.
    /// </summary>
    public bool HandleShortcut(KeyEvent e)
    {
        bool ctrl = (e.Modifiers & KeyModifiers.Control) != 0;
        bool shift = (e.Modifiers & KeyModifiers.Shift) != 0;
        bool alt = (e.Modifiers & KeyModifiers.Alt) != 0;
        string key = e.Key;
        if (string.IsNullOrEmpty(key)) return false;
        bool editing = e.Target is InputElement ||
            string.Equals(e.Target?.Tag, "input", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(e.Target?.Tag, "textarea", StringComparison.OrdinalIgnoreCase);

        if (key.Equals("F1", StringComparison.OrdinalIgnoreCase))
        {
            ToggleShortcutHelp();
            return true;
        }
        if (key.Equals("Escape", StringComparison.OrdinalIgnoreCase))
        {
            if (ShortcutHelpOpen.Peek()) { CloseShortcutHelp(); return true; }
            if (ServiceRecoveryDialogOpen.Peek()) { CloseServiceRecoveryDialog(); return true; }
            if (RunTaskOpen.Peek()) { CloseRunTaskDialog(); return true; }
            if (PluginAnalysisOpen.Peek()) { ClosePluginAnalysis(); return true; }
            if (UpdateDialogOpen.Peek()) { CloseUpdateDialog(); return true; }
            if (OpenMenu.Peek() is not null) { CloseMenu(); return true; }
            if (ServiceContextMenu.Peek() is not null) { CloseServiceContextMenu(); return true; }
            if (StartupContextMenu.Peek() is not null) { CloseStartupContextMenu(); return true; }
            if (ConnectionContextMenu.Peek() is not null) { CloseConnectionContextMenu(); return true; }
            if (ContextMenu.Peek() is not null) { CloseRowContextMenu(); return true; }
            if (Pending.Peek() is not null) { DismissPending(); return true; }
            if (OnboardingOpen.Peek()) { DismissOnboarding(); return true; }
            if (!editing && _selectedPids.Count > 1) { ClearSelection(); return true; }
            return false;
        }
        // Modal surfaces block page/navigation shortcuts; Escape is handled above.
        if (ShortcutHelpOpen.Peek()) return false;
        if (ServiceRecoveryDialogOpen.Peek()) return false;
        if (RunTaskOpen.Peek()) return false;
        if (Pending.Peek() is not null) return false;
        if (UpdateDialogOpen.Peek()) return false;
        if (PluginAnalysisOpen.Peek()) return false;
        if (key.Equals("Delete", StringComparison.OrdinalIgnoreCase))
        {
            if (editing) return false;
            return RequestKillForSelectionShortcut();
        }
        if (alt && !ctrl && key.Equals("e", StringComparison.OrdinalIgnoreCase))
        {
            if (editing) return false;
            return RequestKillForSelectionShortcut();
        }
        if (key.Equals("F5", StringComparison.OrdinalIgnoreCase))
        {
            RefreshNow();
            return true;
        }
        if (!ctrl) return false;
        if (key.Equals("a", StringComparison.OrdinalIgnoreCase))
        {
            if (editing) return false;
            var current = Page.Peek();
            if (current is not (AwamPage.Processes or AwamPage.Favorites)) return false;
            SelectAllVisibleProcesses();
            return true;
        }
        if (key.Equals("f", StringComparison.OrdinalIgnoreCase))
        {
            FocusSearch();
            return true;
        }
        if (key.Equals("Tab", StringComparison.OrdinalIgnoreCase))
        {
            CyclePage(shift ? -1 : 1);
            return true;
        }
        if (key.Equals("p", StringComparison.OrdinalIgnoreCase))
        {
            SetPaused(!Paused.Peek());
            return true;
        }
        if (key.Equals("l", StringComparison.OrdinalIgnoreCase))
        {
            ToggleTheme();
            return true;
        }
        if (key.Length == 1 && key[0] is >= '1' and <= '9')
        {
            int index = key[0] - '1';
            if (index < s_shortcutPages.Length)
            {
                Navigate(s_shortcutPages[index]);
                return true;
            }
        }
        return false;
    }

    public void SetQuery(string value) => Query.Value = value ?? string.Empty;

    public void SetViewMode(ProcessViewMode mode)
    {
        if (ViewMode.Peek() == mode) return;
        Reactive.Batch(() =>
        {
            ViewMode.Value = mode;
            LayoutVersion.Value = LayoutVersion.Peek() + 1;
        });
    }

    public void SetSort(ProcessSortColumn column)
    {
        Reactive.Batch(() =>
        {
            if (SortColumn.Peek() == column)
                SortDescending.Value = !SortDescending.Peek();
            else
            {
                SortColumn.Value = column;
                SortDescending.Value = column != ProcessSortColumn.Name;
            }
        });
    }

    public bool IsCollapsed(string groupKey) =>
        groupKey.StartsWith("app:", StringComparison.Ordinal)
            ? !_expandedAppGroups.Contains(groupKey)
            : _collapsedGroups.Contains(groupKey);

    public bool IsFavoriteGroupExpanded(string groupKey) => _favoriteExpanded.Contains(groupKey);

    public void ToggleGroup(string groupKey)
    {
        if (groupKey.StartsWith("fav:", StringComparison.Ordinal))
        {
            if (!_favoriteExpanded.Remove(groupKey)) _favoriteExpanded.Add(groupKey);
        }
        else if (groupKey.StartsWith("app:", StringComparison.Ordinal))
        {
            if (!_expandedAppGroups.Remove(groupKey)) _expandedAppGroups.Add(groupKey);
        }
        else if (!_collapsedGroups.Remove(groupKey))
        {
            _collapsedGroups.Add(groupKey);
        }
        LayoutVersion.Value = LayoutVersion.Peek() + 1;
    }

    public void SelectProcess(int pid) => Reactive.Batch(() => SelectProcessCore(pid));

    void SelectProcessCore(int pid)
    {
        if (SelectedPid.Peek() == pid && _selectedPids.Count <= 1)
        {
            _selectedPids.Clear();
            SelectedPid.Value = 0;
        }
        else
        {
            _selectedPids.Clear();
            if (pid != 0) _selectedPids.Add(pid);
            SelectedPid.Value = pid;
        }
        _selectionAnchorPid = pid;
        ResetDetailInspection();
        SelectionVersion.Value = SelectionVersion.Peek() + 1;
    }

    public void SelectProcessExplicit(int pid) => Reactive.Batch(() => SelectProcessExplicitCore(pid));

    void SelectProcessExplicitCore(int pid)
    {
        _selectedPids.Clear();
        if (pid != 0) _selectedPids.Add(pid);
        _selectionAnchorPid = pid;
        SelectedPid.Value = pid;
        ResetDetailInspection();
        SelectionVersion.Value = SelectionVersion.Peek() + 1;
    }

    public void ToggleMultiSelection(int pid) => Reactive.Batch(() => ToggleMultiSelectionCore(pid));

    void ToggleMultiSelectionCore(int pid)
    {
        if (pid == 0) return;
        if (!_selectedPids.Add(pid))
        {
            _selectedPids.Remove(pid);
            if (SelectedPid.Peek() == pid)
            {
                int next = 0;
                foreach (int remaining in _selectedPids) { next = remaining; break; }
                SelectedPid.Value = next;
            }
        }
        else
        {
            SelectedPid.Value = pid;
        }
        _selectionAnchorPid = pid;
        ResetDetailInspection();
        SelectionVersion.Value = SelectionVersion.Peek() + 1;
    }

    public void SelectProcessRange(IReadOnlyList<ProcessRow> rows, int targetIndex, int pid) => Reactive.Batch(() => SelectProcessRangeCore(rows, targetIndex, pid));

    void SelectProcessRangeCore(IReadOnlyList<ProcessRow> rows, int targetIndex, int pid)
    {
        int anchor = _selectionAnchorPid != 0 ? _selectionAnchorPid : SelectedPid.Peek();
        int anchorIndex = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            if (!rows[i].IsGroup && rows[i].Process.Pid == anchor) { anchorIndex = i; break; }
        }
        if (anchorIndex < 0 || targetIndex < 0 || targetIndex >= rows.Count)
        {
            SelectProcessExplicit(pid);
            return;
        }
        int from = Math.Min(anchorIndex, targetIndex);
        int to = Math.Max(anchorIndex, targetIndex);
        _selectedPids.Clear();
        for (int i = from; i <= to; i++)
        {
            if (!rows[i].IsGroup) _selectedPids.Add(rows[i].Process.Pid);
        }
        if (_selectedPids.Count == 0) _selectedPids.Add(pid);
        SelectedPid.Value = pid;
        ResetDetailInspection();
        SelectionVersion.Value = SelectionVersion.Peek() + 1;
    }

    public void ClearSelection() => Reactive.Batch(() => ClearSelectionCore());

    void ClearSelectionCore()
    {
        _selectedPids.Clear();
        _selectionAnchorPid = 0;
        SelectedPid.Value = 0;
        ResetDetailInspection();
        SelectionVersion.Value = SelectionVersion.Peek() + 1;
    }

    void ResetDetailInspection()
    {
        Interlocked.Increment(ref _detailRequestVersion);
        if (DetailTab.Peek() != DetailTabOverview) DetailTab.Value = DetailTabOverview;
        if (!ReferenceEquals(DetailActivity.Peek(), ProcessActivityInspection.Idle)) DetailActivity.Value = ProcessActivityInspection.Idle;
        if (!ReferenceEquals(DetailHandles.Peek(), ProcessHandlesInspection.Idle)) DetailHandles.Value = ProcessHandlesInspection.Idle;
        if (!ReferenceEquals(DetailFingerprint.Peek(), ProcessFingerprintInspection.Idle)) DetailFingerprint.Value = ProcessFingerprintInspection.Idle;
    }

    readonly List<int> _staleSelection = [with(capacity: 8)];

    void PruneSelection(MonitorSnapshot snapshot)
    {
        if (_selectedPids.Count == 0 || snapshot.IsEmpty) return;
        int removed = 0;
        var stale = _staleSelection; // reused scratch list: no per-sample allocation
        stale.Clear();
        foreach (int pid in _selectedPids)
            if (snapshot.FindProcess(pid) is null) stale.Add(pid);
        for (int i = 0; i < stale.Count; i++)
            if (_selectedPids.Remove(stale[i])) removed++;
        stale.Clear();
        if (removed == 0) return;
        if (snapshot.FindProcess(SelectedPid.Peek()) is null)
        {
            int next = 0;
            foreach (int remaining in _selectedPids) { next = remaining; break; }
            SelectedPid.Value = next;
        }
        ResetDetailInspection();
        SelectionVersion.Value = SelectionVersion.Peek() + 1;
    }

    public ProcessInfo[] GetSelectedProcesses()
    {
        if (_selectedPids.Count == 0) return [];
        var snapshot = Snapshot.Peek();
        List<ProcessInfo> list = [with(capacity: _selectedPids.Count)];
        foreach (int pid in _selectedPids)
            if (snapshot.FindProcess(pid) is { } p) list.Add(p);
        return list.ToArray();
    }

    public ProcessRule? FindRule(ProcessInfo process)
    {
        string image = ProcessRule.ImageKey(process);
        if (image.Length == 0) return null;
        for (int i = 0; i < _rules.Count; i++)
            if (string.Equals(_rules[i].NormalizedImage, image, StringComparison.OrdinalIgnoreCase)) return _rules[i];
        return null;
    }

    void SaveRules()
    {
        _ruleApplied.Clear();
        RulesVersion.Value = RulesVersion.Peek() + 1;
        SavePreferences();
    }

    public void SetRulePriority(ProcessInfo process, uint priorityClass)
    {
        string image = ProcessRule.ImageKey(process);
        if (image.Length == 0) return;
        int index = -1;
        for (int i = 0; i < _rules.Count; i++)
            if (string.Equals(_rules[i].NormalizedImage, image, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
        bool? eco = index >= 0 ? _rules[index].EfficiencyMode : null;
        var rule = new ProcessRule(image, priorityClass, eco);
        if (index >= 0) _rules[index] = rule; else _rules.Add(rule);
        SaveRules();
        Notify(Loc.F("已为 {0} 保存启动规则：优先级 {1}。", image, Formatting.Priority((int)priorityClass)), NoticeKind.Success);
    }

    public void SetRuleEfficiency(ProcessInfo process, bool enable)
    {
        string image = ProcessRule.ImageKey(process);
        if (image.Length == 0) return;
        int index = -1;
        for (int i = 0; i < _rules.Count; i++)
            if (string.Equals(_rules[i].NormalizedImage, image, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
        uint? priority = index >= 0 ? _rules[index].PriorityClass : null;
        bool? eco = enable ? true : null;
        if (priority is null && eco is null)
        {
            if (index >= 0) _rules.RemoveAt(index);
            SaveRules();
            Notify(Loc.F("已移除 {0} 的启动规则。", image), NoticeKind.Info);
            return;
        }
        var rule = new ProcessRule(image, priority, eco);
        if (index >= 0) _rules[index] = rule; else _rules.Add(rule);
        SaveRules();
        Notify(enable ? Loc.F("已为 {0} 开启启动时效率模式规则。", image) : Loc.F("已取消 {0} 的启动时效率模式规则。", image), NoticeKind.Success);
    }

    public void RemoveRule(string imageName)
    {
        string image = ProcessRule.NormalizeImage(imageName);
        int index = -1;
        for (int i = 0; i < _rules.Count; i++)
            if (string.Equals(_rules[i].NormalizedImage, image, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
        if (index < 0) return;
        _rules.RemoveAt(index);
        SaveRules();
        Notify(Loc.F("已移除 {0} 的启动规则。", image), NoticeKind.Info);
    }

    // ---- My Favorites (watchlist) -------------------------------------------------------------------------
    // Favorites are stored by normalized executable image key (e.g. chrome.exe) so they follow the program
    // across restarts and cover every running instance without depending on volatile PIDs.

    int IndexOfFavorite(string key)
    {
        for (int i = 0; i < _favorites.Count; i++)
            if (string.Equals(_favorites[i], key, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    public bool IsFavoriteImage(string? imageName)
    {
        string key = ProcessRule.NormalizeImage(imageName);
        return key.Length > 0 && IndexOfFavorite(key) >= 0;
    }

    public bool IsFavorite(ProcessInfo process) => IsFavoriteImage(ProcessRule.ImageKey(process));

    bool ApplyFavoriteChange(IReadOnlyList<string> imageKeys, bool favorite)
    {
        bool changed = false;
        for (int i = 0; i < imageKeys.Count; i++)
        {
            string key = ProcessRule.NormalizeImage(imageKeys[i]);
            if (key.Length == 0) continue;
            int index = IndexOfFavorite(key);
            if (favorite)
            {
                if (index >= 0) continue;
                _favorites.Add(key);
                changed = true;
            }
            else
            {
                if (index < 0) continue;
                _favorites.RemoveAt(index);
                _favoriteExpanded.Remove("fav:" + key);
                changed = true;
            }
        }
        if (!changed) return false;
        FavoritesVersion.Value = FavoritesVersion.Peek() + 1;
        SavePreferences();
        return true;
    }

    /// <summary>Adds or removes one executable from My Favorites; returns true when the list changed.</summary>
    public bool SetFavoriteImage(string? imageName, bool favorite)
    {
        string key = ProcessRule.NormalizeImage(imageName);
        if (key.Length == 0 || !ApplyFavoriteChange([key], favorite)) return false;
        string label = Formatting.ExeLabel(key);
        Notify(favorite ? Loc.F("已关注 {0}，可在“我的关注”中查看。", label) : Loc.F("已取消关注 {0}。", label),
            favorite ? NoticeKind.Success : NoticeKind.Info);
        return true;
    }

    /// <summary>Toggles the executable behind a process in My Favorites; returns the resulting favorite state.</summary>
    public bool ToggleFavorite(ProcessInfo process)
    {
        string key = ProcessRule.ImageKey(process);
        if (key.Length == 0) return false;
        bool favorite = !IsFavoriteImage(key);
        SetFavoriteImage(key, favorite);
        return favorite;
    }

    /// <summary>Adds every distinct executable in a row/group to My Favorites, or removes them all when already present.</summary>
    public void SetFavoriteGroup(IReadOnlyList<ProcessInfo> members, bool favorite)
    {
        if (members.Count == 0) return;
        List<string> keys = [with(capacity: members.Count)];
        for (int i = 0; i < members.Count; i++)
        {
            string key = ProcessRule.ImageKey(members[i]);
            if (key.Length == 0) continue;
            bool exists = false;
            for (int j = 0; j < keys.Count; j++)
                if (string.Equals(keys[j], key, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
            if (!exists) keys.Add(key);
        }
        if (keys.Count == 0 || !ApplyFavoriteChange(keys, favorite)) return;
        if (favorite)
            Notify(keys.Count == 1
                ? Loc.F("已关注 {0}，可在“我的关注”中查看。", Formatting.ExeLabel(keys[0]))
                : Loc.F("已关注 {0} 个程序，可在“我的关注”中查看。", keys.Count), NoticeKind.Success);
        else
            Notify(keys.Count == 1
                ? Loc.F("已取消关注 {0}。", Formatting.ExeLabel(keys[0]))
                : Loc.F("已取消关注 {0} 个程序。", keys.Count), NoticeKind.Info);
    }

    public void RemoveFavorite(string imageName) => SetFavoriteImage(imageName, false);

    void ApplyProcessRules(MonitorSnapshot snapshot)
    {
        if (_rules.Count == 0 || snapshot.IsEmpty || snapshot.IsDemo || !OperatingSystem.IsWindows()) return;
        for (int i = 0; i < snapshot.Processes.Length; i++)
        {
            var p = snapshot.Processes[i];
            if (ProcessActions.IsProtected(p.Pid)) continue;
            var key = (p.Pid, p.CreateTime100ns);
            if (_ruleApplied.Contains(key)) continue;
            ProcessRule? rule = null;
            for (int r = 0; r < _rules.Count; r++)
            {
                if (_rules[r].Matches(p)) { rule = _rules[r]; break; }
            }
            if (rule is null) continue;
            _ruleApplied.Add(key);
            try
            {
                if (rule.PriorityClass is uint priority) ProcessActions.SetPriority(p.Pid, priority);
                if (rule.EfficiencyMode == true) ProcessActions.SetEfficiencyMode(p.Pid, true);
            }
            catch
            {
                // Rules are best-effort; access denied for elevated/system processes is expected.
            }
        }
        if (_ruleApplied.Count > 4096)
        {
            HashSet<(int Pid, long CreateTime)> live = [with(capacity: _ruleApplied.Count)];
            for (int i = 0; i < snapshot.Processes.Length; i++)
                live.Add((snapshot.Processes[i].Pid, snapshot.Processes[i].CreateTime100ns));
            _ruleApplied.RemoveWhere(k => !live.Contains(k));
        }
    }

    public void Notify(string text, NoticeKind kind = NoticeKind.Info)
    {
        NoticeText.Value = text;
        NoticeKindState.Value = kind;
        int version = Interlocked.Increment(ref _noticeVersion);
        _noticeTimer?.Dispose();
        _noticeTimer = new Timer(_ =>
        {
            if (version != Volatile.Read(ref _noticeVersion) || _disposed) return;
            void Clear()
            {
                if (version == Volatile.Read(ref _noticeVersion) && !_disposed) NoticeText.Value = null;
            }
            var dispatcher = _dispatcher;
            if (dispatcher is not null && !dispatcher.CheckAccess()) dispatcher.Post(Clear);
            else Clear();
        }, null, 4800, Timeout.Infinite);
    }

    public void RequestConfirm(string title, string message, string confirmLabel, bool destructive, Func<Task> execute)
    {
        ContextMenu.Value = null;
        ServiceContextMenu.Value = null;
        StartupContextMenu.Value = null;
        ConnectionContextMenu.Value = null;
        Pending.Value = new PendingAction(title, message, confirmLabel, destructive, execute);
    }

    public void DismissPending() => Pending.Value = null;

    public void ConfirmPending()
    {
        var pending = Pending.Value;
        if (pending is null) return;
        Pending.Value = null;
        _ = pending.Execute();
    }

    public void RequestKill(ProcessInfo process, bool entireTree, string? displayName = null)
    {
        string label = displayName ?? process.FriendlyName;
        if (ProcessActions.IsProtected(process.Pid))
        {
            Notify(Loc.F("{0} (PID {1}) 是受保护的系统或当前进程，不能结束。", label, process.Pid), NoticeKind.Error);
            return;
        }
        string title = entireTree ? Loc.T("结束进程树") : Loc.T("结束任务");
        string message = entireTree
            ? Loc.F("将结束「{0}」(PID {1}) 及其全部子进程。未保存的数据可能会丢失。", label, process.Pid)
            : Loc.F("将结束「{0}」(PID {1})。未保存的数据可能会丢失。", label, process.Pid);
        bool simulated = IsDemo.Peek();
        if (!simulated && ProcessActions.IsProcessGone(process.Pid, process.CreateTime100ns))
        {
            NotifyProcessAlreadyGone();
            RefreshAfterAction([process.Pid]);
            return;
        }
        RequestConfirm(title, message, entireTree ? Loc.T("结束进程树") : Loc.T("结束任务"), true, async () =>
        {
            if (simulated || IsDemo.Peek()) { Notify(Loc.T("演示数据不会操作系统进程。")); return; }
            string? error = await Task.Run(() => ProcessActions.Kill(process.Pid, entireTree, process.CreateTime100ns)).ConfigureAwait(false);
            if (error is null)
            {
                Notify(Loc.F("已结束 {0} (PID {1})。", label, process.Pid), NoticeKind.Success);
                RefreshAfterAction([process.Pid]);
            }
            else if (ProcessActions.IsGoneError(error))
            {
                NotifyProcessAlreadyGone();
                RefreshAfterAction([process.Pid]);
            }
            else
            {
                Notify(error, NoticeKind.Error);
            }
        });
    }

    public void RequestKillPid(int pid, string displayName, Action? onCompleted = null)
    {
        if (ProcessActions.IsProtected(pid))
        {
            Notify(Loc.F("{0} (PID {1}) 是受保护的系统或当前进程，不能结束。", displayName, pid), NoticeKind.Error);
            return;
        }
        RequestConfirm(Loc.T("结束任务"), Loc.F("将结束「{0}」(PID {1})。未保存的数据可能会丢失。", displayName, pid), Loc.T("结束任务"), true, async () =>
        {
            string? error = await Task.Run(() => ProcessActions.Kill(pid, false)).ConfigureAwait(false);
            if (error is null)
            {
                Notify(Loc.F("已结束 {0} (PID {1})。", displayName, pid), NoticeKind.Success);
                RefreshAfterAction([pid]);
                onCompleted?.Invoke();
            }
            else if (ProcessActions.IsGoneError(error))
            {
                NotifyProcessAlreadyGone();
                RefreshAfterAction([pid]);
                onCompleted?.Invoke();
            }
            else
            {
                Notify(error, NoticeKind.Error);
            }
        });
    }

    /// <summary>Requests suspending or resuming a process (Windows only) after protected/demo checks.</summary>
    public void RequestSuspend(int pid, bool suspend, string? name = null)
    {
        if (_disposed) return;
        var proc = Snapshot.Peek().FindProcess(pid);
        string label = string.IsNullOrWhiteSpace(name) ? proc?.FriendlyName ?? $"PID {pid}" : name!;
        if (!ProcessActions.IsSuspensionSupported || !OperatingSystem.IsWindows())
        {
            Notify(Loc.T("当前系统不支持暂停或恢复进程。"), NoticeKind.Error);
            return;
        }
        if (ProcessActions.IsProtected(pid))
        {
            Notify(suspend
                ? Loc.F("{0} (PID {1}) 是受保护的系统或当前进程，不能暂停。", label, pid)
                : Loc.F("{0} (PID {1}) 是受保护的系统或当前进程，不能恢复。", label, pid), NoticeKind.Error);
            return;
        }
        if (IsDemo.Peek())
        {
            Notify(Loc.T("演示数据不会操作系统进程。"), NoticeKind.Info);
            return;
        }
        long createTime = proc?.CreateTime100ns ?? 0;
        _ = SuspendProcessAsync(pid, suspend, createTime, label);
    }

    async Task SuspendProcessAsync(int pid, bool suspend, long createTime, string label)
    {
        string? error;
        try
        {
            error = await Task.Run(() => ProcessActions.SetSuspended(pid, suspend, createTime)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }
        if (error is null)
        {
            Notify(suspend
                ? Loc.F("已暂停 {0} (PID {1})。", label, pid)
                : Loc.F("已恢复 {0} (PID {1})。", label, pid), NoticeKind.Success);
            RefreshAfterAction();
        }
        else
        {
            try { ErrorLog.Record("process", $"Failed to {(suspend ? "suspend" : "resume")} process PID {pid}: {error}"); } catch { }
            Notify(suspend
                ? Loc.F("{0} (PID {1}) 暂停失败：{2}", label, pid, error)
                : Loc.F("{0} (PID {1}) 恢复失败：{2}", label, pid, error), NoticeKind.Error);
        }
    }

    /// <summary>Requests a window action (bring to front/restore/minimize/maximize/close) for a process main window.</summary>
    public void RequestWindowAction(int pid, ProcessWindowAction action, long createTime, string? name)
    {
        if (_disposed) return;
        var proc = Snapshot.Peek().FindProcess(pid);
        string label = string.IsNullOrWhiteSpace(name) ? proc?.FriendlyName ?? $"PID {pid}" : name!;
        if (!OperatingSystem.IsWindows())
        {
            Notify(Loc.T("仅 Windows 支持窗口操作。"), NoticeKind.Error);
            return;
        }
        if (ProcessActions.IsProtected(pid))
        {
            Notify(Loc.T("该进程受保护，不能执行窗口操作。"), NoticeKind.Error);
            return;
        }
        if (IsDemo.Peek())
        {
            Notify(Loc.T("演示数据不会操作系统进程。"), NoticeKind.Info);
            return;
        }
        _ = WindowActionAsync(pid, action, createTime, label);
    }

    async Task WindowActionAsync(int pid, ProcessWindowAction action, long createTime, string label)
    {
        string? error;
        try
        {
            error = await Task.Run(() => ProcessActions.ApplyWindowAction(pid, action, createTime)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }
        if (error is null)
        {
            Notify(Loc.F("已对 {0} (PID {1}) 执行窗口操作：{2}。", label, pid, WindowActionLabel(action)), NoticeKind.Success);
            RefreshAfterAction();
        }
        else
        {
            try { ErrorLog.Record("process", $"Window action {action} failed for process PID {pid}: {error}"); } catch { }
            Notify(Loc.F("{0} (PID {1}) 窗口操作失败：{2}", label, pid, error), NoticeKind.Error);
        }
    }

    static string WindowActionLabel(ProcessWindowAction action) => action switch
    {
        ProcessWindowAction.BringToFront => Loc.T("置于前台"),
        ProcessWindowAction.Restore => Loc.T("还原窗口"),
        ProcessWindowAction.Minimize => Loc.T("最小化窗口"),
        ProcessWindowAction.Maximize => Loc.T("最大化窗口"),
        ProcessWindowAction.Close => Loc.T("关闭窗口"),
        _ => action.ToString(),
    };

    /// <summary>Selects the process owning the current foreground window and navigates to the Processes page.</summary>
    public void LocateForegroundWindow()
    {
        if (_disposed) return;
        if (!OperatingSystem.IsWindows())
        {
            Notify(Loc.T("当前系统不支持定位前台窗口。"), NoticeKind.Info);
            return;
        }
        if (!ProcessActions.TryGetForegroundWindowOwner(out int pid, out string? title) || pid <= 0)
        {
            Notify(Loc.T("未找到可定位的前台窗口。"), NoticeKind.Info);
            return;
        }
        var proc = Snapshot.Peek().FindProcess(pid);
        Reactive.Batch(() =>
        {
            _selectedPids.Clear();
            _selectedPids.Add(pid);
            _selectionAnchorPid = pid;
            SelectedPid.Value = pid;
            ResetDetailInspection();
            SelectionVersion.Value = SelectionVersion.Peek() + 1;
        });
        Navigate(AwamPage.Processes);
        if (proc is { } found)
        {
            Notify(Loc.F("已定位前台窗口：{0} (PID {1})。", found.FriendlyName, pid), NoticeKind.Success);
            return;
        }
        string windowTitle = (title ?? string.Empty).Trim();
        if (windowTitle.Length > 80) windowTitle = windowTitle[..80];
        if (windowTitle.Length > 0)
            Notify(Loc.F("已定位前台窗口「{0}」(PID {1})。", windowTitle, pid), NoticeKind.Success);
        else
            Notify(Loc.F("已定位前台窗口进程 (PID {0})。", pid), NoticeKind.Success);
    }

    public void ResetUiDefaults()
    {
        Loc.Set(AppLanguage.ZhHans);
        Theme.Value = AppTheme.ClassicLight;
        IsLight.Value = true;
        BackgroundStyle.Value = AppBackgroundStyle.Auto;
        BackgroundColor.Value = string.Empty;
        BackgroundImagePath.Value = string.Empty;
        GlassOpacity.Value = 0.58;
        GlassBlur.Value = 22;
        BackgroundDim.Value = 0.12;
        FollowSystemAccent.Value = false;
        UseMicaBackdrop.Value = false;
        GlobalHotkeyShowHideEnabled.Value = true;
        GlobalHotkeyQuickOpenEnabled.Value = true;
        GlobalHotkeyShowHide.Value = "Ctrl+Alt+Esc";
        GlobalHotkeyShowHideDraft.Value = "Ctrl+Alt+Esc";
        GlobalHotkeyQuickOpen.Value = "Shift+Space";
        GlobalHotkeyQuickOpenDraft.Value = "Shift+Space";
        PluginModeEnabled.Value = false;
        PluginPetEnabled.Value = false;
        PluginThemeTransparencyEnabled.Value = false;
        PluginAiAutoAnalyze.Value = true;
        PluginAiCpuThreshold.Value = PluginAiConfig.DefaultCpuThreshold;
        PluginAiMemoryThreshold.Value = PluginAiConfig.DefaultMemoryThreshold;
        PluginAiCooldownSeconds.Value = PluginAiConfig.DefaultCooldownSeconds;
        PluginThemeBackgroundOpacity.Value = PluginAiConfig.DefaultBackgroundOpacity;
        PluginPetX = double.NaN;
        PluginPetY = double.NaN;
        PluginPetCustomPets.DeleteSaved(PluginPetCustomPath.Peek());
        PluginPetCustomPath.Value = string.Empty;
        PluginPetSpeech.Value = null;
        PluginPetUnread.Value = false;
        PluginPetSessionDismissed.Value = false;
        PluginPetMenuOpen.Value = false;
        _pluginPetHovered = false;
        HidePluginPetBubble();
        PluginAnalysisOpen.Value = false;
        ClearPluginPetReaction();
        PluginPetPlaying.Value = false;
        PluginPetPose.Value = PluginPetViewKind.Front;
        PluginPetMoodState.Value = PluginPetMood.Idle;
        PluginPetLean.Value = 0;
        PluginPetDragging.Value = false;
        _pluginThresholdMonitor.Reset();
        ReduceMotion.Value = false;
        ShowProcessOverview.Value = true;
        PerformanceClassic.Value = false;
        _collapsedGroups.Clear();
        _collapsedGroups.Add("group:sys");
        _expandedAppGroups.Clear();
        FontScale.Value = 1.0;
        ApplyFontScaleToHosts(1.0);
        ArcDesign.Apply(this);
        UpdateAutoUpdate.Value = true;
        UpdateAllowPrerelease.Value = true;
        CloseToTray.Value = true;
        StartHidden.Value = false;
        BackgroundLowPower.Value = true;
        UpdateRunningInterval();
        if (_preferences is not null && StartAtLogin.Peek()) SetStartAtLogin(false);
        SavePreferences();
        if (Paused.Peek()) SetPaused(false);
        if (IntervalMs.Peek() != 1000) SetInterval(1000);
        Query.Value = string.Empty;
        ViewMode.Value = ProcessViewMode.Applications;
        SortColumn.Value = ProcessSortColumn.Name;
        SortDescending.Value = false;
        _selectedPids.Clear();
        _selectionAnchorPid = 0;
        SelectedPid.Value = 0;
        ResetDetailInspection();
        SelectionVersion.Value = SelectionVersion.Peek() + 1;
        ContextMenu.Value = null;
        PerformanceSubDevice.Value = null;
        TableLayout.Value = ProcessTableLayout.Default;
        foreach (var table in _dataTables.Values) table.Reset();
        LayoutVersion.Value = LayoutVersion.Peek() + 1;
        ApplyMicaBackdrop();
        ApplyGlobalHotkeys();
        SavePreferences();
        _tray?.RefreshState(Paused.Peek());
        Notify(Loc.T("已恢复默认界面偏好：简体中文、浅色主题、1 秒采样、按应用分组、名称升序。"), NoticeKind.Success);
    }

    public void OpenRowContextMenu(ProcessRow row, double x, double y) => Reactive.Batch(() => OpenRowContextMenuCore(row, x, y));

    void OpenRowContextMenuCore(ProcessRow row, double x, double y)
    {
        if (row.Kind == ProcessRowKind.Process && !_selectedPids.Contains(row.Process.Pid))
            SelectProcessExplicit(row.Process.Pid);
        ContextPriorityOpen.Value = false;
        ContextRulePriorityOpen.Value = false;
        ContextMenu.Value = new ContextMenuRequest(Math.Max(0, x), Math.Max(0, y), row);
    }

    public void OpenServiceContextMenu(ServiceInfo service, double x, double y) => Reactive.Batch(() =>
    {
        SelectedServiceName.Value = service.Name;
        ServiceRecoveryMenuOpen.Value = false;
        ServiceContextMenu.Value = new ServiceContextMenuRequest(Math.Max(0, x), Math.Max(0, y), service);
    });

    public void CloseServiceContextMenu()
    {
        ServiceRecoveryMenuOpen.Value = false;
        ServiceContextMenu.Value = null;
    }

    public void OpenStartupContextMenu(StartupItem item, double x, double y) =>
        StartupContextMenu.Value = new StartupContextMenuRequest(Math.Max(0, x), Math.Max(0, y), item);

    public void CloseStartupContextMenu() => StartupContextMenu.Value = null;

    public void OpenConnectionContextMenu(ConnectionInfo connection, double x, double y) =>
        ConnectionContextMenu.Value = new ConnectionContextMenuRequest(Math.Max(0, x), Math.Max(0, y), connection);

    public void CloseConnectionContextMenu() => ConnectionContextMenu.Value = null;

    public void RequestStartupReload() => StartupReloadVersion.Value = StartupReloadVersion.Peek() + 1;

    public void RequestStartupToggle(StartupItem item, bool enable) => _ = ToggleStartupAsync(item, enable);

    async Task ToggleStartupAsync(StartupItem item, bool enable)
    {
        string? error = await Task.Run(() => StartupCatalog.SetEnabled(item, enable)).ConfigureAwait(true);
        if (error is null) Notify(Loc.F("启动项「{0}」已{1}。", item.Name, enable ? Loc.T("启用") : Loc.T("禁用")), NoticeKind.Success);
        else Notify(error, NoticeKind.Error);
        RequestStartupReload();
    }

    public void RequestStartupDelete(StartupItem item)
    {
        RequestConfirm(
            Loc.T("删除启动项"),
            item.IsScheduledTask
                ? Loc.F("将删除计划任务「{0}」。此操作不会删除程序本体，但任务将不再自动运行；修改系统任务需要管理员权限。", item.Name)
                : item.IsFolder
                ? Loc.F("将删除启动文件夹中的「{0}」。此操作不会删除程序本体，但程序将不再随登录自动启动。", item.Name)
                : Loc.F("将删除启动项「{0}」的 Run 注册表值及其审批状态。此操作不会删除程序本体，但程序将不再随登录自动启动。", item.Name),
            Loc.T("删除"),
            destructive: true,
            async () =>
            {
                string? error = await Task.Run(() => StartupCatalog.Delete(item)).ConfigureAwait(false);
                if (error is null) Notify(Loc.F("已删除启动项「{0}」。", item.Name), NoticeKind.Success);
                else Notify(error, NoticeKind.Error);
                RequestStartupReload();
            });
    }

    public void RequestOpenPathLocation(string? path, string label) => _ = OpenPathLocationAsync(path, label);

    async Task OpenPathLocationAsync(string? path, string label)
    {
        string? error = await Task.Run(() => ProcessActions.OpenFileLocationPath(path)).ConfigureAwait(true);
        if (error is null) Notify(Loc.F("已打开 {0} 的文件位置。", label), NoticeKind.Success);
        else Notify(error, NoticeKind.Error);
    }

    public void ShowProcess(int pid, string? name = null)
    {
        if (pid <= 0) return;
        Navigate(AwamPage.Processes);
        Query.Value = string.Empty;
        if (Snapshot.Peek().FindProcess(pid) is not null)
            SelectProcessExplicit(pid);
        else
            Notify(Loc.F("进程 {0} 已退出。", name ?? ("PID " + pid.ToString(System.Globalization.CultureInfo.InvariantCulture))), NoticeKind.Info);
    }

    public void RequestServiceStartType(ServiceInfo svc, int startType, bool delayed) =>
        _ = ChangeServiceStartTypeAsync(svc, startType, delayed);

    async Task ChangeServiceStartTypeAsync(ServiceInfo svc, int startType, bool delayed)
    {
        string? error = await Task.Run(() => ServiceCatalog.SetStartType(svc.Name, startType, delayed)).ConfigureAwait(true);
        if (error is null)
        {
            string label = Loc.T(startType switch
            {
                2 when delayed => "自动（延迟启动）",
                2 => "自动",
                3 => "手动",
                _ => "已禁用",
            });
            Notify(Loc.F("已修改服务 {0} 的启动类型为「{1}」。", svc.DisplayName, label), NoticeKind.Success);
            RequestServiceReload();
        }
        else Notify(error, NoticeKind.Error);
    }

    public void RequestServiceRecovery(ServiceInfo svc, ServiceRecoveryPreset preset)
    {
        string label = preset switch
        {
            ServiceRecoveryPreset.None => Loc.T("失败时不执行操作"),
            ServiceRecoveryPreset.RestartFast => Loc.T("失败后重启（1 秒 / 5 秒 / 15 秒）"),
            ServiceRecoveryPreset.RestartSlow => Loc.T("失败后重启（1 分钟 / 5 分钟 / 15 分钟）"),
            _ => svc.RecoveryLabel,
        };
        RequestConfirm(
            Loc.T("修改恢复策略"),
            Loc.F("将把服务「{0}」({1}) 的恢复策略设为「{2}」。此操作会写入服务控制管理器，可能需要管理员权限。", svc.DisplayName, svc.Name, label),
            Loc.T("应用"),
            destructive: false,
            async () =>
            {
                string? error = await Task.Run(() => ServiceCatalog.SetRecovery(svc.Name, preset)).ConfigureAwait(false);
                if (error is null)
                {
                    Notify(Loc.F("已修改服务 {0} 的恢复策略为「{1}」。", svc.DisplayName, label), NoticeKind.Success);
                    RequestServiceReload();
                }
                else Notify(error, NoticeKind.Error);
            });
    }

    public void OpenServiceRecoveryDialog(ServiceInfo svc)
    {
        if (ServiceRecoveryDialogBusy.Peek()) return;
        CloseServiceContextMenu();
        var preset = svc.RecoveryPreset is ServiceRecoveryPreset.Unknown ? ServiceRecoveryPreset.None : svc.RecoveryPreset;
        ServiceRecoveryDraftState.Value = ServiceRecoveryDraft.FromPreset(svc, preset);
        ServiceRecoveryDialogOpen.Value = true;
        if (!IsDemo.Peek() && OperatingSystem.IsWindows())
            _ = LoadServiceRecoveryDraftAsync(svc);
    }

    async Task LoadServiceRecoveryDraftAsync(ServiceInfo svc)
    {
        var (config, error) = await Task.Run(() =>
        {
            var loaded = ServiceCatalog.ReadRecoveryConfig(svc.Name, out string? err);
            return (loaded, err);
        }).ConfigureAwait(true);
        if (error is not null || !ServiceRecoveryDialogOpen.Peek()) return;
        var draft = ServiceRecoveryDraftState.Peek();
        if (draft is null || draft.Service.Name != svc.Name) return;
        ServiceRecoveryDraftState.Value = ServiceRecoveryDraft.FromConfig(svc, config);
    }

    public void CloseServiceRecoveryDialog()
    {
        if (ServiceRecoveryDialogBusy.Peek()) return;
        ServiceRecoveryDialogOpen.Value = false;
    }

    void UpdateServiceRecoveryDraft(Func<ServiceRecoveryDraft, ServiceRecoveryDraft> change)
    {
        var draft = ServiceRecoveryDraftState.Peek();
        if (draft is null) return;
        ServiceRecoveryDraftState.Value = change(draft);
    }

    public void ApplyServiceRecoveryPreset(ServiceRecoveryPreset preset) =>
        UpdateServiceRecoveryDraft(d => ServiceRecoveryDraft.FromPreset(d.Service, preset));

    public void SetServiceRecoveryActionType(int index, int type)
    {
        if (index is < 0 or > 2) return;
        UpdateServiceRecoveryDraft(d =>
        {
            int[] types = (int[])d.ActionTypes.Clone();
            types[index] = type;
            return d with { ActionTypes = types };
        });
    }

    public void SetServiceRecoveryDelay(int index, string text)
    {
        if (index is < 0 or > 2) return;
        UpdateServiceRecoveryDraft(d =>
        {
            string[] delays = (string[])d.Delays.Clone();
            delays[index] = text;
            return d with { Delays = delays };
        });
    }

    public void SetServiceRecoveryResetMinutes(string text) =>
        UpdateServiceRecoveryDraft(d => d with { ResetMinutes = text });

    public void SetServiceRecoveryCommand(string text) =>
        UpdateServiceRecoveryDraft(d => d with { Command = text });

    public void SetServiceRecoveryRebootMessage(string text) =>
        UpdateServiceRecoveryDraft(d => d with { RebootMessage = text });

    public void SetServiceRecoveryNonCrash(bool value) =>
        UpdateServiceRecoveryDraft(d => d with { NonCrash = value });

    public void RequestSaveServiceRecovery()
    {
        if (ServiceRecoveryDialogBusy.Peek()) return;
        var draft = ServiceRecoveryDraftState.Peek();
        if (draft is null) return;
        var config = draft.TryBuildConfig(out string? validationError);
        if (config is null)
        {
            Notify(validationError ?? Loc.T("恢复策略无效。"), NoticeKind.Error);
            return;
        }
        if (IsDemo.Peek())
        {
            Notify(Loc.T("演示数据模式不会修改服务恢复策略。"), NoticeKind.Info);
            return;
        }
        _ = SaveServiceRecoveryAsync(draft.Service, config);
    }

    async Task SaveServiceRecoveryAsync(ServiceInfo svc, ServiceRecoveryConfig config)
    {
        ServiceRecoveryDialogBusy.Value = true;
        string? error = await Task.Run(() => ServiceCatalog.SetRecoveryConfig(svc.Name, config)).ConfigureAwait(true);
        ServiceRecoveryDialogBusy.Value = false;
        if (error is null)
        {
            ServiceRecoveryDialogOpen.Value = false;
            ServiceRecoveryDraftState.Value = null;
            Notify(Loc.F("已更新服务「{0}」的恢复策略。", svc.DisplayName), NoticeKind.Success);
            RequestServiceReload();
        }
        else
        {
            Notify(error, NoticeKind.Error);
        }
    }

    public void RequestServiceDelete(ServiceInfo svc)
    {
        RequestConfirm(
            Loc.T("删除服务"),
            Loc.F("将删除服务「{0}」({1})；此操作不可撤销，服务的程序文件不会被删除。", svc.DisplayName, svc.Name),
            Loc.T("删除服务"),
            destructive: true,
            async () =>
            {
                string? error = await Task.Run(() => ServiceCatalog.Delete(svc.Name)).ConfigureAwait(false);
                if (error is null)
                {
                    Notify(Loc.F("已删除服务 {0}。", svc.Name), NoticeKind.Success);
                    RequestServiceReload();
                }
                else Notify(error, NoticeKind.Error);
            });
    }

    public void SelectService(string name) => SelectedServiceName.Value = name ?? string.Empty;

    public void RequestServiceReload() => ServiceReloadVersion.Value = ServiceReloadVersion.Peek() + 1;

    public void RequestServiceAction(ServiceInfo svc, ServiceActionKind action)
    {
        string title = action switch
        {
            ServiceActionKind.Start => Loc.T("启动服务"),
            ServiceActionKind.Stop => Loc.T("停止服务"),
            _ => Loc.T("重启服务"),
        };
        string message = action switch
        {
            ServiceActionKind.Start => Loc.F("将请求启动服务「{0}」({1})。启动其依赖链可能影响系统行为。", svc.DisplayName, svc.Name),
            ServiceActionKind.Stop => Loc.F("将请求停止服务「{0}」({1})。依赖此服务的功能可能会暂时不可用。", svc.DisplayName, svc.Name),
            _ => Loc.F("将请求重启服务「{0}」({1})。服务会先停止再启动，期间依赖此服务的功能可能短暂不可用。", svc.DisplayName, svc.Name),
        };
        RequestConfirm(
            title,
            message,
            title,
            destructive: action == ServiceActionKind.Stop,
            async () =>
            {
                string? error = await Task.Run(() => action switch
                {
                    ServiceActionKind.Start => ServiceCatalog.Start(svc.Name),
                    ServiceActionKind.Stop => ServiceCatalog.Stop(svc.Name),
                    _ => ServiceCatalog.Restart(svc.Name),
                }).ConfigureAwait(false);
                if (error is null)
                {
                    string done = action switch
                    {
                        ServiceActionKind.Start => Loc.T("启动"),
                        ServiceActionKind.Stop => Loc.T("停止"),
                        _ => Loc.T("重启"),
                    };
                    Notify(Loc.F("已向服务 {0} 发送{1}请求。", svc.DisplayName, done), NoticeKind.Success);
                    await Task.Delay(800).ConfigureAwait(false);
                    RequestServiceReload();
                }
                else
                {
                    Notify(error, NoticeKind.Error);
                }
            });
    }

    public void CloseRowContextMenu() => Reactive.Batch(_closeRowContextMenu ??= CloseRowContextMenuCore);

    Action? _closeRowContextMenu;

    void CloseRowContextMenuCore()
    {
        ContextPriorityOpen.Value = false;
        ContextRulePriorityOpen.Value = false;
        ContextMenu.Value = null;
    }

    static ProcessInfo[] RowMembers(ProcessRow row) => row.Members.Length > 0 ? row.Members : [row.Process];

    public void RequestKillRow(ProcessRow row)
    {
        var targets = RowMembers(row);
        if (targets.Length == 1 && !row.IsApplicationRoot)
        {
            RequestKill(row.Process, false);
            return;
        }
        var allowed = targets.Where(p => !ProcessActions.IsProtected(p.Pid)).ToArray();
        if (allowed.Length == 0)
        {
            Notify(Loc.F("「{0}」中没有可结束的进程（受保护或属于当前 Awam）。", row.Title), NoticeKind.Error);
            return;
        }
        bool simulated = IsDemo.Peek();
        if (!simulated)
        {
            var gone = allowed.Where(p => ProcessActions.IsProcessGone(p.Pid, p.CreateTime100ns)).ToArray();
            if (gone.Length > 0)
            {
                int[] gonePids = gone.Select(p => p.Pid).ToArray();
                var goneSet = new HashSet<int>(gonePids);
                allowed = allowed.Where(p => !goneSet.Contains(p.Pid)).ToArray();
                RefreshAfterAction(gonePids);
                if (allowed.Length == 0)
                {
                    NotifyProcessAlreadyGone();
                    return;
                }
            }
        }
        string title = allowed.Length > 1 ? Loc.T("结束全部进程") : Loc.T("结束任务");
        string message = allowed.Length > 1
            ? Loc.F("将结束「{0}」的全部 {1} 个进程（共 {2} 个，受保护进程会跳过）。未保存的数据可能会丢失。", row.Title, allowed.Length, targets.Length)
            : Loc.F("将结束「{0}」(PID {1})。未保存的数据可能会丢失。", row.Title, allowed[0].Pid);
        RequestConfirm(title, message, title, true, async () =>
        {
            if (simulated || IsDemo.Peek()) { Notify(Loc.T("演示数据不会操作系统进程。")); return; }
            var results = await Task.Run(() =>
            {
                var failures = new List<string>();
                int goneCount = 0;
                foreach (var p in allowed)
                {
                    string? error = ProcessActions.Kill(p.Pid, false, p.CreateTime100ns);
                    if (error is not null)
                    {
                        failures.Add($"{p.FriendlyName} (PID {p.Pid}): {error}");
                        if (ProcessActions.IsGoneError(error)) goneCount++;
                    }
                }
                return (Failures: failures, GoneCount: goneCount);
            }).ConfigureAwait(true);
            int[] pids = allowed.Select(p => p.Pid).ToArray();
            if (results.Failures.Count == 0)
            {
                Notify(allowed.Length > 1 ? Loc.F("已结束「{0}」的 {1} 个进程。", row.Title, allowed.Length) : Loc.F("已结束 {0} (PID {1})。", row.Title, allowed[0].Pid), NoticeKind.Success);
                RefreshAfterAction(pids);
            }
            else
            {
                RefreshAfterAction(pids);
                if (results.GoneCount == allowed.Length)
                    NotifyProcessAlreadyGone();
                else
                    Notify(Loc.F("已结束 {0} 个进程，{1} 个失败：{2}", allowed.Length - results.Failures.Count, results.Failures.Count, results.Failures[0]), NoticeKind.Error);
            }
        });
    }

    public void RequestKillSelected()
    {
        var targets = GetSelectedProcesses();
        if (targets.Length == 0) { Notify(Loc.T("没有选中的进程。"), NoticeKind.Info); return; }
        var allowed = targets.Where(p => !ProcessActions.IsProtected(p.Pid)).ToArray();
        if (allowed.Length == 0)
        {
            Notify(Loc.T("选中的进程均受保护，不能结束。"), NoticeKind.Error);
            return;
        }
        bool simulated = IsDemo.Peek();
        if (!simulated)
        {
            var gone = allowed.Where(p => ProcessActions.IsProcessGone(p.Pid, p.CreateTime100ns)).ToArray();
            if (gone.Length > 0)
            {
                int[] gonePids = gone.Select(p => p.Pid).ToArray();
                var goneSet = new HashSet<int>(gonePids);
                allowed = allowed.Where(p => !goneSet.Contains(p.Pid)).ToArray();
                RefreshAfterAction(gonePids);
                if (allowed.Length == 0)
                {
                    NotifyProcessAlreadyGone();
                    return;
                }
            }
        }
        string title = Loc.T("结束所选进程");
        string message = Loc.F("将结束选中的 {0} 个进程（共 {1} 个，受保护进程会跳过）。未保存的数据可能会丢失。", allowed.Length, targets.Length);
        RequestConfirm(title, message, title, true, async () =>
        {
            if (simulated || IsDemo.Peek()) { Notify(Loc.T("演示数据不会操作系统进程。")); return; }
            var results = await Task.Run(() =>
            {
                var failures = new List<string>();
                int goneCount = 0;
                foreach (var p in allowed)
                {
                    string? error = ProcessActions.Kill(p.Pid, false, p.CreateTime100ns);
                    if (error is not null)
                    {
                        failures.Add($"{p.FriendlyName} (PID {p.Pid}): {error}");
                        if (ProcessActions.IsGoneError(error)) goneCount++;
                    }
                }
                return (Failures: failures, GoneCount: goneCount);
            }).ConfigureAwait(true);
            int[] pids = allowed.Select(p => p.Pid).ToArray();
            if (results.Failures.Count == 0)
            {
                Notify(Loc.F("已结束所选的 {0} 个进程。", allowed.Length), NoticeKind.Success);
                ClearSelection();
                RefreshAfterAction(pids);
            }
            else
            {
                RefreshAfterAction(pids);
                if (results.GoneCount == allowed.Length)
                    NotifyProcessAlreadyGone();
                else
                    Notify(Loc.F("已结束 {0} 个进程，{1} 个失败：{2}", allowed.Length - results.Failures.Count, results.Failures.Count, results.Failures[0]), NoticeKind.Error);
            }
        });
    }

    public void RequestPrioritySelected(uint priorityClass, string label)
    {
        var targets = GetSelectedProcesses();
        if (targets.Length == 0) { Notify(Loc.T("没有选中的进程。"), NoticeKind.Info); return; }
        var allowed = targets.Where(p => !ProcessActions.IsProtected(p.Pid)).ToArray();
        if (allowed.Length == 0)
        {
            Notify(Loc.T("选中的进程均受保护，不能调整优先级。"), NoticeKind.Error);
            return;
        }
        if (!OperatingSystem.IsWindows())
        {
            Notify(Loc.T("当前平台不支持调整进程优先级。"), NoticeKind.Error);
            return;
        }
        bool simulated = IsDemo.Peek();
        RequestConfirm(Loc.T("调整优先级"), Loc.F("将选中的 {0} 个进程优先级设为「{1}」？", allowed.Length, label), Loc.T("应用"), false, async () =>
        {
            if (simulated || IsDemo.Peek()) { Notify(Loc.T("演示数据不会操作系统进程。")); return; }
            var errors = await Task.Run(() =>
            {
                var failures = new List<string>();
                foreach (var p in allowed)
                {
                    string? error = ProcessActions.SetPriority(p.Pid, priorityClass);
                    if (error is not null) failures.Add($"{p.FriendlyName} (PID {p.Pid}): {error}");
                }
                return failures;
            }).ConfigureAwait(true);
            if (errors.Count == 0)
            {
                Notify(Loc.F("已将选中的 {0} 个进程优先级设为「{1}」。", allowed.Length, label), NoticeKind.Success);
                RefreshAfterAction();
            }
            else
            {
                Notify(Loc.F("部分选中进程优先级设置失败：{0}", errors[0]), NoticeKind.Error);
            }
        });
    }

    public void RequestEfficiencySelected(bool enable)
    {
        var targets = GetSelectedProcesses();
        if (targets.Length == 0) { Notify(Loc.T("没有选中的进程。"), NoticeKind.Info); return; }
        var allowed = targets.Where(p => !ProcessActions.IsProtected(p.Pid)).ToArray();
        if (allowed.Length == 0)
        {
            Notify(Loc.T("选中的进程均受保护，不能调整效率模式。"), NoticeKind.Error);
            return;
        }
        if (IsDemo.Peek() || !OperatingSystem.IsWindows())
        {
            Notify(IsDemo.Peek() ? Loc.T("演示数据不会操作系统进程。") : Loc.T("当前平台不支持效率模式。"), NoticeKind.Error);
            return;
        }
        _ = ApplyEfficiencySelectedAsync(allowed, enable);
    }

    async Task ApplyEfficiencySelectedAsync(ProcessInfo[] targets, bool enable)
    {
        var errors = await Task.Run(() =>
        {
            var failures = new List<string>();
            foreach (var p in targets)
            {
                string? error = ProcessActions.SetEfficiencyMode(p.Pid, enable);
                if (error is not null) failures.Add(error);
            }
            return failures;
        }).ConfigureAwait(true);
        if (errors.Count == 0)
        {
            Notify(Loc.F("已为选中的 {0} 个进程{1}效率模式。", targets.Length, enable ? Loc.T("开启") : Loc.T("关闭")), NoticeKind.Success);
            RefreshAfterAction();
        }
        else
        {
            Notify(Loc.F("部分选中进程效率模式调整失败：{0}", errors[0]), NoticeKind.Error);
        }
    }

    public void RequestPriorityRow(ProcessRow row, uint priorityClass, string label)
    {
        var targets = RowMembers(row);
        var allowed = targets.Where(p => !ProcessActions.IsProtected(p.Pid)).ToArray();
        if (allowed.Length == 0)
        {
            Notify(Loc.F("「{0}」中的进程受保护，不能调整优先级。", row.Title), NoticeKind.Error);
            return;
        }
        string message = targets.Length > 1
            ? Loc.F("将「{0}」的 {1} 个进程优先级设为「{2}」？", row.Title, allowed.Length, label)
            : Loc.F("将「{0}」(PID {1}) 的优先级设为「{2}」？", row.Title, allowed[0].Pid, label);
        RequestConfirm(Loc.T("调整优先级"), message, Loc.T("应用"), false, async () =>
        {
            var errors = await Task.Run(() =>
            {
                var failures = new List<string>();
                foreach (var p in allowed)
                {
                    string? error = ProcessActions.SetPriority(p.Pid, priorityClass);
                    if (error is not null) failures.Add($"{p.FriendlyName} (PID {p.Pid}): {error}");
                }
                return failures;
            }).ConfigureAwait(true);
            if (errors.Count == 0)
            {
                Notify(targets.Length > 1 ? Loc.F("「{0}」的 {1} 个进程优先级已设为「{2}」。", row.Title, allowed.Length, label) : Loc.F("{0} 的优先级已设为「{1}」。", row.Title, label), NoticeKind.Success);
                RefreshAfterAction();
            }
            else
            {
                Notify(Loc.F("部分进程优先级设置失败：{0}", errors[0]), NoticeKind.Error);
            }
        });
    }

    public void RequestEfficiencyRow(ProcessRow row, bool enable)
    {
        var targets = RowMembers(row);
        if (targets.Length == 1) { SetEfficiencyMode(targets[0], enable); return; }
        var allowed = targets.Where(p => !ProcessActions.IsProtected(p.Pid)).ToArray();
        if (allowed.Length == 0)
        {
            Notify(Loc.F("「{0}」中的进程受保护，不能调整效率模式。", row.Title), NoticeKind.Error);
            return;
        }
        _ = ApplyEfficiencyRowAsync(row.Title, allowed, enable);
    }

    async Task ApplyEfficiencyRowAsync(string title, ProcessInfo[] targets, bool enable)
    {
        var errors = await Task.Run(() =>
        {
            var failures = new List<string>();
            foreach (var p in targets)
            {
                string? error = ProcessActions.SetEfficiencyMode(p.Pid, enable);
                if (error is not null) failures.Add(error);
            }
            return failures;
        }).ConfigureAwait(true);
        if (errors.Count == 0)
        {
            Notify(Loc.F("已为「{0}」的 {1} 个进程{2}效率模式。", title, targets.Length, enable ? Loc.T("开启") : Loc.T("关闭")), NoticeKind.Success);
            RefreshAfterAction();
        }
        else
        {
            Notify(Loc.F("部分进程效率模式调整失败：{0}", errors[0]), NoticeKind.Error);
        }
    }

    public void RequestOpenFileLocation(ProcessRow row)
    {
        _ = OpenRowLocationAsync(row);
    }

    public void RequestRestartExplorer()
    {
        if (!OperatingSystem.IsWindows())
        {
            Notify(Loc.T("当前平台不支持重启资源管理器。"), NoticeKind.Error);
            return;
        }
        bool simulated = IsDemo.Peek();
        RequestConfirm(
            Loc.T("重启资源管理器"),
            Loc.T("将结束并重新启动 Windows 资源管理器（explorer.exe）。任务栏、开始菜单和已打开的文件夹窗口会短暂消失，未保存的数据可能会丢失。"),
            Loc.T("重启资源管理器"),
            true,
            async () =>
            {
                if (simulated || IsDemo.Peek())
                {
                    Notify(Loc.T("演示数据不会操作系统进程。"));
                    return;
                }
                string? error = await Task.Run(static () => ProcessActions.RestartExplorer()).ConfigureAwait(true);
                if (error is null)
                {
                    Notify(Loc.T("已重新启动 Windows 资源管理器。"), NoticeKind.Success);
                    RefreshAfterAction();
                }
                else
                {
                    Notify(error, NoticeKind.Error);
                }
            });
    }

    /// <summary>Switches the detail pane tab. Handles/fingerprint are loaded lazily only when their tab is opened.</summary>
    public void SelectDetailTab(int tab)
    {
        if (_disposed || tab < DetailTabOverview || tab > DetailTabFingerprint) return;
        if (DetailTab.Peek() == tab) return;
        DetailTab.Value = tab;
        if (tab == DetailTabActivity) StartActivityInspection();
        else if (tab == DetailTabHandles) StartHandlesInspection();
        else if (tab == DetailTabFingerprint) StartFingerprintInspection();
    }

    public void RefreshDetailInspection()
    {
        if (_disposed) return;
        int tab = DetailTab.Peek();
        if (tab == DetailTabActivity) StartActivityInspection();
        else if (tab == DetailTabHandles) StartHandlesInspection();
        else if (tab == DetailTabFingerprint) StartFingerprintInspection();
    }

    void StartActivityInspection()
    {
        int version = Interlocked.Increment(ref _detailRequestVersion);
        int pid = SelectedPid.Peek();
        var snapshot = Snapshot.Peek();
        if (pid == 0 || snapshot.FindProcess(pid) is null)
        {
            DetailActivity.Value = new ProcessActivityInspection(false, null, Localizer.T("请选择一个进程。"));
            return;
        }
        if (IsDemo.Peek())
        {
            DetailActivity.Value = new ProcessActivityInspection(false, null, Localizer.T("演示模式不读取真实端口与文件占用。"));
            return;
        }
        if (!OperatingSystem.IsWindows())
        {
            DetailActivity.Value = new ProcessActivityInspection(false, null, Localizer.T("当前平台不支持查看进程端口与文件占用。"));
            return;
        }
        var pids = new List<int>(8) { pid };
        if (ProcessViewLogic.TryGetApplicationCluster(snapshot, pid, out var members, out _))
        {
            for (int i = 0; i < members.Length && i < 32; i++)
            {
                int memberPid = members[i].Pid;
                if (!pids.Contains(memberPid)) pids.Add(memberPid);
            }
        }
        DetailActivity.Value = new ProcessActivityInspection(true, null, null);
        _ = LoadActivityAsync(version, pids.ToArray(), snapshot);
    }

    async Task LoadActivityAsync(int version, int[] pids, MonitorSnapshot snapshot)
    {
        ProcessActivitySnapshot result;
        try
        {
            result = await Task.Run(() => ProcessActivityService.Load(pids, snapshot)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            result = new ProcessActivitySnapshot(false, Localizer.F("读取端口与文件占用失败：{0}", ex.Message),
                null, null, [], [], 0, false);
        }
        if (_disposed || version != Volatile.Read(ref _detailRequestVersion)) return;
        DetailActivity.Value = new ProcessActivityInspection(false, result, result.Success ? null : result.Error ?? Localizer.T("读取端口与文件占用失败。"));
    }

    void StartHandlesInspection()
    {
        int version = Interlocked.Increment(ref _detailRequestVersion);
        int pid = SelectedPid.Peek();
        if (pid == 0 || Snapshot.Peek().FindProcess(pid) is null)
        {
            DetailHandles.Value = new ProcessHandlesInspection(false, null, Loc.T("请选择一个进程。"));
            return;
        }
        if (IsDemo.Peek())
        {
            DetailHandles.Value = new ProcessHandlesInspection(false, null, Loc.T("演示模式不读取真实句柄。"));
            return;
        }
        if (!OperatingSystem.IsWindows())
        {
            DetailHandles.Value = new ProcessHandlesInspection(false, null, Loc.T("当前平台不支持查看进程句柄。"));
            return;
        }
        DetailHandles.Value = new ProcessHandlesInspection(true, null, null);
        _ = LoadHandlesAsync(version, pid);
    }

    async Task LoadHandlesAsync(int version, int pid)
    {
        ProcessHandleSnapshot result;
        try
        {
            result = await Task.Run(() => ProcessHandleService.Load(pid)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            result = new ProcessHandleSnapshot(false, Localizer.F("读取进程句柄失败：{0}", ex.Message), [], 0, false);
        }
        if (_disposed || version != Volatile.Read(ref _detailRequestVersion)) return;
        DetailHandles.Value = new ProcessHandlesInspection(false, result, result.Success ? null : result.Error ?? Loc.T("读取句柄失败。"));
    }

    void StartFingerprintInspection()
    {
        int version = Interlocked.Increment(ref _detailRequestVersion);
        int pid = SelectedPid.Peek();
        if (pid == 0 || Snapshot.Peek().FindProcess(pid) is null)
        {
            DetailFingerprint.Value = new ProcessFingerprintInspection(false, null, Loc.T("请选择一个进程。"));
            return;
        }
        if (IsDemo.Peek())
        {
            DetailFingerprint.Value = new ProcessFingerprintInspection(false, null, Loc.T("演示模式没有真实可执行文件指纹。"));
            return;
        }
        DetailFingerprint.Value = new ProcessFingerprintInspection(true, null, null);
        _ = LoadFingerprintAsync(version, pid);
    }

    async Task LoadFingerprintAsync(int version, int pid)
    {
        ProcessFingerprint? result = null;
        string? error = null;
        try
        {
            (result, error) = await Task.Run(() =>
            {
                string? path = ProcessActions.TryGetPath(pid);
                if (string.IsNullOrEmpty(path))
                    return ((ProcessFingerprint?)null, (string?)Localizer.T("无法读取进程的可执行文件路径（可能需要更高权限或进程已退出）。"));
                if (!File.Exists(path))
                    return (null, Localizer.F("可执行文件已不存在：{0}", path));
                try
                {
                    return (ProcessFingerprintService.Compute(path), null);
                }
                catch (Exception ex)
                {
                    return (null, Localizer.F("计算文件指纹失败：{0}", ex.Message));
                }
            }).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            error = Localizer.F("计算文件指纹失败：{0}", ex.Message);
        }
        if (_disposed || version != Volatile.Read(ref _detailRequestVersion)) return;
        DetailFingerprint.Value = new ProcessFingerprintInspection(false, result, error);
    }

    async Task OpenRowLocationAsync(ProcessRow row)
    {
        string? error = await Task.Run(() => ProcessActions.OpenFileLocation(row.Process.Pid)).ConfigureAwait(true);
        if (error is null) Notify(Loc.F("已打开 {0} 的文件位置。", row.Title), NoticeKind.Success);
        else Notify(error, NoticeKind.Error);
    }

    /// <summary>Builds tab-separated clipboard text for a multi-process selection (deterministic name/PID order).</summary>
    public static string BuildSelectedProcessesClipboardText(IReadOnlyList<ProcessInfo> processes)
    {
        if (processes.Count == 0) return string.Empty;
        var ordered = processes.OrderBy(p => p.FriendlyName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Pid).ToArray();
        var sb = new StringBuilder(ordered.Length * 80);
        sb.Append(Loc.T("名称")).Append('\t')
            .Append("PID").Append('\t')
            .Append("CPU").Append('\t')
            .Append(Loc.T("内存")).Append('\t')
            .AppendLine(Loc.T("提交内存"));
        for (int i = 0; i < ordered.Length; i++)
        {
            var p = ordered[i];
            sb.Append(p.FriendlyName).Append('\t')
                .Append(p.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\t')
                .Append(Formatting.Percent(p.CpuPercent)).Append('\t')
                .Append(Formatting.Bytes(p.EffectivePrivateWorkingSetBytes)).Append('\t')
                .AppendLine(Formatting.Bytes(p.CommitBytes));
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Builds clipboard text for a context-menu Copy action without touching the clipboard itself.</summary>
    public static string BuildRowClipboardText(ProcessRow row, string mode)
    {
        var members = RowMembers(row);
        switch (mode)
        {
            case "name":
                return row.Title;
            case "pid":
                return row.Process.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture);
            case "path":
                return ProcessActions.TryGetPath(row.Process.Pid) ?? string.Empty;
            case "details":
            {
                var sb = new StringBuilder();
                if (members.Length > 1)
                {
                    var agg = ProcessViewLogic.Aggregate(members);
                    sb.AppendLine(Loc.F("应用: {0}（{1} 个进程）", row.Title, members.Length));
                    sb.Append(Loc.T("内存（专用工作集合计）: ")).AppendLine(Formatting.Bytes(agg.PrivateWorkingSetBytes));
                    sb.Append(Loc.T("提交内存合计: ")).AppendLine(Formatting.Bytes(agg.CommitBytes));
                    sb.Append(Loc.T("完整工作集合计: ")).AppendLine(Formatting.Bytes(agg.WorkingSetBytes));
                    sb.Append(Loc.T("CPU 合计: ")).AppendLine(Formatting.Percent(agg.CpuPercent));
                    sb.Append(Loc.T("GPU 合计: ")).AppendLine(Formatting.Percent(agg.GpuPercent));
                    sb.Append(Loc.T("线程 / 句柄: ")).Append(agg.Threads.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(" / ").AppendLine(agg.Handles.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    sb.AppendLine();
                    foreach (var p in members)
                    {
                        sb.Append("PID ").Append(p.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture))
                            .Append(" · ").Append(p.FriendlyName)
                            .Append(Loc.T(" · 内存 ")).Append(Formatting.Bytes(p.EffectivePrivateWorkingSetBytes))
                            .Append(Loc.T(" · 提交 ")).AppendLine(Formatting.Bytes(p.CommitBytes));
                    }
                    return sb.ToString().TrimEnd();
                }
                var proc = members[0];
                sb.Append(Loc.T("名称: ")).AppendLine(proc.FriendlyName);
                sb.Append(Loc.T("映像: ")).AppendLine(proc.Name);
                sb.Append("PID: ").AppendLine(proc.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture));
                sb.Append(Loc.T("内存（专用工作集）: ")).AppendLine(Formatting.Bytes(proc.EffectivePrivateWorkingSetBytes));
                sb.Append(Loc.T("提交内存: ")).AppendLine(Formatting.Bytes(proc.CommitBytes));
                sb.Append(Loc.T("完整工作集: ")).AppendLine(Formatting.Bytes(proc.WorkingSetBytes));
                sb.Append("CPU: ").AppendLine(Formatting.Percent(proc.CpuPercent));
                sb.Append("GPU: ").AppendLine(Formatting.Percent(proc.GpuPercent));
                sb.Append(Loc.T("线程: ")).AppendLine(proc.Threads.ToString(System.Globalization.CultureInfo.InvariantCulture));
                sb.Append(Loc.T("句柄: ")).AppendLine(proc.Handles.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return sb.ToString().TrimEnd();
            }
            default:
                return string.Empty;
        }
    }

    public void ChangePriority(ProcessInfo process, uint priorityClass, string label)
    {
        if (ProcessActions.IsProtected(process.Pid))
        {
            Notify(Loc.T("该进程受保护，不能调整优先级。"), NoticeKind.Error);
            return;
        }
        RequestConfirm(Loc.T("调整优先级"), Loc.F("将「{0}」(PID {1}) 的优先级设为「{2}」？", process.FriendlyName, process.Pid, label), Loc.T("应用"), false, async () =>
        {
            string? error = await Task.Run(() => ProcessActions.SetPriority(process.Pid, priorityClass)).ConfigureAwait(false);
            if (error is null)
            {
                Notify(Loc.F("{0} 的优先级已设为「{1}」。", process.FriendlyName, label), NoticeKind.Success);
                RefreshAfterAction();
            }
            else
            {
                Notify(error, NoticeKind.Error);
            }
        });
    }

    public void SetEfficiencyMode(ProcessInfo process, bool enable)
    {
        if (ProcessActions.IsProtected(process.Pid))
        {
            Notify(Loc.T("该进程受保护，不能调整效率模式。"), NoticeKind.Error);
            return;
        }
        _ = ApplyEfficiencyAsync(process, enable);
    }

    async Task ApplyEfficiencyAsync(ProcessInfo process, bool enable)
    {
        string? error = await Task.Run(() => ProcessActions.SetEfficiencyMode(process.Pid, enable)).ConfigureAwait(false);
        if (error is null)
        {
            Notify(Loc.F("{0} 的效率模式已{1}。", process.FriendlyName, enable ? Loc.T("开启") : Loc.T("关闭")), NoticeKind.Success);
            RefreshAfterAction();
        }
        else
        {
            Notify(error, NoticeKind.Error);
        }
    }

    public void RequestDisconnect(ConnectionInfo connection)
    {
        RequestConfirm(Loc.T("断开连接"), Loc.F("将断开 {0} → {1}（{2}，PID {3}）？", connection.LocalEndpoint, connection.RemoteEndpoint, connection.FriendlyName, connection.Pid), Loc.T("断开"), true, async () =>
        {
            string? error = await Task.Run(() => ConnectionCatalog.Disconnect(connection)).ConfigureAwait(false);
            if (error is null) Notify(Loc.T("连接已断开。"), NoticeKind.Success);
            else Notify(error, NoticeKind.Error);
        });
    }

    public void OpenUpdateDialog()
    {
        ContextMenu.Value = null;
        UpdateDialogOpen.Value = true;
        if (OperatingSystem.IsWindows() && _preferences is not null && AvailableUpdate.Peek() is null && !UpdateChecking.Peek() && !UpdateDownloading.Peek() && Volatile.Read(ref _updateCheckingFlag) == 0)
            _ = CheckForUpdatesAsync(silent: false);
    }

    public void CloseUpdateDialog() => UpdateDialogOpen.Value = false;

    public void ToggleAutoUpdate()
    {
        bool next = !UpdateAutoUpdate.Peek();
        UpdateAutoUpdate.Value = next;
        SavePreferences();
        Notify(next ? Loc.T("已开启默认自动更新。") : Loc.T("已关闭默认自动更新，仍可手动检查更新。"), NoticeKind.Info);
        if (next && AvailableUpdate.Peek() is { } release && string.IsNullOrEmpty(UpdateDownloadPath.Peek()))
            DownloadUpdateInternal(release, silent: true);
    }

    public void ToggleAllowPrerelease()
    {
        bool next = !UpdateAllowPrerelease.Peek();
        UpdateAllowPrerelease.Value = next;
        SavePreferences();
        AvailableUpdate.Value = null;
        UpdateDownloadPath.Value = null;
        UpdateSecurityNote.Value = null;
        Notify(next ? Loc.T("已允许后续更新（包含预发布版本）。") : Loc.T("已关闭预发布更新，仅检查稳定版本。"), NoticeKind.Info);
        if (UpdateDialogOpen.Peek() && _preferences is not null && Volatile.Read(ref _updateCheckingFlag) == 0)
            _ = CheckForUpdatesAsync(silent: false);
    }

    public void CheckForUpdates(bool silent) => _ = CheckForUpdatesAsync(silent);

    public async Task CheckForUpdatesAsync(bool silent)
    {
        if (!OperatingSystem.IsWindows()) return;
        if (Interlocked.Exchange(ref _updateCheckingFlag, 1) == 1) return;
        UpdateChecking.Value = true;
        UpdateError.Value = null;
        UpdateSecurityNote.Value = null;
        if (!silent) UpdateStatus.Value = Loc.T("正在检查更新…");
        try
        {
            var result = await Task.Run(() => UpdateService.CheckAsync(AppVersion, UpdateAllowPrerelease.Peek())).ConfigureAwait(true);
            UpdateChecking.Value = false;
            if (!result.Success)
            {
                UpdateSecurityNote.Value = null;
                UpdateError.Value = result.Error ?? Loc.T("未知错误");
                UpdateStatus.Value = Loc.T("检查更新失败，请检查网络连接。");
                if (!silent) Notify(Loc.T("检查更新失败，请检查网络连接。"), NoticeKind.Error);
                return;
            }
            if (result.Release is { } release)
            {
                // Never race a manual re-check against an in-flight background download.
                if (Volatile.Read(ref _updateDownloadingFlag) == 0)
                    UpdateService.CleanupOldDownloads(UpdateCacheDirectory(), UpdateService.PackageFileName(release));
                AvailableUpdate.Value = release;
                UpdateError.Value = null;
                UpdateStatus.Value = Loc.F("发现新版本 {0}。", release.Tag);
                if (!silent) Notify(Loc.F("发现新版本 {0}。", release.Tag), NoticeKind.Info);
                if (UpdateAutoUpdate.Peek() && string.IsNullOrEmpty(UpdateDownloadPath.Peek()))
                    DownloadUpdateInternal(release, silent: true);
            }
            else
            {
                AvailableUpdate.Value = null;
                UpdateDownloadPath.Value = null;
                if (Volatile.Read(ref _updateDownloadingFlag) == 0)
                    UpdateService.CleanupOldDownloads(UpdateCacheDirectory());
                UpdateStatus.Value = Loc.F("当前已是最新版本（v{0}）。", AppVersion);
                if (!silent) Notify(Loc.T("当前已是最新版本。"), NoticeKind.Success);
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Record("update", "Failed to check for updates.", ex);
            UpdateChecking.Value = false;
            UpdateError.Value = ex.Message;
            UpdateStatus.Value = Loc.T("检查更新失败，请检查网络连接。");
            if (!silent) Notify(Loc.T("检查更新失败，请检查网络连接。"), NoticeKind.Error);
        }
        finally
        {
            UpdateChecking.Value = false;
            Interlocked.Exchange(ref _updateCheckingFlag, 0);
        }
    }

    public void DownloadUpdate(bool silent)
    {
        if (!OperatingSystem.IsWindows()) return;
        if (AvailableUpdate.Peek() is { } release) DownloadUpdateInternal(release, silent);
    }

    void DownloadUpdateInternal(UpdateRelease release, bool silent)
    {
        if (Interlocked.Exchange(ref _updateDownloadingFlag, 1) == 1) return;
        _ = DownloadUpdateAsync(release, silent);
    }

    static string UpdateCacheDirectory()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root)) root = Path.GetTempPath();
        return Path.Combine(root, "Awam", "updates");
    }

    async Task DownloadUpdateAsync(UpdateRelease release, bool silent)
    {
        UpdateDownloading.Value = true;
        UpdateDownloadProgress.Value = 0;
        UpdateError.Value = null;
        UpdateSecurityNote.Value = null;
        UpdateStatus.Value = Loc.F("正在下载 {0}…", release.Tag);
        try
        {
            string dir = UpdateCacheDirectory();
            // Reuse a previously downloaded package when it still matches release metadata; this avoids
            // re-downloading the same ~19 MB exe on every launch before the user clicks Apply. Hashing is
            // intentionally off the UI thread so cached startup checks stay smooth.
            string? cached = await Task.Run(() => UpdateService.TryReuseVerifiedDownload(release, dir)).ConfigureAwait(true);
            if (cached is not null)
            {
                var cachedInspection = await Task.Run(() => UpdateInstaller.InspectPackage(cached)).ConfigureAwait(true);
                if (cachedInspection.Verdict != UpdatePackageVerdict.Rejected)
                {
                    UpdateSecurityNote.Value = cachedInspection.Status;
                    UpdateDownloadPath.Value = cached;
                    UpdateDownloadProgress.Value = 100;
                    UpdateStatus.Value = Loc.F("更新 {0} 已下载，可应用并重启。", release.Tag);
                    if (!silent)
                        Notify(cachedInspection.Verdict == UpdatePackageVerdict.UnsignedPackage ? cachedInspection.Status : Loc.T("更新包已下载完成并通过签名校验。"), NoticeKind.Success);
                    return;
                }
                UpdateService.DeleteDownload(cached);
            }
            var progress = new Progress<double>(p => UpdateDownloadProgress.Value = p);
            string path = await UpdateService.DownloadAsync(release, dir, progress).ConfigureAwait(true);
            var inspection = await Task.Run(() => UpdateInstaller.InspectPackage(path)).ConfigureAwait(true);
            UpdateSecurityNote.Value = inspection.Status;
            if (inspection.Verdict == UpdatePackageVerdict.Rejected)
            {
                UpdateService.DeleteDownload(path);
                UpdateDownloadPath.Value = null;
                UpdateDownloadProgress.Value = 0;
                UpdateError.Value = inspection.Status;
                UpdateStatus.Value = Loc.T("更新包签名校验失败，已阻止应用。");
                if (!silent) Notify(inspection.Status, NoticeKind.Error);
                return;
            }
            UpdateDownloadPath.Value = path;
            UpdateDownloadProgress.Value = 100;
            UpdateStatus.Value = Loc.F("更新 {0} 已下载，可应用并重启。", release.Tag);
            if (!silent) Notify(inspection.Verdict == UpdatePackageVerdict.UnsignedPackage ? inspection.Status : Loc.T("更新包已下载完成并通过签名校验。"), NoticeKind.Success);
        }
        catch (Exception ex)
        {
            ErrorLog.Record("update", "Failed to download or verify the update.", ex);
            string message = ex.Message.Contains("404", StringComparison.Ordinal)
                ? Loc.T("下载地址暂不可用（HTTP 404）：版本资源可能尚未上传，请稍后重试。")
                : ex.Message;
            UpdateError.Value = message;
            UpdateStatus.Value = Loc.T("下载更新失败。");
            if (!silent) Notify(Loc.F("下载更新失败：{0}", message), NoticeKind.Error);
        }
        finally
        {
            UpdateDownloading.Value = false;
            Interlocked.Exchange(ref _updateDownloadingFlag, 0);
        }
    }

    public void ApplyUpdate()
    {
        if (!OperatingSystem.IsWindows()) return;
        if (UpdateDownloading.Peek())
        {
            string waiting = Loc.T("更新仍在下载中，请等待下载完成后再应用。");
            UpdateError.Value = waiting;
            Notify(waiting, NoticeKind.Info);
            return;
        }
        if (Volatile.Read(ref _updateApplyingFlag) != 0) return;
        if (UpdateDownloadPath.Peek() is not { Length: > 0 } path) return;
        var release = AvailableUpdate.Peek();
        _ = InspectAndApplyUpdateAsync(path, release);
    }

    async Task InspectAndApplyUpdateAsync(string path, UpdateRelease? release)
    {
        // Authenticode inspection reads and hashes the full package; keep it off the UI thread.
        var inspection = await Task.Run(() => UpdateInstaller.InspectPackage(path)).ConfigureAwait(true);
        if (_disposed) return;
        UpdateSecurityNote.Value = inspection.Status;
        if (inspection.Verdict == UpdatePackageVerdict.Rejected)
        {
            UpdateError.Value = inspection.Status;
            Notify(inspection.Status, NoticeKind.Error);
            return;
        }
        if (inspection.Verdict == UpdatePackageVerdict.UnsignedPackage)
        {
            RequestConfirm(
                Loc.T("应用未签名更新"),
                Loc.T("下载的更新包没有可验证的 Authenticode 数字签名。请确认来源可信；应用后 Awam 将退出并替换当前可执行文件，此操作不可撤销。"),
                Loc.T("仍要应用"),
                destructive: true,
                () => { CommitUpdate(path, release); return Task.CompletedTask; });
            return;
        }
        CommitUpdate(path, release);
    }

    void CommitUpdate(string path, UpdateRelease? release)
    {
        if (Interlocked.Exchange(ref _updateApplyingFlag, 1) == 1) return;
        if (UpdateDownloading.Peek())
        {
            Interlocked.Exchange(ref _updateApplyingFlag, 0);
            string waiting = Loc.T("更新仍在下载中，请等待下载完成后再应用。");
            UpdateError.Value = waiting;
            Notify(waiting, NoticeKind.Info);
            return;
        }
        string? error = UpdateInstaller.ApplyAndRestart(path, release);
        if (error is not null)
        {
            Interlocked.Exchange(ref _updateApplyingFlag, 0);
            Notify(Loc.F("应用更新失败：{0}", error), NoticeKind.Error);
        }
        else Notify(Loc.T("正在重启应用以完成更新…"), NoticeKind.Info);
    }

    /// <summary>
    /// Watches briefly for the post-restart marker written by the update helper. Failures after the helper
    /// relaunches the previous build are surfaced as a toast instead of only living in a log file.
    /// </summary>
    public void BeginUpdateStatusWatch()
    {
        if (!OperatingSystem.IsWindows()) return;
        if (Interlocked.Exchange(ref _updateStatusWatchFlag, 1) == 1) return;
        _ = WatchUpdateStatusAsync();
    }

    async Task WatchUpdateStatusAsync()
    {
        await Task.Delay(2200).ConfigureAwait(false);
        string? status = UpdateInstaller.ConsumeStatus();
        if (string.IsNullOrEmpty(status)) return;
        void ApplyStatus()
        {
            if (_disposed) return;
            if (status.StartsWith("error:", StringComparison.OrdinalIgnoreCase))
            {
                string detail = status["error:".Length..].Trim();
                string message = Loc.F("应用更新失败：{0}", detail);
                UpdateError.Value = detail;
                UpdateStatus.Value = message;
                ErrorLog.Record("update", "Update helper reported failure: " + detail);
                Notify(message, NoticeKind.Error);
            }
            else
            {
                ErrorLog.Record("update", "Update helper completed: " + status);
            }
        }
        try
        {
            var dispatcher = _dispatcher;
            if (dispatcher is not null && !dispatcher.CheckAccess()) dispatcher.Post(ApplyStatus);
            else ApplyStatus();
        }
        catch
        {
            // The window may already be closing when the post-restart marker arrives.
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopSampleWatchdog();
        Interlocked.Exchange(ref _pendingUiSnapshot, null);
        lock (_engineGate)
        {
            _running = false;
            Engine.SnapshotProduced -= OnEngineSnapshot;
            _journal?.Flush();
            Engine.Dispose();
        }
        try { _trayCardHost?.Hide(); } catch { }
        try { _desktopWidgetHost?.CloseWindow(); } catch { }
        try { _pluginPetHost?.CloseWindow(); } catch { }
        Interlocked.Increment(ref _pluginRunVersion);
        Interlocked.Exchange(ref _pluginAnalyzingFlag, 0);
        _pluginPetReactionTimer?.Dispose();
        _pluginPetReactionTimer = null;
        Interlocked.Increment(ref _pluginPetBubbleVersion);
        _pluginPetBubbleTimer?.Dispose();
        _pluginPetBubbleTimer = null;
        _globalShortcut?.Dispose();
        _globalShortcut = null;
        _tray?.Dispose();
        _tray = null;
        _journal?.Dispose();
        _noticeTimer?.Dispose();
        _noticeTimer = null;
    }
}
