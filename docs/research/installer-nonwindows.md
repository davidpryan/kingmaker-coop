# Installing the co-op mod on macOS, Linux, Proton and Steam Deck

Date: 2026-12-07. Scope: what is still unknown for non-Windows players. The Windows bundle (issue #469) is skipped here.
Tags: [observed] (read in the files, or seen in a run, with the source given), [guess] (not checked), [unknown] (no
evidence either way). Nothing here is a game run unless it says so.

## 1. The macOS installer: what it does

`tools/mac-installer/Install Kingmaker Co-op.command` (bash) does the following. [observed, read from the script]

| Step | What it does | Where it could fail on a real Mac |
|---|---|---|
| Find the game | Reads `libraryfolders.vdf` in the Steam folder for library paths, looks for `steamapps/common/Pathfinder Kingmaker/Kingmaker.app`; else asks with a folder picker (osascript) | Non-default or external Steam libraries; a changed vdf layout; the picker |
| Checks | Refuses if `Managed/Assembly-CSharp.dll` or the program is missing, if the game is running (`pgrep`), or if the folder is not writable | `pgrep` pattern matching helper processes; a game that stays alive after quit |
| Unity Mod Manager 0.33.3 (Doorstop) | Copies the manager files into `Managed/UnityModManager`, `libdoorstop.dylib` and `run.sh` into `Kingmaker.app` | Only the copy is tested (fake folder) |
| Starter | Renames `Contents/MacOS/Kingmaker` to `Kingmaker-original` and puts `Kingmaker-starter` in its place | Steam "Verify integrity" and updates (see 1.2) |
| Mod | Copies `KingmakerCoop.dll` and `Info.json` to `<game>/Mods/KingmakerCoop` (keeps the old dll as `.previous`) | Low risk |
| Quarantine | `xattr -dr com.apple.quarantine` on the installed files | Gatekeeper behaviour is not tested |
| Test bot | Renames `autotest/enable.txt` so the bot stays off for players | Low risk |
| Log | Writes `install-log.txt` next to the installer | Folder not writable: falls back to no log |

The uninstaller reverses the starter, the loader files, the manager folder (only when it was installed by this
method) and the mod. It writes `uninstall-log.txt`. Saves are not touched (both scripts say so; not tested on a Mac).

### 1.1 Test status

- [observed, 2026-12-07] `bash tests/installer-test.sh` ran in this sandbox against a fake game folder: 15 checks,
  0 failed. It covers install, reinstall, uninstall, Steam verify, game update, a missing program and an Assembly-method
  manager. It does not run `osascript`, `xattr`, `defaults`, `sysctl` or Steam.
- [observed, NOTES 2026-11-27] The owner's Mac test copy was started with the manager's **Assembly** method (it
  patches `UnityEngine.UIModule.dll`), not the Doorstop method this installer uses. The mod loaded (3 of 3 hooks) and
  Ctrl+F10 opened the window; the first start took several minutes.
- [observed, NOTES 2026-11-27] The game binary is x86_64 (runs under Rosetta on Apple silicon).
- [unknown] Whether the installer has ever run on a Mac. No PROGRESS or HANDOFF entry says so.

### 1.2 Steps that have never run on a clean machine

| # | Step | Status | Why it matters |
|---|---|---|---|
| 1 | Doorstop starter: Steam starts the game through `Kingmaker-starter`, `run.sh` and `libdoorstop.dylib`, and the mod loads | [unknown] on a Mac; the same loader ran only in fake-folder tests | This is the path every Mac player gets. If it fails, the bundle does nothing useful |
| 2 | The double-click and Gatekeeper path (Open Anyway, or `bash` plus drag) after the zip is unpacked | [unknown] | Most players will hit this first |
| 3 | Exec bits survive the zip and the unpacking (`zip -qry` in `make-bundle.sh`, Archive Utility) | [unknown]; `chmod` is run on the copies at build time only | Without them the `.command` files open as text, or the starter is not executable |
| 4 | `run.sh` Darwin branch: reads `CFBundleExecutable` with `defaults`, reads the CPU with `sysctl`, sets the executable path | [unknown] on macOS (the `.app` path and Rosetta) | A wrong path stops the loader from starting the game |
| 5 | Steam "Verify integrity" and a game update: Steam restores the program, the installer recovers | [guess] (modelled in the fake-folder test; Steam's real behaviour not seen) | The "game starts without mods" failure in SETUP.md |
| 6 | `pgrep -f "Kingmaker.app/Contents/MacOS"` refusal while the game runs | [unknown]; NOTES 2026-11-27 saw old game processes and crash reports after quit | A false "game is running" blocks the install; a missed one changes files under a live game |
| 7 | The uninstaller on a real Mac after a verify or update | [unknown] (tested in the fake folder only) | Players may need it to get back to vanilla |
| 8 | Local Network and firewall prompts for the TCP or P2P link, and the join between two Macs | [unknown] (SETUP.md asks for them; no two-Mac run) | Direct join fails silently without them |
| 9 | Several minutes before the first window; the window opens with Ctrl+F10 under the Doorstop loader | [guess] (seen under the Assembly method only) | Players may think it hung |
| 10 | `make-bundle.sh` output: the zip has the right files and modes | [unknown]; no bundle has been built and checked in this repo's notes | Missing `PLAYING.md`, `FIRST-SESSION.md` or `SETUP.md` breaks the handout |

## 2. Research items for macOS, Linux, Proton and Steam Deck

Each item: the question, why a player cares, how to find out, and whether it needs a real machine.

### 2.1 macOS

| ID | Question | Why it matters | How to find out | Real machine? |
|---|---|---|---|---|
| M1 | Does the Doorstop install start the game from Steam and open the mod window on a clean Mac (Apple silicon)? | The one path every Mac player uses | Run the installer on a copy of a Steam game folder (never the owner's install); read `install-log.txt` and the manager's `Log.txt` in the game folder; the expected lines are in NOTES 2026-11-27 | Yes |
| M2 | Does the zip keep exec bits, and does Gatekeeper block the `.command` after a browser download? | Decides whether the README text is enough | `zipinfo -l <bundle>.zip` on any machine (modes); the Gatekeeper prompt needs a Mac with a browser download | Partly |
| M3 | What does Steam really do on Verify integrity and on an update to `Kingmaker.app`? | The starter is removed by Steam in that case | On the copy: note the program's hash, run Verify, compare; the installer's messages are in `install-log.txt` | Yes |
| M4 | Does `run.sh` pick the right path and architecture on Apple silicon? | Wrong path = no start | On the Mac: `defaults read <app>/Contents/Info CFBundleExecutable`, `file` on the program; then the installer's log | Yes |
| M5 | Does the vdf parser find libraries on an external drive, and in the newer Steam vdf layout? | Players with a second drive | Inspect the vdf structure on a Mac (keys only, not private paths); test `find_app` with a fake vdf in the tests | Partly |
| M6 | Does the game process check (`pgrep`) give the right answer before and after quit? | False refusals or changes under a live game | On the Mac: `pgrep -fl "Kingmaker.app/Contents/MacOS"` before, during and after quit | Yes |
| M7 | Does the uninstaller restore a vanilla folder after verify and after an update? | Recovery for players | Run it on the copy in the M1 states; compare with a fresh Steam folder listing | Yes |
| M8 | Are Local Network and firewall prompts raised, and does a join across two Macs work? | Direct join and the bot's TCP path | Two Macs or one Mac with two copies, as `docs/steam-bot.md` describes; `Log.txt` and the mod's own log | Yes |
| M9 | Does `make-bundle.sh` produce the documented zip? | The handout itself | Run it against a built `bin/mcs/KingmakerCoop.dll`; `zipinfo` the output; diff the list with the README | No |

### 2.2 Linux, Proton and Steam Deck

| ID | Question | Why it matters | How to find out | Real machine? |
|---|---|---|---|---|
| L1 | Is there a native Linux depot for this release, and is its program name different? | Decides whether Proton is the only way | Steam store page, "System requirements" tab (Linux listed or not); on a Linux Steam install, `ls` the game folder for a `Kingmaker.x86_64` or a `.exe` (Config.xml names `Kingmaker.exe`) | Store: no. Folder: a Linux Steam install |
| L2 | Does the Windows build under Proton load the mod through the manager's Windows loader (winhttp proxy, `doorstop_config.ini`)? | This is the most likely route for Linux and Deck players | Install by hand into a copy of the game folder (the file names are in the #469 body: `winhttp_x64.dll`, `doorstop_config.ini`); read the manager's `Log.txt` | Yes |
| L3 | Does the Proton launch option that the BepInEx Proton guide gives (the link is already in `run.sh`) need to be set, and which Proton version works? | Players must type it into Steam | Read that guide (no install needed); then test L2 on two Proton versions | Yes |
| L4 | Do Steam lobbies, invites and P2P work between a Proton copy and a Mac or Windows copy? | The main join route is Steam | `docs/steam-two-accounts.md`: two accounts, one Proton copy, one other copy; the join code path | Yes, two accounts |
| L5 | Can a Steam Deck player reach the mod window (Ctrl+F10 needs a keyboard; the manager may have its own toggle key)? | Without the window nobody can host or join | Find the toggle-key setting in the manager's own settings files (search the manager folder for the key name); test on the Deck in Desktop mode, with and without a keyboard | Yes (Deck) |
| L6 | Where do the saves, `Player.log` and the mod's logs go under Proton and on native Linux? | "Save my logs" and host saves | The folder list in `src/Game/GameBridge.Leave.cs` (the Linux entry is `~/.config/unity3d/...`, Proton paths are inside the prefix); confirm with a `find` under the game's `compatdata` folder for the game's app id, without copying any save into the repo | Yes |
| L7 | Does a Linux (native or Proton) player need `libdoorstop.so` from the manager's download, and is it in that download? | Decides whether the bundle can ever serve Linux | `ls` the manager's download folder for a `.so` (the mac bundle takes `libdoorstop.dylib` from there) | No |
| L8 | Which Steam install folders does a Linux player have (native, Flatpak, Snap), and where is `libraryfolders.vdf`? | Any Linux installer must find the game | `find "$HOME" -name libraryfolders.vdf 2>/dev/null` on the player's machine; keep the output local | Yes (any Linux Steam install) |
| L9 | Is the game build the same on Linux and Proton as on Mac and Windows (the version the mod checks at join)? | A mismatch is refused at join | `buildid` in `appmanifest_<appid>.acf` in the Steam folder on each machine | Yes |
| L10 | Does the mod window work with a controller only (Steam Input)? | Deck players | Test on the Deck with L5; record what works | Yes |

## 3. Observed, guessed, unknown

| Tag | Item |
|---|---|
| [observed] | The mac installer and uninstaller contents (section 1); `run.sh` has Linux and Darwin branches and refuses Windows (PE32) executables with a message that names Proton |
| [observed] | `Config.xml` names `Kingmaker.exe` as the game program (Windows name) |
| [observed] | The mod already has an OS word `linux` (`GameBridge.Precheck.cs`, `Joincheck.cs`) and a Linux log folder in `GameBridge.Leave.cs` (code reading, not run) |
| [observed] | The Mac test copy in NOTES ran with the Assembly method, 2026-11-27 |
| [observed] | `tests/installer-test.sh` 15 of 15 on a fake folder, 2026-12-07 (sandbox) |
| [guess] | The Doorstop starter works through Steam on macOS (M1) |
| [guess] | The Windows loader files work under Proton (L2); the Proton launch option is needed (L3) |
| [guess] | Steam Deck players can reach the mod window (L5) |
| [unknown] | Native Linux depot, Steam lobbies across Proton, Gatekeeper behaviour, exec bits in the zip, the uninstaller after verify, the vdf layouts on real machines |

## 4. Summary for the owner

Nothing in this page is filed as a GitHub issue. The five items that matter most are M1 (the Doorstop path on a Mac),
M2 (zip modes and Gatekeeper), L2 (Windows loader under Proton), L4 (Steam join across Proton and another copy) and
L5 (the Deck's route to the mod window). The Mac items M1 to M8 and the Linux items L2 to L6 and L10 need a real
machine; M9, L1 (store page part), L7 and the zip check in M2 do not.
