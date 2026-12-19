using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Awam.Core;
using AwAUI.UI;

namespace Awam.App;

public enum UpdatePackageVerdict
{
    Verified,
    UnsignedPackage,
    Rejected,
}

/// <summary>Applies a downloaded single-file NativeAOT update after the current process exits via a hidden PowerShell helper.</summary>
public static class UpdateInstaller
{
    public static UpdatePackageVerdict ClassifySignature(SignatureStatus status) => status switch
    {
        SignatureStatus.Verified => UpdatePackageVerdict.Verified,
        SignatureStatus.NotSigned => UpdatePackageVerdict.UnsignedPackage,
        _ => UpdatePackageVerdict.Rejected,
    };

    /// <summary>Verifies the downloaded update binary's Authenticode status and returns a readable status line.</summary>
    public static (UpdatePackageVerdict Verdict, string Status, SignatureStatus Signature) InspectPackage(string downloadedExe)
    {
        try
        {
            var fingerprint = ProcessFingerprintService.Compute(downloadedExe, useCache: false);
            var verdict = ClassifySignature(fingerprint.SignatureStatus);
            string status = fingerprint.SignatureStatus switch
            {
                SignatureStatus.Verified => Loc.F("更新包签名有效：{0}", fingerprint.Signer ?? Loc.T("受信任发布者")),
                SignatureStatus.NotSigned => Loc.T("更新包未签名；应用前会要求再次确认。"),
                SignatureStatus.Untrusted => Loc.T("更新包签名有效但证书不受信任，已拒绝应用。"),
                SignatureStatus.Invalid => Loc.T("更新包签名无效或文件已被篡改，已拒绝应用。"),
                _ => Loc.T("无法校验更新包签名，已拒绝应用。"),
            };
            return (verdict, status, fingerprint.SignatureStatus);
        }
        catch (Exception ex)
        {
            return (UpdatePackageVerdict.Rejected, Loc.F("无法校验更新包：{0}", ex.Message), SignatureStatus.Unavailable);
        }
    }

    public static string? ApplyAndRestart(string downloadedExe)
    {
        string current = Environment.ProcessPath ?? string.Empty;
        if (string.IsNullOrEmpty(downloadedExe) || !File.Exists(downloadedExe))
            return Loc.T("下载的更新文件不存在。");
        if (string.IsNullOrEmpty(current) || !File.Exists(current))
            return Loc.T("无法确定当前可执行文件路径。");
        try
        {
            string dir = Path.GetDirectoryName(current)!;
            string probe = Path.Combine(dir, ".awam-write-test-" + Guid.NewGuid().ToString("N"));
            using (File.Create(probe)) { }
            File.Delete(probe);
        }
        catch
        {
            return Loc.T("当前程序目录不可写，请打开发布页面手动下载替换。");
        }

        try
        {
            string lang = Loc.Current == AppLanguage.English ? "en" : Loc.Current == AppLanguage.Korean ? "ko" : "zh";
            string src = downloadedExe.Replace("'", "''");
            string dst = current.Replace("'", "''");
            string script =
                "Start-Sleep -Seconds 2; " +
                "$p = Get-Process -Id " + Environment.ProcessId + " -ErrorAction SilentlyContinue; " +
                "if ($p) { $p.WaitForExit(8000) | Out-Null }; " +
                "Copy-Item -LiteralPath '" + src + "' -Destination '" + dst + "' -Force; " +
                "Start-Process -FilePath '" + dst + "' -ArgumentList '--lang " + lang + "'";
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -WindowStyle Hidden -EncodedCommand " + encoded)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            });
            Application.Current?.Lifetime?.Shutdown(0);
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }
}
