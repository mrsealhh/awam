using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Awam.App;
using Awam.Core;
using AwAUI;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.Render;
using AwAUI.Text;
using AwAUI.Themes.Fluent;
using AwAUI.UI;

namespace Awam.Tests;

/// <summary>
/// Mounts the real Awam application into AwAUI's headless platform and renders every page with the software backend.
/// This exercises the component tree, CSS cascade, layout, DrawingSurface painting, input widgets, Portal overlays and
/// the diagnostic pipeline without opening a window.
/// </summary>
public class UiSmokeTests
{
    public static IEnumerable<object[]> Pages => new[]
    {
        new object[] { AwamPage.Processes },
        new object[] { AwamPage.Performance },
        new object[] { AwamPage.History },
        new object[] { AwamPage.Files },
        new object[] { AwamPage.Settings },
        new object[] { AwamPage.About },
        new object[] { AwamPage.Services },
        new object[] { AwamPage.Startup },
        new object[] { AwamPage.Connections },
        new object[] { AwamPage.Plugins },
    };

    [Theory]
    [MemberData(nameof(Pages))]
    public void EveryPage_RendersHeadless_WithZeroDiagnostics(AwamPage page) => RenderPage(page, light: false, openModal: false);

    [Fact]
    public void ProcessesPage_LightTheme_RendersHeadless() => RenderPage(AwamPage.Processes, light: true, openModal: false);

    [Fact]
    public void ModalOverlay_MountsInPortal_AndDismissesCleanly() => RenderPage(AwamPage.Processes, light: false, openModal: true);

    [Fact]
    public void ProcessesPage_SelectedProcessDetail_RendersHeadless()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.SelectedPid.Value = 12120;
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: false, frames: 5);
        Assert.Equal(0, session.ErrorCount);
        Assert.NotNull(session.Window.Framebuffer);
        Assert.Equal(1600, session.Window.Framebuffer!.Width);
        Assert.Equal(1000, session.Window.Framebuffer.Height);
    }

    static void RenderPage(AwamPage page, bool light, bool openModal)
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        if (openModal)
            store.RequestConfirm("结束任务", "这是一个用于无头测试的确认对话框。", "确认", true, () => System.Threading.Tasks.Task.CompletedTask);

        using var session = HeadlessSession.Start(store, page, light, frames: page is AwamPage.Services or AwamPage.Startup or AwamPage.Connections ? 10 : 5);
        Assert.Equal(0, session.ErrorCount);
        Assert.NotNull(session.Window.Framebuffer);
        Assert.Equal(1600, session.Window.Framebuffer!.Width);
        Assert.Equal(1000, session.Window.Framebuffer.Height);
        if (openModal)
        {
            Assert.NotNull(store.Pending.Peek());
            store.DismissPending();
            session.Tick();
            Assert.Null(store.Pending.Peek());
            Assert.Equal(0, session.ErrorCount);
        }
    }
}

internal sealed class HeadlessSession : IDisposable
{
    readonly SingleViewApplicationLifetime _lifetime;
    readonly IDisposable _session;
    readonly ManualUIClock _clock;
    readonly HeadlessPlatform _platform;
    readonly SoftwareRenderBackend _renderer;
    readonly ErrorCounter _errors;

    private HeadlessSession(
        HeadlessPlatform platform, HeadlessWindow window, SoftwareRenderBackend renderer, ManualUIClock clock,
        SingleViewApplicationLifetime lifetime, IDisposable session, ErrorCounter errors)
    {
        _platform = platform;
        Window = window;
        _renderer = renderer;
        _clock = clock;
        _lifetime = lifetime;
        _session = session;
        _errors = errors;
    }

    public HeadlessWindow Window { get; }
    public UIHost Host => _lifetime.Host ?? throw new InvalidOperationException("Headless UI host is not attached.");
    public int ErrorCount => _errors.Value;

    public IEnumerable<Element> Descendants()
    {
        var stack = new Stack<Element>();
        stack.Push(Host.Root.RootElement);
        while (stack.Count > 0)
        {
            var e = stack.Pop();
            yield return e;
            for (int i = e.Children.Count - 1; i >= 0; i--) stack.Push(e.Children[i]);
        }
    }

    public Element? FindById(string id) => Descendants().FirstOrDefault(e => e.Id == id);

    /// <summary>Pumps frames and waits for background catalogs (services/startup/connections) to finish loading.</summary>
    public Element? WaitForIdPrefix(string prefix, int timeoutMs = 10000)
    {
        long deadline = Environment.TickCount64 + timeoutMs;
        while (true)
        {
            var match = Descendants().FirstOrDefault(e => e.Id is { } id && id.StartsWith(prefix, StringComparison.Ordinal));
            if (match is not null || Environment.TickCount64 >= deadline) return match;
            Thread.Sleep(40);
            Settle(2);
        }
    }

