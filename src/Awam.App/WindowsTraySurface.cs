using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Awam.Core;
using AwAUI.Graphics;

namespace Awam.App;

/// <summary>
/// Native Windows tray host implemented directly over Shell_NotifyIconW with NOTIFYICON_VERSION_4 so hover
/// notifications (NIN_POPUPOPEN/NIN_POPUPCLOSE) are delivered. AwAUI 0.2.16's TrayIcon adapter has no hover
/// event, hence this small dedicated surface. Also renders a custom native popup menu from the surface model.
/// </summary>
public sealed class WindowsTraySurface : ITraySurface, IConfigurableHotkeySurface
{
    const int HotkeyId = 0xA1;
    const uint WM_HOTKEY = 0x0312;
    const uint MOD_ALT = 0x0001;
    const uint MOD_CONTROL = 0x0002;
    const uint MOD_SHIFT = 0x0004;
    const uint MOD_WIN = 0x0008;
    const uint VK_ESCAPE = 0x1B;
    const uint NIM_ADD = 0;
    const uint NIM_MODIFY = 1;
    const uint NIM_DELETE = 2;
    const uint NIM_SETVERSION = 4;
    const uint NIF_MESSAGE = 0x1;
    const uint NIF_ICON = 0x2;
    const uint NIF_TIP = 0x4;
    const uint NotifyIconVersion4 = 4;
    const uint TrayMessage = 0x8051;
    const uint HoverTimerId = 1;
    const int HoverDelayMs = 180;

    const uint WM_DESTROY = 0x0002;
    const uint WM_TIMER = 0x0113;
    const uint WM_LBUTTONUP = 0x0202;
    const uint WM_LBUTTONDBLCLK = 0x0203;
    const uint WM_RBUTTONUP = 0x0205;
    const uint WM_CONTEXTMENU = 0x007B;
    const uint WM_NULL = 0x0000;
    const int NinSelect = 0x0400;
    const int NinKeySelect = 0x0401;
    const int NinPopupOpen = 0x0406;
    const int NinPopupClose = 0x0407;

    const uint MF_STRING = 0x0000;
    const uint MF_GRAYED = 0x0001;
    const uint MF_SEPARATOR = 0x0800;
    const uint TPM_RIGHTBUTTON = 0x0002;
    const uint TPM_RETURNCMD = 0x0100;
    const uint TPM_NONOTIFY = 0x0080;

    const uint DI_NORMAL = 0x0003;
    const uint DIB_RGB_COLORS = 0;
    const int IDI_APPLICATION = 32512;
    const uint TrayIconId = 1;

    delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WndClassExW
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NotifyIconDataW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NotifyIconIdentifier
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public Guid guidItem;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Point
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfoHeader
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct IconInfo
    {
        public int fIcon;
        public uint xHotspot;
        public uint yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandleW(string? lpModuleName);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr LoadLibraryW(string lpLibFileName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern ushort RegisterClassExW(ref WndClassExW lpwcx);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool UnregisterClassW(string lpClassName, IntPtr hInstance);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateWindowExW(uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle,
        int x, int y, int nWidth, int nHeight, IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool DestroyWindow(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint RegisterWindowMessageW(string lpString);
    [DllImport("user32.dll", SetLastError = true)]
    static extern UIntPtr SetTimer(IntPtr hWnd, UIntPtr nIDEvent, uint uElapse, IntPtr lpTimerFunc);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool KillTimer(IntPtr hWnd, UIntPtr uIDEvent);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, IntPtr uIDNewItem, string? lpNewItem);
    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool DestroyMenu(IntPtr hMenu);
    [DllImport("user32.dll", SetLastError = true)]
    static extern int TrackPopupMenu(IntPtr hMenu, uint uFlags, int x, int y, int nReserved, IntPtr hWnd, IntPtr prcRect);
    [DllImport("user32.dll")]
    static extern bool GetCursorPos(out Point lpPoint);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")]
    static extern bool PostMessageW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr LoadIconW(IntPtr hInstance, IntPtr lpIconName);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("user32.dll")]
    static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr hIcon, int cx, int cy, uint istepIfAniCur, IntPtr hbrFlickerFreeDraw, uint diFlags);
    [DllImport("user32.dll")]
    static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")]
    static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("user32.dll")]
    static extern IntPtr CreateIconIndirect(ref IconInfo piconinfo);
    [DllImport("gdi32.dll")]
    static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")]
    static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")]
    static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")]
    static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfoHeader pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);
    [DllImport("gdi32.dll")]
    static extern IntPtr CreateBitmap(int nWidth, int nHeight, uint nPlanes, uint nBitCount, IntPtr lpvBits);
    [DllImport("gdi32.dll")]
    static extern int SetBitmapBits(IntPtr hBitmap, uint cbBuffer, IntPtr lpvBits);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern int Shell_NotifyIconW(uint dwMessage, ref NotifyIconDataW lpData);
    [DllImport("shell32.dll")]
    static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier identifier, out Rect iconLocation);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    readonly WndProcDelegate _wndProc;
    readonly string _className;
    readonly IntPtr _hInstance;
    readonly uint _taskbarCreatedMessage;
    IntPtr _hwnd;
    IntPtr _hIcon;
    bool _ownsIcon;
    string? _toolTip = "";
    IReadOnlyList<TrayMenuItemModel> _menuItems = Array.Empty<TrayMenuItemModel>();
    bool _added;
    bool _disposed;
    bool _hoverTimerSet;
    bool _cardOpen;
    bool _hotkeyRegistered;
    uint _hotkeyModifiers = MOD_CONTROL | MOD_ALT;
    uint _hotkeyVirtualKey = VK_ESCAPE;
    const uint MOD_NOREPEAT = 0x4000;

    public WindowsTraySurface()
    {
        _hInstance = GetModuleHandleW(null);
        _wndProc = WndProc;
        _className = "AwamTrayHost_" + Guid.NewGuid().ToString("N");
        var wc = new WndClassExW
        {
            cbSize = (uint)Marshal.SizeOf<WndClassExW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = _hInstance,
            lpszClassName = _className,
        };
        if (RegisterClassExW(ref wc) == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error());
        _hwnd = CreateWindowExW(0, _className, "Awam Tray Host", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, _hInstance, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
        {
            UnregisterClassW(_className, _hInstance);
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        _taskbarCreatedMessage = RegisterWindowMessageW("TaskbarCreated");
        _hIcon = LoadIconW(IntPtr.Zero, new IntPtr(IDI_APPLICATION));
        _ownsIcon = false;
        AddIcon();
        try { _hotkeyRegistered = RegisterHotKey(_hwnd, HotkeyId, _hotkeyModifiers | MOD_NOREPEAT, _hotkeyVirtualKey); } catch { _hotkeyRegistered = false; }
    }

    public event Action? Clicked;
    public event Action? DoubleClicked;
    public event Action<TrayAnchor>? HoverOpen;
    public event Action? HoverClose;
    public event Action? HotkeyPressed;
    public bool HotkeyRegistered => _hotkeyRegistered;

    /// <summary>Registers a new global show/hide chord, or disables registration when modifiers/key are zero.</summary>
    public bool ConfigureHotkey(uint modifiers, uint virtualKey)
    {
        if (_disposed) return false;
        if (_hotkeyRegistered) { UnregisterHotKey(_hwnd, HotkeyId); _hotkeyRegistered = false; }
        _hotkeyModifiers = modifiers & (MOD_ALT | MOD_CONTROL | MOD_SHIFT | MOD_WIN);
        _hotkeyVirtualKey = virtualKey;
        if (_hotkeyModifiers == 0 || _hotkeyVirtualKey == 0) return true;
        try { _hotkeyRegistered = RegisterHotKey(_hwnd, HotkeyId, _hotkeyModifiers | MOD_NOREPEAT, _hotkeyVirtualKey); }
        catch { _hotkeyRegistered = false; }
        return _hotkeyRegistered;
    }

    public void SetIcon(Bitmap? icon)
    {
        if (_disposed) return;
        IntPtr next = icon is null ? LoadIconW(IntPtr.Zero, new IntPtr(IDI_APPLICATION)) : CreateHIcon(icon);
        if (next == IntPtr.Zero) return;
        IntPtr previous = _hIcon;
        bool previousOwned = _ownsIcon;
        _hIcon = next;
        _ownsIcon = icon is not null;
        if (previousOwned && previous != IntPtr.Zero) DestroyIcon(previous);
        ModifyIcon();
    }

    public void SetToolTip(string? toolTip)
    {
        if (_disposed) return;
        _toolTip = toolTip ?? "";
        if (_added) ModifyData();
    }

    public void SetMenu(IReadOnlyList<TrayMenuItemModel> items)
    {
        if (_disposed) return;
        _menuItems = items ?? Array.Empty<TrayMenuItemModel>();
    }

    void AddIcon()
    {
        if (_disposed || _added) return;
        var data = CreateData();
        _added = Shell_NotifyIconW(NIM_ADD, ref data) != 0;
        if (_added)
        {
            var version = new NotifyIconDataW
            {
                cbSize = (uint)Marshal.SizeOf<NotifyIconDataW>(),
                hWnd = _hwnd,
                uID = TrayIconId,
                uVersion = NotifyIconVersion4,
                szTip = "",
                szInfo = "",
                szInfoTitle = "",
            };
            Shell_NotifyIconW(NIM_SETVERSION, ref version);
        }
    }

    void ModifyIcon()
    {
        if (_disposed) return;
        if (!_added) AddIcon();
        else ModifyData();
    }

    void ModifyData()
    {
        var data = CreateData();
        if (Shell_NotifyIconW(NIM_MODIFY, ref data) == 0) _added = false;
    }

    NotifyIconDataW CreateData()
    {
        string tip = _toolTip ?? "";
        if (tip.Length > 127) tip = tip[..127];
        return new NotifyIconDataW
        {
            cbSize = (uint)Marshal.SizeOf<NotifyIconDataW>(),
            hWnd = _hwnd,
            uID = TrayIconId,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = TrayMessage,
            hIcon = _hIcon,
            szTip = tip,
            szInfo = "",
            szInfoTitle = "",
        };
    }

    IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (_disposed) return DefWindowProcW(hWnd, msg, wParam, lParam);
        if (msg == _taskbarCreatedMessage && _taskbarCreatedMessage != 0)
        {
            _added = false;
            AddIcon();
            return IntPtr.Zero;
        }
        if (msg == WM_HOTKEY && wParam.ToInt64() == HotkeyId)
        {
            HotkeyPressed?.Invoke();
            return IntPtr.Zero;
        }
        switch (msg)
        {
            case WM_TIMER:
                if ((nuint)wParam == (nuint)HoverTimerId)
                {
                    if (_hoverTimerSet) KillTimer(_hwnd, new UIntPtr(HoverTimerId));
                    _hoverTimerSet = false;
                    if (!_cardOpen)
                    {
                        _cardOpen = true;
                        HoverOpen?.Invoke(GetIconRect());
                    }
                }
                return IntPtr.Zero;
            case WM_DESTROY:
                if (_hoverTimerSet) KillTimer(_hwnd, new UIntPtr(HoverTimerId));
                _hoverTimerSet = false;
                if (_hotkeyRegistered) { UnregisterHotKey(_hwnd, HotkeyId); _hotkeyRegistered = false; }
                return IntPtr.Zero;
        }
        if (msg == TrayMessage)
        {
            int code = (int)((long)lParam & 0xFFFF);
            switch (code)
            {
                case NinPopupOpen:
                    BeginHover();
                    break;
                case NinPopupClose:
                    EndHover();
                    break;
                case NinSelect:
                case NinKeySelect:
                case (int)WM_LBUTTONUP:
                    EndHover();
                    Clicked?.Invoke();
                    break;
                case (int)WM_LBUTTONDBLCLK:
                    EndHover();
                    DoubleClicked?.Invoke();
                    break;
                case (int)WM_CONTEXTMENU:
                case (int)WM_RBUTTONUP:
                    EndHover();
                    ShowMenu();
                    break;
            }
            return IntPtr.Zero;
        }
        return DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    void BeginHover()
    {
        if (_hoverTimerSet) return;
        if (SetTimer(_hwnd, new UIntPtr(HoverTimerId), HoverDelayMs, IntPtr.Zero) != UIntPtr.Zero)
            _hoverTimerSet = true;
    }

    void EndHover()
    {
        if (_hoverTimerSet)
        {
            KillTimer(_hwnd, new UIntPtr(HoverTimerId));
            _hoverTimerSet = false;
        }
        if (_cardOpen)
        {
            _cardOpen = false;
            HoverClose?.Invoke();
        }
    }

    TrayAnchor GetIconRect()
    {
        try
        {
            var identifier = new NotifyIconIdentifier
            {
                cbSize = (uint)Marshal.SizeOf<NotifyIconIdentifier>(),
                hWnd = _hwnd,
                uID = TrayIconId,
            };
            if (Shell_NotifyIconGetRect(ref identifier, out Rect rect) == 0 && rect.Right > rect.Left && rect.Bottom > rect.Top)
                return new TrayAnchor(rect.Left, rect.Top, rect.Right, rect.Bottom);
        }
        catch
        {
            // Fall back to the cursor position below.
        }
        if (GetCursorPos(out Point pt))
            return new TrayAnchor(pt.X - 12, pt.Y - 12, pt.X + 12, pt.Y + 12);
        return new TrayAnchor(0, 0, 24, 24);
    }

    /// <summary>When set by the desktop app, the tray menu is rendered by the AwAUI card popup instead of TrackPopupMenu.</summary>
    public Action<int, int>? MenuRequested { get; set; }

    void ShowMenu()
    {
        var items = _menuItems;
        if (items.Count == 0) return;
        if (MenuRequested is { } presenter && GetCursorPos(out Point cursor))
        {
            presenter(cursor.X, cursor.Y);
            return;
        }
        IntPtr menu = CreatePopupMenu();
        if (menu == IntPtr.Zero) return;
        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item.IsSeparator)
                {
                    AppendMenuW(menu, MF_SEPARATOR, IntPtr.Zero, null);
                    continue;
                }
                uint flags = MF_STRING | (item.IsEnabled ? 0u : MF_GRAYED);
                AppendMenuW(menu, flags, new IntPtr(i + 1), item.Text);
            }
            if (!GetCursorPos(out Point pt)) return;
            SetForegroundWindow(_hwnd);
            int command = TrackPopupMenu(menu, TPM_RIGHTBUTTON | TPM_RETURNCMD | TPM_NONOTIFY, pt.X, pt.Y, 0, _hwnd, IntPtr.Zero);
            PostMessageW(_hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);
            if (command > 0 && command <= items.Count)
            {
                var selected = items[command - 1];
                if (selected.IsEnabled && !selected.IsSeparator) selected.Action?.Invoke();
            }
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    static unsafe IntPtr CreateHIcon(Bitmap bitmap)
    {
        int width = bitmap.Width, height = bitmap.Height;
        if (width <= 0 || height <= 0 || width > 256 || height > 256) return IntPtr.Zero;
        byte[] rgba = bitmap.ToRgbaUnpremultiplied();
        var header = new BitmapInfoHeader
        {
            biSize = (uint)sizeof(BitmapInfoHeader),
            biWidth = width,
            biHeight = height,
            biPlanes = 1,
            biBitCount = 32,
            biCompression = 0,
            biSizeImage = (uint)(width * height * 4),
        };
        IntPtr color = CreateDIBSection(IntPtr.Zero, ref header, DIB_RGB_COLORS, out IntPtr bits, IntPtr.Zero, 0);
        if (color == IntPtr.Zero || bits == IntPtr.Zero) return IntPtr.Zero;
        int maskStride = ((width + 15) / 16) * 2;
        byte[] maskBits = new byte[maskStride * height];
        byte* dst = (byte*)bits;
        for (int row = 0; row < height; row++)
        {
            int srcRow = (height - 1 - row) * width * 4;
            int maskRow = row * maskStride;
            for (int x = 0; x < width; x++)
            {
                int s = srcRow + x * 4;
                *dst++ = rgba[s + 2];
                *dst++ = rgba[s + 1];
                *dst++ = rgba[s];
                *dst++ = rgba[s + 3];
                if (rgba[s + 3] == 0) maskBits[maskRow + (x >> 3)] |= (byte)(0x80 >> (x & 7));
            }
        }
        IntPtr mask = CreateBitmap(width, height, 1, 1, IntPtr.Zero);
        if (mask == IntPtr.Zero)
        {
            DeleteObject(color);
            return IntPtr.Zero;
        }
        fixed (byte* mb = maskBits) SetBitmapBits(mask, (uint)maskBits.Length, (IntPtr)mb);
        var info = new IconInfo { fIcon = 1, hbmMask = mask, hbmColor = color };
        IntPtr icon = CreateIconIndirect(ref info);
        DeleteObject(mask);
        DeleteObject(color);
        return icon;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_hoverTimerSet) KillTimer(_hwnd, new UIntPtr(HoverTimerId));
        _hoverTimerSet = false;
        if (_hotkeyRegistered) { UnregisterHotKey(_hwnd, HotkeyId); _hotkeyRegistered = false; }
        if (_added)
        {
            var data = new NotifyIconDataW
            {
                cbSize = (uint)Marshal.SizeOf<NotifyIconDataW>(),
                hWnd = _hwnd,
                uID = TrayIconId,
                szTip = "",
                szInfo = "",
                szInfoTitle = "",
            };
            Shell_NotifyIconW(NIM_DELETE, ref data);
            _added = false;
        }
        if (_hwnd != IntPtr.Zero)
        {
            DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
        if (_ownsIcon && _hIcon != IntPtr.Zero) DestroyIcon(_hIcon);
        _hIcon = IntPtr.Zero;
        _ownsIcon = false;
        UnregisterClassW(_className, _hInstance);
        GC.KeepAlive(_wndProc);
    }
}
