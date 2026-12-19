<#
.SYNOPSIS
Generates a standard SHA256SUMS.txt manifest for staged release assets.

.DESCRIPTION
Hashes every matching top-level file in -Directory (default: artifacts/release) and writes
lowercase SHA-256 hex, two spaces and the file name, sorted by ordinal file name.
The output is UTF-8 without BOM with LF line endings. The output file itself and common
temporary files are excluded automatically. Relative paths resolve from the repository root.

.PARAMETER Directory
Directory containing staged release assets. Defaults to artifacts/release.

.PARAMETER Include
File-name wildcard patterns to include. Defaults to all files.

.PARAMETER Output
Manifest path. Defaults to <Directory>/SHA256SUMS.txt.

.PARAMETER Exclude
File-name wildcard patterns to skip. Defaults to SHA256SUMS.txt and common temporary files.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/generate-release-checksums.ps1 -Directory artifacts/release

.OUTPUTS
Exit code 0 on success, 1 on any error.
#>
[CmdletBinding()]
param(
    [string]$Directory = 'artifacts/release',
    [string[]]$Include = @('*'),
    [string]$Output = '',
    [string[]]$Exclude = @('SHA256SUMS.txt', '*.tmp', '*.part', '*.partial', '*.bak', '~*')
)

$ErrorActionPreference = 'Stop'

try {
    $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
    $repoRoot = Split-Path -Parent $scriptDir

    if ([string]::IsNullOrWhiteSpace($Directory)) { throw 'Directory must not be empty.' }
    if (-not [IO.Path]::IsPathRooted($Directory)) { $Directory = Join-Path $repoRoot $Directory }
    $dirPath = [IO.Path]::GetFullPath($Directory)
    if (-not (Test-Path -LiteralPath $dirPath -PathType Container)) {
        throw "Release directory not found: $dirPath"
    }

    if ([string]::IsNullOrWhiteSpace($Output)) {
        $outputPath = Join-Path $dirPath 'SHA256SUMS.txt'
    } else {
        if (-not [IO.Path]::IsPathRooted($Output)) { $Output = Join-Path $repoRoot $Output }
        $outputPath = [IO.Path]::GetFullPath($Output)
    }

    $outputParent = Split-Path -Parent $outputPath
    if (-not [string]::IsNullOrWhiteSpace($outputParent) -and -not (Test-Path -LiteralPath $outputParent -PathType Container)) {
        New-Item -ItemType Directory -Path $outputParent -Force | Out-Null
    }

    $includePatterns = @()
    foreach ($entry in $Include) {
        if ([string]::IsNullOrWhiteSpace($entry)) { continue }
        foreach ($part in $entry.Split(',')) {
            if (-not [string]::IsNullOrWhiteSpace($part)) { $includePatterns += $part.Trim() }
        }
    }
    if ($includePatterns.Count -eq 0) { throw 'Include must contain at least one pattern.' }

    $excludePatterns = @()
    foreach ($entry in $Exclude) {
        if ([string]::IsNullOrWhiteSpace($entry)) { continue }
        foreach ($part in $entry.Split(',')) {
            if (-not [string]::IsNullOrWhiteSpace($part)) { $excludePatterns += $part.Trim() }
        }
    }

    $names = New-Object 'System.Collections.Generic.List[string]'
    $files = @(Get-ChildItem -LiteralPath $dirPath -File -ErrorAction Stop)
    foreach ($file in $files) {
        if ([string]::Equals($file.FullName, $outputPath, [StringComparison]::OrdinalIgnoreCase)) { continue }
        $name = $file.Name
        $excluded = $false
        foreach ($pattern in $excludePatterns) {
            if ($name -like $pattern) { $excluded = $true; break }
        }
        if ($excluded) { continue }
        $included = $false
        foreach ($pattern in $includePatterns) {
            if ($name -like $pattern) { $included = $true; break }
        }
        if (-not $included) { continue }
        if ($name.Contains("`n") -or $name.Contains("`r")) { throw "Unsupported newline in file name: $name" }
        $names.Add($name)
    }

    if ($names.Count -eq 0) { throw "No files matched in $dirPath." }
    $names.Sort([StringComparer]::Ordinal)

    $lines = New-Object 'System.Collections.Generic.List[string]'
    foreach ($name in $names) {
        $path = Join-Path $dirPath $name
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant()
        $lines.Add(('{0}  {1}' -f $hash, $name))
    }

    $content = [string]::Join("`n", $lines) + "`n"
    [IO.File]::WriteAllText($outputPath, $content, (New-Object System.Text.UTF8Encoding($false)))

    Write-Host ("Wrote {0} ({1} files, SHA-256, UTF-8 without BOM, LF)." -f $outputPath, $names.Count)
    exit 0
}
catch {
    [Console]::Error.WriteLine('ERROR: ' + $_.Exception.Message)
    exit 1
}
