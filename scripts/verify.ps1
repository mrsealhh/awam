[CmdletBinding()]
param(
    [switch]$SkipBench,
    [switch]$SkipPreview
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    Write-Host '=== 1/4 Build (Release) ===' -ForegroundColor Cyan
    & dotnet build Awam.slnx -c Release -v minimal
    if ($LASTEXITCODE -ne 0) { throw "Build failed (exit $LASTEXITCODE)." }

    Write-Host '=== 2/4 Tests (Release) ===' -ForegroundColor Cyan
    & dotnet test tests\Awam.Tests\Awam.Tests.csproj -c Release --no-build -v minimal
    if ($LASTEXITCODE -ne 0) { throw "Tests failed (exit $LASTEXITCODE)." }

    if (-not $SkipBench) {
        Write-Host '=== 3/4 Performance allocation gate ===' -ForegroundColor Cyan
        & (Join-Path $PSScriptRoot 'perf-gate.ps1') -Configuration Release -NoBuild
        if ($LASTEXITCODE -ne 0) { throw 'Performance gate failed.' }
    } else {
        Write-Host '=== 3/4 Performance gate skipped (-SkipBench) ===' -ForegroundColor Yellow
    }

    if (-not $SkipPreview) {
        Write-Host '=== 4/4 Deterministic screenshot previews ===' -ForegroundColor Cyan
        & (Join-Path $PSScriptRoot 'render-screenshots.ps1') -Configuration Release -NoBuild
        if ($LASTEXITCODE -ne 0) { throw 'Screenshot previews failed.' }
    } else {
        Write-Host '=== 4/4 Preview skipped (-SkipPreview) ===' -ForegroundColor Yellow
    }

    Write-Host 'All verification steps passed. v0.13.0 verification complete.' -ForegroundColor Green
} finally {
    Pop-Location
}
