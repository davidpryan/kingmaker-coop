## 2026-12-08 — Save bases as a set (risk sweep F, finding U2, option a)

- **Problem (read in code):** with "savedelta" on, each joined copy kept one earlier host save. A save sent to one
  player alone (resync, story repair, refused level-up) moved that player to another base, and the next hand-over to
  all found "the players keep different earlier saves" and sent the whole file to everyone.
- **Change:** `src/Savebases.cs` (game-free). A joined copy keeps its last `Savebases.Keep` = 3 host saves in its
  session folder (the newest under `kept-host-save.bin` as before, older ones as `kept-host-save-<sha256>.bin`; files
  beyond three and stray ones are removed at each push, all of them when the session ends or the parts are refused).
  `savedelta.have` now carries `shas` (all kept, newest first) beside `sha` (the newest, what older builds send and
  read). The host checks each against the saves it sent that player (last 8), keeps the confirmed set, and builds the
  parts against the newest save every recipient keeps (`Savebases.NewestCommon`); whole only when none is common.
  When a save goes to a player, the host stops counting that player's oldest confirmed save (the copy drops it).
  The joined copy picks the kept save by the base hash at the head of the payload (both in the frame and on the save
  worker).
- **Not changed:** a newly joined player still has no save in common with the others, so the first hand-over to all
  after a join is still whole (option b, one stream per base group, would be needed for that). Per-recipient cursors
  (C2) untouched.
- **Tests:** new suite `Savebases` (unit checks plus a host with three joined copies, and a save-worker variant with
  2 MB saves). With the old choice (each player's newest base only) the 3-joiner checks fail ("whole: the players keep
  different earlier saves"); with the change they pass. Disk use on a joined copy: up to three saves instead of one.
- **Not run in the game.** Suggested bot check: a 3-joiner session, `resync` from one player, then travel, then
  `save-delta parts` on the host.
