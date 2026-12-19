# Catts Craptastic Mod Pack - player install (run via Install-Player.bat)
# Copies the mod into your 7 Days to Die Mods folder and makes a no-EAC desktop shortcut.

$ErrorActionPreference = 'Stop'
$ModName = 'CattsCraptasticModPack'
. (Join-Path $PSScriptRoot 'FindGame.ps1')

try {
    $src = Join-Path $PSScriptRoot $ModName
    if (-not (Test-Path "$src\$ModName.dll")) { throw "The $ModName folder is missing. Unzip the whole zip first, then run this." }

    Write-Host "Finding 7 Days to Die..." -ForegroundColor Cyan
    $game = Find-7DTD
    if (-not $game) { throw "7 Days to Die folder not selected." }
    Write-Host "    $game" -ForegroundColor Green

    $dest = Join-Path $game "Mods\$ModName"
    New-Item -ItemType Directory -Force -Path (Join-Path $game 'Mods') | Out-Null
    if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
    Copy-Item $src $dest -Recurse
    Write-Host "Installed to $dest" -ForegroundColor Green

    New-ModdedShortcut $game

    Write-Host ""
    Write-Host "Done! Start the game with the '7 Days to Die (Modded)' shortcut on your desktop," -ForegroundColor Green
    Write-Host "or from Steam's launcher with EAC unticked, then join the server."
}
catch {
    Write-Host ""
    Write-Host "FAILED: $($_.Exception.Message)" -ForegroundColor Red
}
Read-Host "Press Enter to close"
