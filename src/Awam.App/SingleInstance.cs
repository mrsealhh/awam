using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Awam.App;

/// <summary>
/// Per-session single-instance ownership, modelled after Argus: the first process holds a named mutex; a second
/// launch signals a named activation event (which wakes the first instance's listener even if it arrives during
/// startup) and exits immediately. The first instance is responsible for restoring and activating its main window.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    readonly AwAUI.Platform.SingleInstanceGuard? _macGuard;
    readonly object _activationGate = new();
    bool _pending;
    readonly string _eventName;
    Mutex? _mutex;
    EventWaitHandle? _activateEvent;
    ManualResetEvent? _stopEvent;
    Thread? _listener;
    Action? _onActivate;
    bool _listening;
    bool _disposed;

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool AllowSetForegroundWindow(uint dwProcessId);

    public bool IsOwner { get; }

    public SingleInstanceGuard(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Instance id is required.", nameof(id));
        string mutexName = @"Local\" + id + ".mutex";
        _eventName = @"Local\" + id + ".activate";
        if (OperatingSystem.IsMacOS())
        {
            _macGuard = AwAUI.Platform.SingleInstanceGuard.TryAcquire(id, [], _ => ActivateMac());
            IsOwner = _macGuard.IsPrimaryInstance;
            return;
        }
        var mutex = new Mutex(false, mutexName);
        bool owned;
        try
        {
            owned = mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            owned = true;
        }
        if (!owned)
        {
            mutex.Dispose();
            SignalExisting();
            IsOwner = false;
            return;
        }
        _mutex = mutex;
        IsOwner = true;
        // Create/open the activation event first so a second launch can always leave a pending signal.
        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, _eventName);
    }

    void ActivateMac()
    {
        Action? handler;
        lock (_activationGate)
        {
            handler = _onActivate;
            if (handler is null) _pending = true;
        }
        handler?.Invoke();
    }

    void SignalExisting()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            // Like Argus, hand our foreground permission to the already-running instance so its window can be
            // restored above the current foreground window instead of merely flashing in the taskbar.
            int self = Environment.ProcessId;
            string name = Process.GetCurrentProcess().ProcessName;
            foreach (var process in Process.GetProcessesByName(name))
            {
                try
                {
                    if (process.Id != self && process.MainWindowHandle != IntPtr.Zero)
                        AllowSetForegroundWindow((uint)process.Id);
                }
                catch
                {
                    // Ignore processes that exit mid-enumeration.
                }
                finally
                {
                    process.Dispose();
                }
            }
            if (EventWaitHandle.TryOpenExisting(_eventName, out var existing))
            {
                using (existing) existing.Set();
            }
        }
        catch
        {
            // If the first instance is tearing down, it is already leaving; letting this process exit is still safe.
        }
    }

    /// <summary>Start listening for activation requests from later launches. Safe to call after store creation.</summary>
    public void StartListening(Action onActivate)
    {
        if (!IsOwner || _disposed) return;
        if (_listening) throw new InvalidOperationException("The instance listener has already started.");
        ArgumentNullException.ThrowIfNull(onActivate);
        _listening = true;
        if (_macGuard is not null)
        {
            bool pending;
            lock (_activationGate)
            {
                _onActivate = onActivate;
                pending = _pending;
                _pending = false;
            }
            if (pending) onActivate();
            return;
        }
        _onActivate = onActivate;
        _stopEvent = new ManualResetEvent(false);
        _listener = new Thread(ListenLoop)
        {
            IsBackground = true,
            Name = "Awam.SingleInstance",
        };
        _listener.Start();
    }

    void ListenLoop()
    {
        var handles = new WaitHandle[] { _stopEvent!, _activateEvent! };
        while (true)
        {
            int signaled;
            try { signaled = WaitHandle.WaitAny(handles); }
            catch { return; }
            if (signaled == 0) return;
            if (signaled == 1)
            {
                try { _onActivate?.Invoke(); } catch { }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _macGuard?.Dispose();
        if (_listening)
        {
            try { _stopEvent?.Set(); } catch { }
            try { _listener?.Join(500); } catch { }
        }
        _stopEvent?.Dispose();
        _stopEvent = null;
        _activateEvent?.Dispose();
        _activateEvent = null;
        if (_mutex is not null)
        {
            if (IsOwner)
            {
                try { _mutex.ReleaseMutex(); } catch { }
            }
            _mutex.Dispose();
            _mutex = null;
        }
    }
}
