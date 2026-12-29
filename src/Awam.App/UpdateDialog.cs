using System;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.UI;
using ClassValue = AwAUI.UI.ClassValue;

namespace Awam.App;

public sealed partial class UpdateDialogView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        if (!store.UpdateDialogOpen.Value) return new Div();
        var release = store.AvailableUpdate.Value;
        bool checking = store.UpdateChecking.Value;
        bool downloading = store.UpdateDownloading.Value;
        double progress = store.UpdateDownloadProgress.Value;
        string? downloadPath = store.UpdateDownloadPath.Value;
        string? securityNote = store.UpdateSecurityNote.Value;
        string? error = store.UpdateError.Value;
        string status = store.UpdateStatus.Value ?? Loc.T("点击“检查更新”获取最新版本与更新日志。");

        var content = new NodeList();
        content.Add(new Div
        {
            Class = (ClassValue)"update-head",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"spacer",
                    Style = "flex-direction: column; align-items: flex-start; gap: 2px;",
                    Children =
                    [
                        new Text(Loc.T("软件更新")) { Class = (ClassValue)"update-title" },
                        new Text(Loc.F("当前版本 v{0} · 仓库 {1}/{2}", AwamStore.AppVersion, UpdateService.RepoOwner, UpdateService.RepoName)) { Class = (ClassValue)"update-sub" },
                    ],
                },
                Ui.IconButton("update-close", UiIcons.Close, Loc.T("关闭"), _ => store.CloseUpdateDialog(), "btn ghost icon-btn", size: "14px"),
            ],
        });
        if (!SupportsInAppUpdate(OperatingSystem.IsWindows()))
        {
            content.Add(new Text(Loc.T("应用内自动下载与安装更新仅支持 Windows。请在发布页查看并下载适用于当前平台的版本。")) { Class = (ClassValue)"update-status" });
            content.Add(new Text(Loc.T("更新包在应用前会校验 Authenticode 签名与 SHA-256 摘要（如发布方提供）。")) { Id = "update-integrity-note", Class = (ClassValue)"update-status" });
            content.Add(Ui.IconTextButton("update-open-release", UiIcons.Github, Loc.T("打开发布页面"),
                _ => OpenUrl(UpdateService.RepoUrl + "/releases"), "btn primary"));
        }
        else BuildWindowsContent();

        void BuildWindowsContent()
        {
            content.Add(new Text(status) { Class = (ClassValue)"update-status" });

            if (release is not null)
            {
                string date = release.PublishedAt.Length >= 10 ? release.PublishedAt[..10] : release.PublishedAt;
                var releaseRow = new Div
                {
                    Class = (ClassValue)"update-release-row",
                    Children =
                    [
                        new Text(Loc.F("最新版本 {0}", release.Tag)) { Class = (ClassValue)"update-version" },
                        new Text(Loc.F("发布于 {0}", date)) { Class = (ClassValue)"card-sub" },
                        release.AssetUrl is null ? new Text(Loc.T("该版本未附带 Awam.exe 资产，请打开发布页面手动下载。")) { Class = (ClassValue)"update-warn" } : null,
                    ],
                };
                releaseRow.Attributes["data-release"] = release.Tag;
                content.Add(releaseRow);
            }

            if (!string.IsNullOrEmpty(error))
                content.Add(new Text(Loc.F("错误：{0}", error)) { Class = (ClassValue)"update-error" });
            if (!string.IsNullOrEmpty(securityNote))
                content.Add(new Text(securityNote) { Id = "update-security-note", Class = (ClassValue)"update-status" });
            content.Add(new Text(Loc.T("更新包在应用前会校验 Authenticode 签名与 SHA-256 摘要（如发布方提供）。")) { Id = "update-integrity-note", Class = (ClassValue)"update-status" });

            content.Add(new Text(Loc.T("更新日志")) { Class = (ClassValue)"section-label" });
            var notesBox = new Div
            {
                Class = (ClassValue)"update-notes",
                Children =
                [
                    new Text(string.IsNullOrWhiteSpace(release?.Body) ? Loc.T("暂无更新日志。点击“检查更新”查看最新发布说明。") : release!.Body.Trim()) { Class = (ClassValue)"update-notes-text" },
                ],
            };
            notesBox.Attributes["data-notes"] = release?.Body ?? "";
            content.Add(notesBox);

            content.Add(ToggleRow(
                "update-auto-toggle",
                Loc.T("默认自动更新"),
                Loc.T("启动时自动检查更新，并在后台下载可用更新包到本机更新目录。默认开启。"),
                store.UpdateAutoUpdate.Value,
                () => store.ToggleAutoUpdate()));
            content.Add(ToggleRow(
                "update-allow-toggle",
                Loc.T("允许后续更新"),
                Loc.T("检查更新时同时考虑预发布版本与后续主版本；关闭后只选稳定版本。默认开启。"),
                store.UpdateAllowPrerelease.Value,
                () => store.ToggleAllowPrerelease()));

            if (checking || downloading)
                content.Add(new AwA.Arc.Progress { Indeterminate = checking || (downloading && progress <= 0), Value = progress, Max = 100, Size = AwA.Arc.ControlSize.Small });
            if (downloading)
            {
                string progressText = Loc.F("正在下载更新包 {0:0}%…", progress);
                if (release is { AssetSize: > 0 })
                {
                    long totalBytes = release.AssetSize;
                    long doneBytes = (long)Math.Round(totalBytes * Math.Clamp(progress, 0, 100) / 100.0);
                    progressText += " · " + Formatting.Bytes(doneBytes) + " / " + Formatting.Bytes(totalBytes);
                }
                content.Add(new Text(progressText) { Id = "update-progress-text", Class = (ClassValue)"update-progress" });
            }
            else if (!string.IsNullOrEmpty(downloadPath))
                content.Add(new Text(Loc.F("已下载：{0}", downloadPath)) { Id = "update-downloaded-path", Class = (ClassValue)"update-progress" });

            var actions = new NodeList
            {
                Ui.IconTextButton("update-check", UiIcons.Refresh, checking ? Loc.T("检查中…") : Loc.T("检查更新"), _ => store.CheckForUpdates(silent: false), "btn sm", disabled: checking || downloading, iconSize: "12px"),
            };
            if (release is not null && !string.IsNullOrEmpty(release.HtmlUrl))
                actions.Add(Ui.IconTextButton("update-open-release", UiIcons.Github, Loc.T("打开发布页面"), _ => OpenUrl(release.HtmlUrl), "btn sm ghost", iconSize: "12px"));
            if (release is not null && !string.IsNullOrEmpty(release.AssetUrl))
            {
                if (string.IsNullOrEmpty(downloadPath))
                    actions.Add(Ui.IconTextButton("update-download", UiIcons.Download, downloading ? Loc.T("下载中…") : Loc.T("下载更新"), _ => store.DownloadUpdate(silent: false), "btn sm primary", disabled: downloading || checking, iconSize: "12px"));
                else
                    actions.Add(Ui.IconTextButton("update-apply", UiIcons.Play, Loc.T("应用更新并重启"), _ => store.ApplyUpdate(), "btn sm primary", disabled: downloading, iconSize: "12px"));
            }
            actions.Add(Ui.Button("update-close-bottom", Loc.T("关闭"), _ => store.CloseUpdateDialog(), "btn sm"));
            content.Add(new Div
            {
                Class = (ClassValue)"update-actions",
                Children = actions,
            });
        }

        return new Div
        {
            Class = (ClassValue)ThemeRuntime.ScopeClass(store, "overlay-backdrop app-scope"),
            Style = ThemeRuntime.RootStyle(store),
            OnPointerDown = e =>
            {
                if (e.Button == PointerButtons.Left) store.CloseUpdateDialog();
            },
            Children =
            [
                new Div
                {
                    Class = (ClassValue)ArcDesign.Enter("update-modal"),
                    OnPointerDown = e => e.StopPropagation(),
                    OnClick = e => e.StopPropagation(),
                    Children = content,
                },
            ],
        };
    }

    /// <summary>In-app download/apply is Windows-only; Linux and macOS share the open-release-page path.</summary>
    internal static bool SupportsInAppUpdate(bool isWindows) => isWindows;

    static Node ToggleRow(string id, string title, string description, bool on, Action toggle)
    {
        return new Div
        {
            Class = (ClassValue)"update-option",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"spacer",
                    Style = "flex-direction: column; align-items: flex-start; gap: 2px;",
                    Children =
                    [
                        new Text(title) { Class = (ClassValue)"update-option-title" },
                        new Text(description) { Class = (ClassValue)"card-sub", Style = "white-space: normal; line-height: 15px;" },
                    ],
                },
                new AwA.Arc.Switch
                {
                    Id = id, Checked = on, CheckedChanged = _ => toggle(),
                    Rest = new AttributeDictionary { ["aria-label"] = title },
                },
            ],
        };
    }

    void OpenUrl(string url)
    {
        _ = OpenUrlAsync(url);
    }

    async Task OpenUrlAsync(string url)
    {
        try
        {
            var launcher = Root?.Launcher;
            if (launcher is not null) await launcher.LaunchUriAsync(new Uri(url)).ConfigureAwait(true);
        }
        catch
        {
            // Opening the browser is optional; failures stay silent in the dialog.
        }
    }
}
