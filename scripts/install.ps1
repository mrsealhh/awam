[CmdletBinding()]
param(
    [string]$Source = "",
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\Awam'),
    [switch]$NoStartMenu,
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$appName = 'Awam'
$scriptPath = $MyInvocation.MyCommand.Path
$startMenuDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
$shortcutPath = Join-Path $startMenuDir 'Awam.lnk'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Awam'
$installedExe = Join-Path $InstallDir 'Awam.exe'
$installedScript = Join-Path $InstallDir 'install.ps1'

if ($Uninstall) {
    $resolved = [IO.Path]::GetFullPath($InstallDir).TrimEnd('\')
    $expectedRoot = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Programs')).TrimEnd('\')
    if (-not $resolved.StartsWith($expectedRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to uninstall outside LocalAppData\Programs: $resolved"
    }
    if (Test-Path -LiteralPath $shortcutPath) { Remove-Item -LiteralPath $shortcutPath -Force }
    if (Test-Path -LiteralPath $uninstallKey) { Remove-Item -LiteralPath $uninstallKey -Recurse -Force }
    foreach ($file in @($installedExe, $installedScript)) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue }
    }
    try {
        if ((Test-Path -LiteralPath $InstallDir) -and -not (Get-ChildItem -LiteralPath $InstallDir -Force)) {
            Remove-Item -LiteralPath $InstallDir -Force -ErrorAction SilentlyContinue
        }
    } catch { }
    Write-Host "Awam uninstalled from $InstallDir."
    exit 0
}

if ([string]::IsNullOrWhiteSpace($Source)) {
    $candidates = @(
        (Join-Path $PSScriptRoot '..\artifacts\publish-v0205-aot\Awam.exe'),
        (Join-Path $PSScriptRoot '..\publish\Awam.exe'),
        (Join-Path $PSScriptRoot 'Awam.exe')
    )
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate) { $Source = $candidate; break }
    }
}
if ([string]::IsNullOrWhiteSpace($Source) -or -not (Test-Path -LiteralPath $Source)) {
    throw "Awam.exe not found. Pass -Source <path to Awam.exe>."
}
$Source = (Resolve-Path -LiteralPath $Source).Path

$running = Get-Process -Name 'Awam' -ErrorAction SilentlyContinue
if ($running) {
    throw 'Awam is running. Exit or hide it and retry the installation.'
}

New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item -LiteralPath $Source -Destination $installedExe -Force
Copy-Item -LiteralPath $scriptPath -Destination $installedScript -Force
$version = (Get-Item -LiteralPath $installedExe).VersionInfo.FileVersion
if ([string]::IsNullOrWhiteSpace($version)) { $version = '0.0.0.0' }

if (-not $NoStartMenu) {
    New-Item -ItemType Directory -Force -Path $startMenuDir | Out-Null
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($shortcutPath)
    $shortcut.TargetPath = $installedExe
    $shortcut.WorkingDirectory = $InstallDir
    $shortcut.Description = 'Awam - Awa Task Manager'
    $shortcut.IconLocation = "$installedExe,0"
    $shortcut.Save()
}

New-Item -Path $uninstallKey -Force | Out-Null
Set-ItemProperty -Path $uninstallKey -Name 'DisplayName' -Value 'Awam (Awa Task Manager)'
Set-ItemProperty -Path $uninstallKey -Name 'DisplayVersion' -Value $version
Set-ItemProperty -Path $uninstallKey -Name 'Publisher' -Value 'Awam'
Set-ItemProperty -Path $uninstallKey -Name 'InstallLocation' -Value $InstallDir
Set-ItemProperty -Path $uninstallKey -Name 'DisplayIcon' -Value $installedExe
New-ItemProperty -Path $uninstallKey -Name 'NoModify' -Value 1 -PropertyType DWord -Force | Out-Null
New-ItemProperty -Path $uninstallKey -Name 'NoRepair' -Value 1 -PropertyType DWord -Force | Out-Null
$uninstallCommand = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + $installedScript + '" -Uninstall'
Set-ItemProperty -Path $uninstallKey -Name 'UninstallString' -Value $uninstallCommand
Set-ItemProperty -Path $uninstallKey -Name 'QuietUninstallString' -Value $uninstallCommand

Write-Host "Installed $appName $version to $InstallDir"
if (-not $NoStartMenu) { Write-Host "Start Menu shortcut: $shortcutPath" }
Write-Host "Uninstall from Settings > Apps or run: powershell -File `"$installedScript`" -Uninstall"
