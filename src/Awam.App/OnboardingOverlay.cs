using System;
using Awam.Core;
using AwAUI.UI;
using ClassValue = AwAUI.UI.ClassValue;

namespace Awam.App;

/// <summary>
/// Non-blocking first-run welcome card shown once for fresh preference files. It is positioned as a floating
/// card (no full-window backdrop) so the app stays usable while it is visible; both buttons and Escape mark it
/// as seen and persist the choice. <see cref="AwamStore.CreateDefault"/> never shows it without AttachPreferences.
/// </summary>
public sealed partial class OnboardingOverlay : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        if (!store.OnboardingOpen.Value) return new Div();

        static Node Highlight(string title, string detail) => new Div
        {
            Style = "display:flex;align-items:flex-start;gap:8px;",
            Children =
            [
                new Div
                {
                    Style = "width:6px;height:6px;border-radius:3px;background-color:var(--accent);margin-top:6px;flex-shrink:0;",
                },
                new Div
                {
                    Style = "display:flex;flex-direction:column;gap:1px;min-width:0;flex:1;",
                    Children =
                    [
                        new Text(title)
                        {
                            Style = "color:var(--text);font-size:11.5px;font-weight:600;white-space:normal;",
                        },
                        new Text(detail)
                        {
                            Style = "color:var(--text-2);font-size:10.5px;line-height:15px;white-space:normal;",
                        },
                    ],
                },
            ],
        };

        var body = new Div
        {
            Class = (ClassValue)"onboarding-body",
            Style = "display:flex;flex-direction:column;gap:8px;",
            Children =
            [
                Highlight(Loc.T("轻量原生"), Loc.T("原生采样与渲染，启动快、占用低；默认浅色主题。")),
                Highlight(Loc.T("隐私优先"), Loc.T("无遥测、无账号、无云端依赖，数据只留在本机。")),
                Highlight(Loc.T("文件占用"), Loc.T("合并 Restart Manager 与句柄扫描，快速找出锁定文件的进程。")),
                Highlight(Loc.T("本机 MCP"), Loc.T("使用 --mcp 可选开启只读 stdio 服务，方便 AI 工具排查。")),
                Highlight(Loc.T("快捷键"), Loc.T("按 F1 随时查看全部快捷键与可自定义的全局热键。")),
            ],
        };

        var actions = new Div
        {
            Style = "display:flex;align-items:center;gap:8px;margin-top:2px;",
            Children =
            [
                new Text(Loc.T("按 Esc 可跳过"))
                {
                    Style = "flex:1;min-width:0;color:var(--muted);font-size:10px;white-space:normal;",
                },
                new Div { Style = "pointer-events:auto;", Children = [Ui.Button("onboarding-skip", Loc.T("跳过"), _ => store.DismissOnboarding(), "btn sm ghost")] },
                new Div { Style = "pointer-events:auto;", Children = [Ui.Button("onboarding-start", Loc.T("开始使用"), _ => store.DismissOnboarding(), "btn primary sm")] },
            ],
        };

        return new Div
        {
            Id = "onboarding-card",
            Class = (ClassValue)ThemeRuntime.ScopeClass(store, "card onboarding-card app-scope"),
            Style = ShortcutHelpOverlay.CombineStyle(ThemeRuntime.RootStyle(store),
                "position:fixed;right:16px;bottom:16px;width:372px;max-width:calc(100% - 32px);padding:16px 18px;gap:10px;z-index:40;pointer-events:none;box-shadow:0 16px 48px rgba(0,0,0,0.28);"),
            Children =
            [
                new Div
                {
                    Style = "display:flex;align-items:center;gap:8px;",
                    Children =
                    [
                        new Div
                        {
                            Style = "display:flex;align-items:center;color:var(--accent);flex-shrink:0;",
                            Children = [new Icon(UiIcons.Sparkles) { Size = "16px" }],
                        },
                        new Text(Loc.T("欢迎使用 Awam"))
                        {
                            Style = "color:var(--text);font-size:14.5px;font-weight:700;white-space:normal;",
                        },
                    ],
                },
                new Text(Loc.T("轻量、原生、注重隐私的 Windows 任务管理器。"))
                {
                    Style = "color:var(--text-2);font-size:11px;line-height:16px;white-space:normal;",
                },
                body,
                actions,
            ],
        };
    }
}
