using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.Threading;
using AwAUI.UI;

namespace Awam.App;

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

/// <summary>
/// UI-facing application state. Discrete structural state lives in AwAUI <see cref="State{T}"/>; monitoring goes through
/// a single immutable <see cref="MonitorSnapshot"/> state so every component that reads it updates once per sample.
/// </summary>
public sealed class AwamStore : IDisposable
{
    public static readonly int[] IntervalOptions = [500, 1000, 2000, 5000];
    public const int DemoInitialTick = 17331; // 24 h at 5 s + a dense 64 s tail at 1 s
    static readonly AwamPage[] s_pages = Enum.GetValues<AwamPage>();

    readonly HashSet<string> _collapsedGroups = new(StringComparer.Ordinal) { "group:sys" };
    readonly object _engineGate = new();
    readonly LeakTracker _leakTracker = new();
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
    TrayStatus? _tray;
    LeakFinding? _demoLeak;

    public AwamStore(MonitorEngine engine, HardwareInfo hardware, bool primeSnapshot = false, HistoryJournal? journal = null)
    {
        Engine = engine;
        Hardware = hardware;
        _journal = journal;
        IsDemo = new State<bool>(engine.Sampler.IsDemo);
        // Real mode restores retained disk-backed history before the first snapshot is published, so sparklines,
        // performance charts and the history page immediately continue from the previous session.
        if (_journal is not null && !engine.Sampler.IsDemo && engine.History.Count == 0)
            _journal.Load(engine.History, DateTimeOffset.Now);
        MonitorSnapshot initial = MonitorSnapshot.Empty;
        if (primeSnapshot) initial = engine.SampleOnce();
        if (initial.IsDemo) _demoLeak = BuildDemoLeak(initial);
        Snapshot = new State<MonitorSnapshot>(initial);
        engine.SnapshotProduced += OnEngineSnapshot;
        ProcessIcons.OnResolved = ScheduleIconRefresh;
    }

    /// <summary>Wires the desktop platform's tray icon service and UI dispatcher once the host window is ready.</summary>
    public void AttachPlatform(PlatformBackend platform)
    {
        if (_platformAttached || _disposed) return;
        _platformAttached = true;
        _dispatcher = platform.Dispatcher;
        try
        {
            if (platform.GetService<TrayIconProvider>() is { } provider)
            {
                _tray = new TrayStatus(this, platform);
                _tray.Update(Snapshot.Peek());
                _tray.RefreshState(Paused.Peek());
            }
        }
        catch
        {
            _tray?.Dispose();
            _tray = null;
        }
        if (_pendingShowWindow)
        {
            _pendingShowWindow = false;
            ShowMainWindow();
        }
    }

    public TrayStatus? Tray => _tray;
    public int ShowWindowRequests { get; private set; }
    public bool ExitRequestedByTray => _exitRequestedByTray;

