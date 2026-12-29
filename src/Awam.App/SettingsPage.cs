using System;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.Svg;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class SettingsPage : Component
{
    readonly State<string> _bgColorDraft = new(string.Empty);
    readonly State<string> _bgImageDraft = new(string.Empty);
    readonly State<int> _auxVersion = new(0);
    TaskManagerReplacementStatus? _taskManagerStatus;
    int _taskManagerQueriedVersion = -1;
    bool _draftsSeeded;

    void EnableTaskManagerReplacement(AwamStore store)
    {
        string? error = TaskManagerReplacement.Enable();
        if (error is not null) store.Notify(error, NoticeKind.Error);
        else store.Notify(Loc.T("已启用系统任务管理器替换：Ctrl+Shift+Esc、任务栏“任务管理器”或 taskmgr.exe 现在会打开 Awam。"), NoticeKind.Success);
        _auxVersion.Value = _auxVersion.Peek() + 1;
    }

    void DisableTaskManagerReplacement(AwamStore store)
    {
        string? error = TaskManagerReplacement.Disable();
        if (error is not null) store.Notify(error, NoticeKind.Error);
        else store.Notify(Loc.T("已恢复 Windows 自带任务管理器。"), NoticeKind.Success);
        _auxVersion.Value = _auxVersion.Peek() + 1;
    }

    static Node BgOption(string id, string label, bool active, Action onClick) =>
        Ui.Button(id, label, _ => onClick(), active ? "chip is-active" : "chip");

    static string ThemeName(AppTheme theme) => theme switch
    {
        AppTheme.ClassicLight => Loc.T("经典浅色"),
        AppTheme.ClassicDark => Loc.T("经典深色"),
        AppTheme.GlassAurora => Loc.T("极光玻璃"),
        AppTheme.GlassFrost => Loc.T("霜白玻璃"),
        AppTheme.GlassObsidian => Loc.T("曜石玻璃"),
        AppTheme.GlassRose => Loc.T("玫瑰玻璃"),
        AppTheme.GlassOcean => Loc.T("深海玻璃"),
        AppTheme.GlassMint => Loc.T("薄荷玻璃"),
        _ => theme.ToString(),
    };

    static string ThemeSub(AppTheme theme) => theme switch
    {
        AppTheme.ClassicLight => Loc.T("纯色 · 浅色"),
        AppTheme.ClassicDark => Loc.T("纯色 · 深色"),
        AppTheme.GlassFrost or AppTheme.GlassRose or AppTheme.GlassMint => Loc.T("磨砂玻璃 · 浅色"),
        _ => Loc.T("磨砂玻璃 · 深色"),
    };

    void ApplyBackgroundColor(AwamStore store)
    {
        string raw = _bgColorDraft.Value;
        if (string.IsNullOrWhiteSpace(raw))
        {
            store.SetBackgroundColor(string.Empty);
            store.Notify(Loc.T("已清除自定义背景颜色。"), NoticeKind.Success);
            return;
        }
        if (!ThemeCatalog.TryNormalizeHexColor(raw, out var hex))
        {
            store.Notify(Loc.T("颜色格式无效：请输入 #RRGGBB 或 #RGB。"), NoticeKind.Error);
            return;
        }
        store.SetBackgroundColor(hex);
        _bgColorDraft.Value = hex;
        if (store.BackgroundStyle.Peek() != AppBackgroundStyle.Solid)
            store.SetBackgroundStyle(AppBackgroundStyle.Solid);
        store.Notify(Loc.F("已应用背景颜色 {0}。", hex), NoticeKind.Success);
    }

    void ApplyBackgroundImage(AwamStore store)
    {
        string path = _bgImageDraft.Value.Trim().Trim('"');
        if (string.IsNullOrEmpty(path))
        {
            store.SetBackgroundImagePath(string.Empty);
            store.Notify(Loc.T("已清除背景图片。"), NoticeKind.Success);
            return;
        }
        if (!System.IO.File.Exists(path))
        {
            store.Notify(Loc.T("找不到指定的背景图片文件，请检查路径。"), NoticeKind.Error);
            return;
        }
        store.SetBackgroundImagePath(path);
        _bgImageDraft.Value = store.BackgroundImagePath.Value;
        store.SetBackgroundStyle(AppBackgroundStyle.Image);
        store.Notify(Loc.T("已应用本地背景图片。"), NoticeKind.Success);
    }

    void PickBackgroundImage(AwamStore store) => _ = PickBackgroundImageAsync(store);

    async Task PickBackgroundImageAsync(AwamStore store)
    {
        try
        {
            var provider = Root?.StorageProvider;
            if (provider is null)
            {
                store.Notify(Loc.T("当前平台没有提供原生文件选择器，请手动输入背景图片路径。"), NoticeKind.Error);
                return;
            }
            var file = await provider.OpenFileAsync(new FilePickerOptions { Title = Loc.T("选择背景图片") });
            if (file is null) return;
            store.SetBackgroundImagePath(file.Path);
            _bgImageDraft.Value = store.BackgroundImagePath.Value;
            store.SetBackgroundStyle(AppBackgroundStyle.Image);
            store.Notify(Loc.T("已应用本地背景图片。"), NoticeKind.Success);
        }
        catch (Exception ex)
        {
            store.Notify(Loc.F("打开图片选择器失败：{0}", ex.Message), NoticeKind.Error);
        }
    }

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _ = store.HardwareVersion.Value;
        _ = _auxVersion.Value;
        bool paused = store.Paused.Value;
        int interval = store.IntervalMs.Value;
        bool demo = store.IsDemo.Value;
        bool closeToTray = store.CloseToTray.Value;
        var language = Loc.Current;

        var scroll = new Div { Class = (ClassValue)"settings-scroll" };
        var columns = new Div { Class = (ClassValue)"settings-columns" };
        var leftColumn = new Div { Class = (ClassValue)"settings-column" };
        var rightColumn = new Div { Class = (ClassValue)"settings-column" };

        var activeTheme = store.ActiveTheme;
        var bgStyle = store.BackgroundStyle.Value;
        if (!_draftsSeeded)
        {
            _draftsSeeded = true;
            _bgColorDraft.Value = store.BackgroundColor.Value;
            _bgImageDraft.Value = store.BackgroundImagePath.Value;
        }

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
                        new Text(Loc.T("偏好设置")) { Class = (ClassValue)"settings-eyebrow" },
                        new Text(Loc.T("设置")) { Class = (ClassValue)"settings-hero-title" },
                        new Text(Loc.T("管理界面、采样与系统集成，所有更改会立即保存到本机。")) { Class = (ClassValue)"settings-hero-sub" },
                    ],
                },
                new Div
                {
                    Class = (ClassValue)"settings-status-strip",
                    Children =
                    [
                        StatusTile(Loc.T("主题"), ThemeName(activeTheme)),
                        StatusTile(Loc.T("采样间隔"), AwamStore.FormatInterval(interval)),
                        StatusTile(Loc.T("数据源"), demo ? Loc.T("演示数据") : Loc.T("实时")),
                    ],
                },
            ],
        });
        scroll.Children.Add(columns);
        columns.Children.Add(leftColumn);
        columns.Children.Add(rightColumn);

        leftColumn.Children.Add(SectionLabel(Loc.T("外观与体验")));

        var themeTiles = new Div { Class = (ClassValue)"theme-grid" };
        foreach (var option in ThemeCatalog.AllThemes)
        {
            var candidate = option;
            bool active = activeTheme == candidate;
            string key = candidate.Key();
            string tileId = candidate switch
            {
                AppTheme.ClassicLight => "settings-theme-light",
                AppTheme.ClassicDark => "settings-theme-dark",
                _ => "settings-theme-" + key,
            };
            var tile = new Div
            {
                Id = tileId,
                Class = (ClassValue)("theme-tile" + (active ? " is-active" : "")),
                OnClick = _ => store.SetTheme(candidate),
                Children =
                [
                    new Div { Class = (ClassValue)("theme-swatch " + key) },
                    new Div
                    {
                        Class = (ClassValue)"theme-tile-text",
                        Children =
                        [
                            new Text(ThemeName(candidate)) { Class = (ClassValue)"theme-tile-name" },
                            new Text(ThemeSub(candidate)) { Class = (ClassValue)"theme-tile-sub" },
                        ],
                    },
                ],
            };
            tile.Attributes["role"] = "button";
            if (active) tile.Attributes["aria-pressed"] = "true";
            themeTiles.Children.Add(tile);
        }
        double opacityPercent = Math.Round(store.GlassOpacity.Value * 100);
        double blurPx = store.GlassBlur.Value;
        double dimPercent = Math.Round(store.BackgroundDim.Value * 100);

        leftColumn.Children.Add(Card(
            Loc.T("外观与主题"),
            Loc.T("提供经典浅色/深色与 6 款磨砂玻璃主题。玻璃主题采用半透明卡片、背景模糊与渐变光效；切换主题不会重建监控引擎，也不会清空进程或历史数据。"),
            UiIcons.Palette,
            [
                new Div
                {
                    Class = (ClassValue)"option-row",
                    Style = "align-items: flex-start;",
                    Children =
                    [
                        new Text(Loc.T("主题")) { Class = (ClassValue)"option-label" },
                        themeTiles,
                    ],
                },
                Row(Loc.T("字体大小"), [
                    OptionButton("settings-font-85", Loc.T("紧凑 85%"), Math.Abs(store.FontScale.Value - 0.85) < 0.01, () => store.SetFontScale(0.85)),
                    OptionButton("settings-font-100", Loc.T("标准 100%"), Math.Abs(store.FontScale.Value - 1.0) < 0.01, () => store.SetFontScale(1.0)),
                    OptionButton("settings-font-115", Loc.T("大 115%"), Math.Abs(store.FontScale.Value - 1.15) < 0.01, () => store.SetFontScale(1.15)),
                    OptionButton("settings-font-130", Loc.T("特大 130%"), Math.Abs(store.FontScale.Value - 1.3) < 0.01, () => store.SetFontScale(1.3)),
                ]),
                Row(Loc.T("动画"), [new AwA.Arc.Switch
                {
                    Id = "settings-reduce-motion", Label = Loc.T("减少动态效果"),
                    Checked = store.ReduceMotion.Value, CheckedChanged = store.SetReduceMotion,
                }]),
                Row(Loc.T("跟随系统强调色"), [
                    new AwA.Arc.Switch
                    {
                        Id = "settings-follow-accent", Label = Loc.T("跟随 Windows 强调色"),
                        Checked = store.FollowSystemAccent.Value, CheckedChanged = store.SetFollowSystemAccent,
                    },
                    new Text(Loc.T("读取 Windows 个性化强调色并覆盖主题的 --accent 系列变量。")) { Class = (ClassValue)"settings-desc" },
                ]),
                Row(Loc.T("Mica 背景材质"), [
                    new AwA.Arc.Switch
                    {
                        Id = "settings-mica-backdrop", Label = Loc.T("启用 Mica 背景材质"),
                        Checked = store.UseMicaBackdrop.Value, CheckedChanged = store.SetUseMicaBackdrop,
                    },
                    new Text(Loc.T("Windows 11 22H2+：隐藏自带背景层，标题栏、导航与页脚透出系统 Mica 材质。")) { Class = (ClassValue)"settings-desc" },
                ]),
                Row(Loc.T("进程页顶部状态"), [
                    new AwA.Arc.Switch
                    {
                        Id = "settings-process-overview", Label = Loc.T("显示进程页顶部状态"),
                        Checked = store.ShowProcessOverview.Value, CheckedChanged = store.SetShowProcessOverview,
                    },
                    new Text(Loc.T("显示进程页顶部的 CPU、内存、磁盘、网络与 GPU 概览状态卡片；关闭后进程表获得更多空间，默认开启。")) { Class = (ClassValue)"settings-desc" },
                ]),
                Row(Loc.T("性能页风格"), [
                    new AwA.Arc.Switch
                    {
                        Id = "settings-performance-classic", Label = Loc.T("Windows 原版风格性能页"),
                        Checked = store.PerformanceClassic.Value, CheckedChanged = store.SetPerformanceClassic,
                    },
                    new Text(Loc.T("使用接近 Windows 任务管理器的白底小图、引擎网格与硬件属性布局；关闭则使用 Awam 现代卡片风格。")) { Class = (ClassValue)"settings-desc" },
                ]),
            ],
            "span-12"));

        var glassLeft = new NodeList
        {
            Row(Loc.T("背景风格"), [
                BgOption("settings-bg-auto", Loc.T("主题默认"), bgStyle == AppBackgroundStyle.Auto, () => store.SetBackgroundStyle(AppBackgroundStyle.Auto)),
                BgOption("settings-bg-mesh", Loc.T("流光"), bgStyle == AppBackgroundStyle.Mesh, () => store.SetBackgroundStyle(AppBackgroundStyle.Mesh)),
                BgOption("settings-bg-grid", Loc.T("网格"), bgStyle == AppBackgroundStyle.Grid, () => store.SetBackgroundStyle(AppBackgroundStyle.Grid)),
                BgOption("settings-bg-solid", Loc.T("纯色"), bgStyle == AppBackgroundStyle.Solid, () => store.SetBackgroundStyle(AppBackgroundStyle.Solid)),
                BgOption("settings-bg-image", Loc.T("图片"), bgStyle == AppBackgroundStyle.Image, () => store.SetBackgroundStyle(AppBackgroundStyle.Image)),
            ]),
            Row(Loc.T("背景颜色"), [
                new Div
                {
                    Class = (ClassValue)"settings-field-group",
                    Children =
                    [
                        new Input
                        {
                            Id = "settings-bg-color",
                            Class = (ClassValue)"settings-text-input",
                            Value = _bgColorDraft.Value,
                            Placeholder = Loc.T("纯色背景，例如 #0b1234"),
                            OnInput = e => _bgColorDraft.Value = e.Value,
                        },
                        Ui.Button("settings-bg-color-apply", Loc.T("应用颜色"), _ => ApplyBackgroundColor(store), "btn sm"),
                        Ui.Button("settings-bg-color-clear", Loc.T("清除颜色"), _ =>
                        {
                            _bgColorDraft.Value = string.Empty;
                            store.SetBackgroundColor(string.Empty);
                        }, "btn sm ghost"),
                    ],
                },
            ]),
            Row(Loc.T("背景图片"), [
                new Div
                {
                    Class = (ClassValue)"settings-field-group",
                    Children =
                    [
                        new Input
                        {
                            Id = "settings-bg-image",
                            Class = (ClassValue)"settings-text-input",
                            Value = _bgImageDraft.Value,
                            Placeholder = Loc.T("图片路径（PNG / JPG / WebP）"),
                            OnInput = e => _bgImageDraft.Value = e.Value,
                        },
                        Ui.Button("settings-bg-image-apply", Loc.T("应用图片"), _ => ApplyBackgroundImage(store), "btn sm"),
                        Ui.Button("settings-bg-image-pick", Loc.T("选择图片…"), _ => PickBackgroundImage(store), "btn sm"),
                        Ui.Button("settings-bg-image-clear", Loc.T("清除图片"), _ =>
                        {
                            _bgImageDraft.Value = string.Empty;
                            store.SetBackgroundImagePath(string.Empty);
                        }, "btn sm ghost"),
                    ],
                },
            ]),
        };
        if (!string.IsNullOrWhiteSpace(store.BackgroundColor.Value))
            glassLeft.Add(new Text(Loc.F("当前纯色背景：{0}", store.BackgroundColor.Value)) { Class = (ClassValue)"settings-note" });
        if (!string.IsNullOrWhiteSpace(store.BackgroundImagePath.Value))
            glassLeft.Add(new Text(Loc.F("当前背景图片：{0}", store.BackgroundImagePath.Value)) { Class = (ClassValue)"settings-note" });
        if (bgStyle == AppBackgroundStyle.Image && !ThemeRuntime.HasBackgroundImage(store))
            glassLeft.Add(new Text(Loc.T("背景图片尚未设置或文件不存在，将回退到主题默认渐变背景。")) { Class = (ClassValue)"settings-note" });

        var glassRight = new NodeList
        {
            Row(Loc.T("玻璃不透明度"), [
                new AwAUI.Controls.Slider
                {
                    Id = "settings-glass-opacity",
                    Class = (ClassValue)"settings-slider",
                    Minimum = 0.25, Maximum = 0.92, SmallChange = 0.01,
                    Value = store.GlassOpacity.Value,
                    ValueChanged = value => store.SetGlassOpacity(value),
                    ValueText = $"{opacityPercent:0}%",
                },
                new Text($"{opacityPercent:0}%") { Class = (ClassValue)"settings-slider-value" },
            ]),
            Row(Loc.T("背景模糊"), [
                new AwAUI.Controls.Slider
                {
                    Id = "settings-glass-blur",
                    Class = (ClassValue)"settings-slider",
                    Minimum = 0, Maximum = 48, SmallChange = 1,
                    Value = store.GlassBlur.Value,
                    ValueChanged = value => store.SetGlassBlur(value),
                    ValueText = $"{blurPx:0} px",
                },
                new Text($"{blurPx:0} px") { Class = (ClassValue)"settings-slider-value" },
            ]),
            Row(Loc.T("背景压暗"), [
                new AwAUI.Controls.Slider
                {
                    Id = "settings-bg-dim",
                    Class = (ClassValue)"settings-slider",
                    Minimum = 0, Maximum = 0.85, SmallChange = 0.01,
                    Value = store.BackgroundDim.Value,
                    ValueChanged = value => store.SetBackgroundDim(value),
                    ValueText = $"{dimPercent:0}%",
                },
                new Text($"{dimPercent:0}%") { Class = (ClassValue)"settings-slider-value" },
            ]),
            Row(Loc.T("重置玻璃设置"), [
                Ui.IconTextButton("settings-glass-reset", UiIcons.Refresh, Loc.T("恢复默认玻璃与背景设置"), _ =>
                {
                    _bgColorDraft.Value = string.Empty;
                    _bgImageDraft.Value = string.Empty;
                    store.ResetGlassSettings();
                }, "btn sm", iconSize: "12px"),
                activeTheme.IsGlass() ? null : new Text(Loc.T("当前为经典主题，切换到玻璃主题即可看到背景效果。")) { Class = (ClassValue)"settings-desc" },
            ]),
        };

        var glassBody = new NodeList();
        foreach (var child in glassLeft) glassBody.Add(child);
        foreach (var child in glassRight) glassBody.Add(child);
        leftColumn.Children.Add(Card(
            Loc.T("磨砂玻璃与背景"),
            Loc.T("背景、不透明度与模糊设置作用于玻璃主题（经典主题保持纯色）。支持主题默认/流光/网格/纯色/本地图片五种背景风格；图片仅在本地读取，不复制也不上传。"),
            UiIcons.Layout,
            glassBody,
            "span-12"));

        rightColumn.Children.Add(SectionLabel(Loc.T("桌面与系统")));
        rightColumn.Children.Add(Card(
            Loc.T("语言与区域"),
            Loc.T("界面文字立即切换，无需重启；设置仅影响本机界面语言，不改变数据采集。新增语言只需在本地化表中追加一列。"),
            UiIcons.Globe,
            [
                Row(Loc.T("界面语言"), [
                    OptionButton("settings-language-zh", "简体中文", language == AppLanguage.ZhHans, () => store.SetLanguage(AppLanguage.ZhHans)),
                    OptionButton("settings-language-zh-tw", "繁體中文", language == AppLanguage.TraditionalChinese, () => store.SetLanguage(AppLanguage.TraditionalChinese)),
                    OptionButton("settings-language-en", "English", language == AppLanguage.English, () => store.SetLanguage(AppLanguage.English)),
                    OptionButton("settings-language-ja", "日本語", language == AppLanguage.Japanese, () => store.SetLanguage(AppLanguage.Japanese)),
                    OptionButton("settings-language-ko", "한국어", language == AppLanguage.Korean, () => store.SetLanguage(AppLanguage.Korean)),
                    OptionButton("settings-language-de", "Deutsch", language == AppLanguage.German, () => store.SetLanguage(AppLanguage.German)),
                    OptionButton("settings-language-es", "Español", language == AppLanguage.Spanish, () => store.SetLanguage(AppLanguage.Spanish)),
                ]),
            ],
            "span-6"));

        rightColumn.Children.Add(Card(
            Loc.T("后台运行"),
            Loc.T("自动启动在登录系统后生效。隐藏窗口后，可从系统托盘或菜单栏重新打开 Awam。"),
            UiIcons.Power,
            [
                Row(Loc.T("开机自动启动"), [new AwA.Arc.Switch
                {
                    Id = "settings-start-login", Checked = store.StartAtLogin.Value, CheckedChanged = store.SetStartAtLogin,
                }]),
                Row(Loc.T("启动时隐藏主窗口"), [new AwA.Arc.Switch
                {
                    Id = "settings-start-hidden", Checked = store.StartHidden.Value, CheckedChanged = store.SetStartHidden,
                }]),
                Row(Loc.T("后台低功耗模式"), [new AwA.Arc.Switch
                {
                    Id = "settings-background-low-power", Checked = store.BackgroundLowPower.Value,
                    CheckedChanged = store.SetBackgroundLowPower,
                }, new Text(Loc.T("隐藏或最小化时每 5 秒采样一次。")) { Class = (ClassValue)"settings-desc" }]),
                Row(Loc.T("关闭主窗口时"), [
                    OptionButton("settings-close-tray", Loc.T("继续后台运行（默认）"), closeToTray, () => store.SetCloseToTray(true)),
                    OptionButton("settings-close-exit", Loc.T("直接退出"), !closeToTray, () => store.SetCloseToTray(false)),
                ]),
            ],
            "span-6"));

        _ = store.RulesVersion.Value;
        var ruleChildren = new NodeList();
        if (store.Rules.Count == 0)
        {
            ruleChildren.Add(new Text(Loc.T("尚无启动规则。在进程页右键菜单中可为程序设置启动时优先级或效率模式。")) { Class = (ClassValue)"settings-desc" });
        }
        else
        {
            for (int i = 0; i < store.Rules.Count; i++)
            {
                var rule = store.Rules[i];
                var labels = new NodeList
                {
                    new Text(rule.ImageName) { Class = (ClassValue)"settings-title" },
                };
                if (rule.PriorityClass is uint priority)
                    labels.Add(new Text(Loc.F("优先级：{0}", Formatting.Priority((int)priority))) { Class = (ClassValue)"settings-desc" });
                if (rule.EfficiencyMode == true)
                    labels.Add(new Text(Loc.T("启动时自动开启效率模式")) { Class = (ClassValue)"settings-desc" });
                ruleChildren.Add(new Div
                {
                    Class = (ClassValue)"option-row",
                    Style = "justify-content: space-between;",
                    Children =
                    [
                        new Div { Class = (ClassValue)"option-row plain", Style = "flex: 1; min-width: 0;", Children = labels },
                        Ui.Button("rule-remove-" + rule.NormalizedImage, Loc.T("删除"), _ => store.RemoveRule(rule.ImageName), "btn sm danger"),
                    ],
                });
            }
        }
        rightColumn.Children.Add(Card(
            Loc.T("启动规则"),
            Loc.T("为指定程序保存启动时的优先级或效率模式规则，实时采样发现该程序的新进程时自动应用一次；规则仅保存在本机 preferences.txt。"),
            UiIcons.Leaf,
            ruleChildren,
            "span-6"));

        rightColumn.Children.Add(Card(
            Loc.T("桌面常驻卡片"),
            Loc.T("开启后在桌面显示与托盘悬停卡相同的实时趋势卡片（CPU、内存、GPU、网络与磁盘）。默认位于屏幕右上角，可按住卡片拖动到任意位置，位置自动保存到 preferences.txt。"),
            UiIcons.Monitor,
            [
                Row(Loc.T("显示桌面卡片"), [new AwA.Arc.Switch
                {
                    Id = "settings-desktop-widget",
                    Label = Loc.T("常驻桌面卡片"),
                    Checked = store.ShowDesktopWidget.Value,
                    CheckedChanged = store.SetShowDesktopWidget,
                }]),
                Row(Loc.T("卡片位置"), [
                    Ui.IconTextButton("settings-desktop-widget-reset", UiIcons.Refresh, Loc.T("回到屏幕右上角"), _ => store.ResetDesktopWidgetPosition(), "btn sm", iconSize: "12px"),
                    new Text(Loc.T("默认右上角 · 可按住卡片自由拖动")) { Class = (ClassValue)"settings-desc" },
                ]),
            ],
            "span-6"));

        leftColumn.Children.Add(SectionLabel(Loc.T("监控与隐私")));

        var intervalButtons = new NodeList();
        foreach (int option in AwamStore.IntervalOptions)
        {
            int ms = option;
            intervalButtons.Add(OptionButton("settings-interval-" + ms, AwamStore.FormatInterval(ms), interval == ms, () => store.SetInterval(ms)));
        }

        leftColumn.Children.Add(Card(
            Loc.T("采样与性能"),
            Loc.T("采样在后台线程进行，每次产生一个不可变的 MonitorSnapshot。界面只在采样完成时更新，不轮询、不在渲染循环里读取系统 API。缩短间隔会提高时间分辨率，也会增加 CPU 唤醒频率。"),
            UiIcons.Activity,
            [
                Row(Loc.T("采样间隔"), intervalButtons),
                Row(Loc.T("采样控制"), [
                    Ui.IconTextButton("settings-pause-toggle", paused ? UiIcons.Play : UiIcons.Pause, paused ? Loc.T("恢复采样") : Loc.T("暂停采样"), _ => store.SetPaused(!paused), paused ? "btn primary sm" : "btn sm", iconSize: "12px"),
                    Ui.IconTextButton("settings-sample-now", UiIcons.Refresh, Loc.T("立即采样一次"), _ => store.RefreshNow(), "btn sm", iconSize: "12px"),
                ]),
                Row(Loc.T("日志与诊断"), [
                    Ui.IconTextButton("settings-export-diagnostics", UiIcons.Download, Loc.T("导出诊断信息"), _ => BeginExportDiagnostics(store), "btn sm", iconSize: "12px"),
                    Ui.IconTextButton("settings-copy-log-path", UiIcons.Copy, Loc.T("复制日志路径"), _ => BeginCopyLogPath(store), "btn sm", iconSize: "12px"),
                    Ui.IconTextButton("settings-open-log-dir", UiIcons.Folder, Loc.T("打开日志目录"), _ => OpenLogDirectory(store), "btn sm", iconSize: "12px"),
                ]),
                new Text(Loc.F("日志目录：{0}", ErrorLog.StorageDirectory)) { Id = "settings-log-path", Class = (ClassValue)"settings-desc mono" },
                new Text(Loc.T("遇到问题请导出诊断信息，或上传日志目录中的 errors.log 与 awaui-win32.log 以协助定位。")) { Class = (ClassValue)"settings-desc" },
                new SettingsSamplingStatsView(),
            ],
            "span-12"));

        rightColumn.Children.Add(Card(
            Loc.T("数据源"),
            OperatingSystem.IsMacOS() ? Loc.T("实时模式采集本机进程和性能。演示模式使用合成数据，切换数据源会重置历史缓冲区。") : Loc.T("实时模式直接读取本机 Windows 原生接口；演示模式仅替换进程、性能与历史遥测为确定性合成数据（含 24 小时合成历史），不会操作系统进程；服务、启动项、连接与文件占用页面仍只读浏览本机实时系统。切换数据源会重置历史缓冲区。"),
            UiIcons.Server,
            [
                Row(Loc.T("当前数据"), [
                    OptionButton("settings-source-live", Loc.T("实时系统数据"), !demo, () => store.SwitchDemo(false)),
                    OptionButton("settings-source-demo", Loc.T("演示数据（24 小时合成历史）"), demo, () => store.SwitchDemo(true)),
                ]),
            ],
            "span-6"));

        int auxVersion = _auxVersion.Value;
        if (_taskManagerQueriedVersion != auxVersion || _taskManagerStatus is null)
        {
            _taskManagerStatus = TaskManagerReplacement.Query();
            _taskManagerQueriedVersion = auxVersion;
        }
        var tm = _taskManagerStatus;
        var tmButtons = new NodeList();
        if (tm.State == TaskManagerReplacementState.Disabled)
            tmButtons.Add(Ui.Button("settings-taskmgr-enable", Loc.T("启用替换"), _ => EnableTaskManagerReplacement(store), "btn primary sm"));
        if (tm.State == TaskManagerReplacementState.Enabled)
            tmButtons.Add(Ui.Button("settings-taskmgr-disable", Loc.T("恢复 Windows 任务管理器"), _ => DisableTaskManagerReplacement(store), "btn danger sm"));
        tmButtons.Add(Ui.IconTextButton("settings-taskmgr-refresh", UiIcons.Refresh, Loc.T("刷新状态"), _ => _auxVersion.Value = _auxVersion.Peek() + 1, "btn sm", iconSize: "12px"));
        rightColumn.Children.Add(Card(
            Loc.T("系统任务管理器"),
            tm.Detail,
            UiIcons.AppWindow,
            [
                Row(Loc.T("任务管理器替换"), tmButtons),
                new Text(Loc.T("通过 IFEO 的 taskmgr.exe Debugger 值跳转到 Awam；仅修改 Awam 自己写入的值，不覆盖其他工具配置。修改系统入口需要以管理员身份运行 Awam。")) { Class = (ClassValue)"settings-desc" },
            ],
            "span-6"));

        leftColumn.Children.Add(SectionLabel(Loc.T("隐私与快捷键")));

        leftColumn.Children.Add(Card(
            Loc.T("隐私与权限"),
            OperatingSystem.IsMacOS() ? Loc.T("历史记录仅保存在本机，可用 --no-history 关闭。CSV 和诊断报告由你选择保存位置。") : Loc.T("进程、CPU、内存、磁盘、网络、GPU、服务、启动项、连接与文件占用数据全部在本机处理；应用不包含遥测、账号、云同步或自动上传逻辑。实时历史会按批写入本机 LocalAppData 下的日志目录（默认保留 30 天），纯手动写入，可用 --no-history 关闭；演示历史永不写入磁盘。导出的 CSV 与诊断文件只会写入你在系统保存对话框中选择的路径。"),
            UiIcons.Info,
            [
                Row(Loc.T("当前权限"), [
                    new Text(OperatingSystem.IsMacOS() ? Loc.T("当前账户可能无法读取其他用户或系统进程的全部指标。") : store.Hardware.IsAdministrator ? Loc.T("管理员权限：可以读取完整系统计数并尝试结束更多进程。") : Loc.T("标准权限：可以查看全部进程；结束系统进程、调整部分优先级或停止服务可能被 Windows 拒绝。")) { Class = (ClassValue)"settings-desc" },
                ]),
            ],
            "span-6"));

        leftColumn.Children.Add(Card(
            Loc.T("键盘快捷键"),
            Loc.T("窗口内快捷键仅在 Awam 窗口获得焦点时生效；Windows 下可自定义全局显示/隐藏热键（默认 Ctrl+Alt+Esc）与双击快速呼出热键（默认 Shift+Space，连按两次目标键触发）。按键事件从当前焦点控件冒泡到根组件处理。"),
            UiIcons.Terminal,
            [
                Row(Loc.T("全局显示/隐藏"), [
                    new AwA.Arc.Switch
                    {
                        Id = "settings-hotkey-show-enabled", Label = Loc.T("启用显示/隐藏热键"),
                        Checked = store.GlobalHotkeyShowHideEnabled.Value, CheckedChanged = _ => store.ToggleGlobalHotkeyShowHide(),
                    },
                    new Input
                    {
                        Id = "settings-hotkey-show", Class = (ClassValue)"settings-text-input", Style = "width: 150px;",
                        Value = store.GlobalHotkeyShowHideDraft.Value, Placeholder = "Ctrl+Alt+Esc",
                        OnInput = e => store.GlobalHotkeyShowHideDraft.Value = e.Value,
                        OnSubmit = _ => store.ApplyGlobalHotkeyShowHide(),
                    },
                    Ui.Button("settings-hotkey-show-apply", Loc.T("应用"), _ => store.ApplyGlobalHotkeyShowHide(), "btn sm"),
                ]),
                Row(Loc.T("双击快速呼出"), [
                    new AwA.Arc.Switch
                    {
                        Id = "settings-hotkey-quick-enabled", Label = Loc.T("启用双击快速呼出"),
                        Checked = store.GlobalHotkeyQuickOpenEnabled.Value, CheckedChanged = _ => store.ToggleGlobalHotkeyQuickOpen(),
                    },
                    new Input
                    {
                        Id = "settings-hotkey-quick", Class = (ClassValue)"settings-text-input", Style = "width: 150px;",
                        Value = store.GlobalHotkeyQuickOpenDraft.Value, Placeholder = "Shift+Space",
                        OnInput = e => store.GlobalHotkeyQuickOpenDraft.Value = e.Value,
                        OnSubmit = _ => store.ApplyGlobalHotkeyQuickOpen(),
                    },
                    Ui.Button("settings-hotkey-quick-apply", Loc.T("应用"), _ => store.ApplyGlobalHotkeyQuickOpen(), "btn sm"),
                ]),
                new Text(Loc.T("Ctrl+F 聚焦搜索框　·　Ctrl+1–7 切换主导航页　·　Ctrl+8 我的关注　·　Ctrl+9 设置　·　Ctrl+Tab / Ctrl+Shift+Tab 下一个 / 上一个页面")) { Class = (ClassValue)"about-list" },
                new Text(Loc.T("F5 立即采样一次　·　Ctrl+P 暂停 / 恢复采样　·　Ctrl+L 切换深色 / 浅色主题")) { Class = (ClassValue)"about-list" },
                new Text(Loc.F("当前全局热键：{0}（显示/隐藏）　·　{1}（连按两次目标键快速呼出）", store.GlobalHotkeyShowHide.Value, store.GlobalHotkeyQuickOpen.Value)) { Class = (ClassValue)"about-list" },
                new Text(Loc.T("Ctrl/Shift+单击进程：多选与范围选择　·　Delete：结束所选进程　·　Esc：清除多选")) { Class = (ClassValue)"about-list" },
            ],
            "span-6"));

        rightColumn.Children.Add(SectionLabel(Loc.T("维护与扩展")));

        var mcpCard = Card(
            Loc.T("本机只读 MCP（默认关闭）"),
            Loc.T("仅在命令行显式传入 --mcp 时启动 stdio JSON-RPC（MCP）只读服务，不监听网络端口；提供进程、系统摘要、硬件、服务、启动项、连接与文件占用查询，不包含任何修改类工具。默认启动界面时不会运行该服务。"),
            UiIcons.Terminal,
            [
                new Text("Awam.exe --mcp") { Class = (ClassValue)"about-list mono" },
                new Text(Loc.T("适合接入支持 stdio MCP 的本地 AI 客户端；每个请求按需采样或读取，输出单行 JSON，错误写入标准错误。")) { Class = (ClassValue)"settings-desc" },
            ],
            "span-6");
        mcpCard.Id = "settings-mcp-card";
        rightColumn.Children.Add(mcpCard);

        rightColumn.Children.Add(Card(
            Loc.T("配件模式"),
            Loc.T("实验性路线探索：个人任务看板娘桌宠与 AI 性能分析通知、自定义主题背景透明度。启用配件模式可能存在额外性能损耗，可在配件页单独开关每个配件。"),
            UiIcons.Plugin,
            [
                Row(Loc.T("配件与扩展"), [
                    Ui.IconTextButton("settings-open-plugins", UiIcons.Plugin, Loc.T("打开配件与扩展"), _ => store.Navigate(AwamPage.Plugins), "btn sm", iconSize: "13px"),
                    new Div
                    {
                        Class = (ClassValue)(store.PluginModeEnabled.Value ? "plugin-state-pill on" : "plugin-state-pill"),
                        Children = [new Text(store.PluginModeEnabled.Value ? Loc.T("配件模式已启用") : Loc.T("配件模式未启用"))],
                    },
                ]),
            ],
            "span-6"));

        rightColumn.Children.Add(Card(
            Loc.T("恢复默认"),
            Loc.T("恢复默认简体中文、浅色主题、1 秒采样间隔、按应用分组与名称升序，并清空搜索、当前进程选择与右键菜单。不会修改数据源或系统设置。"),
            UiIcons.Refresh,
            [
                Row(Loc.T("默认偏好"), [
                    Ui.IconTextButton("settings-reset", UiIcons.Refresh, Loc.T("恢复默认界面偏好"), _ => store.ResetUiDefaults(), "btn sm", iconSize: "12px"),
                ]),
            ],
            "span-6"));

        return new Div
        {
            Class = (ClassValue)"content-page settings-page",
            Children = [scroll],
        };
    }

    void BeginExportDiagnostics(AwamStore store) => _ = ExportDiagnosticsAsync(store);
    void BeginCopyLogPath(AwamStore store) => _ = CopyLogPathAsync(store);

    async Task CopyLogPathAsync(AwamStore store)
    {
        var clipboard = Root?.Input.Clipboard;
        bool ok = false;
        try
        {
            if (clipboard is not null) ok = await clipboard.SetTextAsync(ErrorLog.StorageDirectory).ConfigureAwait(true);
        }
        catch
        {
        }
        store.Notify(ok ? Loc.T("已复制日志路径。") : Loc.T("复制失败：当前平台不支持剪贴板。"), ok ? NoticeKind.Success : NoticeKind.Error);
    }

    void OpenLogDirectory(AwamStore store)
    {
        try
        {
            System.IO.Directory.CreateDirectory(ErrorLog.StorageDirectory);
            System.Diagnostics.ProcessStartInfo psi = OperatingSystem.IsWindows()
                ? new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{ErrorLog.StorageDirectory}\"") { UseShellExecute = true }
                : OperatingSystem.IsMacOS()
                    ? new System.Diagnostics.ProcessStartInfo("/usr/bin/open", $"\"{ErrorLog.StorageDirectory}\"")
                    : new System.Diagnostics.ProcessStartInfo("xdg-open") { ArgumentList = { ErrorLog.StorageDirectory } };
            using var _ = System.Diagnostics.Process.Start(psi);
        }
        catch (Exception ex)
        {
            store.Notify(Loc.F("打开文件位置失败：{0}", ex.Message), NoticeKind.Error);
        }
    }

    async Task ExportDiagnosticsAsync(AwamStore store)
    {
        string report = DiagnosticsReport.Build(store);
        string suggested = $"awam-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.txt";
        var result = await FileExport.SaveTextAsync(
            Root?.StorageProvider,
            Loc.T("导出 Awam 诊断信息"),
            suggested,
            "txt",
            Loc.T("文本文件"),
            "*.txt",
            report).ConfigureAwait(true);
        if (result.Saved) store.Notify(Loc.T("诊断信息已导出为文本文件（硬件、采样分段、历史与日志状态）。"), NoticeKind.Success);
        else if (!result.Canceled) store.Notify(Loc.F("导出诊断信息失败：{0}", result.Error), NoticeKind.Error);
    }

    internal static string SampleSourceLabel(MonitorSnapshot snap)
    {
        if (snap.IsDemo) return Loc.T("演示采样器");
        if (snap.SampleDurationMs >= 25) return Loc.T("原生系统调用；耗时受当前系统负载影响");
        return Loc.T("原生系统调用");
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

    static Div Card(string title, string description, SvgDocument icon, NodeList children, string span = "span-6")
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

    static Node OptionButton(string id, string label, bool active, Action onClick) =>
        Ui.Button(id, label, _ => onClick(), active ? "chip is-active" : "chip");
}

