#!/usr/bin/env pwsh
<#
.SYNOPSIS
  Build the mod, then run the offline verification suite (179 checks).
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

& dotnet run --project (Join-Path $root "tests/Verify/verify.csproj") -c Release
exit $LASTEXITCODE
