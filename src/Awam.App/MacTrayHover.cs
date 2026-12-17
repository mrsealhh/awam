using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Awam.App;

// Observe the app's existing status button without taking ownership of its menu or click target.
internal sealed class MacTrayHover : IDisposable
{
    const string ObjC = "/usr/lib/libobjc.A.dylib";
    const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    [DllImport(ObjC)] static extern nint objc_getClass(string name);
    [DllImport(ObjC)] static extern nint sel_registerName(string name);
    [DllImport(ObjC)] static extern nint objc_allocateClassPair(nint parent, string name, nuint extra);
    [DllImport(ObjC)] static extern void objc_registerClassPair(nint cls);
    [DllImport(ObjC)] static extern byte class_addMethod(nint cls, nint sel, Callback callback, string types);
    [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern nint Send(nint obj, nint sel);
    [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern nint Arg(nint obj, nint sel, nint arg);
    [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern void Call(nint obj, nint sel, nint arg);
    [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern byte IsA(nint obj, nint sel, nint cls);
    [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern nint Init(nint obj, nint sel, Box rect, nuint options, nint owner, nint info);
    [DllImport(CG)] static extern nint CGEventCreate(nint source);
    [DllImport(CG)] static extern XY CGEventGetLocation(nint e);
    [DllImport(CG)] static extern uint CGGetDisplaysWithPoint(XY point, uint max, out uint display, out uint count);
    [DllImport(CG)] static extern Box CGDisplayBounds(uint display);
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")] static extern void CFRelease(nint obj);
    [StructLayout(LayoutKind.Sequential)] struct XY { public double X,Y; }
    [StructLayout(LayoutKind.Sequential)] struct Box { public double X,Y,W,H; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Callback(nint self, nint cmd, nint e);
    static readonly Callback Handler = Dispatch;
    static nint ownerClass;
    static MacTrayHover? current;
    readonly Action<TrayAnchor> open;
    readonly Action close;
    readonly Action menuClosed;
    readonly Action<Action> post;
    nint button, area, owner;
    readonly System.Threading.Timer hoverTimer;
    readonly Action showIfDue;
    long dueAt;
    bool shown, disposed;
    [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern void Observe(nint center, nint sel, nint observer, nint callback, nint name, nint obj);
    [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern nint StringFromUtf8(nint cls, nint sel, string value);
    static readonly nint MenuBegin = sel_registerName("awamMenuBegin:");
    static readonly nint MenuEnd = sel_registerName("awamMenuEnd:");
    int menuDepth;
    nint center;

    void WatchMenu(string notification, nint selector)
    {
        var name = StringFromUtf8(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), notification);
        Observe(center, sel_registerName("addObserver:selector:name:object:"), owner, selector, name, 0);
    }

    static nint Get(nint obj, string name) => Send(obj, sel_registerName(name));

    public bool IsMenuTracking => menuDepth > 0;

    public MacTrayHover(Action<Action> post, Action<TrayAnchor> open, Action close, Action menuClosed)
    {
        this.post = post;
        showIfDue = ShowIfDue;
        hoverTimer = new System.Threading.Timer(_ => post(showIfDue), null, -1, -1);
        this.open = open;
        this.close = close;
        this.menuClosed = menuClosed;
        post(() => Attach(5));
    }

    static nint Find(nint view, nint cls)
    {
        if (view == 0 || IsA(view, sel_registerName("isKindOfClass:"), cls) != 0) return view;
        var children = Get(view, "subviews");
        var count = Get(children, "count");
        for (nint i = 0; i < count; i++)
        {
            var hit = Find(Arg(children, sel_registerName("objectAtIndex:"), i), cls);
            if (hit != 0) return hit;
        }
        return 0;
    }

    void Attach(int retries)
    {
        if (disposed || area != 0) return;
        var windows = Get(Get(objc_getClass("NSApplication"), "sharedApplication"), "windows");
        var cls = objc_getClass("NSStatusBarButton");
        var count = Get(windows, "count");
        for (nint i = 0; i < count && button == 0; i++)
            button = Find(Get(Arg(windows, sel_registerName("objectAtIndex:"), i), "contentView"), cls);
        if (button == 0)
        {
            if (retries > 0) _ = Later(250, () => Attach(retries - 1));
            return;
        }
        if (ownerClass == 0)
        {
            ownerClass = objc_allocateClassPair(objc_getClass("NSObject"), "AwamHoverOwner", 0);
            if (ownerClass == 0) return;
            class_addMethod(ownerClass, sel_registerName("mouseEntered:"), Handler, "v@:@");
            class_addMethod(ownerClass, sel_registerName("mouseExited:"), Handler, "v@:@");
            class_addMethod(ownerClass, MenuBegin, Handler, "v@:@");
            class_addMethod(ownerClass, MenuEnd, Handler, "v@:@");
            objc_registerClassPair(ownerClass);
        }
        owner = Get(ownerClass, "new");
        // MouseEnteredAndExited | ActiveAlways | InVisibleRect
        area = Init(Get(objc_getClass("NSTrackingArea"), "alloc"), sel_registerName("initWithRect:options:owner:userInfo:"), default, 0x281, owner, 0);
        Get(button, "retain");
        current = this;
        // Native status menus start tracking before the pointer exits the button.
        center = Get(objc_getClass("NSNotificationCenter"), "defaultCenter");
        WatchMenu("NSMenuDidBeginTrackingNotification", MenuBegin);
        WatchMenu("NSMenuDidEndTrackingNotification", MenuEnd);
        Call(button, sel_registerName("addTrackingArea:"), area);
    }

    async Task Later(int ms, Action action)
    {
        await Task.Delay(ms).ConfigureAwait(false);
        if (!disposed) post(() => { if (!disposed) action(); });
    }

    static void Dispatch(nint self, nint cmd, nint e)
    {
        if (current is not { } target || target.owner != self) return;
        if (cmd == MenuEnd)
        {
            // AppKit can end tracking before it dispatches the selected item's action.
            // Keep the current menu alive through that dispatch, even if a sample arrives.
            if (target.menuDepth > 0) target.post(target.EndMenuTracking);
            return;
        }
        if (cmd == MenuBegin) target.menuDepth++;
        if (cmd == sel_registerName("mouseEntered:"))
        {
            if (target.menuDepth != 0) return;
            target.dueAt = Environment.TickCount64 + 180;
            target.hoverTimer.Change(180, -1);
            return;
        }
        target.dueAt = 0;
        target.hoverTimer.Change(-1, -1);
        if (target.shown || cmd == MenuBegin)
        {
            target.shown = false;
            target.close();
        }
    }

    void EndMenuTracking()
    {
        if (disposed || menuDepth == 0) return;
        if (--menuDepth == 0) menuClosed();
    }

    void ShowIfDue()
    {
        // A callback already posted to the UI thread can race with exit/re-entry.
        if (disposed || menuDepth != 0 || shown || dueAt == 0) return;
        long remaining = dueAt - Environment.TickCount64;
        if (remaining > 0)
        {
            hoverTimer.Change(remaining, -1L);
            return;
        }
        dueAt = 0;
        Show();
    }

    void Show()
    {
        var e = CGEventCreate(0);
        if (e == 0) return;
        var point = CGEventGetLocation(e);
        CFRelease(e);
        int x = (int)point.X, y = (int)point.Y;
        shown = true;
        open(new TrayAnchor(x, y, x + 1, y + 1));
    }

    public static TrayCardPosition Position(TrayAnchor anchor)
    {
        var point = new XY { X = anchor.Left, Y = anchor.Top };
        if (CGGetDisplaysWithPoint(point, 1, out var display, out var count) != 0 || count == 0)
            return new TrayCardPosition(anchor.Left, anchor.Bottom + 10);
        var b = CGDisplayBounds(display);
        var bounds = new TrayCardHost.Rect { Left = (int)b.X, Top = (int)b.Y + 32, Right = (int)(b.X+b.W), Bottom = (int)(b.Y+b.H) };
        return TrayCardHost.ComputePlacement(anchor, bounds, 1, TrayCardHost.CardWidth, TrayCardHost.CardHeight);
    }

    public void Dispose()
    {
        disposed = true;
        hoverTimer.Dispose();
        if (current != this) return;
        current = null;
        Call(center, sel_registerName("removeObserver:"), owner);
        Call(button, sel_registerName("removeTrackingArea:"), area);
        Get(area, "release");
        Get(owner, "release");
        Get(button, "release");
    }
}
