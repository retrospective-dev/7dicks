@echo off
title Catts Craptastic Mod Pack - Build
set "CATTS_DIR=%~dp0"
set "CATTS_BAT=%~f0"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$s = Get-Content -LiteralPath $env:CATTS_BAT -Raw; Invoke-Expression $s.Substring($s.IndexOf('#' + 'POWERSHELL'))"
exit /b
#POWERSHELL
# Catts Craptastic Mod Pack - BUILD (server admin only).
# Builds the mod against your game, installs it, and makes CattsCraptasticModPack-Players.zip:
# the prebuilt mod + a copy-only Install.bat for players. Players never need Python or .NET.
#
#  1. finds 7 Days to Die through Steam (or asks)
#  2. downloads and installs Python 3 and the .NET 8 SDK if they're missing
#  3. generates the mod XML from your game files and builds the DLL
#  4. installs the mod into the game's Mods folder (keeps your Settings.xml / models.xml)

$ErrorActionPreference = 'Stop'
$ModName = 'CattsCraptasticModPack'
$Repo = $env:CATTS_DIR.TrimEnd('\')

function Step($t) { Write-Host ""; Write-Host "==> $t" -ForegroundColor Cyan }
function Ok($t)   { Write-Host "    $t" -ForegroundColor Green }
function Warn($t) { Write-Host "    $t" -ForegroundColor Yellow }
function Fail($t) {
    Write-Host ""; Write-Host "FAILED: $t" -ForegroundColor Red
    Write-Host "Send this window's text to whoever is helping you."
    Read-Host "Press Enter to close"; exit 1
}

function Refresh-Path {
    $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' +
                [Environment]::GetEnvironmentVariable('Path', 'User')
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

# ---------------------------------------------------------------- game
Step "Finding 7 Days to Die"
$Game = Find-7DTD
if (-not $Game) { Fail "7 Days to Die folder not selected." }
Ok $Game

# ---------------------------------------------------------------- admin if needed
# Program Files is write-protected: if we can't write to the game's Mods folder,
# re-run this installer with an admin prompt (only then).
function Test-Writable($dir) {
    try {
        New-Item -ItemType Directory -Force -Path $dir -ErrorAction Stop | Out-Null
        $t = Join-Path $dir ".catts_write_test"
        Set-Content -Path $t -Value "x" -ErrorAction Stop
        Remove-Item $t -Force -ErrorAction Stop
        return $true
    } catch { return $false }
}
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not (Test-Writable (Join-Path $Game 'Mods'))) {
    if ($isAdmin) { Fail "Can't write to $Game\Mods even as admin. Is the game running? Close it and try again." }
    Warn "The game folder needs admin rights - Windows will ask for permission."
    Start-Process -FilePath $env:CATTS_BAT -Verb RunAs
    exit
}

# ---------------------------------------------------------------- python
function Get-Python {
    foreach ($c in @('py', 'python', 'python3')) {
        $cmd = Get-Command $c -ErrorAction SilentlyContinue
        if (-not $cmd -or $cmd.Source -like '*WindowsApps*') { continue }  # skip the Store stub
        try { $v = & $c --version 2>&1; if ($v -match 'Python 3') { return $c } } catch {}
    }
    foreach ($p in Get-ChildItem "$env:LOCALAPPDATA\Programs\Python\Python3*\python.exe" -ErrorAction SilentlyContinue) {
        return $p.FullName
    }
    return $null
}

[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
$Downloads = Join-Path $env:TEMP 'catts_deps'

function Try-Winget($id) {
    if (-not (Get-Command winget -ErrorAction SilentlyContinue)) { return }
    try {
        winget install -e --id $id --source winget --accept-package-agreements --accept-source-agreements --silent
    } catch {}
    Refresh-Path
}

function Download($url, $file) {
    New-Item -ItemType Directory -Force -Path $Downloads | Out-Null
    $out = Join-Path $Downloads $file
    Write-Host "    downloading $url"
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest -Uri $url -OutFile $out -UseBasicParsing
    return $out
}

function Install-Python {
    Warn "Python 3 not found - installing it (one time)..."
    Try-Winget 'Python.Python.3.12'
    if (Get-Python) { return }
    $exe = Download 'https://www.python.org/ftp/python/3.12.8/python-3.12.8-amd64.exe' 'python-installer.exe'
    # per-user install, no admin needed
    Start-Process $exe -ArgumentList '/quiet InstallAllUsers=0 PrependPath=1 Include_launcher=1 Include_test=0' -Wait
    Refresh-Path
}

function Install-Dotnet {
    Warn ".NET 8 SDK not found - installing it (one time)..."
    Try-Winget 'Microsoft.DotNet.SDK.8'
    if (Has-DotnetSdk) { return }
    $script = Download 'https://dot.net/v1/dotnet-install.ps1' 'dotnet-install.ps1'
    $dir = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
    & powershell -NoProfile -ExecutionPolicy Bypass -File $script -Channel 8.0 -InstallDir $dir
    $env:Path = "$dir;$env:Path"
    $env:DOTNET_ROOT = $dir
}

function Has-DotnetSdk {
    foreach ($d in @("$env:ProgramFiles\dotnet", (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'))) {
        if ((Test-Path "$d\dotnet.exe") -and ($env:Path -notlike "*$d*")) { $env:Path = "$d;$env:Path" }
    }
    try { return [bool]((& dotnet --list-sdks 2>$null) -match '^\d') } catch { return $false }
}

Step "Checking Python"
$Py = Get-Python
if (-not $Py) { Install-Python; $Py = Get-Python }
if (-not $Py) { Fail "Python still not found after installing. Restart your PC and run this again." }
Ok "using $Py"

Step "Checking .NET SDK"
if (-not (Has-DotnetSdk)) { Install-Dotnet }
if (-not (Has-DotnetSdk)) { Fail ".NET SDK still not found after installing. Restart your PC and run this again." }
Ok "found"

# ---------------------------------------------------------------- build
Step "Generating mod files from your game"
Push-Location $Repo
& $Py "tools/generate.py" --game $Game
if ($LASTEXITCODE -ne 0) { Pop-Location; Fail "generate.py failed (see above)." }

Step "Building the DLL"
& dotnet build Source -c Release -nologo -v q "-p:GamePath=$Game"
if ($LASTEXITCODE -ne 0) { Pop-Location; Fail "DLL build failed (see above)." }
Pop-Location
$Built = Join-Path $Repo "Mods\$ModName"
if (-not (Test-Path "$Built\$ModName.dll")) { Fail "Build finished but $ModName.dll is missing." }
Ok "built"

# ---------------------------------------------------------------- install
Step "Installing into the game"
$Mods = Join-Path $Game 'Mods'
$Dest = Join-Path $Mods $ModName
New-Item -ItemType Directory -Force -Path $Mods | Out-Null
$keep = @{}
foreach ($f in @('Settings.xml', 'Models\models.xml')) {
    $p = Join-Path $Dest $f
    if (Test-Path $p) { $keep[$f] = Get-Content $p -Raw }
}
if (Test-Path $Dest) { Remove-Item $Dest -Recurse -Force }
Copy-Item $Built $Dest -Recurse
foreach ($f in $keep.Keys) {
    Set-Content -Path (Join-Path $Dest $f) -Value $keep[$f] -NoNewline -Encoding UTF8
    Ok "kept your $f"
}
Get-ChildItem $Dest -Recurse -Include *.pdb | Remove-Item -Force
Ok $Dest

# ---------------------------------------------------------------- player installer
Step "Making the player installer (.exe)"
$Stage = Join-Path $env:TEMP "catts_pkg"
if (Test-Path $Stage) { Remove-Item $Stage -Recurse -Force }
New-Item -ItemType Directory -Path $Stage | Out-Null
Copy-Item $Dest (Join-Path $Stage $ModName) -Recurse
$Payload = Join-Path $env:TEMP "catts_payload.zip"
if (Test-Path $Payload) { Remove-Item $Payload -Force }
Compress-Archive -Path (Join-Path $Stage $ModName) -DestinationPath $Payload
Remove-Item $Stage -Recurse -Force
$InstOut = Join-Path $env:TEMP "catts_installer"
& dotnet build (Join-Path $Repo 'tools\Installer') -c Release -nologo -v q "-p:Payload=$Payload" -o $InstOut
if ($LASTEXITCODE -ne 0) { Fail "Installer build failed (see above)." }
$Exe = Join-Path $Repo "$ModName-Installer.exe"
Copy-Item (Join-Path $InstOut "$ModName-Installer.exe") $Exe -Force
Ok $Exe
$Zip = Join-Path $Repo "$ModName.zip"
Copy-Item $Payload $Zip -Force
Ok $Zip
Remove-Item $Payload, $InstOut -Recurse -Force

Step "Making the player updater (.exe)"
$UpdOut = Join-Path $env:TEMP "catts_updater"
& dotnet build (Join-Path $Repo 'tools\Updater') -c Release -nologo -v q -o $UpdOut
if ($LASTEXITCODE -ne 0) { Fail "Updater build failed (see above)." }
$Upd = Join-Path $Repo "$ModName-Updater.exe"
Copy-Item (Join-Path $UpdOut "$ModName-Updater.exe") $Upd -Force
Remove-Item $UpdOut -Recurse -Force
Ok $Upd

Write-Host ""
Write-Host "All done!" -ForegroundColor Green
Write-Host " - Your game has the mod. Start it from Steam with EAC unticked."
Write-Host " - Release: on GitHub make a new release (new tag, e.g. v1.0.1) and attach"
Write-Host "   $ModName-Installer.exe, $ModName-Updater.exe and $ModName.zip."
Write-Host "   Players run the Installer once, then the Updater whenever you release."
Write-Host " - Server: copy $Dest into the server's Mods folder"
Write-Host "   and set EACEnabled to false in serverconfig.xml."
Read-Host "Press Enter to close"