/// <summary>
/// Sampling/history statistics rows isolated behind their own Snapshot subscription so the 1 Hz monitor frame
/// updates only these KV lines instead of rebuilding the whole settings page (theme tiles, sliders, hotkeys, languages).
/// </summary>
public sealed class SettingsSamplingStatsView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var snap = store.Snapshot.Value;
        return new Div
        {
            Class = (ClassValue)"settings-stats",
            Children =
            [
                Ui.KV(Loc.T("上一帧采样耗时"), snap.IsEmpty ? "—" : Loc.F("{0:0.0} ms（{1}）", snap.SampleDurationMs, SettingsPage.SampleSourceLabel(snap))),
                Ui.KV(Loc.T("进程 / 线程 / 句柄"), snap.IsEmpty ? "—" : $"{snap.TotalProcesses} / {Formatting.Count(snap.TotalThreads)} / {Formatting.Count(snap.TotalHandles)}"),
                Ui.KV(Loc.T("历史采样点"), Formatting.Count(store.History.Count)),
                Ui.KV(Loc.T("历史缓冲估算内存"), Formatting.Bytes(store.History.EstimatedBytes)),
                Ui.KV(Loc.T("历史保留上限"), Formatting.Count(store.History.Capacity) + " · " + Loc.T("24 小时") + " / " + Loc.T("30 天")),
                Ui.KV(Loc.T("历史磁盘日志"), store.Journal is null
                    ? Loc.T("未启用（--no-history 或未配置日志）")
                    : store.IsDemo.Value
                        ? Loc.T("演示数据不写入磁盘；切回实时数据源后恢复真实历史")
                        : Loc.F("已启用 · {0}", store.HistoryDirectory)),
                Ui.KV(Loc.T("历史日志上次载入"), store.Journal is null ? "—" : Loc.F("{0} 个样本 · 待写入 {1}", Formatting.Count(store.Journal.LoadedCount), store.Journal.PendingCount)),
                Ui.KV(Loc.T("历史日志错误"), string.IsNullOrEmpty(store.HistoryPersistenceError) ? Loc.T("无") : store.HistoryPersistenceError!),
            ],
        };
    }
}
