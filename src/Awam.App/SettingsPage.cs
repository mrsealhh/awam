using System;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class SettingsPage : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        bool light = store.IsLight.Value;
        bool paused = store.Paused.Value;
        int interval = store.IntervalMs.Value;
        bool demo = store.IsDemo.Value;
        var language = Loc.Current;
        var snap = store.Snapshot.Value;

        var scroll = new Div { Class = (ClassValue)"settings-scroll" };

        scroll.Children.Add(Card(
            Loc.T("语言与区域"),
            Loc.T("界面文字立即切换，无需重启；设置仅影响本机界面语言，不改变数据采集。新增语言只需在本地化表中追加一列。"),
            [
                Row(Loc.T("界面语言"), [
                    OptionButton("settings-language-zh", "简体中文", language == AppLanguage.ZhHans, () => store.SetLanguage(AppLanguage.ZhHans)),
                    OptionButton("settings-language-en", "English", language == AppLanguage.English, () => store.SetLanguage(AppLanguage.English)),
                    OptionButton("settings-language-ko", "한국어", language == AppLanguage.Korean, () => store.SetLanguage(AppLanguage.Korean)),
                ]),
            ]));

        scroll.Children.Add(Card(
            Loc.T("外观与主题"),
            Loc.T("默认浅色主题，可随时切换深色。主窗口使用无系统边框的自绘标题栏与窗口按钮，主题由 CSS 变量控制；切换主题不会重建监控引擎，也不会清空进程或历史数据。"),
            [
                Row(Loc.T("动画"), [new AwA.Arc.Switch
                {
                    Id = "settings-reduce-motion", Label = Loc.T("减少动态效果"),
                    Checked = store.ReduceMotion.Value, CheckedChanged = store.SetReduceMotion,
                }]),
                Row(Loc.T("主题"), [
                    OptionButton("settings-theme-dark", Loc.T("深色"), !light, () => { if (store.IsLight.Peek()) store.ToggleTheme(); }),
                    OptionButton("settings-theme-light", Loc.T("浅色（默认）"), light, () => { if (!store.IsLight.Peek()) store.ToggleTheme(); }),
                ]),
            ]));

        var intervalButtons = new NodeList();
        foreach (int option in AwamStore.IntervalOptions)
        {
            int ms = option;
            intervalButtons.Add(OptionButton("settings-interval-" + ms, AwamStore.FormatInterval(ms), interval == ms, () => store.SetInterval(ms)));
        }

        scroll.Children.Add(Card(
            Loc.T("采样与性能"),
            Loc.T("采样在后台线程进行，每次产生一个不可变的 MonitorSnapshot。界面只在采样完成时更新，不轮询、不在渲染循环里读取系统 API。缩短间隔会提高时间分辨率，也会增加 CPU 唤醒频率。"),
            [
                Row(Loc.T("采样间隔"), intervalButtons),
                Row(Loc.T("采样控制"), [
                    Ui.IconTextButton("settings-pause-toggle", paused ? UiIcons.Play : UiIcons.Pause, paused ? Loc.T("恢复采样") : Loc.T("暂停采样"), _ => store.SetPaused(!paused), paused ? "btn primary sm" : "btn sm", iconSize: "12px"),
                    Ui.IconTextButton("settings-sample-now", UiIcons.Refresh, Loc.T("立即采样一次"), _ => store.RefreshNow(), "btn sm", iconSize: "12px"),
                    Ui.IconTextButton("settings-export-diagnostics", UiIcons.Download, Loc.T("导出诊断信息"), _ => BeginExportDiagnostics(store), "btn sm", iconSize: "12px"),
                ]),
                new Div
                {
                    Class = (ClassValue)"side-section",
                    Children =
                    [
                        Ui.KV(Loc.T("上一帧采样耗时"), snap.IsEmpty ? "—" : Loc.F("{0:0.0} ms（{1}）", snap.SampleDurationMs, SampleSourceLabel(snap))),
                        Ui.KV(Loc.T("进程 / 线程 / 句柄"), snap.IsEmpty ? "—" : $"{snap.TotalProcesses} / {Formatting.Count(snap.TotalThreads)} / {Formatting.Count(snap.TotalHandles)}"),
                        Ui.KV(Loc.T("历史采样点"), Formatting.Count(store.History.Count)),
                        Ui.KV(Loc.T("历史缓冲估算内存"), Formatting.Bytes(store.History.EstimatedBytes)),
                        Ui.KV(Loc.T("历史保留上限"), Loc.F("{0} 个采样点（1 秒间隔时为 30 天）", Formatting.Count(store.History.Capacity))),
                        Ui.KV(Loc.T("历史磁盘日志"), store.Journal is null
                            ? Loc.T("未启用（--no-history 或未配置日志）")
                            : store.IsDemo.Value
                                ? Loc.T("演示数据不写入磁盘；切回实时数据源后恢复真实历史")
                                : Loc.F("已启用 · {0}", store.HistoryDirectory)),
                        Ui.KV(Loc.T("历史日志上次载入"), store.Journal is null ? "—" : Loc.F("{0} 个样本 · 待写入 {1}", Formatting.Count(store.Journal.LoadedCount), store.Journal.PendingCount)),
                        Ui.KV(Loc.T("历史日志错误"), string.IsNullOrEmpty(store.HistoryPersistenceError) ? Loc.T("无") : store.HistoryPersistenceError!),
                    ],
                },
            ]));

        scroll.Children.Add(Card(
            Loc.T("数据源"),
            OperatingSystem.IsMacOS() ? Loc.T("实时模式采集本机进程和性能。演示模式使用合成数据，切换数据源会重置历史缓冲区。") : Loc.T("实时模式直接读取本机 Windows 原生接口；演示模式仅替换进程、性能与历史遥测为确定性合成数据（含 24 小时合成历史），不会操作系统进程；服务、启动项、连接与文件占用页面仍只读浏览本机实时系统。切换数据源会重置历史缓冲区。"),
            [
                Row(Loc.T("当前数据"), [
                    OptionButton("settings-source-live", Loc.T("实时系统数据"), !demo, () => store.SwitchDemo(false)),
                    OptionButton("settings-source-demo", Loc.T("演示数据（24 小时合成历史）"), demo, () => store.SwitchDemo(true)),
                ]),
            ]));

        scroll.Children.Add(Card(
            Loc.T("隐私与权限"),
            OperatingSystem.IsMacOS() ? Loc.T("历史记录仅保存在本机，可用 --no-history 关闭。CSV 和诊断报告由你选择保存位置。") : Loc.T("进程、CPU、内存、磁盘、网络、GPU、服务、启动项、连接与文件占用数据全部在本机处理；应用不包含遥测、账号、云同步或自动上传逻辑。实时历史会按批写入本机 LocalAppData 下的日志目录（默认保留 30 天），纯手动写入，可用 --no-history 关闭；演示历史永不写入磁盘。导出的 CSV 与诊断文件只会写入你在系统保存对话框中选择的路径。"),
            [
                Row(Loc.T("当前权限"), [
                    new Text(OperatingSystem.IsMacOS() ? Loc.T("当前账户可能无法读取其他用户或系统进程的全部指标。") : store.Hardware.IsAdministrator ? Loc.T("管理员权限：可以读取完整系统计数并尝试结束更多进程。") : Loc.T("标准权限：可以查看全部进程；结束系统进程、调整部分优先级或停止服务可能被 Windows 拒绝。")) { Class = (ClassValue)"settings-desc" },
                ]),
            ]));

        scroll.Children.Add(Card(
            Loc.T("键盘快捷键"),
            Loc.T("仅在 Awam 窗口获得焦点时生效，不注册操作系统级全局热键。按键事件从当前焦点控件冒泡到根组件处理。"),
            [
                new Text(Loc.T("Ctrl+F 聚焦搜索框　·　Ctrl+1 … Ctrl+9 切换到第 1–9 个页面　·　Ctrl+Tab / Ctrl+Shift+Tab 下一个 / 上一个页面")) { Class = (ClassValue)"about-list" },
                new Text(Loc.T("F5 立即采样一次　·　Ctrl+P 暂停 / 恢复采样　·　Ctrl+L 切换深色 / 浅色主题")) { Class = (ClassValue)"about-list" },
            ]));

        scroll.Children.Add(Card(
            Loc.T("恢复默认"),
            Loc.T("恢复默认简体中文、浅色主题、1 秒采样间隔、按应用分组与名称升序，并清空搜索、当前进程选择与右键菜单。不会修改数据源或系统设置。"),
            [
                Row(Loc.T("默认偏好"), [
                    Ui.IconTextButton("settings-reset", UiIcons.Refresh, Loc.T("恢复默认界面偏好"), _ => store.ResetUiDefaults(), "btn sm", iconSize: "12px"),
                ]),
            ]));

        return new Div
        {
            Class = (ClassValue)"content-page",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"card",
                    Style = "flex: 1; min-height: 0; padding: 4px 6px;",
                    Children = [scroll],
                },
            ],
        };
    }

    void BeginExportDiagnostics(AwamStore store) => _ = ExportDiagnosticsAsync(store);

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

    static string SampleSourceLabel(MonitorSnapshot snap)
    {
        if (snap.IsDemo) return Loc.T("演示采样器");
        if (snap.SampleDurationMs >= 25) return Loc.T("原生系统调用；耗时受当前系统负载影响");
        return Loc.T("原生系统调用");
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

    static Node OptionButton(string id, string label, bool active, Action onClick) =>
        Ui.Button(id, label, _ => onClick(), active ? "chip is-active" : "chip");
}
