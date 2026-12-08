## 2026-12-08 — Loading existing saves into a co-op session: bot words and four scenarios (thread "saveload")

Question: does co-op work when the host loads a save the mod did not write (a single-player save, the game's quicksave
or autosave, an older save)? Reading the code first: the mod writes no state into game saves (its own files are
`Coop sync*`, `Coop auto backup*`, `Coop fixture*`, `Coop handed over*` saves and ledger files in the mod folder), so
"mod state initialising cleanly" is the session's state after `Game.LoadGame`. What was missing was any way for a
scenario to load such a save: `fixture-load` and `backup-load` find only the mod's own named saves, and nothing read which
save was in play.

Added (nothing ran in the game; the real build against the 2.1.7b dlls compiled and ended `coretypes: ok`):
- `src/Saveload.cs` (game-free, `tests/SaveloadTest.cs`): which save to pick (newest or second newest of a kind, never one
  whose name starts with "Coop ", main campaign unless a DLC campaign is named), the `save-kinds` report line and the
  `loaded-save` verdict.
- `src/Game/GameBridge.Botloadsave.cs`: bot words `save-kinds` (read-only: counts per kind, newest of each, saves of an
  older file format, DLC campaign saves), `load-save <manual|quick|auto|import> [older] [campaign <name>]` (host), and
  `loaded-save <kind>` (the save the game says is in play is of that kind and not the mod's own).
- Scenarios `load-quicksave`, `load-autosave`, `load-manual-plain`, `load-older-save`: back up, load, expect the joined copy
  to follow, compare flags and quests, give an order from player 2, make the mod's backup of the new state, restore it,
  go back to the first backup.

Read in the code, found sound and left alone: the tidy of old co-op saves and backups removes only saves that the mod's ledger
names, whose name and file pattern are the mod's own, so a player's saves from before the mod are never candidates
(`CoopSaveRules`, `Autobackup.ToRemove`).

Open, for the game runs (PC thread): (1) `SaveInfo.SaveType.IronMan` and `ForImport` saves: the mod never mentions the
iron-man mode; a host in it may be refused the mod's own manual saves. `save-kinds` shows whether such saves exist; a run in an
iron-man game is the only way to know. (2) `SaveInfo.CompatibilityVersion`: whether the host loading a save of an older file
format and re-saving it as a co-op save reaches the joined copy unchanged; `save-kinds` marks older-format saves
("older-format"). (3) Mid-combat saves: the scenarios start out of combat; a save made in combat needs the host to load
into a fight and the joined copy to follow (`load-save` works on any save; add a combat quicksave and a scenario line).
Not covered here by choice: DLC ownership mismatch (every player owns the same DLC), saves from older mod versions beyond the
above (the mod keeps no versioned state in saves; the ledger files are plain lists of paths).

Tests: `Saveload`, `Bot`, `Wiring` suites pass; whole suite 6838 ok, 0 failed (cloud, Mono).

Follow-up (same day):
- Iron Man: decided to warn, not block and not support. `src/Ironman.cs` and `GameBridge.Ironman.cs` read
  `Player.UISettings.IronManMode` every 5 s in a session and add one warning to the window and log that co-op needs saves the
  game refuses in that mode. Changing the game's mode or refusing to host would be a bigger change on a guess; the real effect
  (does the mod's save fail?) is still unknown and needs one iron-man run.
- `load-combat-save` (a quicksave made in a fight) and `load-varnhold-save` (a Varnhold's Lot campaign save, loaded by name with
  `load-save manual campaign Varnhold`) added; older-format saves are marked in `save-kinds` ("older-format"). None run in the game.
