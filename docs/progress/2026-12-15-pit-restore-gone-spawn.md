## 2026-12-15 — pit: the put-back line "area-immortal spawned off" no longer fails on a spawn the scenario already killed

PC rerun 2026-12-15 round 7 (main 5437b8c4, qf8c76c511001): pit 37/1/0, the only failure `always H area-immortal spawned off ->
fail: no unit 'spawned' here (id f056...: not in this area's units, destroyed or never made)`, step 166 [pit:41] (the bot's
index counts script lines without comments from 0: pit:41 is the `always` line, not the main `area-immortal spawned off` at
pit:29, which passed). Every check before it passed: `pit-count 1` on both copies ("3 in a pit here (Valerie OnEdge, Amiri
OnEdge, Harrim OnEdge)"), both expect-same. The scenario's own `kill-enemy` had destroyed the spawn; the put-back line then
found no unit. Scenario/test-bot fault, not a sync bug.

- Bot: `area-immortal <spawned|spawned-prev> ... off` on a spawn this copy recorded that is gone now answers "ok: nothing to
  take off: ..." (game-free rule `Immortalpick.Missing`, `tests/ImmortalpickTest.cs` 5 new checks). Putting protection on,
  a member word naming nobody, or no spawn on record still fail. Covers the same `always` line in roundsave and
  gaze-random-pick.
- Triage: `restore-gone-spawn` (setup) for results from older builds; selftest case.
- Seen but not changed: the units in the pit were the party, not the kobold (the party walked into the pit at the enemy).
  `pit-count 1` counts anyone. Whether the kobold should be the one checked is for a later round.

Game members: none new (BotUnitOrSpawned/_botspawnLastId already used). Ran: ImmortalpickTest; triage selftest 107 0 wrong;
real build (build-mcs, coretypes ok); whole suite `test-quiet: 10460 ok, 0 failed, exit 0, 278 s`. Not run in the game.
PC rerun: pit (and roundsave, gaze-random-pick). Bring back the `always H area-immortal spawned off` line.
