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

/// <summary>Parsed global hotkey chord (modifier bits match Win32 MOD_* values).</summary>
public readonly record struct HotkeyChord(uint Modifiers, uint VirtualKey, string Display);

/// <summary>Parses chords such as Ctrl+Alt+Esc, Ctrl+Shift+F12 or Shift+Space.</summary>
public static class HotkeyChordParser
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;

    public static bool TryParse(string? text, out HotkeyChord chord)
    {
        chord = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string[] parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false;
        uint modifiers = 0;
        uint virtualKey = 0;
        string? keyName = null;
        for (int i = 0; i < parts.Length; i++)
        {
            string token = parts[i].Trim();
            if (TryParseModifier(token, out uint bit))
            {
                if ((modifiers & bit) != 0) return false;
                modifiers |= bit;
                continue;
            }
            if (keyName is not null) return false;
            if (!TryParseKey(token, out virtualKey, out keyName)) return false;
        }
        if (modifiers == 0 || keyName is null) return false;
        chord = new HotkeyChord(modifiers, virtualKey, Format(modifiers, keyName));
        return true;
    }

    public static string Format(uint modifiers, string keyName)
    {
        var sb = new System.Text.StringBuilder(24);
        if ((modifiers & ModControl) != 0) sb.Append("Ctrl+");
        if ((modifiers & ModAlt) != 0) sb.Append("Alt+");
        if ((modifiers & ModShift) != 0) sb.Append("Shift+");
        if ((modifiers & ModWin) != 0) sb.Append("Win+");
        sb.Append(keyName);
        return sb.ToString();
    }

    static bool TryParseModifier(string token, out uint bit)
    {
        switch (token.ToLowerInvariant())
        {
            case "ctrl":
            case "control": bit = ModControl; return true;
            case "alt": bit = ModAlt; return true;
            case "shift": bit = ModShift; return true;
            case "win":
            case "windows":
            case "meta":
            case "super": bit = ModWin; return true;
            default: bit = 0; return false;
        }
    }

    static bool TryParseKey(string token, out uint virtualKey, out string canonical)
    {
        virtualKey = 0;
        canonical = "";
        if (token.Length == 1)
        {
            char c = char.ToUpperInvariant(token[0]);
            if (c is >= 'A' and <= 'Z') { virtualKey = (uint)c; canonical = c.ToString(); return true; }
            if (c is >= '0' and <= '9') { virtualKey = (uint)c; canonical = c.ToString(); return true; }
            switch (token)
            {
                case "-": virtualKey = 0xBD; canonical = "-"; return true;
                case "=": virtualKey = 0xBB; canonical = "="; return true;
                case ",": virtualKey = 0xBC; canonical = ","; return true;
                case ".": virtualKey = 0xBE; canonical = "."; return true;
                case "/": virtualKey = 0xBF; canonical = "/"; return true;
                case "\\": virtualKey = 0xDC; canonical = "\\"; return true;
                case ";": virtualKey = 0xBA; canonical = ";"; return true;
                case "'": virtualKey = 0xDE; canonical = "'"; return true;
                case "[": virtualKey = 0xDB; canonical = "["; return true;
                case "]": virtualKey = 0xDD; canonical = "]"; return true;
                case "`": virtualKey = 0xC0; canonical = "`"; return true;
            }
        }
        string upper = token.ToUpperInvariant();
        if ((upper[0] == 'F') && int.TryParse(upper.AsSpan(1), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int fn) && fn is >= 1 and <= 24)
        {
            virtualKey = (uint)(0x70 + fn - 1);
            canonical = "F" + fn.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }
        switch (token.ToLowerInvariant())
        {
            case "space": virtualKey = 0x20; canonical = "Space"; return true;
            case "tab": virtualKey = 0x09; canonical = "Tab"; return true;
            case "enter":
            case "return": virtualKey = 0x0D; canonical = "Enter"; return true;
            case "esc":
            case "escape": virtualKey = 0x1B; canonical = "Esc"; return true;
            case "backspace":
            case "back": virtualKey = 0x08; canonical = "Backspace"; return true;
            case "delete":
            case "del": virtualKey = 0x2E; canonical = "Delete"; return true;
            case "insert":
            case "ins": virtualKey = 0x2D; canonical = "Insert"; return true;
            case "home": virtualKey = 0x24; canonical = "Home"; return true;
            case "end": virtualKey = 0x23; canonical = "End"; return true;
            case "pageup":
            case "pgup":
            case "page_up": virtualKey = 0x21; canonical = "PgUp"; return true;
            case "pagedown":
            case "pgdn":
            case "page_down": virtualKey = 0x22; canonical = "PgDn"; return true;
            case "up":
            case "arrowup": virtualKey = 0x26; canonical = "Up"; return true;
            case "down":
            case "arrowdown": virtualKey = 0x28; canonical = "Down"; return true;
            case "left":
            case "arrowleft": virtualKey = 0x25; canonical = "Left"; return true;
            case "right":
            case "arrowright": virtualKey = 0x27; canonical = "Right"; return true;
            case "minus": virtualKey = 0xBD; canonical = "-"; return true;
            case "equals":
            case "plus": virtualKey = 0xBB; canonical = "="; return true;
            case "comma": virtualKey = 0xBC; canonical = ","; return true;
            case "period": virtualKey = 0xBE; canonical = "."; return true;
            case "slash": virtualKey = 0xBF; canonical = "/"; return true;
            case "backslash": virtualKey = 0xDC; canonical = "\\"; return true;
            case "semicolon": virtualKey = 0xBA; canonical = ";"; return true;
            case "quote": virtualKey = 0xDE; canonical = "'"; return true;
            case "bracketleft": virtualKey = 0xDB; canonical = "["; return true;
            case "bracketright": virtualKey = 0xDD; canonical = "]"; return true;
            case "backquote":
            case "tilde": virtualKey = 0xC0; canonical = "`"; return true;
            default: return false;
        }
    }
}

