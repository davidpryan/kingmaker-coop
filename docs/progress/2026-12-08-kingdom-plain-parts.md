# 2026-12-08: kingdom numbers that drifted on joined copies (PR 749 game run)

Thread "Kingdom system tests". Game run of PR 749 (head 44ee01c) on the PC, pair and 4 copies:

- kingdom-long pair: 161 passed, 7 failed. `kingdom-full` showed only `stats` differing after setup (step 26/27)
  and only `econ` differing after Block A (step 57/58), on every joined copy for the rest of the run.
- kingdom-table (4 copies): the three joined copies agreed with each other and differed from the host the same way.
- Cause: the in-place correction (RepairKingdom) already copies the day, the build-point figures, the raven
  visit and the stats, but none of them was in the compared fingerprint (story.kingdom), so a change of only those
  (a stat set on the host, a day's BPPerTurn) never started a correction. The unrest log and the scheduled
  settlement improvement were neither compared nor copied.
- Fix (switch kingdomdeep): parts kday, kecon, kstats, kunrestlog in the fingerprint, all copied in place; the
  correction now also replaces the unrest log (plain records; KingdomState.Unrest's setter adds none, IL) and sets
  ScheduledSettlementImprovement (public setter, IL). No save load for any of them.
- kingdom-long Block B: `kingdom-loads at-most 0` became `at-most 1`: an event from Block A that ends on one of
  those days changes "events", which only the host's save brings (the run's log: "differs in events").
- Open: kingdom-weeks, the host dropped to the menu after kingdom day 42 -> 49 with a NullReferenceException in
  SaveManager.SaveRoutine (a save made in the kingdom area; no Co-op line asked for one). Not yet known whether
  the mod is involved.

Ran: real build (`tools/build-mcs.sh`, coretypes: ok); whole suite (`tools/test-quiet.sh`), count in the commit.
Not yet run in the game.

Later the same day, the kingdom-weeks crash: the full trace puts it at SaveRoutine IL 0x6c9, right after "Finished
wait for threaded save": `Game.Instance.Player.CrossSceneState` with Game.State.PlayerState null, so the game's state
was gone (a load or the menu) while a save was finishing. The host's log named no save then, so Game.SaveGame's
existing hook (Ownsave) now logs one line per save started: type, name, game mode and area. Whole suite again:
195 suites, 7811 ok.

Then, from the PR 749 logs (seen by the "catch up after time skips" thread): "story.kingdom cannot be corrected in
place; loading the host's save instead" 13 times in a row on joined copies. A key refused in place stayed refused
until a fully clean state check, and with the host passing kingdom days a clean check rarely came, so every later
kingdom difference went straight to a save. Likewise the two tries and the 30 s give-up were only reset by a clean
check, so corrections that took, day after day, still ran out. Session now: asking for the host's save clears the
refusals (the save settles that difference; tries are kept, so a stubborn key still goes to the save); a correction
that took gives the key its tries back and, when everything took, restarts the 30 s give-up. Two new Loopback checks
(each failed before its fix). Whole suite: 195 suites, 7813 ok.
