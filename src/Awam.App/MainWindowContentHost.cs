using System;
using Awam.Core;
using AwAUI.UI;

namespace Awam.App;

/// <summary>
/// Root for the desktop main window. When the app starts hidden (or is sent back to the tray), it renders a
/// tiny placeholder and leaves the full AwamApp tree unmounted so the idle resident footprint stays low.
/// Showing the main window mounts the tree; hiding it again unmounts the tree while keeping AwamStore alive.
/// </summary>
public sealed partial class MainWindowContentHost : Component
{
    readonly AwamStore _store;
    readonly bool _autoStart;
    readonly State<bool> _active;

    public MainWindowContentHost(AwamStore store, bool active, bool autoStart = false)
    {
        _store = store;
        _autoStart = autoStart;
        _active = new State<bool>(active);
    }

    public bool IsActive => _active.Peek();

    public void SetActive(bool active)
    {
        if (_active.Peek() == active) return;
        _active.Value = active;
    }

    protected override Node Build()
    {
        if (!_active.Value)
            return new Div { Id = "main-content-placeholder", Class = (ClassValue)"main-content-placeholder" };
        return new AwamApp(_store, _autoStart, disposeStoreOnUnmount: false);
    }
}
