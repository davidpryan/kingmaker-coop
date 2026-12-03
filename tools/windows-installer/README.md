# Windows installer bundle

**Nothing here has run on Windows yet.** The bundle is built and its rules are tested on Linux only (see below).

`make-bundle.sh <UnityModManagerInstaller folder> <out.zip>` (runs on Linux or a Mac; it refuses a missing or
out-of-date `bin/mcs/KingmakerCoop.dll`, so build the mod first) builds `Kingmaker Co-op/` for a friend on Windows:
unzip, double-click `Install Kingmaker Co-op.bat`. The `.bat` starts `payload\install.ps1` in Windows PowerShell
(5.1 or later, part of Windows 10 and 11) with `-ExecutionPolicy Bypass` for that one run.

The script:
1. finds the game: Steam's folder from the registry (`HKCU\Software\Valve\Steam\SteamPath`, then `HKLM`), then
   every library in `steamapps\libraryfolders.vdf` (both the current and the old layout), looking for
   `steamapps\common\Pathfinder Kingmaker\Kingmaker.exe`; then GOG (its registry entries under
   `SOFTWARE\WOW6432Node\GOG.com\Games` whose `gameName` names Kingmaker, then `GOG Galaxy\Games\Pathfinder Kingmaker`
   and `C:\GOG Games\Pathfinder Kingmaker`); else it asks with a folder window. A `.game-path` file next to the
   `.bat` files (tests only) or `-GamePath` names another folder.
2. installs Unity Mod Manager 0.33.3 by its Doorstop method, as the manager's own installer does: the manager's files
   in `Kingmaker_Data\Managed\UnityModManager` (with `Config.xml`, the game's entry from the manager's list), the
   loader `winhttp_x64.dll` or `winhttp_x86.dll` (by the type of `Kingmaker.exe`) as `winhttp.dll` next to
   `Kingmaker.exe`, and `doorstop_config.ini` (`[General]`, `enabled = true`, `target_assembly = <full path of
   UnityModManager.dll>`). No game file is changed. A manager installed by its Assembly method is left alone; another
   loader's `doorstop_config.ini` or `winhttp.dll` stops the installer before it changes anything.
3. copies the mod to `Mods\KingmakerCoop` (the previous dll kept as `.previous`, the test bot switched off), and
   writes `kingmaker-coop-install.txt` in the game folder: what it added, so `Uninstall Kingmaker Co-op.bat` removes
   only that (a manager that was there before stays).

Nothing is downloaded at install time. The manager's files are not in this repository; the builder copies them
from the manager's official download, like the Mac bundle. Unity Mod Manager is under the MIT licence and the
Doorstop loader under the LGPL 2.1; both licences go into the bundle (`payload\`).

The rules that can be tested without Windows are in `WinInstall.cs` (vdf parsing, the folders to look in, the
program type from `Kingmaker.exe`'s header, the config text, the install record). `install.ps1` loads that same
file with `Add-Type`, and the suite compiles it (`tests/WininstallTest.cs`), so the tests check the code the
installer runs. It is kept C# 5 with `System` only for Windows PowerShell's compiler. The rest of `install.ps1`
(registry, copying, dialogs) is untested: PowerShell was not available where it was written.

What a first run on Windows should check: a Steam copy in a second library, a GOG copy, the folder window when
neither is found, a reinstall over an older version, an uninstall (the game then starts without the mod manager), a
manager installed earlier with its own installer (kept on uninstall), and the game under `C:\Program Files`
(needs "Run as administrator").