/// <summary>Generic double-tap chord detector: the same key tapped twice while the required modifiers stay down.</summary>
public sealed class DoubleTapChordDetector
{
    public const int MaxGapMs = 650;
    public DoubleTapChordDetector(uint virtualKey) => VirtualKey = virtualKey;

    public uint VirtualKey { get; }
    bool _targetDown;
    long _lastTapMs;

    public bool OnKey(bool down, bool modifiersDown, uint virtualKey, long timestampMs)
    {
        if (virtualKey != VirtualKey) return false;
        if (!down)
        {
            _targetDown = false;
            return false;
        }
        if (_targetDown) return false;
        _targetDown = true;
        if (!modifiersDown)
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

    public void OnModifierReleased() => _lastTapMs = 0;
    public void Reset()
    {
        _targetDown = false;
        _lastTapMs = 0;
    }
}

/// <summary>
/// Windows global keyboard hook that listens for a configurable double-tap chord (default Shift+Space+Space)
/// and invokes a callback without registering/swallowing a normal hotkey. Runs its own message-pumped
/// background thread so it works while the main window is hidden or another application has focus.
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
    readonly uint _modifiers;
    readonly uint _virtualKey;
    readonly DoubleTapChordDetector _detector;
    readonly LowLevelKeyboardProc _proc;
    readonly ManualResetEventSlim _ready = new(false);
    Thread? _thread;
    uint _threadId;
    nint _hook;
    volatile bool _disposed;

    public GlobalKeyboardShortcut(Action onTrigger)
        : this(onTrigger, HotkeyChordParser.ModShift, 0x20)
    {
    }

    public GlobalKeyboardShortcut(Action onTrigger, uint modifiers, uint virtualKey)
    {
        _onTrigger = onTrigger ?? throw new ArgumentNullException(nameof(onTrigger));
        _modifiers = modifiers & (HotkeyChordParser.ModAlt | HotkeyChordParser.ModControl | HotkeyChordParser.ModShift | HotkeyChordParser.ModWin);
        _virtualKey = virtualKey;
        if (_modifiers == 0 || _virtualKey == 0) throw new ArgumentException("A global shortcut needs at least one modifier and a target key.");
        _detector = new DoubleTapChordDetector(_virtualKey);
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
    public uint Modifiers => _modifiers;
    public uint VirtualKey => _virtualKey;

    static bool IsKeyDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    bool AreRequiredModifiersDown()
    {
        if ((_modifiers & HotkeyChordParser.ModControl) != 0 &&
            !(IsKeyDown(0x11) || IsKeyDown(0xA2) || IsKeyDown(0xA3))) return false;
        if ((_modifiers & HotkeyChordParser.ModAlt) != 0 &&
            !(IsKeyDown(0x12) || IsKeyDown(0xA4) || IsKeyDown(0xA5))) return false;
        if ((_modifiers & HotkeyChordParser.ModShift) != 0 &&
            !(IsKeyDown(0x10) || IsKeyDown(0xA0) || IsKeyDown(0xA1))) return false;
        if ((_modifiers & HotkeyChordParser.ModWin) != 0 &&
            !(IsKeyDown(0x5B) || IsKeyDown(0x5C))) return false;
        return true;
    }

    static uint ModifierBitFor(int virtualKey) => virtualKey switch
    {
        0x10 or 0xA0 or 0xA1 => HotkeyChordParser.ModShift,
        0x11 or 0xA2 or 0xA3 => HotkeyChordParser.ModControl,
        0x12 or 0xA4 or 0xA5 => HotkeyChordParser.ModAlt,
        0x5B or 0x5C => HotkeyChordParser.ModWin,
        _ => 0,
    };

    void ThreadMain()
    {
        try
        {
            _threadId = GetCurrentThreadId();
            // Force creation of the thread message queue before publishing readiness so Dispose can post WM_QUIT.
            _ = PeekMessageW(out _, nint.Zero, 0, 0, 0);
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
                    uint vk = data.VkCode;
                    uint modifierBit = ModifierBitFor((int)vk);
                    if (modifierBit != 0 && (_modifiers & modifierBit) != 0 && up)
                        _detector.OnModifierReleased();
                    if (vk == _virtualKey)
                    {
                        // Query modifier state at the target key event so injected/virtual input and
                        // startup-while-held cases behave like hardware input.
                        if (_detector.OnKey(down, AreRequiredModifiersDown(), vk, Environment.TickCount64))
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
