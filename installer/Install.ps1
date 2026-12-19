# Catts Craptastic Mod Pack - one-click build + install (run via Install.bat)
#
#  1. finds 7 Days to Die through Steam (or asks)
#  2. downloads and installs Python 3 and the .NET 8 SDK if they're missing
#  3. generates the mod XML from your game files and builds the DLL
#  4. installs the mod into the game's Mods folder (keeps your Settings.xml / models.xml)
#  5. writes CattsCraptasticModPack-Players.zip (next to Install.bat) for players and the server

$ErrorActionPreference = 'Stop'
$ModName = 'CattsCraptasticModPack'
$Repo = Split-Path -Parent $PSScriptRoot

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

. (Join-Path $PSScriptRoot 'FindGame.ps1')

# ---------------------------------------------------------------- game
Step "Finding 7 Days to Die"
$Game = Find-7DTD
if (-not $Game) { Fail "7 Days to Die folder not selected." }
Ok $Game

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

# ---------------------------------------------------------------- players / server zip
Step "Making the package for players and the server"
$Stage = Join-Path $env:TEMP "catts_pkg"
if (Test-Path $Stage) { Remove-Item $Stage -Recurse -Force }
New-Item -ItemType Directory -Path $Stage | Out-Null
Copy-Item $Dest (Join-Path $Stage $ModName) -Recurse
Copy-Item (Join-Path $PSScriptRoot 'Install-Player.bat') $Stage
Copy-Item (Join-Path $PSScriptRoot 'Install-Player.ps1') $Stage
Copy-Item (Join-Path $PSScriptRoot 'FindGame.ps1') $Stage
Copy-Item (Join-Path $PSScriptRoot 'READ-ME-PLAYERS.txt') $Stage
$Zip = Join-Path $Repo "$ModName-Players.zip"
if (Test-Path $Zip) { Remove-Item $Zip -Force }
Compress-Archive -Path (Join-Path $Stage '*') -DestinationPath $Zip
Remove-Item $Stage -Recurse -Force
Ok $Zip

Write-Host ""
Write-Host "All done!" -ForegroundColor Green
Write-Host " - Play: start the game from Steam with EAC unticked in the launcher."
Write-Host " - Players: send them $Zip"
Write-Host "            They unzip it and double-click Install-Player.bat."
Write-Host " - Server: upload the $ModName folder from inside that zip into the server's Mods folder,"
Write-Host "           and set EACEnabled to false in serverconfig.xml."
Read-Host "Press Enter to close"
