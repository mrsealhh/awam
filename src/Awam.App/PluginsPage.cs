using System;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.UI;

namespace Awam.App;

/// <summary>
/// Plugin mode exploration page: master warning/consent switch plus two isolated optional plugins
/// (personal task mascot desktop pet with AI threshold analysis, and custom theme background opacity).
/// Uses Arc controls/switches consistent with the rest of the app.
/// </summary>
public sealed partial class PluginsPage : Component
{
    readonly State<string> _endpointDraft = new(PluginAiConfig.DefaultEndpoint);
    readonly State<string> _apiKeyDraft = new(string.Empty);
    readonly State<string> _modelDraft = new(PluginAiConfig.DefaultModel);
    bool _seeded;

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _ = store.PluginVersion.Value;
        if (!_seeded)
        {
            _seeded = true;
            _endpointDraft.Value = store.PluginAiEndpoint.Value;
            _apiKeyDraft.Value = store.PluginAiApiKey.Value;
            _modelDraft.Value = store.PluginAiModel.Value;
        }

        bool mode = store.PluginModeEnabled.Value;
        bool pet = store.PluginPetEnabled.Value;
        bool petDismissed = store.PluginPetSessionDismissed.Value;
        bool petActive = mode && pet && !petDismissed;
        bool busy = store.PluginAnalysisBusy.Value;
        bool auto = store.PluginAiAutoAnalyze.Value;
        var latest = store.PluginLatestAnalysis.Value;
        string? aiStatus = store.PluginAiStatus.Value;
        var scroll = new Div { Class = (ClassValue)"settings-scroll" };

        // ---- Warning banner (always visible on the plugins page) -------------------------------------------
        scroll.Children.Add(new Div
        {
            Id = "plugin-mode-warning",
            Class = (ClassValue)"plugin-warning",
            Children =
            [
                new Icon(UiIcons.Alert) { Size = "17px", Class = (ClassValue)"plugin-warning-icon" },
                new Div
                {
                    Class = (ClassValue)"plugin-warning-text",
                    Children =
                    [
                        new Text(Loc.T("实验性功能提示：启用插件模式可能存在性能损耗")) { Class = (ClassValue)"plugin-warning-title" },
                        new Text(Loc.T("插件模式用于路线探索。启用后，桌面宠物窗口、后台 AI 请求与自定义背景透明层可能带来额外的 CPU、内存、网络或渲染开销；如出现卡顿可随时关闭插件模式，关闭后不会影响原有任务管理器功能。")) { Class = (ClassValue)"plugin-warning-desc" },
                    ],
                },
            ],
        });

        // ---- Master switch --------------------------------------------------------------------------------
        scroll.Children.Add(Card(
            Loc.T("插件模式"),
            Loc.T("插件模式是隔离的路线探索功能，默认关闭。启用前会再次提示可能存在的性能损耗；所有插件都需要先启用插件模式才会运行，且可单独开关。"),
            [
                Row(Loc.T("总开关"), [
                    new AwA.Arc.Switch
                    {
                        Id = "plugin-mode-toggle",
                        Label = Loc.T("启用插件模式"),
                        Checked = mode,
                        CheckedChanged = store.RequestPluginMode,
                    },
                    new Div
                    {
                        Class = (ClassValue)(mode ? "plugin-state-pill on" : "plugin-state-pill"),
                        Children = [new Text(mode ? Loc.T("已启用 · 请留意性能") : Loc.T("未启用"))],
                    },
                ]),
                new Text(Loc.T("所有插件设置仅保存在本机 preferences.txt；AI 分析会将当前性能快照摘要发送到你在插件 1 中配置的接口。")) { Class = (ClassValue)"settings-desc" },
            ]));

