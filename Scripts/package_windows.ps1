#!/usr/bin/env pwsh
#Requires -Version 7
# Package one executable for Intel and AMD x64 PCs. No separate runtime is needed.
param(
    [ValidateSet("win-x64")]
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$rootDir = Split-Path -Parent $PSScriptRoot
$zipName = "UsageKun-Windows-x64.zip"
$zipPath = Join-Path $rootDir $zipName
$stage = Join-Path ([IO.Path]::GetTempPath()) ("usage-kun-" + [guid]::NewGuid())
$publishDir = Join-Path $stage "publish"

# Resolve the repository's pinned SDK even when invoked from another folder.
Push-Location -LiteralPath $rootDir
try {
    dotnet run --project Windows/tests/UsageKun.Core.Check -c Release
    if ($LASTEXITCODE -ne 0) { throw "UsageKun.Core.Check failed." }

    dotnet publish Windows/src/UsageKun.App -c Release -r $Runtime `
        --self-contained true -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false `
        -p:DebugType=none -o $publishDir
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

    $exe = Join-Path $publishDir "UsageKun.exe"
    if (!(Test-Path -LiteralPath $exe -PathType Leaf) -or
        @(Get-ChildItem -LiteralPath $publishDir -Force).Count -ne 1) {
        throw "Expected a single UsageKun.exe with all native dependencies bundled."
    }
    $config = Get-Content "Windows/src/UsageKun.App/bin/Release/net10.0-windows/$Runtime/UsageKun.runtimeconfig.json" -Raw | ConvertFrom-Json
    $included = $config.runtimeOptions.includedFrameworks
    foreach ($name in "Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App") {
        if (!($included | Where-Object { $_.name -eq $name -and $_.version -like "10.*" })) {
            throw "Missing bundled framework: $name"
        }
    }
    if ($IsWindows) {
        # Invalid arguments exit before config, provider or tray initialization.
        $smoke = Start-Process -FilePath $exe -ArgumentList "--invalid-package-check" -PassThru
        if (!$smoke.WaitForExit(30000) -or $smoke.ExitCode -ne 2) {
            throw "Packaged Windows app did not reach its argument check."
        }
    }

    $archive = Join-Path $stage $zipName
    Compress-Archive -LiteralPath $exe -DestinationPath $archive
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    Move-Item -LiteralPath $archive -Destination $zipPath -Force
    "$hash  $zipName" | Set-Content -Encoding ascii -LiteralPath "$zipPath.sha256"
    Write-Host "Built $zipPath"
}
finally {
    Pop-Location
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
