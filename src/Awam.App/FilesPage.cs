using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class FilesPage : Component
{
    readonly State<string> _path = new(string.Empty);
    readonly State<bool> _busy = new(false);
    readonly State<FileLockResult?> _result = new((FileLockResult?)null);
    AwamStore? _store;
    string? _scheduledDrop;

    protected override void OnMount()
    {
        base.OnMount();
        if (TryUse<AwamStore>(out var store)) store.FindDataTable("files")?.ResetScroll();
    }

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _store = store;
        string path = _path.Value;
        bool busy = _busy.Value;
        var result = _result.Value;
        string? dropped = store.DroppedFilePath.Value;
        if (!string.IsNullOrEmpty(dropped) && !string.Equals(_scheduledDrop, dropped, StringComparison.Ordinal))
        {
            _scheduledDrop = dropped;
            Root?.RequestAfterLayout(() => ConsumeDroppedPath(store, dropped));
        }

        var toolbar = new Div
        {
            Class = (ClassValue)"toolbar-row",
            Children =
            [
                new Text(Loc.T("文件占用")) { Class = (ClassValue)"card-title" },
                new Text(OperatingSystem.IsMacOS() ? Loc.T("仅显示当前账户可见的文件持有者。打开文件不一定会阻止修改。") : Loc.T("查找正在占用文件或文件夹的进程 · Restart Manager + 句柄扫描")) { Class = (ClassValue)"card-sub" },
                new Div { Class = (ClassValue)"spacer" },
                Ui.Button("file-pick", Loc.T("选择文件…"), _ => BeginPick(), "btn sm", disabled: busy),
                Ui.Button("file-pick-folder", Loc.T("选择文件夹…"), _ => BeginPickFolder(), "btn sm", disabled: busy || !OperatingSystem.IsWindows()),
                Ui.Button("file-analyze-top", busy ? Loc.T("分析中…") : Loc.T("分析占用"), _ => BeginAnalyze(), "btn primary sm", disabled: busy || string.IsNullOrWhiteSpace(path), loading: busy),
            ],
        };

        var input = new Input
        {
            Id = "file-path",
            Class = (ClassValue)"input-box",
            Style = "flex: 1;",
            Value = path,
            Placeholder = OperatingSystem.IsMacOS() ? Loc.T("输入文件完整路径，例如 /Users/me/report.pdf") : Loc.T("输入要检查的文件或文件夹完整路径，例如 C:\\Windows\\System32\\notepad.exe"),
            OnInput = e => _path.Value = e.Value,
            OnSubmit = _ => BeginAnalyze(),
        };

        var hero = new Div
        {
            Class = (ClassValue)"file-hero",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"file-row",
                    Children = [input],
                },
                new Text(OperatingSystem.IsMacOS() ? Loc.T("仅显示当前账户可见的文件持有者。打开文件不一定会阻止修改。") : Loc.T("合并 Restart Manager 与用户态句柄扫描：列出登记占用以及共享打开、目录当前目录句柄的进程；受保护进程或无权限句柄可能被跳过。分析只读；结束进程前仍需确认。可直接把文件或文件夹拖到窗口；文件夹递归扫描（最多 512 个文件、8 层）。")) { Class = (ClassValue)"file-tip" },
            ],
        };

        Node body;
        if (busy)
        {
            body = Empty(Loc.T("正在分析文件占用…"), OperatingSystem.IsMacOS() ? Loc.T("仅显示当前账户可见的文件持有者。打开文件不一定会阻止修改。") : Loc.T("已向 Restart Manager 注册文件或文件夹并等待占用进程列表。"));
        }
        else if (result is null)
        {
            body = Empty(Loc.T("选择一个文件或文件夹开始分析"), Loc.T("点击“选择文件…”或“选择文件夹…”调用原生选择器，直接输入路径后按 Enter，或把文件/文件夹拖到窗口。"));
        }
        else if (!result.Success)
        {
            body = Empty(Loc.T("无法分析该文件"), result.Error ?? Loc.T("未知错误"));
        }
        else if (result.Holders.Length == 0)
        {
            string detail = result.Recursive
                ? Loc.F("已递归扫描 {0} 个文件{1}，Restart Manager 没有报告占用进程。", result.ScannedFiles, result.Truncated ? Loc.T("（达到扫描上限，结果可能不完整）") : "")
                : OperatingSystem.IsMacOS() ? Loc.T("仅显示当前账户可见的文件持有者。打开文件不一定会阻止修改。") : Loc.T("Restart Manager 没有报告任何正在登记使用此文件的进程。部分以独占方式映射或缺少保存通知支持的程序可能不会出现在列表中。");
            body = Empty(Loc.T("没有发现占用进程"), WithScanDiagnostics(detail, result));
        }
        else
        {
            var columns = new DataTableColumn[]
            {
                new("name", Loc.T("进程名称"), 190, 120, 620, Flexible: true),
                new("image", Loc.T("映像"), 190, 110, 620),
                new("pid", "PID", 64, 48, 160, AlignRight: true),
                new("source", Loc.T("来源"), 108, 76, 200),
                new("path", Loc.T("应用程序路径"), 320, 180, 1200),
                new("actions", Loc.T("操作"), 104, 92, 240, AlignRight: true),
            };
            var tableState = store.GetDataTable("files", () => DataTableLayout.Create(columns));
            Node table = DataTableWidget.Build(
                store,
                tableState,
                columns,
                result.Holders.Length,
                i => BuildHolderRow(result.Holders[i]),
                requestAfterLayout: action => Root?.RequestAfterLayout(action));
            string diagnostics = ScanDiagnostics(result);
            body = result.Recursive
                ? new Div
                {
                    Class = (ClassValue)"file-result",
                    Children =
                    [
                        new Text(WithScanDiagnostics(Loc.F("已递归扫描 {0} 个文件{1}，发现 {2} 个占用进程。", result.ScannedFiles, result.Truncated ? Loc.T("（达到扫描上限，结果可能不完整）") : "", result.Holders.Length), result)) { Id = "file-scan-summary", Class = (ClassValue)"history-hint" },
                        table,
                    ],
                }
                : diagnostics.Length > 0
                    ? new Div
                    {
                        Class = (ClassValue)"file-result",
                        Children =
                        [
                            new Text(WithScanDiagnostics(Loc.F("发现 {0} 个占用进程。", result.Holders.Length), result)) { Id = "file-scan-summary", Class = (ClassValue)"history-hint" },
                            table,
                        ],
                    }
                    : table;
        }

        return new Div
        {
            Class = (ClassValue)"content-page",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"card",
                    Style = "flex: 1; min-height: 0;",
                    Children = [toolbar, hero, body],
                },
            ],
        };
    }

    DataTableRow BuildHolderRow(FileHolder h)
    {
        var cells = new Dictionary<string, Node?>
        {
            ["name"] = new Div { Class = (ClassValue)"tcell strong", Children = [new Text(h.FriendlyName)] },
            ["image"] = new Div { Class = (ClassValue)"tcell mono", Children = [new Text(h.ImageName)] },
            ["pid"] = new Div { Class = (ClassValue)"tcell num mono", Children = [new Text(h.Pid.ToString(CultureInfo.InvariantCulture))] },
            ["source"] = new Div { Class = (ClassValue)"tcell", Children = [new Text(h.Source)] },
            ["path"] = new Div { Class = (ClassValue)"tcell mono", Children = [new Text(string.IsNullOrEmpty(h.ApplicationPath) ? Loc.T("无法读取路径") : h.ApplicationPath)] },
            ["actions"] = new Div
            {
                Class = (ClassValue)"tcell actions",
                Children = [Ui.Button("holder-kill-" + h.Pid.ToString(CultureInfo.InvariantCulture), Loc.T("结束任务"), _ => RequestKillHolder(h), "btn sm danger")],
            },
        };
        return new DataTableRow("holder:" + h.Pid.ToString(CultureInfo.InvariantCulture), cells, DomId: "file-holder-" + h.Pid.ToString(CultureInfo.InvariantCulture));
    }

    static string ScanDiagnostics(FileLockResult result)
    {
        var parts = new List<string>(3);
        if (result.UncheckedFiles > 0) parts.Add(Loc.F("未检查文件 {0} 个", result.UncheckedFiles));
        if (result.HandleScanSkipped > 0) parts.Add(Loc.F("跳过句柄 {0} 个", result.HandleScanSkipped));
        if (result.HandleScanDenied > 0) parts.Add(Loc.F("拒绝访问 {0} 项", result.HandleScanDenied));
        return parts.Count == 0 ? "" : string.Join(" · ", parts);
    }

    static string WithScanDiagnostics(string text, FileLockResult result)
    {
        string diagnostics = ScanDiagnostics(result);
        return diagnostics.Length == 0 ? text : text + " · " + diagnostics;
    }

    static Div Empty(string title, string text) => new()
    {
        Class = (ClassValue)"empty-state",
        Children =
        [
            new Text(title) { Class = (ClassValue)"empty-title" },
            new Text(text) { Class = (ClassValue)"empty-text" },
        ],
    };

    void BeginPick() { _ = PickFileAsync(); }
    void BeginPickFolder() { _ = PickFolderAsync(); }
    void BeginAnalyze() { _ = AnalyzeAsync(); }

    void ConsumeDroppedPath(AwamStore store, string dropped)
    {
        _scheduledDrop = null;
        if (string.Equals(store.DroppedFilePath.Peek(), dropped, StringComparison.Ordinal))
            store.DroppedFilePath.Value = null;
        _path.Value = dropped;
        _ = AnalyzeAsync();
    }

    async Task PickFolderAsync()
    {
        if (_store is not { } store) return;
        if (!OperatingSystem.IsWindows())
        {
            store.Notify(Loc.T("仅 Windows 支持文件夹递归扫描。"), NoticeKind.Error);
            return;
        }
        try
        {
            var provider = Root?.StorageProvider;
            if (provider is null)
            {
                store.Notify(Loc.T("当前平台没有提供原生文件夹选择器，请在上方手动输入文件夹完整路径。"), NoticeKind.Error);
                return;
            }
            var folder = await provider.OpenFolderAsync(new FilePickerOptions { Title = Loc.T("选择要检查占用的文件夹") });
            if (folder is null) return;
            _path.Value = folder.Path;
            await AnalyzeAsync();
        }
        catch (Exception ex)
        {
            store.Notify(Loc.F("打开文件夹选择器失败：{0}", ex.Message), NoticeKind.Error);
        }
    }

    async Task PickFileAsync()
    {
        if (_store is not { } store) return;
        try
        {
            var provider = Root?.StorageProvider;
            if (provider is null)
            {
                store.Notify(Loc.T("当前平台没有提供原生文件选择器，请在上方手动输入文件完整路径。"), NoticeKind.Error);
                return;
            }
            var file = await provider.OpenFileAsync(new FilePickerOptions { Title = Loc.T("选择要检查占用的文件") });
            if (file is null) return;
            _path.Value = file.Path;
            await AnalyzeAsync();
        }
        catch (Exception ex)
        {
            store.Notify(Loc.F("打开文件选择器失败：{0}", ex.Message), NoticeKind.Error);
        }
    }

    async Task AnalyzeAsync()
    {
        if (_busy.Peek()) return;
        string path = _path.Peek();
        _busy.Value = true;
        _result.Value = null;
        try
        {
            var result = await Task.Run(() => FileLockService.FindHolderProcesses(path)).ConfigureAwait(true);
            _result.Value = result;
        }
        catch (Exception ex)
        {
            _result.Value = new FileLockResult(false, ex.Message, []);
        }
        finally
        {
            _busy.Value = false;
        }
    }

    void RequestKillHolder(FileHolder holder)
    {
        if (_store is not { } store) return;
        store.RequestKillPid(holder.Pid, holder.FriendlyName, () => { _ = AnalyzeAsync(); });
    }
}
