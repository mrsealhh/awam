using System;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.Svg;
using AwAUI.UI;

namespace Awam.App;

/// <summary>
/// Accessories page: warning/consent master switch, the mascot desktop pet with custom appearance
/// import and AI threshold analysis, and custom theme background opacity. Uses the same calm
/// hero/columns/section/card layout as the refreshed Settings page and Arc controls throughout.
/// </summary>
public sealed partial class PluginsPage : Component
{
    readonly State<string> _endpointDraft = new(PluginAiConfig.DefaultEndpoint);
    readonly State<string> _apiKeyDraft = new(string.Empty);
    readonly State<string> _modelDraft = new(PluginAiConfig.DefaultModel);
    bool _seeded;

    void PickCustomPet(AwamStore store) => _ = PickCustomPetAsync(store);

    async Task PickCustomPetAsync(AwamStore store)
    {
        try
        {
            var provider = Root?.StorageProvider;
            if (provider is null)
            {
                store.Notify(Loc.T("当前平台没有提供原生文件选择器，无法导入自定义桌宠形象。"), NoticeKind.Error);
                return;
            }
            var options = new FilePickerOptions { Title = Loc.T("选择自定义桌宠形象") };
            var filter = new FilePickerFileType(Loc.T("桌宠动画 / 图片"));
            foreach (string pattern in new[] { "*.webp", "*.gif", "*.png", "*.jpg", "*.jpeg" })
                filter.Patterns.Add(pattern);
            options.FileTypes.Add(filter);
            var file = await provider.OpenFileAsync(options);
            if (file is null) return;
            store.ImportPluginPetCustom(file.Path);
        }
        catch (Exception ex)
        {
            store.Notify(Loc.F("打开图片选择器失败：{0}", ex.Message), NoticeKind.Error);
        }
    }

    void CopyCustomPetPrompt(AwamStore store) => _ = CopyCustomPetPromptAsync(store);

    async Task CopyCustomPetPromptAsync(AwamStore store)
    {
        var clipboard = Root?.Input.Clipboard;
        bool ok = false;
        try
        {
            if (clipboard is not null)
                ok = await clipboard.SetTextAsync(PluginPetCustomPets.AiPrompt).ConfigureAwait(true);
        }
        catch
        {
            ok = false;
        }
        store.Notify(
            ok ? Loc.T("已复制 AI 制作提示词，可交给 AI 生成自定义桌宠动画。") : Loc.T("复制失败：当前平台不支持剪贴板。"),
            ok ? NoticeKind.Success : NoticeKind.Error);
    }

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
        string customPath = store.PluginPetCustomPath.Value;
        string? customName = PluginPetCustomPets.DisplayName(customPath);
        bool hasCustom = customName is not null;
        bool bgOn = store.PluginThemeTransparencyEnabled.Value;
        double opacityPct = Math.Round(store.PluginThemeBackgroundOpacity.Value * 100);

        var scroll = new Div { Class = (ClassValue)"settings-scroll" };
        var columns = new Div { Class = (ClassValue)"settings-columns" };
        var leftColumn = new Div { Class = (ClassValue)"settings-column" };
        var rightColumn = new Div { Class = (ClassValue)"settings-column" };