        // ---- Plugin 1: mascot desktop pet + AI threshold analysis -----------------------------------------
        var petChildren = new NodeList();
        if (!mode)
        {
            petChildren.Add(new Div
            {
                Id = "plugin-pet-locked",
                Class = (ClassValue)"settings-note",
                Children = [new Text(Loc.T("插件模式未启用：请先在上方打开插件模式，再启用看板娘桌宠与 AI 分析。"))],
            });
        }
        else
        {
            var petRow = new NodeList
            {
                new AwA.Arc.Switch
                {
                    Id = "plugin-pet-toggle",
                    Label = Loc.T("启用看板娘桌宠"),
                    Checked = pet,
                    CheckedChanged = store.SetPluginPetEnabled,
                },
                new Div
                {
                    Class = (ClassValue)(petActive ? "plugin-state-pill on" : "plugin-state-pill"),
                    Children = [new Text(petActive ? Loc.T("桌宠运行中") : petDismissed ? Loc.T("本次已退出") : Loc.T("桌宠已关闭"))],
                },
            };
            if (!petActive)
                petRow.Add(Ui.Button("plugin-pet-reopen", Loc.T("重新打开桌宠"), _ => store.ReopenPluginPet(), "btn primary sm"));
            petRow.Add(Ui.IconTextButton("plugin-pet-reset", UiIcons.Refresh, Loc.T("桌宠回到右下角"), _ => store.ResetPluginPetPosition(), "btn sm", iconSize: "12px"));
            petChildren.Add(Row(Loc.T("看板娘桌宠"), petRow));
            petChildren.Add(new Text(Loc.T("桌宠动画素材来自 Bai-Cute/big-blue-fish-desktop-pet（PC2005-cloud/dsh-pet，MIT License）；Awam 将其预处理为透明 WebP 嵌入资源并自行实现状态机播放，未打包 WebView/ffmpeg 运行时。")) { Class = (ClassValue)"settings-note" });

            petChildren.Add(Row(Loc.T("AI 接口地址"), [
                new Input
                {
                    Id = "plugin-ai-endpoint",
                    Class = (ClassValue)"settings-text-input plugin-ai-input",
                    Value = _endpointDraft.Value,
                    Placeholder = PluginAiConfig.DefaultEndpoint,
                    OnInput = e => _endpointDraft.Value = e.Value,
                },
            ]));
            petChildren.Add(Row(Loc.T("API Key"), [
                new Input
                {
                    Id = "plugin-ai-key",
                    InputType = "password",
                    Class = (ClassValue)"settings-text-input plugin-ai-input",
                    Value = _apiKeyDraft.Value,
                    Placeholder = Loc.T("可选（本地兼容接口可不填）"),
                    OnInput = e => _apiKeyDraft.Value = e.Value,
                },
            ]));
            petChildren.Add(Row(Loc.T("模型名称"), [
                new Input
                {
                    Id = "plugin-ai-model",
                    Class = (ClassValue)"settings-text-input plugin-ai-input",
                    Value = _modelDraft.Value,
                    Placeholder = PluginAiConfig.DefaultModel,
                    OnInput = e => _modelDraft.Value = e.Value,
                },
                Ui.Button("plugin-ai-save", Loc.T("保存 AI 配置"), _ => store.SavePluginAiConfig(_endpointDraft.Value, _apiKeyDraft.Value, _modelDraft.Value), "btn primary sm"),
            ]));
            petChildren.Add(new Text(Loc.T("兼容 OpenAI Chat Completions 格式（例如 OpenAI / 本地兼容网关）。Key 以明文保存在本机 preferences.txt；不填写 Key 时不会发送 Authorization 头。")) { Class = (ClassValue)"settings-desc" });

            petChildren.Add(Row(Loc.T("自动分析"), [
                new AwA.Arc.Switch
                {
                    Id = "plugin-ai-auto-toggle",
                    Label = Loc.T("指标超阈值自动分析"),
                    Checked = auto,
                    CheckedChanged = store.SetPluginAiAutoAnalyze,
                },
                new Text(auto ? Loc.T("超过阈值时后台静默分析并主动通知") : Loc.T("自动分析已暂停，可手动分析")) { Class = (ClassValue)"settings-desc" },
            ]));

            int cpu = (int)Math.Round(store.PluginAiCpuThreshold.Value);
            int mem = (int)Math.Round(store.PluginAiMemoryThreshold.Value);
            int cooldown = store.PluginAiCooldownSeconds.Value;
            petChildren.Add(Row(Loc.T("CPU 触发阈值"), [
                new AwAUI.Controls.Slider
                {
                    Id = "plugin-ai-cpu-threshold",
                    Class = (ClassValue)"settings-slider",
                    Minimum = 30, Maximum = 99, SmallChange = 1,
                    Value = cpu,
                    ValueChanged = value => store.SetPluginAiCpuThreshold(value),
                    ValueText = $"{cpu}%",
                },
                new Text($"{cpu}%") { Class = (ClassValue)"settings-slider-value" },
            ]));
            petChildren.Add(Row(Loc.T("内存触发阈值"), [
                new AwAUI.Controls.Slider
                {
                    Id = "plugin-ai-memory-threshold",
                    Class = (ClassValue)"settings-slider",
                    Minimum = 30, Maximum = 99, SmallChange = 1,
                    Value = mem,
                    ValueChanged = value => store.SetPluginAiMemoryThreshold(value),
                    ValueText = $"{mem}%",
                },
                new Text($"{mem}%") { Class = (ClassValue)"settings-slider-value" },
            ]));
            petChildren.Add(Row(Loc.T("触发冷却"), [
                new AwAUI.Controls.Slider
                {
                    Id = "plugin-ai-cooldown",
                    Class = (ClassValue)"settings-slider",
                    Minimum = 10, Maximum = 600, SmallChange = 10,
                    Value = cooldown,
                    ValueChanged = value => store.SetPluginAiCooldownSeconds((int)Math.Round(value)),
                    ValueText = $"{cooldown} 秒",
                },
                new Text($"{cooldown} 秒") { Class = (ClassValue)"settings-slider-value" },
            ]));

            petChildren.Add(Row(Loc.T("看板娘操作"), [
                Ui.Button("plugin-analyze-now", Loc.T("立即分析"), _ => store.ManualPluginAnalysis(), "btn primary sm", loading: busy),
                latest is null ? null : Ui.Button("plugin-open-latest", Loc.T("查看最近报告"), _ => store.OpenPluginAnalysis(), "btn sm"),
                new Text(busy ? Loc.T("后台静默分析中…") : auto ? Loc.T("空闲时等待阈值触发") : Loc.T("自动分析已暂停")) { Class = (ClassValue)"settings-desc" },
            ]));
            petChildren.Add(new Text(aiStatus ?? Loc.T("提示：配置好 AI 后，看板娘会在 CPU 或内存达到阈值时自动分析，并在桌宠气泡与提示中通知主人；点击桌宠气泡可查看完整报告。")) { Id = "plugin-ai-status", Class = (ClassValue)"settings-desc" });

            if (latest is not null)
            {
                petChildren.Add(new Div
                {
                    Id = "plugin-latest-analysis",
                    Class = (ClassValue)"plugin-analysis-panel",
                    Children =
                    [
                        new Text(Loc.F("最近分析 · {0} · {1} · {2}", latest.Timestamp.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), latest.Model, latest.TriggerSummary)) { Class = (ClassValue)"plugin-analysis-meta" },
                        new Text(PluginAiText.Shorten(latest.Content, 220)) { Class = (ClassValue)"plugin-analysis-text" },
                    ],
                });
            }
        }
        scroll.Children.Add(Card(
            Loc.T("插件 1 · 个人任务看板娘桌宠"),
            Loc.T("在桌面上放置一位像大肥鱼一样的二次元看板娘桌宠：会在桌面自由游动、偶尔打闹，可拖动位置并配置 AI 接口。点击大肥鱼会触发互动并打开主页面；当 CPU 或内存指标超过设定阈值时，自动在后台静默调用 AI 分析当前性能快照，完成后通过桌宠气泡、应用提示和可交互分析报告主动通知主人。"),
            petChildren));

        // ---- Plugin 2: custom theme background opacity ----------------------------------------------------
        var bgChildren = new NodeList();
        if (!mode)
        {
            bgChildren.Add(new Div
            {
                Id = "plugin-theme-locked",
                Class = (ClassValue)"settings-note",
                Children = [new Text(Loc.T("插件模式未启用：请先在上方打开插件模式，再自定义主题背景透明度。"))],
            });
        }
        else
        {
            bool bgOn = store.PluginThemeTransparencyEnabled.Value;
            double opacityPct = Math.Round(store.PluginThemeBackgroundOpacity.Value * 100);
            bgChildren.Add(Row(Loc.T("自定义背景透明度"), [
                new AwA.Arc.Switch
                {
                    Id = "plugin-theme-transparency-toggle",
                    Label = Loc.T("启用自定义主题背景透明度"),
                    Checked = bgOn,
                    CheckedChanged = store.SetPluginThemeTransparencyEnabled,
                },
                new Div
                {
                    Class = (ClassValue)(store.IsPluginBackgroundActive ? "plugin-state-pill on" : "plugin-state-pill"),
                    Children = [new Text(store.IsPluginBackgroundActive ? Loc.T("已启用") : Loc.T("已关闭"))],
                },
            ]));
            bgChildren.Add(Row(Loc.T("背景不透明度"), [
                new AwAUI.Controls.Slider
                {
                    Id = "plugin-theme-bg-opacity",
                    Class = (ClassValue)"settings-slider",
                    Minimum = 10, Maximum = 100, SmallChange = 1,
                    Value = opacityPct,
                    ValueChanged = value => store.SetPluginThemeBackgroundOpacity(value / 100.0),
                    ValueText = $"{opacityPct:0}%",
                },
                new Text($"{opacityPct:0}%") { Class = (ClassValue)"settings-slider-value" },
            ]));
            bgChildren.Add(new Div
            {
                Class = (ClassValue)"option-row",
                Children =
                [
                    new Text(Loc.T("实时预览")) { Class = (ClassValue)"option-label" },
                    new Div
                    {
                        Id = "plugin-bg-preview",
                        Class = (ClassValue)"plugin-bg-preview",
                        Children =
                        [
                            new Div
                            {
                                Id = "plugin-bg-preview-layer",
                                Class = (ClassValue)"plugin-bg-preview-layer",
                                Style = $"opacity:{store.PluginThemeBackgroundOpacity.Value:0.##};",
                            },
                        ],
                    },
                    new Text(Loc.F("背景层不透明度 {0}% · 越低越透出主题底色", opacityPct)) { Class = (ClassValue)"settings-desc" },
                ],
            });
            bgChildren.Add(new Text(Loc.T("开启后，经典主题与玻璃主题都会启用主题背景层（主题渐变、流光、网格、纯色或本地背景图片），并按上面的不透明度叠在主题底色上：数值越低背景层越透明，露出主题底色；卡片仍保持清晰可读。")) { Class = (ClassValue)"settings-desc" });
            bgChildren.Add(new Text(Loc.T("背景风格与本地图片沿用“设置 → 磨砂玻璃与背景”中的选项；该插件不会改变卡片不透明度。")) { Class = (ClassValue)"settings-desc" });
        }
        scroll.Children.Add(Card(
            Loc.T("插件 2 · 自定义主题背景透明度"),
            Loc.T("允许用户自定义主题背景层的透明度，让经典与玻璃主题都能更灵活地叠配主题渐变、流光、网格、纯色或本地图片背景。"),
            bgChildren));

        return new Div
        {
            Class = (ClassValue)"content-page",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"card",
                    Style = "flex: 1; min-height: 0; padding: 8px;",
                    Children = [scroll],
                },
            ],
        };
    }

    static Div Card(string title, string description, NodeList children)
    {
        var div = new Div { Class = (ClassValue)"card settings-card" };
        div.Children.Add(new Text(title) { Class = (ClassValue)"settings-title" });
        div.Children.Add(new Text(description) { Class = (ClassValue)"settings-desc" });
        foreach (var child in children) div.Children.Add(child);
        return div;
    }

    static Div Row(string label, NodeList children)
    {
        var row = new Div { Class = (ClassValue)"option-row" };
        row.Children.Add(new Text(label) { Class = (ClassValue)"option-label" });
        foreach (var child in children) row.Children.Add(child);
        return row;
    }
}

