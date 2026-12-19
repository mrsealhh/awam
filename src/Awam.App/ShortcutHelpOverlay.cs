using System;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.UI;
using ClassValue = AwAUI.UI.ClassValue;

namespace Awam.App;

/// <summary>
/// Portal help overlay toggled by F1. Lists every in-window shortcut and the currently configured Windows
/// global hotkeys; closes via the close button, F1 or Escape (handled by <see cref="AwamStore.HandleShortcut"/>).
/// </summary>
public sealed partial class ShortcutHelpOverlay : Component
{
    internal static string CombineStyle(string root, string extra) =>
        string.IsNullOrEmpty(root) ? extra : root.TrimEnd(';') + ";" + extra;

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        if (!store.ShortcutHelpOpen.Value) return new Div();

        static Node Section(string title) => new Text(title)
        {
            Class = (ClassValue)"shortcut-help-section",
            Style = "margin-top:4px;color:var(--text);font-size:11.5px;font-weight:700;letter-spacing:0.2px;",
        };

        static Node Row(string keys, string description) => new Div
        {
            Class = (ClassValue)"shortcut-help-row",
            Style = "display:flex;align-items:center;gap:10px;min-height:23px;",
            Children =
            [
                new Text(keys)
                {
                    Class = (ClassValue)"shortcut-help-keys",
                    Style = "min-width:132px;flex-shrink:0;padding:2px 7px;border-radius:5px;border:1px solid var(--border);background-color:var(--card-2);color:var(--text);font-size:11px;font-weight:600;white-space:nowrap;",
                },
                new Text(description)
                {
                    Class = (ClassValue)"shortcut-help-desc",
                    Style = "flex:1;min-width:0;color:var(--text-2);font-size:11.5px;line-height:17px;white-space:normal;",
                },
            ],
        };

        var rows = new NodeList
        {
            Section(Loc.T("窗口内快捷键")),
            Row("Ctrl+1–9", Loc.T("切换页面（1–9 对应导航栏顺序）")),
            Row("Ctrl+Tab", Loc.T("切换到下一个页面")),
            Row("Ctrl+Shift+Tab", Loc.T("切换到上一个页面")),
            Row("Ctrl+F", Loc.T("聚焦顶部搜索框")),
            Row("Ctrl+P", Loc.T("暂停或继续采样")),
            Row("Ctrl+L", Loc.T("切换浅色 / 深色主题")),
            Row("F5", Loc.T("立即刷新采样")),
            Row("Ctrl+A", Loc.T("全选当前进程页或我的关注页中可见的进程")),
            Row("Delete", Loc.T("结束选中的进程（弹出确认）")),
            Row("Alt+E", Loc.T("结束选中的进程（与 Delete 相同确认流程）")),
            Row("F1", Loc.T("打开或关闭快捷键帮助")),
            Row("Esc", Loc.T("关闭帮助 / 菜单 / 确认框，或清除多选")),
            Section(Loc.T("Windows 全局热键（可在设置中自定义）")),
        };

        string showHide = store.GlobalHotkeyShowHide.Value + (store.GlobalHotkeyShowHideEnabled.Value ? string.Empty : " " + Loc.T("（未启用）"));
        string quickOpen = store.GlobalHotkeyQuickOpen.Value + (store.GlobalHotkeyQuickOpenEnabled.Value ? string.Empty : " " + Loc.T("（未启用）"));
        rows.Add(Row(showHide, Loc.T("显示或隐藏主窗口")));
        rows.Add(Row(quickOpen, Loc.T("连续按两次快速呼出主窗口")));
        rows.Add(new Text(OperatingSystem.IsWindows()
            ? Loc.T("全局热键由系统注册，可在设置中启用、停用或修改；格式无效或已被占用时会自动回滚并提示。")
            : Loc.T("自定义全局热键仅在 Windows 可用。"))
        {
            Class = (ClassValue)"shortcut-help-note",
            Style = "margin-top:2px;color:var(--muted);font-size:10.5px;line-height:16px;white-space:normal;",
        });

        var header = new Div
        {
            Style = "display:flex;align-items:center;gap:10px;",
            Children =
            [
                new Icon(UiIcons.Settings) { Size = "17px", Class = (ClassValue)"shortcut-help-icon" },
                new Text(Loc.T("快捷键帮助"))
                {
                    Class = (ClassValue)"modal-title",
                    Style = "flex:1;min-width:0;",
                },
                Ui.IconButton("shortcut-help-close", UiIcons.Close, Loc.T("关闭快捷键帮助"), _ => store.CloseShortcutHelp(),
                    "btn sm ghost icon-btn", size: "14px"),
            ],
        };

        var card = new Div
        {
            Id = "shortcut-help-card",
            Class = (ClassValue)"card shortcut-help-card",
            Style = "width:620px;max-width:100%;max-height:calc(100% - 16px);padding:16px 20px;gap:6px;overflow-y:auto;box-shadow:0 24px 80px rgba(0,0,0,0.42);",
            OnPointerDown = e => e.StopPropagation(),
            OnClick = e => e.StopPropagation(),
            Children =
            [
                header,
                new Text(Loc.T("按 F1 或 Esc 关闭；点击空白处也可关闭。"))
                {
                    Class = (ClassValue)"settings-note",
                    Style = "margin-bottom:2px;",
                },
                new Div
                {
                    Class = (ClassValue)"shortcut-help-list",
                    Style = "display:flex;flex-direction:column;gap:3px;",
                    Children = rows,
                },
            ],
        };

        return new Div
        {
            Id = "shortcut-help-overlay",
            Class = (ClassValue)ThemeRuntime.ScopeClass(store, "overlay-backdrop app-scope"),
            Style = CombineStyle(ThemeRuntime.RootStyle(store), "z-index:300;"),
            OnPointerDown = e =>
            {
                if (e.Button == PointerButtons.Left)
                {
                    e.PreventDefault();
                    store.CloseShortcutHelp();
                }
            },
            Children = [card],
        };
    }
}
