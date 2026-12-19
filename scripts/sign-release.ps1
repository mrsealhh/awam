[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Path,
    [string]$PfxPath = $env:AWAM_SIGN_PFX,
    [string]$PfxPassword = $env:AWAM_SIGN_PFX_PASSWORD,
    [string]$CertThumbprint = $env:AWAM_SIGN_CERT_THUMBPRINT,
    [string]$TimestampUrl = 'http://timestamp.digicert.com',
    [switch]$SkipVerify
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Path)) { throw "File not found: $Path" }
$file = (Resolve-Path -LiteralPath $Path).Path

function Find-SignTool {
    if (-not [string]::IsNullOrWhiteSpace($env:AWAM_SIGNTOOL) -and (Test-Path -LiteralPath $env:AWAM_SIGNTOOL)) {
        return $env:AWAM_SIGNTOOL
    }
    $cmd = Get-Command 'signtool.exe' -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    if (Test-Path -LiteralPath $kits) {
        $found = Get-ChildItem -LiteralPath $kits -Recurse -Filter 'signtool.exe' -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
            Sort-Object FullName -Descending | Select-Object -First 1
        if ($found) { return $found.FullName }
    }
    return $null
}

$signtool = Find-SignTool
if (-not $signtool) {
    throw 'signtool.exe not found. Install the Windows SDK or set AWAM_SIGNTOOL to its full path.'
}
if (-not [string]::IsNullOrWhiteSpace($PfxPath)) {
    if (-not (Test-Path -LiteralPath $PfxPath)) { throw "PFX file not found: $PfxPath" }
    $signArgs = @('sign', '/f', $PfxPath)
    if (-not [string]::IsNullOrWhiteSpace($PfxPassword)) { $signArgs += @('/p', $PfxPassword) }
    $signArgs += @('/fd', 'SHA256', '/tr', $TimestampUrl, '/td', 'SHA256')
} elseif (-not [string]::IsNullOrWhiteSpace($CertThumbprint)) {
    $signArgs = @('sign', '/sha1', ($CertThumbprint -replace '\s', ''), '/fd', 'SHA256', '/tr', $TimestampUrl, '/td', 'SHA256')
} else {
    throw 'No signing certificate configured. Set AWAM_SIGN_PFX (with AWAM_SIGN_PFX_PASSWORD) or AWAM_SIGN_CERT_THUMBPRINT.'
}
$signArgs += $file
& $signtool @signArgs
if ($LASTEXITCODE -ne 0) { throw "signtool sign failed with exit code $LASTEXITCODE." }
if (-not $SkipVerify) {
    & $signtool verify /pa /v $file
    if ($LASTEXITCODE -ne 0) { throw "signtool verify failed with exit code $LASTEXITCODE." }
}
$hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
Write-Host "Signed $file"
Write-Host "SHA-256: $hash"