        // ---- Hero: accessories summary + live status tiles ------------------------------------------------
        scroll.Children.Add(new Div
        {
            Class = (ClassValue)"settings-hero",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"settings-hero-main",
                    Children =
                    [
                        new Text(Loc.T("配件中心")) { Class = (ClassValue)"settings-eyebrow" },
                        new Text(Loc.T("配件")) { Class = (ClassValue)"settings-hero-title" },
                        new Text(Loc.T("按需开启看板娘桌宠、AI 性能分析与主题背景透明度；所有配件默认关闭，设置仅保存在本机。")) { Class = (ClassValue)"settings-hero-sub" },
                    ],
                },
                new Div
                {
                    Class = (ClassValue)"settings-status-strip",
                    Children =
                    [
                        StatusTile(Loc.T("配件模式"), mode ? Loc.T("已启用") : Loc.T("未启用")),
                        StatusTile(Loc.T("看板娘桌宠"), petActive ? Loc.T("桌宠运行中") : petDismissed ? Loc.T("本次已退出") : Loc.T("桌宠已关闭")),
                        StatusTile(Loc.T("主题背景透明度"), mode && bgOn ? $"{opacityPct:0}%" : Loc.T("已关闭")),
                    ],
                },
            ],
        });

        // ---- Warning banner (always visible on the accessories page) --------------------------------------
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
                        new Text(Loc.T("实验性功能提示：启用配件模式可能存在性能损耗")) { Class = (ClassValue)"plugin-warning-title" },
                        new Text(Loc.T("配件模式用于路线探索。启用后，桌面宠物窗口、后台 AI 请求与自定义背景透明层可能带来额外的 CPU、内存、网络或渲染开销；如出现卡顿可随时关闭配件模式，关闭后不会影响原有任务管理器功能。")) { Class = (ClassValue)"plugin-warning-desc" },
                    ],
                },
            ],
        });

        scroll.Children.Add(columns);
        columns.Children.Add(leftColumn);
        columns.Children.Add(rightColumn);

        // ---- Left column: master switch + desktop pet / AI analysis ---------------------------------------
        leftColumn.Children.Add(SectionLabel(Loc.T("看板娘与 AI 分析")));
        var masterChildren = new NodeList
        {
            Row(Loc.T("总开关"), [
                new AwA.Arc.Switch
                {
                    Id = "plugin-mode-toggle",
                    Label = Loc.T("启用配件模式"),
                    Checked = mode,
                    CheckedChanged = store.RequestPluginMode,
                },
                new Div
                {
                    Class = (ClassValue)(mode ? "plugin-state-pill on" : "plugin-state-pill"),
                    Children = [new Text(mode ? Loc.T("已启用 · 请留意性能") : Loc.T("未启用"))],
                },
            ]),
            new Text(Loc.T("所有配件设置仅保存在本机 preferences.txt；AI 分析会将当前性能快照摘要发送到你在配件 1 中配置的接口。")) { Class = (ClassValue)"settings-note" },
        };
        leftColumn.Children.Add(Card(
            Loc.T("配件模式"),
            Loc.T("配件模式是隔离的路线探索功能，默认关闭。启用前会再次提示可能存在的性能损耗；所有配件都需要先启用配件模式才会运行，且可单独开关。"),
            UiIcons.Plugin,
            masterChildren));

        var petChildren = new NodeList
        {
            new Text(Loc.T("隐私提示：启用 AI 分析后，Awam 会将当前性能指标摘要与占用最高的 Top 8 进程名称（含 PID、CPU、内存及可用时的 GPU 占用）发送到你在上方填写的 AI 接口地址；不会发送进程完整路径、命令行、本机文件路径或 API Key（API Key 仅用于请求的 Authorization 头，Windows 下以系统 DPAPI 加密保存在本机 preferences.txt，其他平台仅做兼容编码）。")) { Id = "plugin-ai-privacy-hint", Class = (ClassValue)"settings-note" },
        };
        if (!mode)
        {
            petChildren.Add(new Div
            {
                Id = "plugin-pet-locked",
                Class = (ClassValue)"settings-note",
                Children = [new Text(Loc.T("配件模式未启用：请先在上方打开配件模式，再启用看板娘桌宠与 AI 分析。"))],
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
                Ui.Button("plugin-ai-save", Loc.T("保存 AI 配置"), _ =>
                {
                    if (!store.SavePluginAiConfig(_endpointDraft.Value, _apiKeyDraft.Value, _modelDraft.Value)) return;
                    _endpointDraft.Value = store.PluginAiEndpoint.Peek();
                    _modelDraft.Value = store.PluginAiModel.Peek();
                }, "btn primary sm"),
            ]));
            petChildren.Add(new Text(Loc.T("兼容 OpenAI Chat Completions 格式（例如 OpenAI / 本地兼容网关）。API Key 在 Windows 下以系统 DPAPI 加密保存在本机 preferences.txt（其他平台仅做兼容编码）；不填写 Key 时不会发送 Authorization 头。非本机地址必须使用 HTTPS，http 仅允许 localhost、127.0.0.1 或 [::1]。")) { Class = (ClassValue)"settings-note" });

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
            petChildren.Add(new Text(aiStatus ?? Loc.T("提示：配置好 AI 后，看板娘会在 CPU 或内存达到阈值时自动分析，并在桌宠气泡与提示中通知主人；点击桌宠气泡可查看完整报告。")) { Id = "plugin-ai-status", Class = (ClassValue)"settings-note" });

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
        leftColumn.Children.Add(Card(
            Loc.T("配件 1 · 个人任务看板娘桌宠"),
            Loc.T("在桌面上放置一位像大肥鱼一样的二次元看板娘桌宠：会在桌面自由游动、偶尔打闹，可拖动位置并配置 AI 接口。点击大肥鱼会触发互动并打开主页面；当 CPU 或内存指标超过设定阈值时，自动在后台静默调用 AI 分析当前性能快照，完成后通过桌宠气泡、应用提示和可交互分析报告主动通知主人。"),
            UiIcons.Sparkles,
            petChildren));

        // ---- Right column: custom pet appearance + theme background opacity -------------------------------
        rightColumn.Children.Add(SectionLabel(Loc.T("外观与扩展")));
        var customChildren = new NodeList
        {
            Row(Loc.T("当前形象"), [
                new Text(hasCustom ? Loc.F("自定义：{0}", customName!) : Loc.T("默认大肥鱼动画")) { Id = "plugin-pet-custom-name", Class = (ClassValue)"settings-desc" },
                hasCustom ? Ui.Button("plugin-pet-custom-clear", Loc.T("恢复默认形象"), _ => store.ClearPluginPetCustom(), "btn sm ghost") : null,
            ]),
            Row(Loc.T("导入形象"), [
                Ui.Button("plugin-pet-custom-import", Loc.T("导入自定义桌宠…"), _ => PickCustomPet(store), "btn primary sm"),
                Ui.Button("plugin-pet-custom-prompt", Loc.T("复制 AI 制作提示词"), _ => CopyCustomPetPrompt(store), "btn sm"),
            ]),
            new Text(Loc.T("支持透明动画 WebP / GIF 或 PNG/JPG 静态图（推荐 220×208）。单个文件会用于全部状态；也可在同一文件夹放入 idle / walk / float / wave / happy / drag / think 命名的分状态动画，缺失状态自动回退。")) { Class = (ClassValue)"settings-note" },
            new Text(Loc.T("点击“复制 AI 制作提示词”，把规格与动作清单交给 AI 生成透明素材，再回到这里导入即可，不需要重新编译 Awam。")) { Class = (ClassValue)"settings-note" },
        };
        rightColumn.Children.Add(Card(
            Loc.T("自定义桌宠形象"),
            Loc.T("更换看板娘外观，无需修改程序；自定义素材仅保存在本机，不会上传到网络。"),
            UiIcons.Image,
            customChildren));

        var bgChildren = new NodeList();
        if (!mode)
        {
            bgChildren.Add(new Div
            {
                Id = "plugin-theme-locked",
                Class = (ClassValue)"settings-note",
                Children = [new Text(Loc.T("配件模式未启用：请先在上方打开配件模式，再自定义主题背景透明度。"))],
            });
        }
        else
        {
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
            bgChildren.Add(new Text(Loc.T("背景风格与本地图片沿用“设置 → 磨砂玻璃与背景”中的选项；该配件不会改变卡片不透明度。")) { Class = (ClassValue)"settings-note" });
        }
        rightColumn.Children.Add(Card(
            Loc.T("配件 2 · 自定义主题背景透明度"),
            Loc.T("允许用户自定义主题背景层的透明度，让经典与玻璃主题都能更灵活地叠配主题渐变、流光、网格、纯色或本地图片背景。"),
            UiIcons.Palette,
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

    static Div SectionLabel(string title) => new()
    {
        Class = (ClassValue)"settings-section-label",
        Children =
        [
            new Div { Class = (ClassValue)"settings-section-mark" },
            new Text(title),
        ],
    };

    static Div StatusTile(string label, string value) => new()
    {
        Class = (ClassValue)"settings-status-tile",
        Children =
        [
            new Text(label) { Class = (ClassValue)"settings-status-label" },
            new Text(value) { Class = (ClassValue)"settings-status-value" },
        ],
    };

    static Div Card(string title, string description, SvgDocument icon, NodeList children, string span = "span-12")
    {
        var div = new Div { Class = (ClassValue)("card settings-card " + span) };
        var head = new Div { Class = (ClassValue)"settings-card-head" };
        head.Children.Add(new Div
        {
            Class = (ClassValue)"settings-card-icon",
            Children = [new Icon(icon) { Size = "15px" }],
        });
        var text = new Div { Class = (ClassValue)"settings-card-headtext" };
        text.Children.Add(new Text(title) { Class = (ClassValue)"settings-title" });
        text.Children.Add(new Text(description) { Class = (ClassValue)"settings-desc" });
        head.Children.Add(text);
        div.Children.Add(head);
        var body = new Div { Class = (ClassValue)"settings-card-body" };
        foreach (var child in children)
            if (child is not null) body.Children.Add(child);
        div.Children.Add(body);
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

/// <summary>Interactive full analysis report opened by clicking the desktop-pet bubble or the accessories page button.</summary>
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
                                Ui.Button("plugin-analysis-open-plugin", Loc.T("打开配件页"), _ =>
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