    public Element? FindByAttribute(string name, string value) => Descendants().FirstOrDefault(e => e.GetAttribute(name) == value);

    /// <summary>Dispatches a real mouse move/down/up sequence at an element's layout center, then advances deterministic frames.</summary>
    public void Click(Element element)
    {
        var p = element.BoundingRect.Center;
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Move, PointerType.Mouse, 1, p, PointerButtons.None, PointerButtons.None, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Down, PointerType.Mouse, 1, p, PointerButtons.Left, PointerButtons.Left, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Up, PointerType.Mouse, 1, p, PointerButtons.Left, PointerButtons.None, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        Settle(3);
    }

    /// <summary>Dispatches a real left click with Ctrl/Shift modifiers for multi-selection tests.</summary>
    public void ClickWithModifiers(Element element, KeyModifiers modifiers)
    {
        var p = element.BoundingRect.Center;
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Move, PointerType.Mouse, 1, p, PointerButtons.None, PointerButtons.None, modifiers, TimeSpan.Zero, 0.5f, 0, 0));
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Down, PointerType.Mouse, 1, p, PointerButtons.Left, PointerButtons.Left, modifiers, TimeSpan.Zero, 0.5f, 0, 0));
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Up, PointerType.Mouse, 1, p, PointerButtons.Left, PointerButtons.None, modifiers, TimeSpan.Zero, 0.5f, 0, 0));
        Settle(3);
    }

    /// <summary>Dispatches a real right-button move/down/up sequence at an element's layout center.</summary>
    public void RightClick(Element element)
    {
        var p = element.BoundingRect.Center;
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Move, PointerType.Mouse, 1, p, PointerButtons.None, PointerButtons.None, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Down, PointerType.Mouse, 1, p, PointerButtons.Right, PointerButtons.Right, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Up, PointerType.Mouse, 1, p, PointerButtons.Right, PointerButtons.None, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        Settle(3);
    }

    /// <summary>Dispatches a real left-button drag from one element's center to another element's center.</summary>
    public void Drag(Element from, Element to)
    {
        var start = from.BoundingRect.Center;
        var end = to.BoundingRect.Center;
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Move, PointerType.Mouse, 1, start, PointerButtons.None, PointerButtons.None, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Down, PointerType.Mouse, 1, start, PointerButtons.Left, PointerButtons.Left, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        for (int i = 1; i <= 8; i++)
        {
            float t = i / 8f;
            var p = new Point(start.X + (end.X - start.X) * t, start.Y + (end.Y - start.Y) * t);
            Window.SendPointer(new RawPointerEvent(RawPointerEventType.Move, PointerType.Mouse, 1, p, PointerButtons.None, PointerButtons.Left, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
            Tick();
        }
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Up, PointerType.Mouse, 1, end, PointerButtons.Left, PointerButtons.None, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        Settle(3);
    }

    public void DragBy(Element element, float dx, float dy)
    {
        var start = element.BoundingRect.Center;
        var end = new Point(start.X + dx, start.Y + dy);
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Move, PointerType.Mouse, 1, start, PointerButtons.None, PointerButtons.None, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Down, PointerType.Mouse, 1, start, PointerButtons.Left, PointerButtons.Left, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        for (int i = 1; i <= 6; i++)
        {
            float t = i / 6f;
            var p = new Point(start.X + dx * t, start.Y + dy * t);
            Window.SendPointer(new RawPointerEvent(RawPointerEventType.Move, PointerType.Mouse, 1, p, PointerButtons.None, PointerButtons.Left, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
            Tick();
        }
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Up, PointerType.Mouse, 1, end, PointerButtons.Left, PointerButtons.None, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        Settle(3);
    }

    public void ClickAt(float x, float y)
    {
        var p = new Point(x, y);
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Move, PointerType.Mouse, 1, p, PointerButtons.None, PointerButtons.None, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Down, PointerType.Mouse, 1, p, PointerButtons.Left, PointerButtons.Left, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        Window.SendPointer(new RawPointerEvent(RawPointerEventType.Up, PointerType.Mouse, 1, p, PointerButtons.Left, PointerButtons.None, KeyModifiers.None, TimeSpan.Zero, 0.5f, 0, 0));
        Settle(3);
    }

    public void Settle(int frames = 3)
    {
        for (int i = 0; i < frames; i++) Tick();
    }

    public void SendText(string text)
    {
        Window.SendText(text);
        Settle(2);
    }

    public void PressKey(PhysicalKey key, KeyModifiers modifiers = KeyModifiers.None)
    {
        Window.TypeKey(key, modifiers);
        Settle(3);
    }

    public static HeadlessSession Start(AwamStore store, AwamPage page, bool light, int frames, bool trayCard = false, bool trayMenu = false, bool pluginPet = false, int width = 1600, int height = 1000)
    {
        store.Page.Value = page;
        store.IsLight.Value = light;
        Application application = pluginPet
            ? new AwamPluginPetPreviewApplication(store)
            : trayCard
                ? new AwamTrayCardPreviewApplication(store)
                : trayMenu
                    ? new AwamTrayMenuPreviewApplication(store)
                    : new AwamDesktopApplication(store, autoStart: false);
        var platform = new HeadlessPlatform { DefaultScale = 1.0 };
        var size = pluginPet ? new Size(320, 360) : trayCard ? new Size(448, 384) : trayMenu ? new Size(460, 640) : new Size(width, height);
        var window = (HeadlessWindow)platform.CreateWindow(new WindowOptions { Title = "Awam · Awa Task Manager", Size = size });
        var renderer = new SoftwareRenderBackend();
        var clock = new ManualUIClock();
        var errors = new ErrorCounter();
        var lifetime = new SingleViewApplicationLifetime(window, platform, renderer, CreateTextEngine())
        {
            HostConfiguring = host =>
            {
                host.Root.Clock = clock;
                host.Root.Diagnostic += d =>
                {
                    if (d.Severity == DiagnosticSeverity.Error)
                    {
                        Interlocked.Increment(ref errors.Value);
                        Console.Error.WriteLine(d.ToString());
                    }
                };
                host.UseFluentTheme();
                ArcDesign.Attach(host.Root, store);
            },
        };
        var session = lifetime.Attach(application, []);
        bool asyncCatalog = page is AwamPage.Services or AwamPage.Startup or AwamPage.Connections;
        for (int i = 0; i < frames; i++)
        {
            if (asyncCatalog) Thread.Sleep(35);
            clock.Advance(platform.FrameInterval);
            platform.RunFrame();
        }
        return new HeadlessSession(platform, window, renderer, clock, lifetime, session, errors);
    }

    public static HeadlessSession StartRoot(AwamStore store, Node root, int frames = 4, int width = 1600, int height = 1000)
    {
        var platform = new HeadlessPlatform { DefaultScale = 1.0 };
        var window = (HeadlessWindow)platform.CreateWindow(new WindowOptions { Title = "Awam test root", Size = new Size(width, height) });
        var renderer = new SoftwareRenderBackend();
        var clock = new ManualUIClock();
        var errors = new ErrorCounter();
        var lifetime = new SingleViewApplicationLifetime(window, platform, renderer, CreateTextEngine())
        {
            HostConfiguring = host =>
            {
                host.Root.Clock = clock;
                host.Root.Diagnostic += d =>
                {
                    if (d.Severity == DiagnosticSeverity.Error)
                    {
                        Interlocked.Increment(ref errors.Value);
                        Console.Error.WriteLine(d.ToString());
                    }
                };
                host.UseFluentTheme();
                ArcDesign.Attach(host.Root, store);
            },
        };
        var session = lifetime.Attach(new FixedRootApplication(root), []);
        for (int i = 0; i < frames; i++)
        {
            clock.Advance(platform.FrameInterval);
            platform.RunFrame();
        }
        return new HeadlessSession(platform, window, renderer, clock, lifetime, session, errors);
    }

    sealed class FixedRootApplication : Application
    {
        readonly Node _root;
        public FixedRootApplication(Node root) => _root = root;
        public override void OnFrameworkInitializationCompleted()
        {
            if (Lifetime is SingleViewApplicationLifetime single)
                single.MainView = _root;
        }
    }

    public void Tick()
    {
        _clock.Advance(_platform.FrameInterval);
        _platform.RunFrame();
    }

    public void Dispose()
    {
        _session.Dispose();
        _renderer.Dispose();
    }

    static TextEngine CreateTextEngine()
    {
        var fonts = new FontCollection { SystemFonts = SystemFonts.Default };
        string? fontFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", "msyh.ttc");
        if (File.Exists(fontFile))
        {
            try { fonts.RegisterFile(fontFile); } catch { }
        }
        foreach (string generic in new[] { "sans-serif", "system-ui", "ui-sans-serif", "serif" }) fonts.SetGenericFamily(generic, "Microsoft YaHei UI");
        foreach (string generic in new[] { "monospace", "ui-monospace" }) fonts.SetGenericFamily(generic, "Consolas");
        return new DefaultTextEngine(fonts);
    }

    sealed class ErrorCounter
    {
        public int Value;
    }
}