    /// <summary>Restores, activates and brings the main window to the foreground (tray click / second launch).</summary>
    public void ShowMainWindow()
    {
        if (_disposed) return;
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.Post(ShowMainWindow);
            return;
        }
        if (_dispatcher is null && HostWindow is not null)
        {
            _pendingShowWindow = true;
            return;
        }
        ShowWindowRequests++;
        try
        {
            if (HostWindow is { IsClosed: false } window) window.BringToFront();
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
            LayoutVersion.Update(v => v + 1);
        });
    }

    public HistoryJournal? Journal => _journal;
    public bool HistoryPersistenceEnabled => _journal is not null && !IsDemo.Peek();
    public string? HistoryDirectory => _journal?.DirectoryPath;
    public string? HistoryPersistenceError => _journal?.LastError;

    /// <summary>Forces pending real samples to disk (used by diagnostics/tests and on shutdown).</summary>
    public void FlushHistory() => _journal?.Flush();

    /// <summary>Assigned by the desktop application after the main Window is created; null in headless single-view sessions.</summary>
    public Window? HostWindow { get; set; }

    public MonitorEngine Engine { get; private set; }
    public HardwareInfo Hardware { get; private set; }
    public HistoryStore History => Engine.History;
    public CoreUsageHistory CoreHistory => Engine.CoreHistory;
    public bool IsRunning => _running;

    /// <summary>Element ref of the header search input, used by the Ctrl+F shortcut.</summary>
    public Ref<Element> SearchInputRef { get; } = new();

    public State<MonitorSnapshot> Snapshot { get; }
    public State<AwamPage> Page { get; } = new(AwamPage.Processes);
    public State<ProcessViewMode> ViewMode { get; } = new(ProcessViewMode.Applications);
    public State<string> Query { get; } = new(string.Empty);
    public State<ProcessSortColumn> SortColumn { get; } = new(ProcessSortColumn.Name);
    public State<bool> SortDescending { get; } = new(false);
    public State<int> SelectedPid { get; } = new(0);
    public State<int> LayoutVersion { get; } = new(0);
    public State<int> PerformanceDevice { get; } = new(0);
    public State<bool> ReduceMotion { get; } = new(false);
    public State<bool> IsLight { get; } = new(true);
    public State<bool> Paused { get; } = new(false);
    public State<int> IntervalMs { get; } = new(1000);
    public State<bool> IsDemo { get; }
    public State<string?> NoticeText { get; } = new((string?)null);
    public State<NoticeKind> NoticeKindState { get; } = new(NoticeKind.Info);
    public State<PendingAction?> Pending { get; } = new((PendingAction?)null);
    public State<ContextMenuRequest?> ContextMenu { get; } = new((ContextMenuRequest?)null);
    public State<bool> ContextPriorityOpen { get; } = new(false);
    public const string AppVersion = "0.7.0";
    public State<bool> IsMaximized { get; } = new(false);
    public State<bool> IsPinned { get; } = new(false);
    /// <summary>True while the main window is the active (focused) window.</summary>
    public State<bool> IsWindowActive { get; } = new(true);
    public State<ProcessTableLayout> TableLayout { get; } = new(ProcessTableLayout.Default);
    public State<UpdateRelease?> AvailableUpdate { get; } = new((UpdateRelease?)null);
    public State<bool> UpdateDialogOpen { get; } = new(false);
    public State<bool> UpdateChecking { get; } = new(false);
    public State<bool> UpdateDownloading { get; } = new(false);
    public State<double> UpdateDownloadProgress { get; } = new(0);
    public State<string?> UpdateDownloadPath { get; } = new((string?)null);
    public State<string?> UpdateError { get; } = new((string?)null);
    public State<string?> UpdateStatus { get; } = new((string?)null);
    public State<bool> UpdateAutoUpdate { get; } = new(true);
    public State<bool> UpdateAllowPrerelease { get; } = new(true);
    UserPreferences? _preferences;
    int _updateCheckingFlag;
    int _updateDownloadingFlag;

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

    public void EndHeaderDrag() => _headerDragColumn = null;

    public bool ConsumeSortSuppression()
    {
        bool suppressed = _suppressSortClick;
        _suppressSortClick = false;
        return suppressed;
    }

    public void BeginColumnResize(ProcessSortColumn column, double x)
    {
        _resizeColumn = column;
        _resizeStartX = x;
        _resizeStartWidth = TableLayout.Peek().Width(column);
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
        _resizeColumn = null;
    }

    public void ResetTableLayout()
    {
        TableLayout.Value = ProcessTableLayout.Default;
        LayoutVersion.Value = LayoutVersion.Peek() + 1;
    }

    public ChartPalette Palette => IsLight.Value ? ChartPalette.Light : ChartPalette.Dark;
    public AppLanguage Language => Loc.Current;

    public void AttachPreferences(UserPreferences preferences)
    {
        _preferences = preferences;
        Loc.Set(preferences.Language);
        IsLight.Value = preferences.IsLight;
        ReduceMotion.Value = preferences.ReduceMotion;
        UpdateAutoUpdate.Value = preferences.AutoUpdate;
        UpdateAllowPrerelease.Value = preferences.AllowPrerelease;
    }

    void SavePreferences()
    {
        if (_preferences is null) return;
        _preferences.Language = Loc.Current;
        _preferences.IsLight = IsLight.Peek();
        _preferences.ReduceMotion = ReduceMotion.Peek();
        _preferences.AutoUpdate = UpdateAutoUpdate.Peek();
        _preferences.AllowPrerelease = UpdateAllowPrerelease.Peek();
        _preferences.Save();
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
        var native = SystemSamplerFactory.Create(false);
        var nativeEngine = new MonitorEngine(native);
        return new AwamStore(nativeEngine, SystemSamplerFactory.GetHardware(false, native), primeSnapshot: false, journal: journal);
    }

    static MonitorEngine CreateDemoEngine()
    {
        var now = DateTimeOffset.Now;
        var sampler = new DemoSystemSampler(now, initialTick: DemoInitialTick);
        var engine = new MonitorEngine(sampler, new HistoryStore());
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
        if (snapshot.IsDemo)
        {
            _demoLeak = BuildDemoLeak(snapshot);
        }
        else
        {
            _demoLeak = null;
            _leakTracker.Observe(snapshot);
        }
        Snapshot.Value = snapshot;
        _journal?.Enqueue(snapshot);
        _tray?.Update(snapshot);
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
            Engine.IsPaused = Paused.Value;
            Engine.Start();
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

    void RefreshAfterAction()
    {
        if (_disposed) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(280).ConfigureAwait(false);
                var snap = Engine.SampleOnce();
                OnEngineSnapshot(snap);
            }
            catch { }
        });
    }

    public void SetPaused(bool paused)
    {
        Paused.Value = paused;
        Engine.IsPaused = paused;
        _tray?.RefreshState(paused);
        Notify(paused ? Loc.T("已暂停采样，界面保留最后一帧数据。") : Loc.T("已恢复采样。"), NoticeKind.Info);
    }

    public void SetInterval(int intervalMs)
    {
        if (Array.IndexOf(IntervalOptions, intervalMs) < 0) return;
        IntervalMs.Value = intervalMs;
        lock (_engineGate)
        {
            Engine.Interval = TimeSpan.FromMilliseconds(intervalMs);
            if (_running)
            {
                Engine.Stop();
                Engine.IsPaused = Paused.Value;
                Engine.Start();
            }
        }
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
            _running = false;
            Engine.Stop();
            Engine.SnapshotProduced -= OnEngineSnapshot;
            _journal?.Flush(); // persist pending real samples before swapping the engine
            _leakTracker.Reset();
            _demoLeak = null;
            ContextMenu.Value = null;
            Engine.Dispose();

            if (demo)
            {
                Engine = CreateDemoEngine();
                Hardware = DemoSnapshotFactory.DemoHardware;
            }
            else
            {
                var native = SystemSamplerFactory.Create(false);
                var liveEngine = new MonitorEngine(native);
                if (_journal is not null && liveEngine.History.Count == 0)
                    _journal.Load(liveEngine.History, DateTimeOffset.Now);
                restoredSamples = liveEngine.History.Count;
                Engine = liveEngine;
                Hardware = SystemSamplerFactory.GetHardware(false, native);
            }
            Engine.Interval = TimeSpan.FromMilliseconds(IntervalMs.Peek());
            Engine.IsPaused = Paused.Peek();
            Engine.SnapshotProduced += OnEngineSnapshot;
            IsDemo.Value = demo;

            if (demo)
            {
                var demoSnapshot = Engine.SampleOnce();
                _demoLeak = BuildDemoLeak(demoSnapshot);
                Snapshot.Value = demoSnapshot;
            }
            else
            {
                Snapshot.Value = MonitorSnapshot.Empty;
                OnEngineSnapshot(Engine.SampleOnce());
            }
            SelectedPid.Value = 0;
            LayoutVersion.Value = LayoutVersion.Peek() + 1;
            _tray?.Update(Snapshot.Peek());
            if (wasRunning)
            {
                _running = true;
                Engine.Start();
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

    public void ToggleTheme()
    {
        IsLight.Value = !IsLight.Peek();
        ArcDesign.Apply(this);
        SavePreferences();
    }

    public void SetPinned(bool pinned)
    {
        IsPinned.Value = pinned;
        if (HostWindow is { } window) window.Topmost = pinned;
    }

    public void Navigate(AwamPage page) => Page.Value = page;

    public void CyclePage(int delta)
    {
        int current = Array.IndexOf(s_pages, Page.Peek());
        if (current < 0) current = 0;
        int next = ((current + delta) % s_pages.Length + s_pages.Length) % s_pages.Length;
        Page.Value = s_pages[next];
    }

    public void FocusSearch() => SearchInputRef.Current?.Focus();

    /// <summary>
    /// Process-level keyboard shortcuts (active while the Awam window has focus; not OS-global hotkeys).
    /// Returns true when the key was consumed. Global registration (for example Ctrl+Alt+Esc) is a future item.
    /// </summary>
    public bool HandleShortcut(KeyEvent e)
    {
        bool ctrl = (e.Modifiers & KeyModifiers.Control) != 0;
        bool shift = (e.Modifiers & KeyModifiers.Shift) != 0;
        string key = e.Key;
        if (string.IsNullOrEmpty(key)) return false;
        if (key.Equals("Escape", StringComparison.OrdinalIgnoreCase))
        {
            if (ContextMenu.Peek() is not null) { CloseRowContextMenu(); return true; }
            if (Pending.Peek() is not null) { DismissPending(); return true; }
            return false;
        }
        if (key.Equals("F5", StringComparison.OrdinalIgnoreCase))
        {
            RefreshNow();
            return true;
        }
        if (!ctrl) return false;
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
            if (index < s_pages.Length)
            {
                Page.Value = s_pages[index];
                return true;
            }
        }
        return false;
    }

    public void SetQuery(string value) => Query.Value = value ?? string.Empty;

    public void SetViewMode(ProcessViewMode mode)
    {
        if (ViewMode.Value == mode) return;
        ViewMode.Value = mode;
        LayoutVersion.Value = LayoutVersion.Peek() + 1;
    }

    public void SetSort(ProcessSortColumn column)
    {
        if (SortColumn.Value == column)
            SortDescending.Value = !SortDescending.Peek();
        else
        {
            SortColumn.Value = column;
            SortDescending.Value = column != ProcessSortColumn.Name;
        }
    }

    public bool IsCollapsed(string groupKey) => _collapsedGroups.Contains(groupKey);

    public void ToggleGroup(string groupKey)
    {
        if (!_collapsedGroups.Remove(groupKey)) _collapsedGroups.Add(groupKey);
        LayoutVersion.Value = LayoutVersion.Peek() + 1;
    }

    public void SelectProcess(int pid) => SelectedPid.Value = SelectedPid.Value == pid ? 0 : pid;

    public void SelectProcessExplicit(int pid) => SelectedPid.Value = pid;

    public void Notify(string text, NoticeKind kind = NoticeKind.Info)
    {
        NoticeText.Value = text;
        NoticeKindState.Value = kind;
        int version = Interlocked.Increment(ref _noticeVersion);
        _noticeTimer?.Dispose();
        _noticeTimer = new Timer(_ =>
        {
            if (version == Volatile.Read(ref _noticeVersion) && !_disposed) NoticeText.Value = null;
        }, null, 4800, Timeout.Infinite);
    }

    public void RequestConfirm(string title, string message, string confirmLabel, bool destructive, Func<Task> execute)
    {
        ContextMenu.Value = null;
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
        RequestConfirm(title, message, entireTree ? Loc.T("结束进程树") : Loc.T("结束任务"), true, async () =>
        {
            if (simulated || IsDemo.Peek()) { Notify(Loc.T("演示数据不会操作系统进程。")); return; }
            string? error = await Task.Run(() => ProcessActions.Kill(process.Pid, entireTree, process.CreateTime100ns)).ConfigureAwait(false);
            if (error is null)
            {
                Notify(Loc.F("已结束 {0} (PID {1})。", label, process.Pid), NoticeKind.Success);
                RefreshAfterAction();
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
                onCompleted?.Invoke();
            }
            else
            {
                Notify(error, NoticeKind.Error);
            }
        });
    }

    public void ResetUiDefaults()
    {
        Loc.Set(AppLanguage.ZhHans);
        IsLight.Value = true;
        ReduceMotion.Value = false;
        ArcDesign.Apply(this);
        UpdateAutoUpdate.Value = true;
        UpdateAllowPrerelease.Value = true;
        SavePreferences();
        if (Paused.Peek()) SetPaused(false);
        if (IntervalMs.Peek() != 1000) SetInterval(1000);
        Query.Value = string.Empty;
        ViewMode.Value = ProcessViewMode.Applications;
        SortColumn.Value = ProcessSortColumn.Name;
        SortDescending.Value = false;
        SelectedPid.Value = 0;
        ContextMenu.Value = null;
        TableLayout.Value = ProcessTableLayout.Default;
        LayoutVersion.Value = LayoutVersion.Peek() + 1;
        _tray?.RefreshState(Paused.Peek());
        Notify(Loc.T("已恢复默认界面偏好：简体中文、浅色主题、1 秒采样、按应用分组、名称升序。"), NoticeKind.Success);
    }

    public void OpenRowContextMenu(ProcessRow row, double x, double y)
    {
        if (row.Kind == ProcessRowKind.Process)
            SelectedPid.Value = row.Process.Pid;
        ContextPriorityOpen.Value = false;
        ContextMenu.Value = new ContextMenuRequest(Math.Max(0, x), Math.Max(0, y), row);
    }

    public void CloseRowContextMenu()
    {
        ContextPriorityOpen.Value = false;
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
        string title = allowed.Length > 1 ? Loc.T("结束全部进程") : Loc.T("结束任务");
        string message = allowed.Length > 1
            ? Loc.F("将结束「{0}」的全部 {1} 个进程（共 {2} 个，受保护进程会跳过）。未保存的数据可能会丢失。", row.Title, allowed.Length, targets.Length)
            : Loc.F("将结束「{0}」(PID {1})。未保存的数据可能会丢失。", row.Title, allowed[0].Pid);
        bool simulated = IsDemo.Peek();
        RequestConfirm(title, message, title, true, async () =>
        {
            if (simulated || IsDemo.Peek()) { Notify(Loc.T("演示数据不会操作系统进程。")); return; }
            var errors = await Task.Run(() =>
            {
                var failures = new List<string>();
                foreach (var p in allowed)
                {
                    string? error = ProcessActions.Kill(p.Pid, false, p.CreateTime100ns);
                    if (error is not null) failures.Add($"{p.FriendlyName} (PID {p.Pid}): {error}");
                }
                return failures;
            }).ConfigureAwait(true);
            if (errors.Count == 0)
            {
                Notify(allowed.Length > 1 ? Loc.F("已结束「{0}」的 {1} 个进程。", row.Title, allowed.Length) : Loc.F("已结束 {0} (PID {1})。", row.Title, allowed[0].Pid), NoticeKind.Success);
                RefreshAfterAction();
            }
            else
            {
                Notify(Loc.F("已结束 {0} 个进程，{1} 个失败：{2}", allowed.Length - errors.Count, errors.Count, errors[0]), NoticeKind.Error);
            }
        });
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

    async Task OpenRowLocationAsync(ProcessRow row)
    {
        string? error = await Task.Run(() => ProcessActions.OpenFileLocation(row.Process.Pid)).ConfigureAwait(true);
        if (error is null) Notify(Loc.F("已打开 {0} 的文件位置。", row.Title), NoticeKind.Success);
        else Notify(error, NoticeKind.Error);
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
    }

    public void ToggleAllowPrerelease()
    {
        bool next = !UpdateAllowPrerelease.Peek();
        UpdateAllowPrerelease.Value = next;
        SavePreferences();
        AvailableUpdate.Value = null;
        UpdateDownloadPath.Value = null;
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
        if (!silent) UpdateStatus.Value = Loc.T("正在检查更新…");
        try
        {
            var result = await Task.Run(() => UpdateService.CheckAsync(AppVersion, UpdateAllowPrerelease.Peek())).ConfigureAwait(true);
            UpdateChecking.Value = false;
            if (!result.Success)
            {
                UpdateError.Value = result.Error ?? Loc.T("未知错误");
                UpdateStatus.Value = Loc.T("检查更新失败，请检查网络连接。");
                if (!silent) Notify(Loc.T("检查更新失败，请检查网络连接。"), NoticeKind.Error);
                return;
            }
            if (result.Release is { } release)
            {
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
                UpdateStatus.Value = Loc.F("当前已是最新版本（v{0}）。", AppVersion);
                if (!silent) Notify(Loc.T("当前已是最新版本。"), NoticeKind.Success);
            }
        }
        catch (Exception ex)
        {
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

    async Task DownloadUpdateAsync(UpdateRelease release, bool silent)
    {
        UpdateDownloading.Value = true;
        UpdateDownloadProgress.Value = 0;
        UpdateError.Value = null;
        UpdateStatus.Value = Loc.F("正在下载 {0}…", release.Tag);
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Awam", "updates");
            var progress = new Progress<double>(p => UpdateDownloadProgress.Value = p);
            string path = await UpdateService.DownloadAsync(release, dir, progress).ConfigureAwait(true);
            UpdateDownloadPath.Value = path;
            UpdateDownloadProgress.Value = 100;
            UpdateStatus.Value = Loc.F("更新 {0} 已下载，可应用并重启。", release.Tag);
            if (!silent) Notify(Loc.T("更新包已下载完成。"), NoticeKind.Success);
        }
        catch (Exception ex)
        {
            UpdateError.Value = ex.Message;
            UpdateStatus.Value = Loc.T("下载更新失败。");
            if (!silent) Notify(Loc.F("下载更新失败：{0}", ex.Message), NoticeKind.Error);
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
        if (UpdateDownloadPath.Peek() is not { Length: > 0 } path) return;
        string? error = UpdateInstaller.ApplyAndRestart(path);
        if (error is not null) Notify(Loc.F("应用更新失败：{0}", error), NoticeKind.Error);
        else Notify(Loc.T("正在重启应用以完成更新…"), NoticeKind.Info);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_engineGate)
        {
            _running = false;
            Engine.SnapshotProduced -= OnEngineSnapshot;
            _journal?.Flush();
            Engine.Dispose();
        }
        _tray?.Dispose();
        _tray = null;
        _journal?.Dispose();
        _noticeTimer?.Dispose();
        _noticeTimer = null;
    }
}
