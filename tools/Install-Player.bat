@echo off
title Catts Craptastic Mod Pack - Install
set "CATTS_DIR=%~dp0"
set "CATTS_BAT=%~f0"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$s = Get-Content -LiteralPath $env:CATTS_BAT -Raw; Invoke-Expression $s.Substring($s.IndexOf('#' + 'POWERSHELL'))"
exit /b
#POWERSHELL
# Catts Craptastic Mod Pack - player install.
# Copies the prebuilt mod next to this file into your game's Mods folder. Nothing else.

$ErrorActionPreference = 'Stop'
$ModName = 'CattsCraptasticModPack'
$Here = $env:CATTS_DIR.TrimEnd('\')

function Done($msg, $color) {
    Write-Host ""; Write-Host $msg -ForegroundColor $color
    Read-Host "Press Enter to close"; exit
}

function Find-7DTD {
    $candidates = New-Object System.Collections.Generic.List[string]

    # Steam install path(s) from the registry
    $steamRoots = @()
    foreach ($key in @('HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam')) {
        try {
            $k = Get-ItemProperty $key -ErrorAction Stop
            foreach ($v in @($k.SteamPath, $k.InstallPath)) { if ($v) { $steamRoots += ($v -replace '/', '\') } }
        } catch {}
    }
    $steamRoots += "${env:ProgramFiles(x86)}\Steam"

    # every Steam library listed in libraryfolders.vdf
    foreach ($root in ($steamRoots | Select-Object -Unique)) {
        $candidates.Add((Join-Path $root 'steamapps\common\7 Days To Die'))
        $vdf = Join-Path $root 'steamapps\libraryfolders.vdf'
        if (Test-Path $vdf) {
            foreach ($m in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) {
                $lib = $m.Groups[1].Value -replace '\\\\', '\'
                $candidates.Add((Join-Path $lib 'steamapps\common\7 Days To Die'))
            }
        }
    }

    foreach ($c in ($candidates | Select-Object -Unique)) {
        if (Test-Path (Join-Path $c 'Data\Config\quests.xml')) { return (Resolve-Path $c).Path }
    }

    # not found: ask
    Add-Type -AssemblyName System.Windows.Forms
    $dlg = New-Object System.Windows.Forms.FolderBrowserDialog
    $dlg.Description = "Couldn't find 7 Days to Die automatically. Select the game folder (the one containing 7DaysToDie.exe)."
    while ($dlg.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) {
        if (Test-Path (Join-Path $dlg.SelectedPath 'Data\Config\quests.xml')) { return $dlg.SelectedPath }
        [System.Windows.Forms.MessageBox]::Show("That isn't the 7 Days to Die folder (no Data\Config inside). Try again.") | Out-Null
    }
    return $null
}

function Test-Writable($dir) {
    try {
        New-Item -ItemType Directory -Force -Path $dir -ErrorAction Stop | Out-Null
        $t = Join-Path $dir ".catts_write_test"
        Set-Content -Path $t -Value "x" -ErrorAction Stop
        Remove-Item $t -Force -ErrorAction Stop
        return $true
    } catch { return $false }
}

try {
    $src = Join-Path $Here $ModName
    if (-not (Test-Path (Join-Path $src "$ModName.dll"))) {
        Done "The $ModName folder isn't next to this Install.bat. Unzip the whole zip first, then run Install.bat from inside it." Red
    }

    Write-Host "Finding 7 Days to Die..." -ForegroundColor Cyan
    $game = Find-7DTD
    if (-not $game) { Done "No game folder selected - nothing installed." Red }
    Write-Host "    $game"

    while (Get-Process -Name '7DaysToDie*' -ErrorAction SilentlyContinue) {
        Write-Host "7 Days to Die is running. Close the game, then press Enter." -ForegroundColor Yellow
        Read-Host | Out-Null
    }

    $mods = Join-Path $game 'Mods'
    if (-not (Test-Writable $mods)) {
        $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
        if ($isAdmin) { Done "Windows won't allow writing to $mods." Red }
        Write-Host "The game folder needs admin rights - click Yes on the Windows prompt." -ForegroundColor Yellow
        Start-Process -FilePath $env:CATTS_BAT -Verb RunAs
        exit
    }

    $dest = Join-Path $mods $ModName
    if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
    Copy-Item $src $dest -Recurse
    Done "Installed! Start 7 Days to Die from Steam with EAC unticked, then join the server." Green
}
catch {
    Done ("FAILED: " + $_.Exception.Message) Red
}
