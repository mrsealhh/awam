<#
.SYNOPSIS
Verifies staged release assets offline against a SHA256SUMS.txt manifest.

.DESCRIPTION
Checks every manifest entry: the file must exist inside -Directory and its SHA-256 must
match the manifest (hex comparison is case-insensitive). Malformed lines, duplicate
entries, missing files and mismatches fail the run (exit 1). Optional -RequireAssets
asserts that important release files exist and are listed; optional -RejectExtraFiles
also fails when files in -Directory are not covered by the manifest. This script never
uses the network.

.PARAMETER Directory
Directory containing the assets and (by default) the checksum file. Defaults to
artifacts/release. Relative paths resolve from the repository root.

.PARAMETER ChecksumFile
Checksum manifest path. A relative value is resolved inside -Directory first, then
against the repository root. Defaults to SHA256SUMS.txt.

.PARAMETER RequireAssets
Asset names that must both exist and be listed in the manifest. Commas are accepted
for convenience when invoking from cmd/powershell -File.

.PARAMETER RejectExtraFiles
Fail when -Directory contains files that are not listed in the manifest. The checksum
file itself is ignored.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-release-assets.ps1 -Directory artifacts/release -RequireAssets Awam.exe,Awam-Setup.exe -RejectExtraFiles

.OUTPUTS
Exit code 0 when every check passes, 1 on any failure or error.
#>
[CmdletBinding()]
param(
    [string]$Directory = 'artifacts/release',
    [string]$ChecksumFile = 'SHA256SUMS.txt',
    [string[]]$RequireAssets = @(),
    [switch]$RejectExtraFiles
)

$ErrorActionPreference = 'Stop'