/// <summary>Interactive full analysis report opened by clicking the desktop-pet bubble or the plugin page button.</summary>
public sealed partial class PluginAnalysisOverlay : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var analysis = store.PluginLatestAnalysis.Value;
        if (analysis is null) return new Div();

        return new Div
        {
            Id = "plugin-analysis-backdrop",
            Class = (ClassValue)ThemeRuntime.ScopeClass(store, "overlay-backdrop app-scope"),
            Style = ThemeRuntime.RootStyle(store),
            Children =
            [
                new Div
                {
                    Id = "plugin-analysis-modal",
                    Class = (ClassValue)ArcDesign.Enter("plugin-analysis-modal"),
                    Children =
                    [
                        new Div
                        {
                            Class = (ClassValue)"plugin-analysis-head",
                            Children =
                            [
                                new Icon(UiIcons.Sparkles) { Size = "20px" },
                                new Div
                                {
                                    Class = (ClassValue)"option-row",
                                    Style = "flex:1;min-width:0;flex-direction:column;align-items:flex-start;gap:2px;",
                                    Children =
                                    [
                                        new Text(Loc.T("看板娘的分析报告")) { Class = (ClassValue)"plugin-analysis-title" },
                                        new Text(Loc.F("{0} · {1} · {2}", analysis.Timestamp.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), analysis.Model, analysis.TriggerSummary)) { Class = (ClassValue)"plugin-analysis-sub" },
                                    ],
                                },
                                Ui.IconButton("plugin-analysis-x", UiIcons.Close, Loc.T("关闭"), _ => store.ClosePluginAnalysis(), "btn sm ghost icon-btn", size: "13px"),
                            ],
                        },
                        new Div
                        {
                            Class = (ClassValue)"plugin-analysis-panel plugin-analysis-scroll",
                            Children = [new Text(analysis.Content) { Id = "plugin-analysis-content", Class = (ClassValue)"plugin-analysis-text" }],
                        },
                        new Text(Loc.T("提示：分析结果由 AI 生成，请结合本机实际情况判断；可按 Esc 关闭。")) { Class = (ClassValue)"settings-note" },
                        new Div
                        {
                            Class = (ClassValue)"plugin-analysis-actions",
                            Children =
                            [
                                Ui.Button("plugin-analysis-open-plugin", Loc.T("打开插件页"), _ =>
                                {
                                    store.ClosePluginAnalysis();
                                    store.Navigate(AwamPage.Plugins);
                                }, "btn sm ghost"),
                                Ui.Button("plugin-analysis-close", Loc.T("知道了"), _ => store.ClosePluginAnalysis(), "btn primary sm"),
                            ],
                        },
                    ],
                },
            ],
        };
    }
}
