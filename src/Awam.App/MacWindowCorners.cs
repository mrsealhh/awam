using System;
using System.Runtime.InteropServices;
using AwAUI.Platform;
using AwAUI.UI;

namespace Awam.App;

// AwAUI's WindowDecorations.None maps to a square borderless NSWindow on macOS (Windows 11 already gets DWM
// rounding from AwAUI itself). We clip the content view's layer to a rounded rect and make the NSWindow
// non-opaque so the corners are transparent; the Metal sublayer stays opaque, so rendering cost is unchanged.
// Called on the desktop UI thread only.
internal static class MacWindowCorners
{
    const string ObjC = "/usr/lib/libobjc.A.dylib";

    /// <summary>Main window radius (pt), close to native macOS window corners.</summary>
    public const double MainWindowRadius = 12;

    /// <summary>Applies <paramref name="radius"/> to the window's native frame; full screen always gets square corners.</summary>
    public static void Apply(Window window, double radius)
    {
        if (!OperatingSystem.IsMacOS() || window.IsClosed) return;
        if (window.TryGetPlatformHandle() is not { IsValid: true } handle) return;
        nint nsWindow = handle.Handle;
        nint view = Send(nsWindow, Sel("contentView"));
        if (view == 0) return;

        double r = window.WindowState == WindowState.FullScreen ? 0 : Math.Max(0, radius);
        SendBool(nsWindow, Sel("setOpaque:"), 0);
        var clear = Send(objc_getClass("NSColor"), Sel("clearColor"));
        if (clear != 0) SendPtr(nsWindow, Sel("setBackgroundColor:"), clear);
        SendBool(nsWindow, Sel("setHasShadow:"), 1);

        SendBool(view, Sel("setWantsLayer:"), 1);
        nint layer = Send(view, Sel("layer"));
        if (layer == 0) return;
        SendDouble(layer, Sel("setCornerRadius:"), r);
        SendBool(layer, Sel("setMasksToBounds:"), (byte)(r > 0 ? 1 : 0));
        var cornerCurve = Sel("setCornerCurve:"); // macOS 10.15+: Apple-style continuous corners.
        if (RespondsTo(layer, Sel("respondsToSelector:"), cornerCurve) != 0)
        {
            var continuous = StringFromUtf8(objc_getClass("NSString"), Sel("stringWithUTF8String:"), "continuous");
            if (continuous != 0) SendPtr(layer, cornerCurve, continuous);
        }
        // The shadow is computed from window alpha; recompute it after the corner mask changes.
        SendVoid(nsWindow, Sel("invalidateShadow"));
    }

    static nint Sel(string name) => sel_registerName(name);

    [DllImport(ObjC)] static extern nint objc_getClass(string name);
    [DllImport(ObjC)] static extern nint sel_registerName(string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern nint Send(nint receiver, nint selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SendVoid(nint receiver, nint selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SendBool(nint receiver, nint selector, byte value);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SendPtr(nint receiver, nint selector, nint value);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SendDouble(nint receiver, nint selector, double value);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern byte RespondsTo(nint receiver, nint selector, nint query);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern nint StringFromUtf8(nint cls, nint selector, string value);
}
