# Kingmaker Co-op installer for Windows (issue #469). Started by "Install Kingmaker Co-op.bat" or
# "Uninstall Kingmaker Co-op.bat" next to the payload folder; Windows PowerShell 5.1 or later.
# Installs Unity Mod Manager 0.33.3 by its Doorstop method (winhttp.dll and doorstop_config.ini next to Kingmaker.exe,
# the manager in Kingmaker_Data\Managed\UnityModManager; no game file is patched) and the mod in Mods\KingmakerCoop.
# Everything comes from the bundle: nothing is downloaded. Never touches saves.
# The rules that can be tested without Windows (vdf parsing, candidate folders, program type, config text) are in
# WinInstall.cs next to this file, loaded below; tests/WininstallTest.cs runs them in the suite.
# -GamePath (or a .game-path file next to the .bat files) points it at another game folder: tests only.
param(
    [ValidateSet('install', 'uninstall')] [string] $Action = 'install',
    [string] $GamePath = '',
    [switch] $NoDialog
)
$ErrorActionPreference = 'Stop'
$Payload = $PSScriptRoot
$Here = Split-Path -Parent $Payload
$LogFile = Join-Path $Here ($(if ($Action -eq 'install') { 'install-log.txt' } else { 'uninstall-log.txt' }))
try { Set-Content -LiteralPath $LogFile -Value '' -Encoding ASCII } catch { $LogFile = $null }
$RecordName = 'kingmaker-coop-install.txt'

function Say([string] $Text) {
    Write-Host $Text
    if ($LogFile) { try { Add-Content -LiteralPath $LogFile -Value $Text -Encoding UTF8 } catch { } }
}

function Show-Box([string] $Text, [bool] $IsError) {
    if ($NoDialog) { return }
    try {
        Add-Type -AssemblyName System.Windows.Forms
        $icon = $(if ($IsError) { [System.Windows.Forms.MessageBoxIcon]::Error } else { [System.Windows.Forms.MessageBoxIcon]::Information })
        [void][System.Windows.Forms.MessageBox]::Show($Text, 'Kingmaker Co-op', [System.Windows.Forms.MessageBoxButtons]::OK, $icon)
    } catch { }
}

function Stop-With([string] $Text) {
    $word = $(if ($Action -eq 'install') { 'NOT INSTALLED' } else { 'NOT REMOVED' })
    Say ''
    Say ($word + ': ' + $Text)
    Show-Box ($word + ': ' + $Text) $true
    exit 1
}

# ---------- the shared rules
$rules = Join-Path $Payload 'WinInstall.cs'
if (-not (Test-Path -LiteralPath $rules)) { Stop-With 'payload\WinInstall.cs is missing. Unzip the whole download and run the installer from there.' }
try { Add-Type -Path $rules } catch { Stop-With ('PowerShell could not load the installer''s helper (' + $_.Exception.Message + '). Install the mod by hand as READ ME FIRST.txt describes.') }

# ---------- finding the game
function Get-RegistryValue([string] $Key, [string] $Name) {
    try { $v = Get-ItemProperty -LiteralPath $Key -Name $Name -ErrorAction Stop; return [string]$v.$Name } catch { return '' }
}

