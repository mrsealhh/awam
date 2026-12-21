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
    # Build each root project directly rather than via Awam.slnx: the .slnx graph builder currently builds
    # out-of-solution ProjectReferences (the pinned AwAUI source submodule) with the Debug configuration even
    # under -c Release; direct project builds propagate Configuration=Release correctly.
    foreach ($project in @(
        'src\Awam.App\Awam.App.csproj',
        'tests\Awam.Tests\Awam.Tests.csproj',
        'tools\Awam.Preview\Awam.Preview.csproj',
        'tools\Awam.Bench\Awam.Bench.csproj',
        'tools\Awam.PerfProbe\Awam.PerfProbe.csproj')) {
        & dotnet build $project -c Release -v minimal
        if ($LASTEXITCODE -ne 0) { throw "Build failed for $project (exit $LASTEXITCODE)." }
    }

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

    Write-Host 'All verification steps passed. v0.23.7 verification complete.' -ForegroundColor Green
} finally {
    Pop-Location
}
