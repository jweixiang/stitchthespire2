#!/usr/bin/env pwsh
<#
.SYNOPSIS
  Build the release and write dist/StitchtheSpire2-<version>.zip.

.DESCRIPTION
  The zip has the layout the game expects:
    StitchtheSpire2/
      StitchtheSpire2.dll
      StitchtheSpire2.json
      README.md
      README.zh-CN.md
      LICENSE
      docs/...
#>
param(
    [string]$Sts2Dir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

& (Join-Path $PSScriptRoot "build.ps1") -Configuration Release -Sts2Dir $Sts2Dir
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$manifest = Get-Content (Join-Path $root "StitchtheSpire2.json") -Raw | ConvertFrom-Json
$version = $manifest.version
$dist = Join-Path $root "dist"
$stage = Join-Path $dist "staging"
$package = Join-Path $stage "StitchtheSpire2"
$zip = Join-Path $dist "StitchtheSpire2-$version.zip"

if (Test-Path $stage) {
    Remove-Item $stage -Recurse -Force
}
New-Item -ItemType Directory -Path (Join-Path $package "docs") -Force | Out-Null

Copy-Item (Join-Path $root "bin/Release/net9.0/StitchtheSpire2.dll") $package
Copy-Item (Join-Path $root "StitchtheSpire2.json") $package
Copy-Item (Join-Path $root "README.md") $package
Copy-Item (Join-Path $root "README.zh-CN.md") $package
Copy-Item (Join-Path $root "LICENSE") $package
Copy-Item (Join-Path $root "docs/TEST-MATRIX.md") (Join-Path $package "docs")
Copy-Item (Join-Path $root "docs/WORKSHOP.md") (Join-Path $package "docs")
Copy-Item (Join-Path $root "docs/ARCHITECTURE.md") (Join-Path $package "docs")

if (Test-Path $zip) {
    Remove-Item $zip -Force
}

# Compress-Archive on Windows PowerShell writes backslash entry names. Build
# the archive by hand so every path uses the zip-standard "/" separator.
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$stream = [System.IO.File]::Open($zip, [System.IO.FileMode]::Create)
$archive = New-Object System.IO.Compression.ZipArchive($stream, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    $base = (Resolve-Path $stage).Path
    Get-ChildItem $stage -Recurse -File | ForEach-Object {
        $relative = $_.FullName.Substring($base.Length + 1).Replace('\', '/')
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $archive, $_.FullName, $relative, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
}
finally {
    $archive.Dispose()
    $stream.Dispose()
}

Remove-Item $stage -Recurse -Force

Write-Host "Wrote $zip"
Get-ChildItem $zip | Select-Object Name, Length, LastWriteTime