# Steam's own folders: from the registry, then the usual places.
function Get-SteamRoots {
    $roots = New-Object System.Collections.Generic.List[string]
    foreach ($p in @(
            (Get-RegistryValue 'HKCU:\Software\Valve\Steam' 'SteamPath'),
            (Get-RegistryValue 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam' 'InstallPath'),
            (Get-RegistryValue 'HKLM:\SOFTWARE\Valve\Steam' 'InstallPath'),
            $(if (${env:ProgramFiles(x86)}) { Join-Path ${env:ProgramFiles(x86)} 'Steam' } else { '' }),
            $(if ($env:ProgramFiles) { Join-Path $env:ProgramFiles 'Steam' } else { '' }))) {
        if ($p -and (Test-Path -LiteralPath $p)) { $roots.Add(($p -replace '/', '\')) }
    }
    return , $roots
}

# Every Steam library named in libraryfolders.vdf (steamapps\ and the older config\ place).
function Get-SteamLibraries($Roots) {
    $libs = New-Object System.Collections.Generic.List[string]
    foreach ($r in $Roots) {
        foreach ($vdf in @((Join-Path $r 'steamapps\libraryfolders.vdf'), (Join-Path $r 'config\libraryfolders.vdf'))) {
            if (-not (Test-Path -LiteralPath $vdf)) { continue }
            try {
                $text = [System.IO.File]::ReadAllText($vdf)
                foreach ($p in [KingmakerCoopInstall.WinInstall]::VdfLibraryPaths($text)) { $libs.Add($p) }
            } catch { Say ('Could not read ' + $vdf + ': ' + $_.Exception.Message) }
        }
    }
    return , $libs
}

# GOG: the folders its registry names for this game, then its default folders.
function Get-GogFolders {
    $fromRegistry = New-Object System.Collections.Generic.List[string]
    foreach ($base in @('HKLM:\SOFTWARE\WOW6432Node\GOG.com\Games', 'HKLM:\SOFTWARE\GOG.com\Games')) {
        try {
            foreach ($k in (Get-ChildItem -LiteralPath $base -ErrorAction Stop)) {
                $name = Get-RegistryValue $k.PSPath 'gameName'
                $path = Get-RegistryValue $k.PSPath 'path'
                if ($path -and ($name -like '*Kingmaker*' -or (Test-Path -LiteralPath (Join-Path $path 'Kingmaker.exe')))) { $fromRegistry.Add($path) }
            }
        } catch { }
    }
    return , [KingmakerCoopInstall.WinInstall]::GogDefaults(${env:ProgramFiles(x86)}, $fromRegistry)
}

function Test-GameFolder([string] $Folder) {
    if (-not $Folder) { return $false }
    return (Test-Path -LiteralPath (Join-Path $Folder 'Kingmaker.exe')) -and (Test-Path -LiteralPath (Join-Path $Folder 'Kingmaker_Data\Managed\Assembly-CSharp.dll'))
}

function Find-Game {
    $roots = Get-SteamRoots
    $libs = Get-SteamLibraries $roots
    $gog = Get-GogFolders
    foreach ($c in [KingmakerCoopInstall.WinInstall]::Candidates($roots, $libs, $gog)) {
        if (Test-GameFolder $c) { return $c }
    }
    return ''
}

function Ask-GameFolder {
    try {
        Add-Type -AssemblyName System.Windows.Forms
        $d = New-Object System.Windows.Forms.FolderBrowserDialog
        $d.Description = 'Choose the Pathfinder Kingmaker folder (the one with Kingmaker.exe). In Steam: right-click the game > Manage > Browse local files. In GOG Galaxy: the game > Manage installation > Show folder.'
        if ($d.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) { return $d.SelectedPath }
        return ''
    } catch {
        return (Read-Host 'Type the Pathfinder Kingmaker folder (the one with Kingmaker.exe)')
    }
}

function Test-GameRunning { return [bool](Get-Process -Name 'Kingmaker' -ErrorAction SilentlyContinue) }

# ---------- install
function Install-Manager([string] $Game) {
    $managed = Join-Path $Game 'Kingmaker_Data\Managed'
    $umm = Join-Path $managed 'UnityModManager'
    $added = @{ manager = $false; loader = $false; loaderName = '' }
    # The manager's other method patches UnityEngine.UIModule.dll and keeps the original beside it.
    $orig = Join-Path $managed 'UnityEngine.UIModule.dll.original_'
    if ((Test-Path -LiteralPath $orig) -and (Test-Path -LiteralPath $umm)) {
        $a = (Get-FileHash -LiteralPath $orig).Hash; $b = (Get-FileHash -LiteralPath (Join-Path $managed 'UnityEngine.UIModule.dll')).Hash
        if ($a -ne $b) { Say 'Unity Mod Manager is already installed (its Assembly method); leaving it as it is.'; return $added }
    }
    $ini = Join-Path $Game 'doorstop_config.ini'
    $proxy = Join-Path $Game 'winhttp.dll'
    if ((Test-Path -LiteralPath $ini) -and -not [KingmakerCoopInstall.WinInstall]::ConfigLoadsManager([System.IO.File]::ReadAllText($ini))) {
        Stop-With ('another mod loader is installed in the game folder (its doorstop_config.ini does not load Unity Mod Manager). Remove it first, or install Unity Mod Manager yourself; then copy the mod as READ ME FIRST.txt describes.')
    }
    $head = New-Object byte[] 4096
    $fs = [System.IO.File]::OpenRead((Join-Path $Game 'Kingmaker.exe'))
    try { [void]$fs.Read($head, 0, $head.Length) } finally { $fs.Close() }
    $arch = [KingmakerCoopInstall.WinInstall]::ExeArch($head)
    $loaderName = [KingmakerCoopInstall.WinInstall]::LoaderFor($arch)
    if (-not $loaderName) { Stop-With 'Kingmaker.exe is not a program this installer knows (neither 64-bit nor 32-bit Windows).' }
    $loader = Join-Path $Payload ('loader\' + $loaderName)
    if ((Test-Path -LiteralPath $proxy) -and -not (Test-Path -LiteralPath $ini)) {
        Stop-With 'the game folder already has a winhttp.dll that is not Unity Mod Manager''s (no doorstop_config.ini beside it). Another tool uses it; remove it first.'
    }
    $managerThere = (Test-Path -LiteralPath (Join-Path $umm 'UnityModManager.dll')) -and (Test-Path -LiteralPath $ini)
    Say ('Installing Unity Mod Manager 0.33.3 (Doorstop method, ' + $arch + ')...')
    New-Item -ItemType Directory -Force -Path $umm | Out-Null
    foreach ($f in @('0Harmony.dll', '0Harmony12.dll', '0Harmony-1.2.dll', 'dnlib.dll', 'UnityModManager.dll', 'UnityModManager.xml', 'Config.xml')) {
        Copy-Item -LiteralPath (Join-Path $Payload ('UnityModManager\' + $f)) -Destination (Join-Path $umm $f) -Force
    }
    Copy-Item -LiteralPath $loader -Destination $proxy -Force
    [System.IO.File]::WriteAllText($ini, [KingmakerCoopInstall.WinInstall]::DoorstopConfig($Game), (New-Object System.Text.UTF8Encoding($false)))
    New-Item -ItemType Directory -Force -Path (Join-Path $Game 'Mods') | Out-Null
    if ($managerThere) { Say 'Unity Mod Manager was already there; its files were brought to 0.33.3.' }
    # Only what this installer put there for the first time is recorded for the uninstaller; a manager that was
    # there before stays when the mod is removed.
    $record = Join-Path $Game $RecordName
    $before = [KingmakerCoopInstall.WinInstall]::ReadRecord($(if (Test-Path -LiteralPath $record) { [System.IO.File]::ReadAllText($record) } else { '' }))
    $added.manager = $before['manager'] -or -not $managerThere
    $added.loader = $before['loader'] -or -not $managerThere
    $added.loaderName = $loaderName
    return $added
}

# Warn (never block) when the game's Assembly-CSharp.dll is not one of the builds listed in tested-builds.txt.
function Test-TestedBuild([string] $Game) {
    try {
        $list = Join-Path $Payload 'tested-builds.txt'
        if (-not (Test-Path -LiteralPath $list)) { return }
        $known = @(Get-Content -LiteralPath $list | Where-Object { $_ -match '^\s*[0-9A-Fa-f]{64}\b' } | ForEach-Object { ($_ -split '\s+')[0].ToLower() })
        if ($known.Count -eq 0) { return }
        $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $Game 'Kingmaker_Data\Managed\Assembly-CSharp.dll')).Hash.ToLower()
        if ($known -notcontains $hash) { Say ('WARNING: this game build (Assembly-CSharp ' + $hash.Substring(0, 12) + '...) is not one the mod was tested with. Installing anyway; if the game misbehaves, tell whoever gave you this.') }
    } catch { }
}

function Install-All {
    Say ('Kingmaker Co-op installer (' + (Get-Date) + ')')
    if (-not (Test-Path -LiteralPath (Join-Path $Payload 'KingmakerCoop\KingmakerCoop.dll'))) { Stop-With 'the payload folder is incomplete. Unzip the whole download and run the installer from there.' }
    # Files from a download carry a mark ("blocked") that can stop Windows from loading them.
    try { Get-ChildItem -LiteralPath $Here -Recurse -File | Unblock-File } catch { }
    $game = Resolve-Game
    if (Test-GameRunning) { Stop-With 'the game is running. Quit Pathfinder: Kingmaker, then run this again.' }
    $warn = [KingmakerCoopInstall.WinInstall]::PathWarning($game)
    if ($warn) { Say $warn }
    Test-TestedBuild $game
    try { $added = Install-Manager $game } catch { Stop-With ('could not install Unity Mod Manager: ' + $_.Exception.Message + ' (if the game is under Program Files, run the installer again with right-click > Run as administrator)') }

    $mod = Join-Path $game 'Mods\KingmakerCoop'
    try {
        New-Item -ItemType Directory -Force -Path $mod | Out-Null
        $dll = Join-Path $mod 'KingmakerCoop.dll'
        if (Test-Path -LiteralPath $dll) { Copy-Item -LiteralPath $dll -Destination ($dll + '.previous') -Force }
        Copy-Item -LiteralPath (Join-Path $Payload 'KingmakerCoop\KingmakerCoop.dll') -Destination $dll -Force
        Copy-Item -LiteralPath (Join-Path $Payload 'KingmakerCoop\Info.json') -Destination (Join-Path $mod 'Info.json') -Force
        $bot = Join-Path $mod 'autotest\enable.txt'
        if (Test-Path -LiteralPath $bot) { Move-Item -LiteralPath $bot -Destination (Join-Path $mod 'autotest\enable.off') -Force; Say 'Switched off the test bot (autotest\enable.txt renamed).' }
        [System.IO.File]::WriteAllText((Join-Path $game $RecordName), [KingmakerCoopInstall.WinInstall]::Record($added.manager, $added.loader, $added.loaderName), (New-Object System.Text.UTF8Encoding($false)))
    } catch { Stop-With ('could not copy the mod: ' + $_.Exception.Message) }
    $version = [KingmakerCoopInstall.WinInstall]::InfoVersion([System.IO.File]::ReadAllText((Join-Path $Payload 'KingmakerCoop\Info.json')))
    Say ('Installed Kingmaker Co-op ' + $version + ' in ' + $mod)
    Say ''
    Say 'Done. Start Pathfinder: Kingmaker from Steam or GOG as usual. In the game press Ctrl+F10 to open the mod window.'
    Say 'The first start can take a few minutes. To remove everything, run "Uninstall Kingmaker Co-op.bat".'
    Show-Box ('Kingmaker Co-op ' + $version + " is installed.`n`nStart Pathfinder: Kingmaker as usual, then press Ctrl+F10 in the game to open the mod window.`n`nThe first start can take a few minutes.") $false
}

# ---------- uninstall
function Uninstall-All {
    Say ('Kingmaker Co-op uninstaller (' + (Get-Date) + ')')
    $game = Resolve-Game
    if (Test-GameRunning) { Stop-With 'the game is running. Quit it first.' }
    $recordPath = Join-Path $game $RecordName
    $record = [KingmakerCoopInstall.WinInstall]::ReadRecord($(if (Test-Path -LiteralPath $recordPath) { [System.IO.File]::ReadAllText($recordPath) } else { '' }))
    $done = New-Object System.Collections.Generic.List[string]
    try {
        $mod = Join-Path $game 'Mods\KingmakerCoop'
        if (Test-Path -LiteralPath $mod) {
            foreach ($f in @('KingmakerCoop.dll', 'KingmakerCoop.dll.previous', 'Info.json')) { Remove-Item -LiteralPath (Join-Path $mod $f) -Force -ErrorAction SilentlyContinue }
            if (-not (Get-ChildItem -LiteralPath $mod -Force)) { Remove-Item -LiteralPath $mod -Force }
            $done.Add('the Kingmaker Co-op mod (its logs, if any, stay in Mods\KingmakerCoop\logs)')
        }
        if ($record['loader']) {
            foreach ($f in @('winhttp.dll', 'doorstop_config.ini')) { Remove-Item -LiteralPath (Join-Path $game $f) -Force -ErrorAction SilentlyContinue }
            $done.Add('the mod manager''s loader (winhttp.dll, doorstop_config.ini)')
        }
        if ($record['manager']) {
            Remove-Item -LiteralPath (Join-Path $game 'Kingmaker_Data\Managed\UnityModManager') -Recurse -Force -ErrorAction SilentlyContinue
            $done.Add('Unity Mod Manager')
        } elseif (Test-Path -LiteralPath (Join-Path $game 'Kingmaker_Data\Managed\UnityModManager')) {
            Say 'Unity Mod Manager was not installed by this installer; it stays (remove it with its own installer if you want).'
        }
        $mods = Join-Path $game 'Mods'
        if ((Test-Path -LiteralPath $mods) -and -not (Get-ChildItem -LiteralPath $mods -Force)) { Remove-Item -LiteralPath $mods -Force }
        Remove-Item -LiteralPath $recordPath -Force -ErrorAction SilentlyContinue
    } catch { Stop-With ('could not remove everything: ' + $_.Exception.Message + ' (if the game is under Program Files, run it again with right-click > Run as administrator)') }
    if ($done.Count -eq 0) {
        Say 'Done. Nothing of Kingmaker Co-op was found; nothing was changed.'
        Show-Box 'Nothing of Kingmaker Co-op was found in this game folder; nothing was changed. Saves were not touched.' $false
    } else {
        foreach ($d in $done) { Say ('Removed ' + $d + '.') }
        Say 'Done. Saves were not touched.'
        Show-Box ("Removed:`n- " + ($done -join "`n- ") + "`n`nSaves were not touched.") $false
    }
}

function Resolve-Game {
    $game = $GamePath
    $pathFile = Join-Path $Here '.game-path'
    if (-not $game -and (Test-Path -LiteralPath $pathFile)) { $game = (Get-Content -LiteralPath $pathFile -TotalCount 1).Trim(); Say 'Using the game folder named in .game-path (test setup).' }
    if (-not $game) { $game = Find-Game }
    if (-not (Test-GameFolder $game)) {
        Say 'The game was not found in the usual Steam and GOG places; asking where it is.'
        $game = Ask-GameFolder
    }
    if (-not (Test-GameFolder $game)) { Stop-With 'Pathfinder: Kingmaker was not found (no Kingmaker.exe and Kingmaker_Data folder there).' }
    $game = $game.TrimEnd('\')
    Say ('Game: ' + $game)
    return $game
}

if ($Action -eq 'install') { Install-All } else { Uninstall-All }
exit 0
