## 2026-12-08 — automatic host backups before risky moments, and a one-step restore for everyone (switch "autobackup")

A desync should never cost a session's progress. The host's game now keeps its own saves, named `Coop auto backup rolling | chapter | boss area | kingdom event`
(not "Coop sync", so the sync tidy-up leaves them; not the bot's `Coop backup <label>` either), written at the first quiet moment that does not collide with a
handoff save, a player loading or a save being stored. Rules are game-free in `src/Autobackup.cs` (planner, names, tidy-up, newest, boss-area and kingdom-day rules),
the session part is `src/Autobackupsession.cs` (a second file of `partial class Session`), the game part `src/Game/GameBridge.Autobackup.cs`.

| Moment | Rule | Source of the fact |
|---|---|---|
| chapter ends | `Player.Chapter` went up (first sight and a lower number are not moments) | the backup is of the *start* of the new chapter: the game gives no earlier warning |
| irreversible story choice | a conversation or cutscene begins: the **newest backup is pinned** (kept by the tidy-up, up to 3 pins), because the game refuses saves inside one | pre-choice state = the last quiet backup, at most ten minutes old; not a save made at the click |
| kingdom event that fails by itself | kingdom day is 1-2 days before a game-over day of `Calendar.Ladders` | wiki days, `[guess]` |
| boss area | the area name holds a part of `Autobackup.BossAreaParts` or of `autobackup-areas.txt` | `[guess]` from the 413 area names (areas.jsonl.gz); none confirmed in play |
| rolling | every 10 minutes (`Session.BackupRollingSeconds`) | |

At most one backup per 45 s; a moment waits for a quiet moment up to 300 s, then is dropped with a log line. Kept: the newest 3 rolling and 6 other backups, plus up to 3 pinned.
Only manual saves of the exact name and file pattern that the mod noted in `autobackups-made.txt` are ever removed; the save in play never is. The folder is the one the game
uses now: the usual one, or a test pair's own folder when `SaveFolderOverride` is set (the per-pair folder of PR 650 needs nothing more from this change).

**Restore for everyone** (`Session.RestoreLastBackup`, the mod window's "Restore last backup for everyone" with a second click, bot `H backup-restore`): the host loads the newest
backup in its own game; when the game is back in, `RequestHandoff` makes the host's usual co-op save and sends it to **every connected player**, who each load it. No new transfer
path, so it is the handoff's own 3-player and 4-player behaviour (a player still loading or joining gets it from the same handoff). Refused for a joined player, with no backup,
while a save is being written or stored, or while a restore runs.

Bot: `backup-now [rolling|chapter|boss|kingdom]`, `backup-restore`, `backup-list [n | max n | kind]` (ok only when met, for `retry`). Scenarios `backup-rolling`, `backup-events`,
`backup-restore` (need a save; `backup-events` and `backup-restore` change state, so backup first). Tests: `tests/AutobackupTest.cs` (93 checks: names, planner, tidy-up, and a host with two
joined players that makes backups and restores them, all loading the same save).

Built against the 2.1.7b libraries (`tools/build-mcs.sh`), `coretypes: ok`. Not run in the game: whether `SaveManager.CreateNewSave` + `Game.SaveGame` under these names gives the
file names `Manual_<n>_Coop_auto_backup_<kind>.zks` (copied from the solo backup's guess), whether `DlcsaveWrittenPath` finds them, and the area names are all unconfirmed.
Next: a first run of `backup-rolling` and `backup-restore` in the two-copy setup; a design pass on pre-choice saves if the pin turns out too old to be useful; four-player run of the restore.
