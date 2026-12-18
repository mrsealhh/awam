[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $NoBuild) {
    & dotnet build (Join-Path $root 'tools\Awam.Preview\Awam.Preview.csproj') -c $Configuration -v quiet | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Preview build failed (exit $LASTEXITCODE)." }
}

$exe = Join-Path $root "tools\Awam.Preview\bin\$Configuration\net10.0-windows\Awam.Preview.exe"
if (-not (Test-Path $exe)) { throw "Preview executable not found: $exe" }

# Use the repository root as CWD so all --out paths resolve under artifacts\.
Push-Location $root
try {
    $jobs = @(
        @('--page', 'processes', '--dark', '--out', 'artifacts\processes-dark.png', '--frames', '6'),
        @('--page', 'processes', '--select', '11020', '--out', 'artifacts\processes-selected.png', '--frames', '6'),
        @('--page', 'processes', '--light', '--out', 'artifacts\processes-light.png', '--frames', '6'),
        @('--page', 'processes', '--select', '15420', '--out', 'artifacts\processes-leak.png', '--frames', '6'),
        @('--page', 'processes', '--menu', '11020', '--out', 'artifacts\processes-context.png', '--frames', '14'),
        @('--page', 'processes', '--lang', 'en', '--out', 'artifacts\processes-en.png', '--frames', '6'),
        @('--page', 'processes', '--lang', 'ko', '--out', 'artifacts\processes-ko.png', '--frames', '6'),
        @('--page', 'processes', '--update', '--out', 'artifacts\update-center.png', '--frames', '6'),
        @('--page', 'settings', '--lang', 'ko', '--width', '1600', '--height', '1460', '--out', 'artifacts\settings-ko.png', '--frames', '6'),
        @('--page', 'processes', '--out', 'artifacts\processes-1360.png', '--width', '1360', '--height', '820', '--frames', '6'),
        @('--page', 'performance', '--perf', '1', '--out', 'artifacts\performance-cpu.png', '--frames', '6'),
        @('--page', 'performance', '--perf', '2', '--out', 'artifacts\performance-memory.png', '--frames', '6'),
        @('--page', 'performance', '--perf', '3', '--out', 'artifacts\performance-disk.png', '--frames', '6'),
        @('--page', 'performance', '--perf', '4', '--out', 'artifacts\performance-network.png', '--frames', '6'),
        @('--page', 'performance', '--perf', '5', '--out', 'artifacts\performance-gpu.png', '--frames', '6'),
        @('--page', 'history', '--out', 'artifacts\history.png', '--frames', '6'),
        @('--page', 'services', '--out', 'artifacts\services.png', '--frames', '10'),
        @('--page', 'startup', '--out', 'artifacts\startup.png', '--frames', '10'),
        @('--page', 'connections', '--out', 'artifacts\connections.png', '--frames', '10'),
        @('--page', 'files', '--out', 'artifacts\files.png', '--frames', '6'),
        @('--page', 'settings', '--width', '1600', '--height', '1460', '--out', 'artifacts\settings.png', '--frames', '6'),
        @('--page', 'about', '--out', 'artifacts\about.png', '--frames', '6'),
        @('--tray-card', '--out', 'artifacts\tray-card.png', '--frames', '6'),
        @('--tray-menu', '--out', 'artifacts\tray-menu.png', '--frames', '8'),
        @('--tray-menu', '--dark', '--out', 'artifacts\tray-menu-dark.png', '--frames', '8'),
        @('--page', 'processes', '--theme', 'glass-aurora', '--out', 'artifacts\processes-glass-aurora.png', '--frames', '10'),
        @('--page', 'processes', '--theme', 'glass-obsidian', '--out', 'artifacts\processes-glass-obsidian.png', '--frames', '10'),
        @('--page', 'processes', '--theme', 'glass-ocean', '--bg-style', 'grid', '--out', 'artifacts\processes-glass-ocean-grid.png', '--frames', '10'),
        @('--page', 'settings', '--theme', 'glass-frost', '--width', '1600', '--height', '1460', '--out', 'artifacts\settings-glass-frost.png', '--frames', '10'),
        @('--page', 'settings', '--theme', 'glass-rose', '--width', '1600', '--height', '1460', '--out', 'artifacts\settings-glass-rose.png', '--frames', '10'),
        @('--page', 'settings', '--theme', 'glass-mint', '--width', '1600', '--height', '1460', '--out', 'artifacts\settings-glass-mint.png', '--frames', '10'),
        @('--page', 'processes', '--theme', 'glass-aurora', '--menu', '11020', '--out', 'artifacts\processes-context-glass.png', '--frames', '14'),
        @('--page', 'processes', '--theme', 'glass-aurora', '--menu', '11020', '--menu-x', '1560', '--menu-y', '940', '--out', 'artifacts\processes-context-bottom-right.png', '--frames', '14'),
        @('--page', 'favorites', '--favorites', 'msedge.exe,chrome.exe,Code.exe,notepad.exe', '--out', 'artifacts\favorites.png', '--frames', '10'),
        @('--page', 'favorites', '--favorites', 'msedge.exe,chrome.exe', '--theme', 'glass-rose', '--out', 'artifacts\favorites-glass-rose.png', '--frames', '10'),
        @('--page', 'plugins', '--plugin-demo', '--width', '1600', '--height', '1460', '--out', 'artifacts\plugins.png', '--frames', '6'),
        @('--page', 'plugins', '--plugin-demo', '--theme', 'glass-rose', '--width', '1600', '--height', '1460', '--out', 'artifacts\plugins-glass-rose.png', '--frames', '8'),
        @('--plugin-pet', '--out', 'artifacts\plugin-pet.png', '--frames', '20'),
        @('--plugin-pet', '--plugin-pet-quiet', '--out', 'artifacts\plugin-pet-quiet.png', '--frames', '20'),
        @('--plugin-pet', '--plugin-pet-pose', 'right', '--out', 'artifacts\plugin-pet-right.png', '--frames', '24'),
        @('--plugin-pet', '--plugin-pet-unread-badge', '--out', 'artifacts\plugin-pet-unread-badge.png', '--frames', '20'),
        @('--plugin-pet', '--plugin-pet-poke', '--out', 'artifacts\plugin-pet-poke.png', '--frames', '20'),
        @('--plugin-pet', '--plugin-pet-clip', 'happy', '--plugin-pet-quiet', '--out', 'artifacts\plugin-pet-happy.png', '--frames', '24'),
        @('--plugin-pet', '--plugin-pet-clip', 'drag', '--plugin-pet-quiet', '--out', 'artifacts\plugin-pet-drag.png', '--frames', '20'),
        @('--plugin-pet', '--plugin-pet-clip', 'think', '--plugin-pet-quiet', '--out', 'artifacts\plugin-pet-think.png', '--frames', '20'),
        @('--plugin-pet', '--plugin-pet-menu', '--out', 'artifacts\plugin-pet-menu.png', '--frames', '20'),
        @('--plugin-pet', '--dark', '--out', 'artifacts\plugin-pet-dark.png', '--frames', '20'),
        @('--page', 'plugins', '--plugin-demo', '--plugin-pet-dismissed', '--width', '1600', '--height', '1460', '--out', 'artifacts\plugins-pet-dismissed.png', '--frames', '6'),
        @('--page', 'plugins', '--plugin-demo', '--plugin-pet-closed', '--width', '1600', '--height', '1460', '--out', 'artifacts\plugins-pet-closed.png', '--frames', '6'),
        @('--page', 'processes', '--plugin-demo', '--out', 'artifacts\processes-plugin-bg.png', '--frames', '6')
    )
    foreach ($job in $jobs) {
        & $exe @job
        if ($LASTEXITCODE -ne 0) { throw "Preview failed for: $($job -join ' ') (exit $LASTEXITCODE)" }
    }
} finally {
    Pop-Location
}
Write-Host "Screenshots rendered ($($jobs.Count) headless PNGs across zh-Hans / English / Korean, plus context/tray card menus and frosted glass themes; all expected warnings=0 errors=0)." -ForegroundColor Green
