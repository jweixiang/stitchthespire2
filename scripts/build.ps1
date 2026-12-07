#!/usr/bin/env pwsh
<#
.SYNOPSIS
  Build the mod against the Slay the Spire 2 managed assemblies.

.EXAMPLE
  ./scripts/build.ps1
  ./scripts/build.ps1 -Sts2Dir "D:\Steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64"
#>
param(
    [string]$Configuration = "Release",
    [string]$Sts2Dir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

$arguments = @("build", (Join-Path $root "StitchtheSpire2.csproj"), "-c", $Configuration)
if ($Sts2Dir) {
    $arguments += "-p:Sts2Dir=$Sts2Dir"
}

& dotnet @arguments
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}
