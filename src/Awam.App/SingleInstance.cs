using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;

namespace Awam.App;

/// <summary>
/// Per-session single-instance ownership: the first process holds a named mutex; a second launch signals a named
/// activation event (which wakes the first instance's listener even if it arrives during startup) and waits for an
/// acknowledgement before exiting. A stale/unresponsive owner is terminated and replaced so a direct launch or the
/// Task Manager replacement can never silently do nothing because an old process is still alive.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    readonly AwAUI.Platform.SingleInstanceGuard? _macGuard;
    readonly string _id;
    readonly string _eventName;
    readonly string _ackEventName;
    readonly string _ownerFilePath;
    FileStream? _unixLock;
    string? _unixLockPath;
    string? _unixPipeName;
    CancellationTokenSource? _unixCts;
    readonly object _activationGate = new();
    bool _pending;
    Mutex? _mutex;
    EventWaitHandle? _activateEvent;
    EventWaitHandle? _ackEvent;
    ManualResetEvent? _stopEvent;
    Thread? _listener;
    Action? _onActivate;
    bool _listening;
    bool _disposed;

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool AllowSetForegroundWindow(uint dwProcessId);

    public bool IsOwner { get; }
    public bool ActivationAcknowledged { get; private set; }
    public bool StaleOwnerRecovered { get; private set; }
    public bool IsRecoveryInstance { get; private set; }

    public SingleInstanceGuard(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Instance id is required.", nameof(id));
        _id = id;
        string mutexName = @"Local\" + id + ".mutex";
        _eventName = @"Local\" + id + ".activate";
        _ackEventName = @"Local\" + id + ".ack";
        _ownerFilePath = OwnerFilePath(id);
        if (OperatingSystem.IsMacOS())
        {
            _macGuard = AwAUI.Platform.SingleInstanceGuard.TryAcquire(id, [], _ => ActivateMac());
            IsOwner = _macGuard.IsPrimaryInstance;
            return;
        }
        if (!OperatingSystem.IsWindows())
        {
            IsOwner = TryAcquireUnix(id);
            return;
        }
        // Create/open both events before taking the mutex. This lets a fast second launch leave a queued
        // activation signal even while the owner is still between WaitOne and StartListening.
        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, _eventName);
        _ackEvent = new EventWaitHandle(false, EventResetMode.ManualReset, _ackEventName);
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
            try { _ackEvent.Reset(); } catch { }
            SignalExisting();
            IsOwner = false;
            return;
        }
        _mutex = mutex;
        IsOwner = true;
        try { _ackEvent.Reset(); } catch { }
        WriteOwnerIdentity();
    }

    static string OwnerFilePath(string id)
    {
        var chars = new char[id.Length];
        for (int i = 0; i < id.Length; i++)
        {
            char c = id[i];
            chars[i] = char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_';
        }
        return Path.Combine(Path.GetTempPath(), "Awam." + new string(chars) + ".owner");
    }

    void WriteOwnerIdentity()
    {
        try
        {
            long started = 0;
            try { started = Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks; } catch { }
            File.WriteAllText(_ownerFilePath,
                Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + "\n" + started.ToString(CultureInfo.InvariantCulture));
        }
        catch
        {
            // Best-effort metadata used only for stale-owner recovery.
        }
    }

    bool TryReadOwnerProcess(out int pid, out long startedTicks)
    {
        pid = 0;
        startedTicks = 0;
        try
        {
            if (!File.Exists(_ownerFilePath)) return false;
            string[] lines = File.ReadAllLines(_ownerFilePath);
            if (lines.Length == 0 || !int.TryParse(lines[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out pid)) return false;
            if (lines.Length > 1) _ = long.TryParse(lines[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out startedTicks);
            return pid > 4;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Terminates the process recorded as the current owner when it is an unresponsive Awam peer.</summary>
    bool TerminateStaleOwner()
    {
        if (IsOwner || !TryReadOwnerProcess(out int pid, out long startedTicks)) return false;
        if (pid == Environment.ProcessId) return false;
        Process? process = null;
        try
        {
            process = Process.GetProcessById(pid);
            string selfName = Process.GetCurrentProcess().ProcessName;
            if (!process.ProcessName.Equals(selfName, StringComparison.OrdinalIgnoreCase)) return false;
            if (startedTicks > 0)
            {
                long actual = process.StartTime.ToUniversalTime().Ticks;
                if (Math.Abs(actual - startedTicks) > TimeSpan.TicksPerSecond) return false;
            }
            process.Kill(entireProcessTree: false);
            if (!process.WaitForExit(3000)) return false;
            try { if (File.Exists(_ownerFilePath)) File.Delete(_ownerFilePath); } catch { }
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            process?.Dispose();
        }
    }

    /// <summary>
    /// Acquires ownership with an acknowledged activation handshake. A healthy existing instance shows its main
    /// window and acknowledges; a hung/stuck owner is replaced. If takeover is impossible, an isolated recovery
    /// owner is returned so the caller still opens a visible window instead of exiting into a black hole.
    /// </summary>
    public static SingleInstanceGuard Acquire(string id, int activationTimeoutMs = 3000, bool recoverStaleOwner = true)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Instance id is required.", nameof(id));
        activationTimeoutMs = Math.Max(250, activationTimeoutMs);
        bool recovered = false;
        if (OperatingSystem.IsWindows())
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                var guard = new SingleInstanceGuard(id);
                if (guard.IsOwner)
                {
                    guard.StaleOwnerRecovered = recovered;
                    return guard;
                }
                bool acknowledged = guard.WaitForActivation(activationTimeoutMs);
                guard.ActivationAcknowledged = acknowledged;
                if (acknowledged || !recoverStaleOwner) return guard;
                if (!guard.TerminateStaleOwner())
                {
                    guard.Dispose();
                    break;
                }
                recovered = true;
                guard.Dispose();
                Thread.Sleep(120);
            }
            if (recovered)
            {
                var retry = new SingleInstanceGuard(id);
                if (retry.IsOwner)
                {
                    retry.StaleOwnerRecovered = true;
                    return retry;
                }
                retry.Dispose();
            }
            var fallback = new SingleInstanceGuard(id + ".Recovery." + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            fallback.IsRecoveryInstance = true;
            fallback.StaleOwnerRecovered = recovered;
            return fallback;
        }
        var normal = new SingleInstanceGuard(id);
        if (!normal.IsOwner && activationTimeoutMs > 0)
            normal.ActivationAcknowledged = normal.WaitForActivation(activationTimeoutMs);
        return normal;
    }

    /// <summary>Waits for the current owner to acknowledge that it processed the activation request.</summary>
    public bool WaitForActivation(int timeoutMs)
    {
        if (IsOwner || _disposed || _ackEvent is null) return false;
        try { return _ackEvent.WaitOne(Math.Max(0, timeoutMs)); }
        catch { return false; }
    }

    public void AcknowledgeActivation()
    {
        if (!IsOwner || _disposed) return;
        try { _ackEvent?.Set(); } catch { }
    }

    bool TryAcquireUnix(string id)
    {
        string safe = id.Replace('\\', '_').Replace('/', '_');
        _unixLockPath = Path.Combine(Path.GetTempPath(), safe + ".lock");
        _unixPipeName = safe + ".pipe";
        try
        {
            _unixLock = new FileStream(_unixLockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            SignalExistingUnix(safe);
            return false;
        }
    }

    static void SignalExistingUnix(string safe)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", safe + ".pipe", PipeDirection.Out);
            client.Connect(600);
            client.WriteByte(1);
            client.Flush();
        }
        catch
        {
            // First instance may still be starting up.
        }
    }

    void UnixListenLoop()
    {
        while (!_disposed)
        {
            try
            {
                using var server = new NamedPipeServerStream(_unixPipeName!, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.None);
                server.WaitForConnectionAsync(_unixCts!.Token).GetAwaiter().GetResult();
                var buffer = new byte[1];
                _ = server.Read(buffer, 0, 1);
            }
            catch (OperationCanceledException) { return; }
            catch
            {
                if (_disposed) return;
                continue;
            }
            try { _onActivate?.Invoke(); } catch { }
        }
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
            _activateEvent?.Set();
        }
        catch
        {
            // If the first instance is tearing down, it is already leaving; letting this process exit is still safe.
        }
    }

    /// <summary>Start listening for activation requests from later launches. Safe to call after store creation.</summary>
    public void StartListening(Action onActivate)
    {
        ArgumentNullException.ThrowIfNull(onActivate);
        StartListeningCore(() =>
        {
            try { onActivate(); }
            finally { AcknowledgeActivation(); }
        });
    }

    /// <summary>Start listening and hand an acknowledgement callback to the activation handler (for UI-thread ack).</summary>
    public void StartListening(Action<Action> onActivateWithAck)
    {
        ArgumentNullException.ThrowIfNull(onActivateWithAck);
        StartListeningCore(() => onActivateWithAck(AcknowledgeActivation));
    }

    void StartListeningCore(Action activation)
    {
        if (!IsOwner || _disposed) return;
        if (_listening) throw new InvalidOperationException("The instance listener has already started.");
        _listening = true;
        if (_macGuard is not null)
        {
            bool pending;
            lock (_activationGate)
            {
                _onActivate = activation;
                pending = _pending;
                _pending = false;
            }
            if (pending) activation();
            return;
        }
        _onActivate = activation;
        if (!OperatingSystem.IsWindows())
        {
            _unixCts = new CancellationTokenSource();
            _listener = new Thread(UnixListenLoop)
            {
                IsBackground = true,
                Name = "Awam.SingleInstance",
            };
            _listener.Start();
            return;
        }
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
            try { _unixCts?.Cancel(); } catch { }
            try { _stopEvent?.Set(); } catch { }
            try { _listener?.Join(500); } catch { }
        }
        _unixCts?.Dispose();
        _unixCts = null;
        if (_unixLock is not null)
        {
            try { _unixLock.Dispose(); } catch { }
            _unixLock = null;
            try { if (_unixLockPath is not null && File.Exists(_unixLockPath)) File.Delete(_unixLockPath); } catch { }
        }
        _stopEvent?.Dispose();
        _stopEvent = null;
        _activateEvent?.Dispose();
        _activateEvent = null;
        _ackEvent?.Dispose();
        _ackEvent = null;
        if (OperatingSystem.IsWindows() && IsOwner)
        {
            try
            {
                if (TryReadOwnerProcess(out int ownerPid, out _) && ownerPid == Environment.ProcessId && File.Exists(_ownerFilePath))
                    File.Delete(_ownerFilePath);
            }
            catch { }
        }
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
