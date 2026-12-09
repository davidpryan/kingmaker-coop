## 2026-12-09 — Waits after a load end once every copy is back in step (speed)

Measured on the PC's full-suite run of 2026-12-09 (main 9b326b9, 423 scenarios, 11.9 h from first chunk to last;
logs in the PC's `local/fullsuite` and `local/logs`): a `fixture-load` with its two loads and the save sent to the
joined copy took about 20 s, then the script's `wait 60` ran on for about 40 s more with both copies in step;
`backup-load` + `wait 45` the same with about 25 s idle. The scenarios hold 135 such waits after loads (fixture-load
1545 s, backup-load 3355 s, handoff 796 s, load-save 270 s in all) and the full-suite runner adds a `wait 60` after
each of its ~150 fixture loads.

Change (`src/TestBot.cs`, `QuickSettle`): a `wait N` right after an `H fixture-load / backup-load / load-save / handoff`
step ends once the host is in the game, no save is being made, sent or loaded, and every joined player is InStep,
held for 5 s and at least 8 s after the wait began. N stays the ceiling; any other wait is unchanged;
`autotest/fullwaits.txt` turns it off for a run. The bot logs `wait N after <verb> ended after X s`.

Expected: about 2 h of chunk time per full suite (roughly 45-60 min of wall clock on two to three pairs). Not yet seen
in the game: the first PC run on this build should compare the SCENARIOTIME lines and the pass list with the run of
2026-12-09; if a scenario fails only with the early end, put `fullwaits.txt` in its run or lengthen its own step.

Tests: `BotTest` (new check group "settle": early end after backup-load, full wait after other steps and with
fullwaits.txt); whole suite before the commit (count in the commit message).
