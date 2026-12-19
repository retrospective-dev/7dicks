# Shared helpers: locate the 7 Days to Die install and make a no-EAC shortcut.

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

function New-ModdedShortcut($game) {
    $exe = Join-Path $game '7DaysToDie.exe'
    if (-not (Test-Path $exe)) { Write-Host "    7DaysToDie.exe not found, no shortcut made" -ForegroundColor Yellow; return }
    $lnk = Join-Path ([Environment]::GetFolderPath('Desktop')) '7 Days to Die (Modded).lnk'
    $sh = New-Object -ComObject WScript.Shell
    $s = $sh.CreateShortcut($lnk)
    $s.TargetPath = $exe
    $s.Arguments = '-noeac'
    $s.WorkingDirectory = $game
    $s.IconLocation = "$exe,0"
    $s.Description = 'Start 7 Days to Die without EAC (needed for Catts Craptastic Mod Pack)'
    $s.Save()
    Write-Host "    $lnk" -ForegroundColor Green
}
