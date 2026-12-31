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

$modVersion = (Get-Content -LiteralPath (Join-Path $root "StitchtheSpire2.json") -Raw | ConvertFrom-Json).version
$version = if ($modVersion -eq "1.1.1") { "1.1.1-r1" } else { $modVersion }
$dist = Join-Path $root "dist"
$zipName = "StitchtheSpire2-$version.zip"
$zip = Join-Path $dist $zipName
$release = "docs/releases/RELEASE-$version.md"
$notesPath = Join-Path $root $release
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$notes = [IO.File]::ReadAllText($notesPath, $utf8)

# The ZIP cannot contain its own digest. Both language sections link to the release.
$pattern = [regex]::new('(?m)(?<=^\*\*SHA-256\*\* )`[a-fA-F0-9]{64}  ' + [regex]::Escape($zipName) + '`(?=\r?$)')
if ($pattern.Matches($notes).Count -ne 2) {
    throw "Expected two SHA-256 lines for $zipName in $release."
}
$link = "[v$version](https://github.com/jweixiang/stitchthespire2/releases/tag/v$version)"
$files = @(
    "StitchtheSpire2.dll", "StitchtheSpire2.json", "README.md", "README.zh-CN.md", "LICENSE",
    "docs/TEST-MATRIX.md", "docs/WORKSHOP.md", "docs/ARCHITECTURE.md"
)

# Prepare each output beside its destination. Track only files we created.
$pending = [ordered]@{}
function New-PackageStream([string]$target) {
    $temp = "$target.$([guid]::NewGuid().ToString('N')).tmp"
    $stream = [IO.File]::Open($temp, [IO.FileMode]::CreateNew)
    $pending[$target] = $temp
    return $stream
}

function Write-PackageText([IO.Stream]$stream, [string]$text) {
    try {
        $bytes = $utf8.GetBytes($text)
        $stream.Write($bytes, 0, $bytes.Length)
    }
    finally { $stream.Dispose() }
}

[void][IO.Directory]::CreateDirectory($dist)
try {
    $stream = New-PackageStream $zip
    try {
        $archive = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($file in $files) {
                $source = if ($file.EndsWith(".dll")) { "bin/Release/net9.0/$file" } else { $file }
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                    $archive, (Join-Path $root $source), "StitchtheSpire2/$file")
            }
            $entry = $archive.CreateEntry("StitchtheSpire2/$release")
            Write-PackageText ($entry.Open()) ($pattern.Replace($notes, $link))
        }
        finally { $archive.Dispose() }
    }
    finally { $stream.Dispose() }

    $hash = (Get-FileHash -LiteralPath $pending[$zip] -Algorithm SHA256).Hash.ToLowerInvariant()
    $checksum = "$hash  $zipName"
    Write-PackageText (New-PackageStream "$zip.sha256") "$checksum`n"
    $updatedNotes = $pattern.Replace($notes, ('`' + $checksum + '`'))
    if ($updatedNotes -cne $notes) {
        Write-PackageText (New-PackageStream $notesPath) $updatedNotes
    }

    # Keep the previous files until all replacements have succeeded.
    $published = @{}
    $complete = $false
    try {
        foreach ($target in $pending.Keys) {
            $temp = $pending[$target]
            if ([IO.File]::Exists($target)) {
                [IO.File]::Replace($temp, $target, "$temp.bak")
                $published[$target] = "$temp.bak"
            }
            else {
                [IO.File]::Move($temp, $target)
                $published[$target] = $null
            }
        }
        $complete = $true
    }
    finally {
        foreach ($target in $published.Keys) {
            $backup = $published[$target]
            try {
                if ($complete) {
                    if ($backup) { [IO.File]::Delete($backup) }
                }
                elseif ($backup) { [IO.File]::Move($backup, $target, $true) }
                else { [IO.File]::Delete($target) }
            }
            catch { Write-Warning "Check $target and its backup '$backup'. $_" }
        }
    }
}
finally {
    foreach ($temp in $pending.Values) { [IO.File]::Delete($temp) }
}

Write-Host "Wrote $zip"
Write-Host "SHA-256 $hash"
Get-Item -LiteralPath $zip | Select-Object Name, Length, LastWriteTime
