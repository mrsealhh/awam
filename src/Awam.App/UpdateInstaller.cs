using System;
using System.Diagnostics;
using System.Globalization;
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
    public const string ErrorLogCategory = "update";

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

    /// <summary>Installer-only release packages (Awam-Setup.exe) are applied by running the Inno Setup installer silently.</summary>
    public static bool UsesInstaller(UpdateRelease? release) =>
        release is not null && string.Equals(release.AssetName, UpdateService.InstallerAssetName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Default per-user install directory used by installer/Awam.iss (PrivilegesRequired=lowest).</summary>
    internal static string DefaultInstallDirectory()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root)) root = Path.GetTempPath();
        return Path.Combine(root, "Programs", "Awam");
    }

    /// <summary>Backward-compatible entry point; applies the package without digest/size metadata.</summary>
    public static string? ApplyAndRestart(string downloadedExe) => ApplyAndRestart(downloadedExe, null);

    /// <summary>
    /// Verifies the downloaded package against the release metadata (when present), then starts a hidden
    /// PowerShell helper that waits for this process to exit and atomically replaces the executable.
    /// Returns null when the helper was started, otherwise a readable error line.
    /// </summary>
    public static string? ApplyAndRestart(string downloadedExe, UpdateRelease? release)
    {
        if (string.IsNullOrEmpty(downloadedExe) || !File.Exists(downloadedExe))
        {
            string missing = Loc.T("下载的更新文件不存在。");
            RecordUpdateError(missing + " path=" + (downloadedExe ?? ""));
            return missing;
        }
        if (release is not null)
        {
            var check = UpdateIntegrity.Verify(downloadedExe, release.AssetDigest, release.AssetSize);
            if (!check.Ok)
            {
                string failure = Loc.F("更新包完整性校验失败：{0}", check.Error ?? "校验未通过");
                RecordUpdateError(failure);
                return failure;
            }
        }
        string current = Environment.ProcessPath ?? string.Empty;
        if (string.IsNullOrEmpty(current) || !File.Exists(current))
        {
            string message = Loc.T("无法确定当前可执行文件路径。");
            RecordUpdateError(message);
            return message;
        }

        string dir = Path.GetDirectoryName(current)!;
        string probe = Path.Combine(dir, ".awam-write-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (File.Create(probe)) { }
            File.Delete(probe);
        }
        catch (Exception ex)
        {
            try { if (File.Exists(probe)) File.Delete(probe); } catch { }
            string message = DescribeWriteFailure(dir);
            RecordUpdateError(message + " dir=" + dir, ex);
            return message;
        }

        try
        {
            ClearStatus();
            string lang = RestartLanguageCode(Loc.Current);
            string script;
            if (UsesInstaller(release))
            {
                string installDir = DefaultInstallDirectory();
                script = BuildSetupApplyScript(
                    downloadedExe,
                    current,
                    installDir,
                    Environment.ProcessId,
                    lang,
                    release?.AssetDigest,
                    release?.AssetSize ?? 0,
                    ErrorLogPath(),
                    StatusPath());
            }
            else
            {
                script = BuildApplyScript(
                    downloadedExe,
                    current,
                    Environment.ProcessId,
                    lang,
                    release?.AssetDigest,
                    release?.AssetSize ?? 0,
                    ErrorLogPath(),
                    StatusPath());
            }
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
            string message = Loc.F("无法启动更新程序：{0}", ex.Message);
            RecordUpdateError(message, ex);
            return message;
        }
    }

    internal static string RestartLanguageCode(AppLanguage language) => Localizer.LanguageCode(language);

    internal static string BuildRestartArguments(AppLanguage language) => "--lang " + RestartLanguageCode(language);

    internal static string ErrorLogPath() => LocalDataPath("logs", "update-error.log");

    internal static string StatusPath() => LocalDataPath("updates", "update-status.txt");

    /// <summary>Reads and removes the helper's ok/error marker written after an update attempt restarts the app.</summary>
    public static string? ConsumeStatus(string? path = null)
    {
        string file = path ?? StatusPath();
        try
        {
            if (!File.Exists(file)) return null;
            string text = File.ReadAllText(file, Encoding.UTF8).Trim();
            try { File.Delete(file); } catch { }
            return text.Length == 0 ? null : text;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Removes a previous update result before starting a new helper run.</summary>
    public static void ClearStatus(string? path = null)
    {
        try
        {
            string file = path ?? StatusPath();
            if (File.Exists(file)) File.Delete(file);
        }
        catch
        {
        }
    }

    static string LocalDataPath(string folder, string file)
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(root)) root = Path.GetTempPath();
        return Path.Combine(root, "Awam", folder, file);
    }

    internal static string DescribeWriteFailure(string directory)
    {
        if (IsProtectedInstallDirectory(directory))
            return Loc.T("当前程序位于 Program Files 或只读目录，无法自动更新。请打开发布页面手动下载并替换，或以管理员身份安装到可写目录。");
        return Loc.T("当前程序目录不可写，请打开发布页面手动下载替换。");
    }

    internal static bool IsProtectedInstallDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return false;
        string dir;
        try { dir = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
        catch { return false; }
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string programsX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        return IsUnderDirectory(dir, programs) || IsUnderDirectory(dir, programsX86);
    }

    static bool IsUnderDirectory(string directory, string? root)
    {
        if (string.IsNullOrWhiteSpace(root)) return false;
        string normalized;
        try { normalized = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
        catch { return false; }
        if (normalized.Length == 0) return false;
        if (directory.Equals(normalized, StringComparison.OrdinalIgnoreCase)) return true;
        if (directory.Length <= normalized.Length || !directory.StartsWith(normalized, StringComparison.OrdinalIgnoreCase)) return false;
        char next = directory[normalized.Length];
        return next == Path.DirectorySeparatorChar || next == Path.AltDirectorySeparatorChar;
    }

    internal static string QuotePowerShellLiteral(string? value) =>
        "'" + (value ?? string.Empty).Replace("'", "''") + "'";

    /// <summary>
    /// Builds the PowerShell helper script. Kept pure/internal so tests can assert all safety guards without
    /// launching a process or touching the real executable.
    /// </summary>
    internal static string BuildApplyScript(
        string downloadedExe,
        string targetExe,
        int waitProcessId,
        string languageCode,
        string? expectedSha256,
        long expectedSize,
        string errorLogPath,
        string statusPath)
    {
        if (!UpdateIntegrity.TryNormalizeDigest(expectedSha256, out string? normalizedDigest, out string? digestError))
            throw new ArgumentException(digestError ?? "无效的 SHA-256 摘要。", nameof(expectedSha256));
        string lang = string.IsNullOrWhiteSpace(languageCode) ? RestartLanguageCode(AppLanguage.ZhHans) : languageCode.Trim();
        if (expectedSize < 0) expectedSize = 0;

        const string template = """
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$source = @@SOURCE@@
$target = @@TARGET@@
$waitPid = @@WAIT_PID@@
$lang = @@LANG@@
$expectedSha256 = @@SHA@@
$expectedSize = @@SIZE@@
$logPath = @@LOG_PATH@@
$statusPath = @@STATUS_PATH@@
$staged = $target + '.' + [Guid]::NewGuid().ToString('N') + '.update-new'
$backup = $target + '.update-backup'

function Write-UpdateError([string]$message) {
    try {
        $logDir = Split-Path -Parent $logPath
        if ($logDir -and -not (Test-Path -LiteralPath $logDir)) { New-Item -ItemType Directory -Path $logDir -Force | Out-Null }
        $line = ('[{0}] pid={1} target={2} error={3}' -f (Get-Date).ToString('o'), $PID, $target, $message)
        Add-Content -LiteralPath $logPath -Value $line -Encoding UTF8
    } catch { }
    try {
        $statusDir = Split-Path -Parent $statusPath
        if ($statusDir -and -not (Test-Path -LiteralPath $statusDir)) { New-Item -ItemType Directory -Path $statusDir -Force | Out-Null }
        Set-Content -LiteralPath $statusPath -Value ('error: ' + $message) -Encoding UTF8
    } catch { }
}

function Test-FileLocked([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return $false }
    $stream = $null
    try {
        $stream = [System.IO.File]::Open($path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
        return $false
    } catch {
        return $true
    } finally {
        if ($stream) { $stream.Dispose() }
    }
}

$replaced = $false
$backedUp = $false
$started = $false
try {
    # Wait (with timeout/retry) for the old Awam process to exit.
    $exitDeadline = (Get-Date).AddSeconds(20)
    while ($true) {
        $proc = Get-Process -Id $waitPid -ErrorAction SilentlyContinue
        if (-not $proc) { break }
        if ((Get-Date) -ge $exitDeadline) {
            # The update was explicitly confirmed: never leave a stuck old instance blocking replacement.
            try { $proc.Kill() } catch { }
            if (-not $proc.WaitForExit(5000)) { throw "旧进程未退出且无法结束（PID $waitPid）。" }
            break
        }
        Start-Sleep -Milliseconds 200
    }

    # Wait (with timeout/retry) until the target exe is no longer locked by the OS.
    $unlockDeadline = (Get-Date).AddSeconds(15)
    while (Test-Path -LiteralPath $target) {
        if (-not (Test-FileLocked $target)) { break }
        if ((Get-Date) -ge $unlockDeadline) { throw "目标程序仍被占用，无法替换。" }
        Start-Sleep -Milliseconds 200
    }

    if (-not (Test-Path -LiteralPath $source)) { throw "下载的更新文件不存在：$source" }

    # Copy to a unique staging file in the same directory so the final move is an atomic rename.
    Copy-Item -LiteralPath $source -Destination $staged -Force
    if (-not (Test-Path -LiteralPath $staged)) { throw "创建暂存更新文件失败。" }

    # Verify size and SHA-256 again immediately before replacing the executable.
    $stageInfo = Get-Item -LiteralPath $staged
    if ($expectedSize -gt 0 -and $stageInfo.Length -ne $expectedSize) {
        throw "更新包大小不符：期望 $expectedSize 字节，实际 $($stageInfo.Length) 字节。"
    }
    if ($expectedSha256) {
        $actualHash = (Get-FileHash -LiteralPath $staged -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualHash -ne $expectedSha256.ToLowerInvariant()) {
            throw "更新包 SHA-256 摘要不符：期望 $expectedSha256，实际 $actualHash。"
        }
    }

    # Rename the old executable to the backup, then atomically move the staged file into place.
    if (Test-Path -LiteralPath $target) {
        if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Force }
        [System.IO.File]::Move($target, $backup)
        $backedUp = $true
    }
    try {
        [System.IO.File]::Move($staged, $target)
        $replaced = $true
    } catch {
        if ($backedUp -and (Test-Path -LiteralPath $backup)) {
            try {
                if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Force }
                [System.IO.File]::Move($backup, $target)
                $backedUp = $false
            } catch {
                Write-UpdateError ("恢复旧版本失败：" + $_.Exception.Message)
            }
        }
        throw
    }

    # Start the new version with the full 7-language code preserved and confirm it stays alive.
    $argLine = '--lang ' + $lang
    $launchAttempts = 0
    while ($true) {
        $launchAttempts++
        $newProc = Start-Process -FilePath $target -ArgumentList $argLine -PassThru
        Start-Sleep -Milliseconds 900
        if ($newProc -and -not $newProc.HasExited) { break }
        if ($launchAttempts -ge 2) {
            $exitCode = if ($newProc) { $newProc.ExitCode } else { -1 }
            throw "新版本启动后立即退出（退出代码 $exitCode）。"
        }
        Start-Sleep -Milliseconds 300
    }
    $started = $true
    try {
        $statusDir = Split-Path -Parent $statusPath
        if ($statusDir -and -not (Test-Path -LiteralPath $statusDir)) { New-Item -ItemType Directory -Path $statusDir -Force | Out-Null }
        Set-Content -LiteralPath $statusPath -Value ('ok ' + $target) -Encoding UTF8
    } catch { }
    # The downloaded copy is no longer needed once the replacement is running.
    if ($source -ne $target) {
        try { if (Test-Path -LiteralPath $source) { Remove-Item -LiteralPath $source -Force } } catch { }
    }
}
catch {
    $message = $_.Exception.Message
    $restoredOld = $false
    if (-not $started -and $backedUp -and (Test-Path -LiteralPath $backup)) {
        try {
            if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Force }
            [System.IO.File]::Move($backup, $target)
            $backedUp = $false
            $restoredOld = $true
            $message = $message + '（已恢复旧版本）'
        } catch {
            $message = $message + '（恢复旧版本失败：' + $_.Exception.Message + '）'
        }
    }
    if (-not $started -and (Test-Path -LiteralPath $target) -and ($restoredOld -or -not $backedUp)) {
        # A failed update must not leave the user without Awam (and therefore without the Task Manager
        # replacement). Relaunch the restored/current file when the old process is gone or was restored.
        if ($restoredOld -or -not (Get-Process -Id $waitPid -ErrorAction SilentlyContinue)) {
            try {
                Start-Process -FilePath $target -ArgumentList ('--lang ' + $lang) | Out-Null
                $message = $message + '（已重新启动现有版本）'
            } catch {
                $message = $message + '（重新启动失败：' + $_.Exception.Message + '）'
            }
        }
    }
    Write-UpdateError $message
    exit 1
}
finally {
    if (Test-Path -LiteralPath $staged) {
        try { Remove-Item -LiteralPath $staged -Force -ErrorAction SilentlyContinue } catch { }
    }
    # On success the previous exe is kept as *.update-backup for manual rollback; the next update replaces it.
}
exit 0
""";
        return template
            .Replace("@@SOURCE@@", QuotePowerShellLiteral(downloadedExe))
            .Replace("@@TARGET@@", QuotePowerShellLiteral(targetExe))
            .Replace("@@WAIT_PID@@", waitProcessId.ToString(CultureInfo.InvariantCulture))
            .Replace("@@LANG@@", QuotePowerShellLiteral(lang))
            .Replace("@@SHA@@", QuotePowerShellLiteral(normalizedDigest ?? string.Empty))
            .Replace("@@SIZE@@", expectedSize.ToString(CultureInfo.InvariantCulture))
            .Replace("@@LOG_PATH@@", QuotePowerShellLiteral(errorLogPath))
            .Replace("@@STATUS_PATH@@", QuotePowerShellLiteral(statusPath));
    }

    /// <summary>
    /// Builds the silent Inno Setup apply script for installer-only releases (Awam-Setup.exe). Kept pure/internal
    /// for unit tests of the rollback and launch guards.
    /// </summary>
    internal static string BuildSetupApplyScript(
        string installerPath,
        string currentExe,
        string installDir,
        int waitProcessId,
        string languageCode,
        string? expectedSha256,
        long expectedSize,
        string errorLogPath,
        string statusPath)
    {
        if (!UpdateIntegrity.TryNormalizeDigest(expectedSha256, out string? normalizedDigest, out string? digestError))
            throw new ArgumentException(digestError ?? "无效的 SHA-256 摘要。", nameof(expectedSha256));
        string lang = string.IsNullOrWhiteSpace(languageCode) ? RestartLanguageCode(AppLanguage.ZhHans) : languageCode.Trim();
        if (expectedSize < 0) expectedSize = 0;

        const string template = """
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$source = @@SOURCE@@
$current = @@CURRENT@@
$installDir = @@INSTALL_DIR@@
$target = $installDir + '\Awam.exe'
$waitPid = @@WAIT_PID@@
$lang = @@LANG@@
$expectedSha256 = @@SHA@@
$expectedSize = @@SIZE@@
$logPath = @@LOG_PATH@@
$statusPath = @@STATUS_PATH@@
$backup = $target + '.update-backup'

function Write-UpdateError([string]$message) {
    try {
        $logDir = Split-Path -Parent $logPath
        if ($logDir -and -not (Test-Path -LiteralPath $logDir)) { New-Item -ItemType Directory -Path $logDir -Force | Out-Null }
        $line = ('[{0}] pid={1} target={2} error={3}' -f (Get-Date).ToString('o'), $PID, $target, $message)
        Add-Content -LiteralPath $logPath -Value $line -Encoding UTF8
    } catch { }
    try {
        $statusDir = Split-Path -Parent $statusPath
        if ($statusDir -and -not (Test-Path -LiteralPath $statusDir)) { New-Item -ItemType Directory -Path $statusDir -Force | Out-Null }
        Set-Content -LiteralPath $statusPath -Value ('error: ' + $message) -Encoding UTF8
    } catch { }
}

$backedUp = $false
$started = $false
try {
    # Wait (with timeout) for the old Awam process to exit before the installer replaces files.
    $exitDeadline = (Get-Date).AddSeconds(20)
    while ($true) {
        $proc = Get-Process -Id $waitPid -ErrorAction SilentlyContinue
        if (-not $proc) { break }
        if ((Get-Date) -ge $exitDeadline) {
            try { $proc.Kill() } catch { }
            if (-not $proc.WaitForExit(5000)) { throw "旧进程未退出且无法结束（PID $waitPid）。" }
            break
        }
        Start-Sleep -Milliseconds 200
    }

    if (-not (Test-Path -LiteralPath $source)) { throw "下载的更新安装器不存在。" }
    $sourceInfo = Get-Item -LiteralPath $source
    if ($expectedSize -gt 0 -and $sourceInfo.Length -ne $expectedSize) {
        throw "更新安装器大小不符：期望 $expectedSize 字节，实际 $($sourceInfo.Length) 字节。"
    }
    if ($expectedSha256) {
        $actualHash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualHash -ne $expectedSha256.ToLowerInvariant()) {
            throw "更新安装器 SHA-256 摘要不符：期望 $expectedSha256，实际 $actualHash。"
        }
    }

    if (Test-Path -LiteralPath $target) {
        try { Copy-Item -LiteralPath $target -Destination $backup -Force; $backedUp = $true } catch { $backedUp = $false }
    }

    # Install silently into the per-user folder; /DIR overrides a previous or default location.
    $installerArgs = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /FORCECLOSEAPPLICATIONS /DIR="' + $installDir + '"'
    $setupProc = Start-Process -FilePath $source -ArgumentList $installerArgs -PassThru -Wait
    if ($setupProc -and $setupProc.ExitCode -ne 0 -and $setupProc.ExitCode -ne 3010) {
        throw "更新安装器退出代码 $($setupProc.ExitCode)。"
    }
    if (-not (Test-Path -LiteralPath $target)) { throw "更新后未找到 Awam.exe。" }

    $argLine = '--lang ' + $lang
    $launchAttempts = 0
    while ($true) {
        $launchAttempts++
        $newProc = Start-Process -FilePath $target -ArgumentList $argLine -PassThru
        Start-Sleep -Milliseconds 900
        if ($newProc -and -not $newProc.HasExited) { break }
        if ($launchAttempts -ge 2) {
            $exitCode = if ($newProc) { $newProc.ExitCode } else { -1 }
            throw "新版本启动后立即退出（退出代码 $exitCode）。"
        }
        Start-Sleep -Milliseconds 300
    }
    $started = $true
    try {
        $statusDir = Split-Path -Parent $statusPath
        if ($statusDir -and -not (Test-Path -LiteralPath $statusDir)) { New-Item -ItemType Directory -Path $statusDir -Force | Out-Null }
        Set-Content -LiteralPath $statusPath -Value ('ok ' + $target) -Encoding UTF8
    } catch { }
    if ($source -ne $target) {
        try { if (Test-Path -LiteralPath $source) { Remove-Item -LiteralPath $source -Force } } catch { }
    }
}
catch {
    $message = $_.Exception.Message
    if (-not $started -and $backedUp -and (Test-Path -LiteralPath $backup)) {
        try {
            if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Force }
            [System.IO.File]::Move($backup, $target)
            $backedUp = $false
            $message = $message + '（已恢复旧版本）'
        } catch {
            $message = $message + '（恢复旧版本失败：' + $_.Exception.Message + '）'
        }
    }
    if (-not $started) {
        $relaunch = if (Test-Path -LiteralPath $target) { $target } elseif (Test-Path -LiteralPath $current) { $current } else { '' }
        if ($relaunch) {
            try {
                Start-Process -FilePath $relaunch -ArgumentList ('--lang ' + $lang) | Out-Null
                $message = $message + '（已重新启动现有版本）'
            } catch {
                $message = $message + '（重新启动失败：' + $_.Exception.Message + '）'
            }
        }
    }
    Write-UpdateError $message
    exit 1
}
exit 0
""";
        return template
            .Replace("@@SOURCE@@", QuotePowerShellLiteral(installerPath))
            .Replace("@@CURRENT@@", QuotePowerShellLiteral(currentExe))
            .Replace("@@INSTALL_DIR@@", QuotePowerShellLiteral(installDir))
            .Replace("@@WAIT_PID@@", waitProcessId.ToString(CultureInfo.InvariantCulture))
            .Replace("@@LANG@@", QuotePowerShellLiteral(lang))
            .Replace("@@SHA@@", QuotePowerShellLiteral(normalizedDigest ?? string.Empty))
            .Replace("@@SIZE@@", expectedSize.ToString(CultureInfo.InvariantCulture))
            .Replace("@@LOG_PATH@@", QuotePowerShellLiteral(errorLogPath))
            .Replace("@@STATUS_PATH@@", QuotePowerShellLiteral(statusPath));
    }

    static void RecordUpdateError(string message, Exception? ex = null)
    {
        try { ErrorLog.Record(ErrorLogCategory, message, ex); }
        catch { }
    }
}
