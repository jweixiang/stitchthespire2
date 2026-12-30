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
if (!$Sts2Dir) { $Sts2Dir = $env:STS2_DIR }
if ($Sts2Dir) {
    $Sts2Dir = (Resolve-Path -LiteralPath $Sts2Dir).ProviderPath
    foreach ($name in "sts2.dll", "GodotSharp.dll", "0Harmony.dll") {
        $path = Join-Path $Sts2Dir $name
        if (![IO.File]::Exists($path)) { throw "Missing game assembly: $path" }
    }
    $arguments += "-p:Sts2Dir=$Sts2Dir"
}

& dotnet @arguments
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}
