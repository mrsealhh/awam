using System;
using System.Runtime.InteropServices;
using AwAUI.Graphics;
using AwAUI.UI;

namespace Awam.App;

internal static class MacMetalMemory
{
    const string ObjC = "/usr/lib/libobjc.A.dylib";

    // CAMetalLayer keeps a pool of full-size drawables even when its NSWindow is ordered out.
    // Invalidate spare buffers after TrimMemory(true) has drained GPU work. Restore the exact
    // pixel size in the same UI turn, before another frame or a display change can run.
    public static void ReleaseSpareDrawable(UIHost host)
    {
        if (!OperatingSystem.IsMacOS() || host.Window.IsVisible ||
            host.Window.Surface.GetFeature<IMetalLayerSurface>() is not { } surface) return;
        nint layer = surface.MetalLayer;
        if (layer == 0) return;
        nint setter = sel_registerName("setDrawableSize:");
        var size = GetSize(layer, sel_registerName("drawableSize"));
        if (size.Width <= 1 || size.Height <= 1) return;
        SetSize(layer, setter, new CGSize(1, 1));
        SetSize(layer, setter, size);
    }

    [StructLayout(LayoutKind.Sequential)]
    readonly struct CGSize(double width, double height)
    {
        public readonly double Width = width;
        public readonly double Height = height;
    }

    [DllImport(ObjC)] static extern nint sel_registerName(string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern CGSize GetSize(nint layer, nint selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SetSize(nint layer, nint selector, CGSize size);
}
