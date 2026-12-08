# Setting up a session: one page for both players

The **host** is the player whose game and save count; **player 2** joins. Do these steps in order. The details
are in [FIRST-SESSION.md](../FIRST-SESSION.md) (the first evening, step by step) and [PLAYING.md](../PLAYING.md)
(everything else); this page only puts them in order and says where to look.

## 1. Install (both of you)

Back up your saves folder first. Then quit the game and install from the zip the host gives you (both of you the
**same zip**):

| Your computer | Zip | What to do |
|---|---|---|
| Mac (Steam) | `KingmakerCoop-<version>-Mac.zip` | Double-click `Install Kingmaker Co-op.command`. If macOS blocks it, see `READ ME FIRST.txt` in the zip. |
| Windows (Steam or GOG) | `KingmakerCoop-<version>-Windows.zip` | Unzip the whole folder, double-click `Install Kingmaker Co-op.bat`. If Windows says "protected your PC": More info > Run anyway. See `READ ME FIRST.txt`. The Windows installer is new and has not been tried on Windows yet: if it fails, install by hand (below) and tell us what it said (`install-log.txt`). |
| Either, by hand | | Unity Mod Manager 0.33.3, then the `KingmakerCoop` folder into the game's `Mods` folder: [PLAYING.md, "What each player needs"](../PLAYING.md#what-each-player-needs). |

Start the game as usual and press **Ctrl+F10** (Mac laptop: Fn+Ctrl+F10). The co-op mod window opens.
A Mac and a Windows computer are meant to play together (the game's release and the mod are the same on both), but
that has not been tried yet: tell us how it went.

## 2. The same game and mod on both computers

Before you host, check in the mod window (or the zip name) that:

- **The mod version** is the same on both (the top line of the mod window). A different version is turned away
  when joining unless the host allows it; do not.
- **The game version** is the same release on both (2.1.7b). Steam updates it by itself; on GOG, update in GOG
  Galaxy. The Mac and Windows builds of one release may show a different ending after the number; that is fine.
- **The same DLC** are on, and **no other mods** on either computer for the first sessions (or the very same ones).
- The **difficulty options**, **turn-based mode** and **language** are the same.

You do not have to compare all this by hand: **Check before playing** (step 4) does it, and the host's window lists
at join what player 2 must change.

## 3. Host or join

Pick one way; [FIRST-SESSION.md, section 2](../FIRST-SESSION.md#2-host-and-join) has every click.

- **Steam, Steam friends** (easiest): host presses **Host through Steam (friends only)** and sends the join code;
  player 2 types it into **Join code** and presses **Join by code** (or accepts the host's Steam invite).
- **Steam, not Steam friends**: the host ticks "make it a public lobby" before pressing Host, sends the code, and
  presses **Let in** when player 2 asks to join.
- **Direct address** (no Steam, e.g. a GOG copy, or the same home network): host presses **Host a game**;
  player 2 types the address the host's window shows into "Direct: address" and presses **Join**. Over the
  internet the host's router must forward port 7777: see [PLAYING.md, "Hosting and joining"](../PLAYING.md#hosting-and-joining).
  Allow the game through the firewall when asked (Windows: private networks; Mac: Network > Firewall, and Local
  Network under Privacy & Security).

The host loads a calm save (a town, no fight, no conversation) before player 2 joins. Player 2 waits while the
host's save arrives and loads.

## 4. Check before playing

Once joined, both press **Check before playing**: "Ready" means go; otherwise it lists what to fix
([FIRST-SESSION.md, section 3](../FIRST-SESSION.md#3-check-before-playing-both-of-you-once-joined)).

## 5. If the join is refused

Player 2's mod window keeps the reason under "Last attempt"; the host's window shows the same reason, and the list
of everything player 2 must change. Then:

| The reason says | Do this |
|---|---|
| different co-op mod version, protocol or build | Both install the same zip again (step 1), restart the game, join again. |
| game version differs | Update the older game (Steam: let it update; GOG Galaxy: update the game), then join again. |
| DLC differs, a switch differs | Not a refusal: fix it (turn on the same DLC, set the switch the same in the mod window's Features) and run Check before playing again. |
| the host refused you, or did not answer in 2 minutes (public lobby) | Ask the host to press **Let in** this time, then join again. |
| the session is full | Someone else is in your place; the host decides. |
| no answer, timed out, connection refused (direct address) | The address, the firewall or the router: see [PLAYING.md, "Hosting and joining"](../PLAYING.md#hosting-and-joining), or use Steam instead. |

Anything else: [FIRST-SESSION.md, section 6](../FIRST-SESSION.md#6-when-something-looks-wrong), then both press
**Save my logs** and send them to whoever gave you the zip.

## Install test matrix (for the owner and testers)

Tick a row when it has been run, and write the date and the line from `install-log.txt`. Nothing here has been run
unless it is ticked. The installers compare the game's `Assembly-CSharp.dll` with `tools/tested-builds.txt` (owner
fills it; empty means no check) and only warn.

Partly run, no row ticked: 2026-12-07, Windows 11, `install.ps1 -GamePath` on two copies of a Steam install (not the
game folder itself, so finding the game was not tested). Installed, and the mod loaded. Ctrl+F10 and uninstall not run.

| Done | Computer | Game from | Check |
|---|---|---|---|
| [ ] | Mac | Steam | install on a clean copy; mod window opens with Ctrl+F10; uninstall leaves the game as before |
| [ ] | Mac | Steam | install again over an install (the old DLL is kept as `.previous`) |
| [ ] | Windows 10/11 | Steam, default folder | install; Ctrl+F10; uninstall |
| [ ] | Windows 10/11 | Steam, library on another drive | the installer finds the game; install; uninstall |
| [ ] | Windows 10/11 | GOG | the installer finds the game; install; uninstall |
| [ ] | Windows | game under Program Files, no admin | the installer says to run it as administrator |
| [ ] | Either | game build not in `tested-builds.txt` (add one hash, test with another) | a WARNING line appears, the install still finishes |
| [ ] | Either | game build in `tested-builds.txt` | no warning |
| [ ] | Mac + Windows | host on one, join from the other | join accepted, Check before playing is green |
