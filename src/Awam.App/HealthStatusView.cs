using System;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.UI;

namespace Awam.App;

/// <summary>
/// Isolated sampling-health banner. Only this small component subscribes to <see cref="AwamStore.Snapshot"/>, so the
/// 1 Hz snapshot cadence never rebuilds the Shell root. Renders nothing when the latest snapshot has no warning.
/// </summary>
public sealed partial class HealthStatusView : Component
{
    Computed<string?>? _warning;
    int _buildCount;

    internal int BuildCount => _buildCount;

    protected override Node Build()
    {
        _buildCount++;
        var store = Use<AwamStore>();
        // Computed compares the warning string so an unchanged null warning does not dirty this component
        // on every 1 Hz snapshot; only an actual warning transition rebuilds the banner.
        var warning = (_warning ??= new Computed<string?>(() => store.Snapshot.Value.Warning)).Value;
        if (string.IsNullOrWhiteSpace(warning)) return new Div();

        return new Div
        {
            Id = "sampling-warning",
            Style = "display: flex; align-items: center; gap: 10px; margin: 6px 12px 0 12px; padding: 7px 10px; border-radius: 8px; border: 1px solid rgba(245, 165, 36, 0.35); background-color: rgba(245, 165, 36, 0.10); flex-shrink: 0;",
            Children =
            [
                new Div
                {
                    Style = "display: flex; align-items: center; color: var(--warn); flex-shrink: 0;",
                    Children = [new Icon(UiIcons.Alert) { Size = "15px" }],
                },
                new Div
                {
                    Style = "flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px;",
                    Children =
                    [
                        new Text(Loc.T("采样警告")) { Style = "color: var(--warn); font-size: 11.5px; font-weight: 700;" },
                        new Text(warning) { Id = "sampling-warning-text", Style = "color: var(--text-2); font-size: 10.5px; line-height: 16px; white-space: normal; word-break: break-all;" },
                    ],
                },
                new AwAUI.UI.Button
                {
                    Id = "sampling-warning-export",
                    Class = (ClassValue)"btn sm",
                    OnClick = e => { _ = ExportDiagnosticsAsync(store); },
                    Children = [new Text(Loc.T("导出诊断"))],
                },
            ],
        };
    }

    async Task ExportDiagnosticsAsync(AwamStore store)
    {
        try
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
        catch (Exception ex)
        {
            store.Notify(Loc.F("导出诊断信息失败：{0}", ex.Message), NoticeKind.Error);
        }
    }
}
