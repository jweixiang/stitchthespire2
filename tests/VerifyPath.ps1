#!/usr/bin/env pwsh
# Run the whole suite with a stale environment path and a valid explicit override.
param(
    [Parameter(Mandatory)]
    [string]$Sts2Dir
)

$ErrorActionPreference = "Stop"
$previousDir = $env:STS2_DIR
$missing = Join-Path $PSScriptRoot ("missing-" + [guid]::NewGuid().ToString("N"))
try {
    $env:STS2_DIR = $Sts2Dir
    $rejected = $false
    try { & (Join-Path $PSScriptRoot "../scripts/verify.ps1") -Sts2Dir $missing }
    catch [System.Management.Automation.ItemNotFoundException] { $rejected = $true }
    if (!$rejected -or $env:STS2_DIR -cne $Sts2Dir) { throw "verify.ps1 ignored an invalid -Sts2Dir or changed STS2_DIR" }

    $env:STS2_DIR = $missing
    & (Join-Path $PSScriptRoot "../scripts/verify.ps1") -Sts2Dir $Sts2Dir
    $result = $LASTEXITCODE
    if ($env:STS2_DIR -cne $missing) { throw "verify.ps1 changed the caller's STS2_DIR" }
    if ($result -ne 0) { exit $result }
    Write-Host "Verified the explicit assembly path and restored STS2_DIR."
}
finally {
    $env:STS2_DIR = $previousDir
}
