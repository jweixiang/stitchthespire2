#!/usr/bin/env pwsh
# Exercise packaging with disposable files and a stub build.
$ErrorActionPreference = "Stop"
$work = [IO.Directory]::CreateTempSubdirectory("stitch-package-")
$root = $work.FullName
$package = Join-Path $root "scripts/package.ps1"
$originals = @{
    "dist/staging/keep.txt" = "unrelated file"
    "dist/StitchtheSpire2-1.1.1.zip" = "original zip"
    "dist/StitchtheSpire2-1.1.1.zip.sha256" = "original hash"
    "docs/releases/RELEASE-1.1.1.md" = "original notes"
}

function Assert-Originals {
    foreach ($file in $originals.Keys) {
        if ([IO.File]::ReadAllText((Join-Path $root $file)) -cne $originals[$file]) {
            throw "Packaging changed $file."
        }
    }
    if (Get-ChildItem -LiteralPath $root -Recurse -File | Where-Object Name -Match '\.(tmp|bak)$') {
        throw "Packaging left temporary files."
    }
}

function Assert-PackageFailure {
    $failed = $false
    try { & $package | Out-Null }
    catch { $failed = $true }
    if (!$failed) { throw "Packaging unexpectedly succeeded." }
    Assert-Originals
    if ([IO.File]::ReadAllText($zip) -cne "old zip" -or
        [IO.File]::ReadAllText("$zip.sha256") -cne "old hash") {
        throw "Packaging changed an existing file."
    }
}

function Test-Release([string]$modVersion, [string]$releaseVersion) {
    $zipName = "StitchtheSpire2-$releaseVersion.zip"
    $zip = Join-Path $root "dist/$zipName"
    $release = "docs/releases/RELEASE-$releaseVersion.md"
    $notes = Join-Path $root $release
    $manifest = '{"version":"' + $modVersion + '"}'
    [IO.File]::WriteAllText((Join-Path $root "StitchtheSpire2.json"), $manifest)
    [IO.File]::WriteAllText($zip, "old zip")
    [IO.File]::WriteAllText("$zip.sha256", "old hash")
    $line = '**SHA-256** `' + ('0' * 64) + "  $zipName``"
    [IO.File]::WriteAllText($notes, "$line`n$line`n")
    $architecture = Join-Path $root "docs/ARCHITECTURE.md"
    if (![IO.File]::Exists($architecture)) {
        Assert-PackageFailure  # Missing source file.
        [IO.File]::WriteAllText($architecture, "architecture")
    }

    if ($IsWindows) {
        foreach ($locked in "$zip.sha256", $notes) {
            $lock = [IO.File]::Open($locked, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
            try { Assert-PackageFailure }
            finally { $lock.Dispose() }
            if ([IO.File]::ReadAllText($notes) -cne "$line`n$line`n") { throw "Release notes changed." }
        }
    }

    [IO.File]::WriteAllText($notes, "$line`n")
    Assert-PackageFailure  # Missing second digest.

    [IO.File]::WriteAllText($notes, "$line`n$line`n")
    & $package | Out-Null
    Assert-Originals
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    $checksum = "$hash  $zipName"
    if ([IO.File]::ReadAllText("$zip.sha256") -cne "$checksum`n" -or
        [IO.File]::ReadAllText($notes) -cne ("**SHA-256** ``$checksum```n" * 2)) {
        throw "Release files do not match."
    }
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $link = "[v$releaseVersion](https://github.com/jweixiang/stitchthespire2/releases/tag/v$releaseVersion)"
        $expected = @{
            "StitchtheSpire2.dll" = "bin/Release/net9.0/StitchtheSpire2.dll"
            "StitchtheSpire2.json" = $manifest
            "docs/ARCHITECTURE.md" = "architecture"
            $release = "**SHA-256** $link`n" * 2
        }
        foreach ($file in $commonFiles) { $expected[$file] = $file }
        if ($archive.Entries.Count -ne $expected.Count) { throw "Unexpected archive contents." }
        foreach ($file in $expected.Keys) {
            $entry = $archive.GetEntry("StitchtheSpire2/$file")
            if (!$entry) { throw "Missing $file in $zipName." }
            $reader = [IO.StreamReader]::new($entry.Open())
            try {
                if ($reader.ReadToEnd() -cne $expected[$file]) { throw "Invalid $file in $zipName." }
            }
            finally { $reader.Dispose() }
        }
    }
    finally { $archive.Dispose() }
    Write-Host "Verified $zipName, rollback and release checksums."
}

try {
    foreach ($dir in "scripts", "docs/releases", "bin/Release/net9.0", "dist/staging") {
        [void][IO.Directory]::CreateDirectory((Join-Path $root $dir))
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "../scripts/package.ps1") -Destination $package
    [IO.File]::WriteAllText((Join-Path $root "scripts/build.ps1"), "exit 0")
    foreach ($file in $originals.Keys) {
        [IO.File]::WriteAllText((Join-Path $root $file), $originals[$file])
    }
    $commonFiles = "README.md", "README.zh-CN.md", "LICENSE", "docs/TEST-MATRIX.md", "docs/WORKSHOP.md"
    foreach ($file in $commonFiles + "bin/Release/net9.0/StitchtheSpire2.dll") {
        [IO.File]::WriteAllText((Join-Path $root $file), $file)
    }
    Test-Release "1.1.1" "1.1.1-r1"
    Test-Release "1.2.3" "1.2.3"
}
finally { $work.Delete($true) }
