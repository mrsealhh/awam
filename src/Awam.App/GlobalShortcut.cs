using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Awam.App;

/// <summary>
/// Pure detector for the global “Shift + Space + Space” chord. A tap is a fresh Space key-down while Shift
/// is held; two taps within 650 ms trigger once. Key auto-repeat and unmatching keys are ignored.
/// </summary>
public sealed class ShiftSpaceDetector
{
    const int VkShift = 0x10;
    const int VkLShift = 0xA0;
    const int VkRShift = 0xA1;
    const int VkSpace = 0x20;
    public const int MaxGapMs = 650;

    bool _spaceDown;
    long _lastTapMs;

    public bool OnKey(bool down, bool shiftDown, int virtualKey, long timestampMs)
    {
        if (virtualKey is VkLShift or VkRShift or VkShift)
        {
            if (!down) _lastTapMs = 0;
            return false;
        }
        if (virtualKey != VkSpace) return false;
        if (!down)
        {
            _spaceDown = false;
            return false;
        }
        if (_spaceDown) return false; // auto-repeat
        _spaceDown = true;
        if (!shiftDown)
        {
            _lastTapMs = 0;
            return false;
        }
        if (_lastTapMs != 0 && timestampMs - _lastTapMs <= MaxGapMs)
        {
            _lastTapMs = 0;
            return true;
        }
        _lastTapMs = timestampMs;
        return false;
    }

    public void Reset()
    {
        _spaceDown = false;
        _lastTapMs = 0;
    }
}

/// <summary>
/// Windows global keyboard hook that listens for Shift+Space+Space and invokes a callback without
/// registering/swallowing a normal hotkey. Runs its own message-pumped background thread so it works
/// while the main window is hidden or another application has focus.
/// </summary>
public sealed class GlobalKeyboardShortcut : IDisposable
{
    const int WhKeyboardLl = 13;
    const int WmKeyDown = 0x0100;
    const int WmKeyUp = 0x0101;
    const int WmSysKeyDown = 0x0104;
    const int WmSysKeyUp = 0x0105;
    const int WmQuit = 0x0012;
    const int VkShift = 0x10;
    const int VkLShift = 0xA0;
    const int VkRShift = 0xA1;
    const int VkSpace = 0x20;

    [StructLayout(LayoutKind.Sequential)]
    struct KbdLlHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public nuint DwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Msg
    {
        public nint Hwnd;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int PtX;
        public int PtY;
        public uint LPrivate;
    }

    delegate nint LowLevelKeyboardProc(int nCode, nint wParam, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    static extern nint SetWindowsHookExW(int idHook, LowLevelKeyboardProc lpfn, nint hMod, uint dwThreadId);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool UnhookWindowsHookEx(nint hhk);
    [DllImport("user32.dll")]
    static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern nint GetModuleHandleW(string? lpModuleName);
    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")]
    static extern int GetMessageW(out Msg lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax);
    [DllImport("user32.dll")]
    static extern bool PostThreadMessageW(uint idThread, uint msg, nuint wParam, nint lParam);
    [DllImport("user32.dll")]
    static extern bool PeekMessageW(out Msg lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);
    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    readonly Action _onTrigger;
    readonly ShiftSpaceDetector _detector = new();
    bool _shiftDown;
    readonly LowLevelKeyboardProc _proc;
    readonly ManualResetEventSlim _ready = new(false);
    Thread? _thread;
    uint _threadId;
    nint _hook;
    volatile bool _disposed;

    public GlobalKeyboardShortcut(Action onTrigger)
    {
        _onTrigger = onTrigger ?? throw new ArgumentNullException(nameof(onTrigger));
        _proc = HookProc;
        if (!OperatingSystem.IsWindows()) return;
        _thread = new Thread(ThreadMain)
        {
            IsBackground = true,
            Name = "Awam.GlobalShortcut",
        };
        _thread.Start();
        _ready.Wait(1500);
    }

    public bool IsInstalled => _hook != nint.Zero;

    void ThreadMain()
    {
        try
        {
            _threadId = GetCurrentThreadId();
            // Force creation of the thread message queue before publishing readiness so Dispose can post WM_QUIT.
            _ = PeekMessageW(out _, nint.Zero, 0, 0, 0);
            _shiftDown = (GetAsyncKeyState(VkShift) & 0x8000) != 0;
            _hook = SetWindowsHookExW(WhKeyboardLl, _proc, GetModuleHandleW(null), 0);
            _ready.Set();
            if (_hook == nint.Zero) return;
            while (!_disposed && GetMessageW(out Msg msg, nint.Zero, 0, 0) > 0)
            {
                if (msg.Message == WmQuit) break;
            }
        }
        catch
        {
            // Hooks are best-effort; the tray hotkey and UI remain available.
        }
        finally
        {
            if (_hook != nint.Zero)
            {
                UnhookWindowsHookEx(_hook);
                _hook = nint.Zero;
            }
            try { _ready.Set(); } catch { }
        }
    }

    nint HookProc(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0 && !_disposed)
        {
            try
            {
                int msg = (int)wParam;
                bool down = msg is WmKeyDown or WmSysKeyDown;
                bool up = msg is WmKeyUp or WmSysKeyUp;
                if (down || up)
                {
                    var data = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
                    int vk = (int)data.VkCode;
                    if (vk == VkSpace || vk == VkShift || vk == VkLShift || vk == VkRShift)
                    {
                        bool isShift = vk == VkShift || vk == VkLShift || vk == VkRShift;
                        if (isShift) _shiftDown = down;
                        // Track Shift from hook events, with GetAsyncKeyState as a fallback when the
                        // hook started while Shift was already held. Injected/virtual keyboard input
                        // is handled the same way as hardware input so macro keys and remote sessions work.
                        bool shiftDown = isShift ? down : (_shiftDown || (GetAsyncKeyState(VkShift) & 0x8000) != 0);
                        if (_detector.OnKey(down, shiftDown, vk, Environment.TickCount64))
                        {
                            try { _onTrigger(); } catch { }
                        }
                    }
                }
            }
            catch
            {
                // Never let hook exceptions interfere with keyboard input.
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            if (_threadId != 0) PostThreadMessageW(_threadId, WmQuit, 0, 0);
            _thread?.Join(600);
        }
        catch { }
        _thread = null;
        try { _ready.Dispose(); } catch { }
    }
}
