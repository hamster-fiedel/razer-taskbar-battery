#Requires -Version 5.1
<#
.SYNOPSIS
    Builds the ready-made release ZIP (includes the .NET runtime, so users need nothing else).
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\build-release.ps1 -Version 1.0.0
#>
param([Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)

$ErrorActionPreference = 'Stop'
$dist = Join-Path $PSScriptRoot 'dist'
$root = Join-Path $dist 'RazerTaskbarBattery'
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }

& dotnet publish (Join-Path $PSScriptRoot 'src\RazerTaskbarBattery.Widget\RazerTaskbarBattery.Widget.csproj') -c Release -r win-x64 --self-contained true `
    -p:Version=$Version -p:DebugType=none -o (Join-Path $root 'app')
if ($LASTEXITCODE -ne 0) { throw 'Publishing the widget failed.' }
foreach ($file in 'Install.ps1', 'Uninstall.ps1', 'README.md', 'LICENSE') { Copy-Item (Join-Path $PSScriptRoot $file) $root }

$zip = Join-Path $dist "RazerTaskbarBattery-$Version-win-x64.zip"
Compress-Archive -Path $root -DestinationPath $zip
Write-Host "Created $zip" -ForegroundColor Green
