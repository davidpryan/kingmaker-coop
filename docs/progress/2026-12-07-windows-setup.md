## 2026-12-07: first Windows setup and game start

- Two test copies of the Steam install under `local/`; Assembly-CSharp SHA256 `3b6450ffec440e296e586f71c711b195aed144b28d53e1cbb29406d18fef5afb`.
- `tools/build-mcs.sh` built 0.9.5 with Mono 6.12 in Git Bash (`COOP_SKIP_REGEN=1`); coretypes ok. Suites run: Fizzle, Door only (44 ok).
- Unity Mod Manager **0.32.4** was bundled and installed; the installer's text says 0.33.3 whatever is bundled.
- `make-bundle.sh` fails where `zip` lacks `-y` (Gow); made with a Compress-Archive stand-in (then fixed: `zip -qr`). `install.ps1` installed into both copies.
- In the game: both copies start outside the Steam folder (no `steam_appid.txt`; SteamAPI_Init fails), the mod loads with all hooks
  matching (2.1.7b), the bot picks up `run.txt` through one shared `autotest` folder (a junction in each copy).
  Each logs a NullReferenceException in `BugReportCanvas.OnEnable` at start.
- Not tested: anything past the main menu (no co-op save on this machine).
- Blueprint list (guid, type, name; 74,038 rows, 5.0 MB) made from `sharedassets1.assets` into `local/blueprint-names.tsv`.
- Later the same day, first bot runs on Windows over localhost, no screen control, from a new-game save (party of one):
  `hookcheck` 24 passed 1 failed (`precheck-expect ready-or-slow` right after joining: "slow connection (479 ms)", the copy still Settling),
  `mirror` 28/0, `motion` 35/0. `spawn-dialog` and `spawn-fight` mostly skipped: they need more than one party member.
- Mono 6.12 is installed under Program Files on C: and is not on PATH.
- The new game itself was started through screen control; the save was made by the owner.
- One crash seen in the host copy while the game was quitting (after the mod's goodbye); not looked into.
