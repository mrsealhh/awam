<#
.SYNOPSIS
Signs a Windows release binary with Authenticode and optionally verifies it or refreshes SHA256SUMS.txt.

.DESCRIPTION
Signing uses signtool.exe (from the Windows SDK or AWAM_SIGNTOOL) with either a PFX
(AWAM_SIGN_PFX / AWAM_SIGN_PFX_PASSWORD) or a certificate thumbprint
(AWAM_SIGN_CERT_THUMBPRINT). Authenticode signatures are embedded in the PE file, so no
detached signature file is produced. The script never creates a certificate and never
treats an unsigned file as signed.

Use -VerifyOnly to verify an already-signed file without signing it. -GenerateChecksums
runs scripts/generate-release-checksums.ps1 for the file's directory after a successful
sign/verify; SHA256SUMS.txt is integrity metadata, not a signature.

.PARAMETER Path
Binary to sign or verify.

.PARAMETER PfxPath
PFX certificate path. Defaults to AWAM_SIGN_PFX.

.PARAMETER PfxPassword
PFX password. Defaults to AWAM_SIGN_PFX_PASSWORD.

.PARAMETER CertThumbprint
Certificate thumbprint in the current user's certificate store. Defaults to AWAM_SIGN_CERT_THUMBPRINT.

.PARAMETER TimestampUrl
RFC 3161 timestamp server. Defaults to http://timestamp.digicert.com.

.PARAMETER SkipVerify
Skip signtool verify after signing. Cannot be combined with -VerifyOnly.

.PARAMETER VerifyOnly
Verify an already-signed file (signtool verify /pa /v) without signing it.

.PARAMETER GenerateChecksums
After successful sign/verify, regenerate SHA256SUMS.txt in the file's directory.

.OUTPUTS
Exit code 0 on success; terminating error (non-zero exit when run with -File) on failure.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Path,
    [string]$PfxPath = $env:AWAM_SIGN_PFX,
    [string]$PfxPassword = $env:AWAM_SIGN_PFX_PASSWORD,
    [string]$CertThumbprint = $env:AWAM_SIGN_CERT_THUMBPRINT,
    [string]$TimestampUrl = 'http://timestamp.digicert.com',
    [switch]$SkipVerify,
    [switch]$VerifyOnly,
    [switch]$GenerateChecksums
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "File not found: $Path" }
$file = (Resolve-Path -LiteralPath $Path).Path
if ($VerifyOnly -and $SkipVerify) { throw '-SkipVerify cannot be combined with -VerifyOnly.' }

function Find-SignTool {
    if (-not [string]::IsNullOrWhiteSpace($env:AWAM_SIGNTOOL) -and (Test-Path -LiteralPath $env:AWAM_SIGNTOOL -PathType Leaf)) {
        return $env:AWAM_SIGNTOOL
    }
    $cmd = Get-Command 'signtool.exe' -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $kitsRoot = ${env:ProgramFiles(x86)}
    if (-not [string]::IsNullOrWhiteSpace($kitsRoot)) {
        $kits = Join-Path $kitsRoot 'Windows Kits\10\bin'
        if (Test-Path -LiteralPath $kits) {
            $found = Get-ChildItem -LiteralPath $kits -Recurse -Filter 'signtool.exe' -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
                Sort-Object FullName -Descending | Select-Object -First 1
            if ($found) { return $found.FullName }
        }
    }
    return $null
}

$signtool = Find-SignTool
if (-not $signtool) {
    throw 'signtool.exe not found. Install the Windows SDK or set AWAM_SIGNTOOL to its full path.'
}

if ($VerifyOnly) {
    & $signtool verify /pa /v $file
    if ($LASTEXITCODE -ne 0) { throw "signtool verify failed with exit code $LASTEXITCODE." }
} else {
    if (-not [string]::IsNullOrWhiteSpace($PfxPath)) {
        if (-not (Test-Path -LiteralPath $PfxPath -PathType Leaf)) { throw "PFX file not found: $PfxPath" }
        $pfxResolved = (Resolve-Path -LiteralPath $PfxPath).Path
        $signArgs = @('sign', '/f', $pfxResolved)
        if (-not [string]::IsNullOrWhiteSpace($PfxPassword)) { $signArgs += @('/p', $PfxPassword) }
        $signArgs += @('/fd', 'SHA256', '/tr', $TimestampUrl, '/td', 'SHA256')
    } elseif (-not [string]::IsNullOrWhiteSpace($CertThumbprint)) {
        $cleanThumbprint = $CertThumbprint -replace '\s', ''
        if ([string]::IsNullOrWhiteSpace($cleanThumbprint)) { throw 'AWAM_SIGN_CERT_THUMBPRINT is empty.' }
        $signArgs = @('sign', '/sha1', $cleanThumbprint, '/fd', 'SHA256', '/tr', $TimestampUrl, '/td', 'SHA256')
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
}

$hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
if ($VerifyOnly) { Write-Host "Verified $file" } else { Write-Host "Signed $file" }
Write-Host "SHA-256: $hash"

if ($GenerateChecksums) {
    $generator = Join-Path $PSScriptRoot 'generate-release-checksums.ps1'
    if (-not (Test-Path -LiteralPath $generator -PathType Leaf)) { throw "Checksum generator not found: $generator" }
    $fileDir = Split-Path -Parent $file
    & $generator -Directory $fileDir
    if ($LASTEXITCODE -ne 0) { throw "Checksum generation failed with exit code $LASTEXITCODE." }
}
