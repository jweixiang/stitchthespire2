#!/usr/bin/env pwsh
<#
.SYNOPSIS
  Build the mod, then run the offline verification suite.
#>
param(
    [string]$Sts2Dir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

$previousDir = $env:STS2_DIR
try {
    $runArgs = @("run", "--project", (Join-Path $root "tests/Verify/verify.csproj"), "-c", "Release")
    if (!$Sts2Dir) { $Sts2Dir = $previousDir }
    if ($Sts2Dir) {
        # Resolve once. MSBuild and the runtime resolver can have different working directories.
        $Sts2Dir = (Resolve-Path -LiteralPath $Sts2Dir).ProviderPath
        $env:STS2_DIR = $Sts2Dir
        $runArgs += "--property:Sts2Dir=$Sts2Dir"
    }
    & (Join-Path $PSScriptRoot "build.ps1") -Configuration Release -Sts2Dir $Sts2Dir
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }

    & dotnet @runArgs
    exit $LASTEXITCODE
}
finally {
    $env:STS2_DIR = $previousDir
}
