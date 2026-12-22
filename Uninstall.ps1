#Requires -Version 5.1
<#
.SYNOPSIS
    Removes Razer Taskbar Battery: program, Start Menu shortcut, start at sign-in, settings and log.
    Drivers, firmware and Synapse are not touched.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\Uninstall.ps1
#>
[CmdletBinding()]
param([switch]$KeepSettings)

$ErrorActionPreference = 'Stop'
Get-Process -Name 'RazerTaskbarBattery.Widget', 'RazerTaskbarBattery.Monitor' -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'RazerTaskbarBattery' -ErrorAction SilentlyContinue

Remove-Item (Join-Path ([Environment]::GetFolderPath('Programs')) 'Razer Taskbar Battery.lnk') -Force -ErrorAction SilentlyContinue

$paths = @(
    (Join-Path ([Environment]::GetFolderPath('Programs')) 'Razer Taskbar Battery'),
    (Join-Path $env:LOCALAPPDATA 'Programs\RazerTaskbarBattery')
)
if (-not $KeepSettings) { $paths += Join-Path $env:LOCALAPPDATA 'RazerTaskbarBattery' }
foreach ($path in $paths) {
    if (-not (Test-Path $path)) { continue }
    try {
        # Files first: Windows refuses to delete a folder that is the current folder of an open console.
        Get-ChildItem -LiteralPath $path -Force | Remove-Item -Recurse -Force
        Remove-Item $path -Force
        Write-Host "Removed $path"
    }
    catch { Write-Warning "Could not remove $path completely, you can delete it later: $($_.Exception.Message)" }
}
Write-Host 'Uninstalled.' -ForegroundColor Green
