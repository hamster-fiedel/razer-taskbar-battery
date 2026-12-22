#Requires -Version 5.1
<#
.SYNOPSIS
    Installs Razer Taskbar Battery for the current user. No admin rights needed.

.DESCRIPTION
    From a release ZIP (contains an "app" folder): copies the ready-made program.
    From the source code: builds it first, which needs the .NET 11 SDK.

    Installs to %LOCALAPPDATA%\Programs\RazerTaskbarBattery, creates a Start Menu shortcut
    (unless -NoShortcut), starts at sign-in (unless -NoAutoStart) and launches the widget
    (unless -NoLaunch). Replaces the earlier "NagaBattery" version if present.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\Install.ps1
#>
[CmdletBinding()]
param(
    [switch]$NoShortcut,
    [switch]$NoAutoStart,
    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'
$InstallDir = Join-Path $env:LOCALAPPDATA 'Programs\RazerTaskbarBattery'
$DataDir    = Join-Path $env:LOCALAPPDATA 'RazerTaskbarBattery'
$Programs   = [Environment]::GetFolderPath('Programs')
$Shortcut   = Join-Path $Programs 'Razer Taskbar Battery.lnk'
$RunKey     = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$WidgetExe  = Join-Path $InstallDir 'RazerTaskbarBattery.Widget.exe'

function Write-Step($text) { Write-Host "==> $text" -ForegroundColor Cyan }

# Windows refuses to delete a folder that is the current folder of an open console, but not the files in it.
function Clear-Folder($path) {
    Get-ChildItem -LiteralPath $path -Force | Remove-Item -Recurse -Force
}

$prebuilt = Join-Path $PSScriptRoot 'app'
$staging = $null
try {
    if (Test-Path (Join-Path $prebuilt 'RazerTaskbarBattery.Widget.exe')) {
        $files = $prebuilt
    }
    else {
        Write-Step 'Building from source (needs the .NET 11 SDK)'
        if (-not (Get-Command dotnet -ErrorAction SilentlyContinue) -or -not (& dotnet --list-sdks | Where-Object { $_ -match '^11\.' })) {
            throw 'No .NET 11 SDK found. Install it from https://dotnet.microsoft.com/download, or use the ready-made release ZIP.'
        }
        $staging = Join-Path ([IO.Path]::GetTempPath()) ('RazerTaskbarBattery-' + [guid]::NewGuid().ToString('N'))
        & dotnet publish (Join-Path $PSScriptRoot 'src\RazerTaskbarBattery.Widget\RazerTaskbarBattery.Widget.csproj') -c Release -r win-x64 --self-contained false -o $staging
        if ($LASTEXITCODE -ne 0) { throw 'Building the widget failed.' }
        $files = $staging
    }

    Get-Process -Name 'RazerTaskbarBattery.Widget', 'RazerTaskbarBattery.Monitor', 'NagaBattery.Widget', 'NagaBattery.Monitor' -ErrorAction SilentlyContinue |
        Stop-Process -Force
    Start-Sleep -Milliseconds 500

    Write-Step "Installing to $InstallDir"
    if (Test-Path $InstallDir) { Clear-Folder $InstallDir }
    New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
    Copy-Item -Path (Join-Path $files '*') -Destination $InstallDir -Recurse -Force
    # A downloaded ZIP marks its files as "from the internet"; this script was already allowed to run.
    Get-ChildItem $InstallDir -Recurse -File | Unblock-File
}
finally {
    if ($staging -and (Test-Path $staging)) { Remove-Item $staging -Recurse -Force -ErrorAction SilentlyContinue }
}

# Replace the earlier version of this app, keeping its settings.
$oldInstall = Join-Path $env:LOCALAPPDATA 'Programs\NagaBattery'
$oldData    = Join-Path $env:LOCALAPPDATA 'NagaBattery'
if ((Test-Path $oldInstall) -or (Test-Path $oldData)) {
    Write-Step 'Removing the earlier NagaBattery version (settings are kept)'
    Remove-ItemProperty -Path $RunKey -Name 'NagaBatteryWidget' -ErrorAction SilentlyContinue
    $oldSettings = Join-Path $oldData 'settings.json'
    if ((Test-Path $oldSettings) -and -not (Test-Path (Join-Path $DataDir 'settings.json'))) {
        New-Item -ItemType Directory -Force -Path $DataDir | Out-Null
        Copy-Item $oldSettings $DataDir
    }
    foreach ($path in $oldInstall, $oldData, (Join-Path $Programs 'Naga Battery')) {
        if (-not (Test-Path $path)) { continue }
        try { Clear-Folder $path; Remove-Item $path -Force }
        catch { Write-Warning "Could not remove $path completely, you can delete it later: $($_.Exception.Message)" }
    }
}

# Earlier versions created a Start Menu folder with several entries.
$oldMenu = Join-Path $Programs 'Razer Taskbar Battery'
if (Test-Path $oldMenu) { Remove-Item $oldMenu -Recurse -Force }

if (-not $NoShortcut) {
    Write-Step 'Creating the Start Menu shortcut'
    $lnk = (New-Object -ComObject WScript.Shell).CreateShortcut($Shortcut)
    $lnk.TargetPath = $WidgetExe
    $lnk.WorkingDirectory = $InstallDir
    $lnk.Save()
}

if (-not $NoAutoStart) {
    Write-Step 'Enabling start at sign-in'
    New-ItemProperty -Path $RunKey -Name 'RazerTaskbarBattery' -Value "`"$WidgetExe`"" -PropertyType String -Force | Out-Null
}

if (-not $NoLaunch) {
    Write-Step 'Starting the widget'
    # Through WMI, so the widget is not a child of this shell: a host that runs its children in a job
    # object (some IDEs and terminal hosts) would otherwise kill the widget when it closes.
    $result = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
        CommandLine      = "`"$WidgetExe`""
        CurrentDirectory = $InstallDir
    }
    if ($result.ReturnValue -ne 0) { Start-Process -FilePath $WidgetExe -WorkingDirectory $InstallDir }
}

Write-Host "`nInstalled to $InstallDir" -ForegroundColor Green
Write-Host "Settings and log: $DataDir"
