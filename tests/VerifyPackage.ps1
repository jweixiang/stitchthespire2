#!/usr/bin/env pwsh
# Exercise packaging with disposable files and a stub build.
$ErrorActionPreference = "Stop"
$work = [IO.Directory]::CreateTempSubdirectory("stitch-package-")
$root = $work.FullName
$package = Join-Path $root "scripts/package.ps1"
$zip = Join-Path $root "dist/StitchtheSpire2-1.2.3.zip"
$notes = Join-Path $root "docs/RELEASE-1.2.3.md"
$sentinel = Join-Path $root "dist/staging/keep.txt"

function Assert-OldRelease {
    if ([IO.File]::ReadAllText($zip) -cne "old zip" -or
        [IO.File]::ReadAllText("$zip.sha256") -cne "old hash" -or
        [IO.File]::ReadAllText($sentinel) -cne "unrelated file") {
        throw "Packaging changed an existing file."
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
}

try {
    foreach ($dir in "scripts", "docs", "bin/Release/net9.0", "dist/staging") {
        [void][IO.Directory]::CreateDirectory((Join-Path $root $dir))
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "../scripts/package.ps1") -Destination $package
    [IO.File]::WriteAllText((Join-Path $root "scripts/build.ps1"), "exit 0")
    [IO.File]::WriteAllText((Join-Path $root "StitchtheSpire2.json"), '{"version":"1.2.3"}')
    [IO.File]::WriteAllText($zip, "old zip")
    [IO.File]::WriteAllText("$zip.sha256", "old hash")
    [IO.File]::WriteAllText($sentinel, "unrelated file")
    foreach ($file in "bin/Release/net9.0/StitchtheSpire2.dll", "README.md", "README.zh-CN.md",
                       "LICENSE", "docs/TEST-MATRIX.md", "docs/WORKSHOP.md") {
        [IO.File]::WriteAllText((Join-Path $root $file), $file)
    }

    $line = '**SHA-256** `' + ('0' * 64) + '  StitchtheSpire2-1.2.3.zip`'
    [IO.File]::WriteAllText($notes, "$line`n$line`n")
    Assert-PackageFailure  # Missing source file.
    Assert-OldRelease
    [IO.File]::WriteAllText((Join-Path $root "docs/ARCHITECTURE.md"), "architecture")

    if ($IsWindows) {
        foreach ($locked in "$zip.sha256", $notes) {
            $lock = [IO.File]::Open($locked, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
            try { Assert-PackageFailure }
            finally { $lock.Dispose() }
            Assert-OldRelease
            if ([IO.File]::ReadAllText($notes) -cne "$line`n$line`n") { throw "Release notes changed." }
        }
    }

    [IO.File]::WriteAllText($notes, "$line`n")
    Assert-PackageFailure  # Missing second digest.
    Assert-OldRelease

    [IO.File]::WriteAllText($notes, "$line`n$line`n")
    & $package | Out-Null
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    $checksum = "$hash  StitchtheSpire2-1.2.3.zip"
    if ([IO.File]::ReadAllText("$zip.sha256") -cne "$checksum`n" -or
        [IO.File]::ReadAllText($notes) -cne ("**SHA-256** ``$checksum```n" * 2) -or
        [IO.File]::ReadAllText($sentinel) -cne "unrelated file") {
        throw "Release files do not match."
    }
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        if ($archive.Entries.Count -ne 9 -or !$archive.GetEntry("StitchtheSpire2/docs/RELEASE-1.2.3.md")) {
            throw "Unexpected archive contents."
        }
    }
    finally { $archive.Dispose() }
    Write-Host "Verified package failure, rollback and release checksums."
}
finally { $work.Delete($true) }