function Resolve-AssetPath {
    param([string]$DirFull, [string]$RelativeName)
    if ([string]::IsNullOrWhiteSpace($RelativeName)) { throw 'Empty asset name.' }
    if ([IO.Path]::IsPathRooted($RelativeName)) { throw "Absolute paths are not allowed: $RelativeName" }
    $normalized = $RelativeName.Replace('\', '/')
    foreach ($segment in $normalized.Split('/')) {
        if ($segment -eq '' -or $segment -eq '.' -or $segment -eq '..') {
            throw "Unsafe path in checksum manifest: $RelativeName"
        }
    }
    $platformPath = $normalized.Replace('/', [IO.Path]::DirectorySeparatorChar)
    $full = [IO.Path]::GetFullPath((Join-Path $DirFull $platformPath))
    $prefix = $DirFull.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $comparison = [StringComparison]::Ordinal
    if ([IO.Path]::DirectorySeparatorChar -eq '\') { $comparison = [StringComparison]::OrdinalIgnoreCase }
    if (-not $full.StartsWith($prefix, $comparison)) { throw "Path escapes the release directory: $RelativeName" }
    return $full
}

try {
    $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
    $repoRoot = Split-Path -Parent $scriptDir

    if ([string]::IsNullOrWhiteSpace($Directory)) { throw 'Directory must not be empty.' }
    if (-not [IO.Path]::IsPathRooted($Directory)) { $Directory = Join-Path $repoRoot $Directory }
    $dirPath = [IO.Path]::GetFullPath($Directory)
    if (-not (Test-Path -LiteralPath $dirPath -PathType Container)) {
        throw "Release directory not found: $dirPath"
    }

    if ([string]::IsNullOrWhiteSpace($ChecksumFile)) { throw 'ChecksumFile must not be empty.' }
    if ([IO.Path]::IsPathRooted($ChecksumFile)) {
        $checksumPath = [IO.Path]::GetFullPath($ChecksumFile)
    } else {
        $inDirectory = [IO.Path]::GetFullPath((Join-Path $dirPath $ChecksumFile))
        $fromRoot = [IO.Path]::GetFullPath((Join-Path $repoRoot $ChecksumFile))
        if (Test-Path -LiteralPath $inDirectory -PathType Leaf) {
            $checksumPath = $inDirectory
        } elseif (Test-Path -LiteralPath $fromRoot -PathType Leaf) {
            $checksumPath = $fromRoot
        } else {
            $checksumPath = $inDirectory
        }
    }
    if (-not (Test-Path -LiteralPath $checksumPath -PathType Leaf)) {
        throw "Checksum file not found: $checksumPath"
    }

    $raw = [IO.File]::ReadAllText($checksumPath, [Text.Encoding]::UTF8)
    if ($raw.Length -gt 0 -and [int]$raw[0] -eq 0xFEFF) { $raw = $raw.Substring(1) }
    $rawLines = $raw -split '\r?\n'

    $missing = New-Object 'System.Collections.Generic.List[string]'
    $mismatched = New-Object 'System.Collections.Generic.List[string]'
    $invalid = New-Object 'System.Collections.Generic.List[string]'
    $unlistedRequired = New-Object 'System.Collections.Generic.List[string]'
    $extra = New-Object 'System.Collections.Generic.List[string]'
    $seen = @{}
    $okCount = 0
    $lineNumber = 0
    $pattern = '^([0-9A-Fa-f]{64}) [ *](.+)$'

    foreach ($line in $rawLines) {
        $lineNumber++
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        $match = [regex]::Match($line, $pattern)
        if (-not $match.Success) {
            $invalid.Add("line $lineNumber (expected '<sha256>  <file>')")
            continue
        }
        $expected = $match.Groups[1].Value.ToLowerInvariant()
        $name = $match.Groups[2].Value
        if ($name -ne $name.Trim()) {
            $invalid.Add("line $lineNumber (file name has surrounding whitespace)")
            continue
        }
        $normalized = $name.Replace('\', '/')
        if ($seen.ContainsKey($normalized)) {
            $invalid.Add("line $lineNumber (duplicate entry: $name)")
            continue
        }
        $seen[$normalized] = $true

        try {
            $fullPath = Resolve-AssetPath -DirFull $dirPath -RelativeName $name
        } catch {
            $invalid.Add("line $lineNumber ($($_.Exception.Message))")
            continue
        }

        if (-not (Test-Path -LiteralPath $fullPath -PathType Leaf)) {
            $missing.Add($name)
            Write-Host ("MISSING  {0}" -f $name)
            continue
        }
        $actual = (Get-FileHash -LiteralPath $fullPath -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant()
        if ([string]::Equals($actual, $expected, [StringComparison]::OrdinalIgnoreCase)) {
            $okCount++
            Write-Host ("OK       {0}" -f $name)
        } else {
            $mismatched.Add($name)
            Write-Host ("MISMATCH {0} (expected {1}, actual {2})" -f $name, $expected, $actual)
        }
    }

    if ($seen.Count -eq 0) { $invalid.Add('manifest has no entries') }

    $requiredList = New-Object 'System.Collections.Generic.List[string]'
    foreach ($entry in $RequireAssets) {
        if ([string]::IsNullOrWhiteSpace($entry)) { continue }
        foreach ($part in $entry.Split(',')) {
            if (-not [string]::IsNullOrWhiteSpace($part)) { $requiredList.Add($part.Trim()) }
        }
    }
    foreach ($required in $requiredList) {
        $requiredFull = Resolve-AssetPath -DirFull $dirPath -RelativeName $required
        $requiredNormalized = $required.Replace('\', '/')
        $listed = $seen.ContainsKey($requiredNormalized)
        $exists = Test-Path -LiteralPath $requiredFull -PathType Leaf
        if (-not $exists -and -not $listed) {
            $missing.Add($required)
            Write-Host ("MISSING  required asset {0}" -f $required)
        }
        if (-not $listed) {
            $unlistedRequired.Add($required)
            Write-Host ("UNLISTED required asset {0} is not in the manifest" -f $required)
        }
    }

    if ($RejectExtraFiles) {
        $checksumFull = [IO.Path]::GetFullPath($checksumPath)
        $comparison = [StringComparison]::Ordinal
        if ([IO.Path]::DirectorySeparatorChar -eq '\') { $comparison = [StringComparison]::OrdinalIgnoreCase }
        $prefix = $dirPath.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
        foreach ($file in @(Get-ChildItem -LiteralPath $dirPath -File -Recurse -ErrorAction Stop)) {
            if ([string]::Equals($file.FullName, $checksumFull, $comparison)) { continue }
            $relative = $file.FullName.Substring($prefix.Length).Replace('\', '/')
            if (-not $seen.ContainsKey($relative)) {
                $extra.Add($relative)
                Write-Host ("EXTRA    {0}" -f $relative)
            }
        }
    }

    $failureCount = $missing.Count + $mismatched.Count + $invalid.Count + $unlistedRequired.Count
    if ($RejectExtraFiles) { $failureCount += $extra.Count }

    Write-Host ("Summary: {0} verified, {1} missing, {2} mismatched, {3} invalid, {4} unlisted required, {5} extra (manifest: {6})" -f $okCount, $missing.Count, $mismatched.Count, $invalid.Count, $unlistedRequired.Count, $extra.Count, $checksumPath)
    if ($failureCount -gt 0) {
        foreach ($item in $invalid) { Write-Host ("INVALID  {0}" -f $item) }
        Write-Host 'Release asset verification FAILED.' -ForegroundColor Red
        exit 1
    }
    Write-Host ("Release asset verification PASSED ({0} file(s) from {1})." -f $okCount, $checksumPath) -ForegroundColor Green
    exit 0
}
catch {
    [Console]::Error.WriteLine('ERROR: ' + $_.Exception.Message)
    exit 1
}
