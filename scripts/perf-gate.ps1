[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [switch]$NoBuild,
    [int]$PdhAllocBudgetBytes = 32,
    [double]$NativeAllocBudgetBytesPerProcess = 96,
    [int]$EngineAllocBudgetBytes = 64,
    [int]$DeviceHistoryAllocBudgetBytes = 64,
    [double]$PdhTimeBudgetMs = 12.0,
    [double]$NativeTimeBudgetMs = 60.0
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $NoBuild) {
    & dotnet build (Join-Path $root 'tools\Awam.Bench\Awam.Bench.csproj') -c $Configuration -v quiet | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Bench build failed (exit $LASTEXITCODE)." }
}

$exe = Join-Path $root "tools\Awam.Bench\bin\$Configuration\net10.0-windows\Awam.Bench.exe"
if (-not (Test-Path $exe)) { throw "Bench executable not found: $exe" }

# Capture stdout as raw text instead of PowerShell's 2>&1 pipeline: optional graphics
# vendor libraries (e.g. Intel ControlLib/ze_loader) may write harmless trace lines to
# stderr, which Windows PowerShell would otherwise promote to NativeCommandError.
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $exe
$psi.Arguments = 'profile'
$psi.UseShellExecute = $false
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$psi.CreateNoWindow = $true
$process = [System.Diagnostics.Process]::Start($psi)
$output = $process.StandardOutput.ReadToEnd()
$stderr = $process.StandardError.ReadToEnd()
$process.WaitForExit()
if ($process.ExitCode -ne 0) { throw "Awam.Bench profile failed (exit $($process.ExitCode))." }
$output = $output | Out-String
$artifactDir = Join-Path $root 'artifacts'
New-Item -ItemType Directory -Force $artifactDir | Out-Null
Set-Content -Path (Join-Path $artifactDir 'bench-profile-gate.txt') -Value $output -Encoding UTF8
Write-Host $output.Trim()

$inv = [System.Globalization.CultureInfo]::InvariantCulture
if ($output -notmatch 'PDH\.Sample 1-in-4 GPU x\d+: ([0-9.]+) ms/sample, (\d+) B/sample allocated') {
    throw 'Unable to parse PDH profile line from Awam.Bench output.'
}
$pdhMs = [double]::Parse($Matches[1], $inv)
$pdhBytes = [int]$Matches[2]

if ($output -notmatch 'WindowsSystemSampler\.Sample x\d+ \(250 ms apart\): ([0-9.]+) ms/sample, ([0-9,]+) B/sample allocated, avg-processes=(\d+)') {
    throw 'Unable to parse native sampler profile line from Awam.Bench output.'
}
$nativeMs = [double]::Parse($Matches[1], $inv)
$nativeBytes = [int]($Matches[2] -replace ',', '')
$processes = [int]$Matches[3]
$bytesPerProcess = [Math]::Round($nativeBytes / [Math]::Max(1, $processes), 1)

if ($output -notmatch 'MonitorEngine\.SampleOnce x\d+ \(empty sampler, sequence only\): ([0-9.]+) ms/sample, (\d+) B/sample allocated') {
    throw 'Unable to parse MonitorEngine profile line from Awam.Bench output.'
}
$engineMs = [double]::Parse($Matches[1], $inv)
$engineBytes = [int]$Matches[2]

if ($output -notmatch 'DeviceHistoryStore\.Append x\d+ \(demo devices\): ([0-9.]+) ms/sample, (\d+) B/sample allocated') {
    throw 'Unable to parse DeviceHistoryStore profile line from Awam.Bench output.'
}
$deviceHistoryMs = [double]::Parse($Matches[1], $inv)
$deviceHistoryBytes = [int]$Matches[2]

$failures = New-Object System.Collections.Generic.List[string]
if ($pdhBytes -gt $PdhAllocBudgetBytes) { $failures.Add("PDH allocation $pdhBytes B/sample exceeds budget $PdhAllocBudgetBytes B/sample.") }
if ($bytesPerProcess -gt $NativeAllocBudgetBytesPerProcess) { $failures.Add("Native sampler allocation $bytesPerProcess B/process exceeds budget $NativeAllocBudgetBytesPerProcess B/process.") }
if ($pdhMs -gt $PdhTimeBudgetMs) { $failures.Add("PDH sample time $pdhMs ms exceeds loose time budget $PdhTimeBudgetMs ms.") }
if ($nativeMs -gt $NativeTimeBudgetMs) { $failures.Add("Native sampler time $nativeMs ms exceeds loose time budget $NativeTimeBudgetMs ms.") }
if ($engineBytes -gt $EngineAllocBudgetBytes) { $failures.Add("MonitorEngine.SampleOnce allocation $engineBytes B/sample exceeds budget $EngineAllocBudgetBytes B/sample.") }
if ($deviceHistoryBytes -gt $DeviceHistoryAllocBudgetBytes) { $failures.Add("DeviceHistoryStore.Append allocation $deviceHistoryBytes B/sample exceeds budget $DeviceHistoryAllocBudgetBytes B/sample.") }

Write-Host ("Perf gate: PDH {0:0.00} ms / {1} B per sample (budget {2:0.0} ms / {3} B); native {4:0.00} ms / {5:0.0} B per process, {6} processes (budget {7:0.0} ms / {8:0.0} B)" -f `
    $pdhMs, $pdhBytes, $PdhTimeBudgetMs, $PdhAllocBudgetBytes, $nativeMs, $bytesPerProcess, $processes, $NativeTimeBudgetMs, $NativeAllocBudgetBytesPerProcess)
Write-Host ("Perf gate: engine {0:0.000} ms / {1} B per sample (budget {2} B); device history {3:0.000} ms / {4} B per sample (budget {5} B)" -f `
    $engineMs, $engineBytes, $EngineAllocBudgetBytes, $deviceHistoryMs, $deviceHistoryBytes, $DeviceHistoryAllocBudgetBytes)

if ($failures.Count -gt 0) {
    foreach ($failure in $failures) { Write-Host "FAIL: $failure" -ForegroundColor Red }
    exit 1
}
Write-Host 'Perf gate PASSED.' -ForegroundColor Green
exit 0
