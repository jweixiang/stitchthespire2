#!/usr/bin/env pwsh
<#
.SYNOPSIS
  Build the release ZIP, write its .sha256 file and refresh the release notes.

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

# The ZIP cannot contain its own digest. Link to the release in the packaged
# copy and fill in the actual checksum in the repository after closing the ZIP.
$notesPath = Join-Path $root "docs/RELEASE-$version.md"
$notes = [System.IO.File]::ReadAllText($notesPath)
$zipName = Split-Path -Leaf $zip
$checksumPattern = '`[a-fA-F0-9]{64}  ' + [regex]::Escape($zipName) + '`'
$releaseLink = "[v$version](https://github.com/jweixiang/stitchthespire2/releases/tag/v$version)"
$packagedNotes = Join-Path $package "docs/RELEASE-$version.md"
[System.IO.File]::WriteAllText($packagedNotes, ($notes -replace $checksumPattern, $releaseLink))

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

$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
$checksum = "$hash  $zipName"
[System.IO.File]::WriteAllText("$zip.sha256", "$checksum`n")
$updatedNotes = $notes -replace $checksumPattern, ('`' + $checksum + '`')
if ($updatedNotes -cne $notes) {
    [System.IO.File]::WriteAllText($notesPath, $updatedNotes)
}

Write-Host "Wrote $zip"
Write-Host "SHA-256 $hash"
Get-ChildItem $zip | Select-Object Name, Length, LastWriteTime
