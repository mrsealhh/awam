using System;
using System.Collections.Generic;
using AwAUI.Graphics;
using AwAUI.Platform;

namespace Awam.App;

/// <summary>One entry in the tray right-click menu; separators ignore Text/IsEnabled/Action.</summary>
public sealed record TrayMenuItemModel(string Text, bool IsEnabled = true, bool IsSeparator = false, Action? Action = null, bool IsDanger = false, string? Icon = null, string? Section = null, bool Compact = false);

/// <summary>Physical-pixel screen rectangle of the tray icon, used to place the hover card beside it.</summary>
public readonly record struct TrayAnchor(int Left, int Top, int Right, int Bottom);

/// <summary>
/// Minimal platform tray abstraction. The production Windows surface is our own Shell_NotifyIcon host so it can
/// receive NOTIFYICON_VERSION_4 hover notifications and show a card; headless tests/fallback use an AwAUI TrayIcon.
/// </summary>
public interface ITraySurface : IDisposable
{
    void SetIcon(Bitmap? icon);
    void SetToolTip(string? toolTip);
    void SetMenu(IReadOnlyList<TrayMenuItemModel> items);
    event Action? Clicked;
    event Action? DoubleClicked;
    event Action<TrayAnchor>? HoverOpen;
    event Action? HoverClose;
}

/// <summary>Optional Windows-only surface capability: system-wide show/hide hotkey (Ctrl+Alt+Esc).</summary>
public interface IGlobalHotkeySurface
{
    bool HotkeyRegistered { get; }
    event Action? HotkeyPressed;
}

/// <summary>Optional Windows-only capability: re-register the hotkey chord at runtime (0/0 disables it).</summary>
public interface IConfigurableHotkeySurface : IGlobalHotkeySurface
{
    bool ConfigureHotkey(uint modifiers, uint virtualKey);
}

/// <summary>Adapter over AwAUI's <see cref="TrayIcon"/> + <see cref="NativeMenu"/> (used by headless tests and non-Win32 fallback).</summary>
public sealed class AwAuiTraySurface : ITraySurface
{
    readonly TrayIcon _icon;
    readonly NativeMenu _menu = new();

    readonly MacTrayHover? _hover;
    IReadOnlyList<TrayMenuItemModel>? _pendingMenu;

    public AwAuiTraySurface(TrayIcon icon, Action<Action>? post = null)
    {
        _icon = icon ?? throw new ArgumentNullException(nameof(icon));
        _icon.Menu = _menu;
        if (OperatingSystem.IsMacOS() && post != null)
            _hover = new MacTrayHover(post, anchor => HoverOpen?.Invoke(anchor), () => HoverClose?.Invoke(), FlushPendingMenu);
        _icon.Clicked += OnClicked;
        _icon.DoubleClicked += OnDoubleClicked;
    }

    public TrayIcon Underlying => _icon;

    public void SetIcon(Bitmap? icon) => _icon.Icon = icon;

    public void SetToolTip(string? toolTip)
    {
        // AppKit's native tooltip obscures the live chart on hover.
        if (_hover is null) _icon.ToolTip = toolTip;
    }

    public void SetMenu(IReadOnlyList<TrayMenuItemModel> items)
    {
        // Rebuilding an open NSMenu drops AwAUI's mapping from the displayed items to their actions.
        if (_hover is { IsMenuTracking: true })
        {
            _pendingMenu = items;
            return;
        }
        _menu.Items.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.IsSeparator)
            {
                _menu.Items.Add(NativeMenuItem.Separator());
                continue;
            }
            var native = new NativeMenuItem(item.Text) { IsEnabled = item.IsEnabled };
            if (item.Action is { } action) native.Click += () => action();
            _menu.Items.Add(native);
        }
        _menu.NotifyChanged();
    }

    void FlushPendingMenu()
    {
        if (_pendingMenu is not { } latest) return;
        _pendingMenu = null;
        SetMenu(latest);
    }

    void OnClicked() => Clicked?.Invoke();
    void OnDoubleClicked() => DoubleClicked?.Invoke();

    public event Action? Clicked;
    public event Action? DoubleClicked;
    public event Action<TrayAnchor>? HoverOpen;
    public event Action? HoverClose;

    public void Dispose()
    {
        _hover?.Dispose();
        _pendingMenu = null;
        _icon.Clicked -= OnClicked;
        _icon.DoubleClicked -= OnDoubleClicked;
        _icon.Menu = null;
        _icon.Dispose();
    }
}
