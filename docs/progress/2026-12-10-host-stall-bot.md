## 2026-12-10 — host-stall "hang" in q940g001: two test-bot faults, no host freeze

Logs: PC chunk q940g001 (main 9e3c674, guard-detect then host-stall), `local/logs/a-q940g001.log` (host) and
`b-q940g001.log` (joined copy). The overnight sort listed host-stall as HUNG and asked whether the host froze.

What the logs show:
- No freeze. The host has no "stall watch" line; its only long frames are the scenario's own `H stall 15` and
  `H stall 40`. No negative-level step ran in the chunk, so the energy-drain revive loop (#926) is ruled out.
- Fault 1 (joined copy's bot): `do` lines were matched with `StartsWith("rejoin")`, so `rejoinhold-mark`,
  `rejoinhold-expect noholds|noload|resumed` and `rejoinhold` were taken for `rejoin`: the copy left for 5 s and rejoined
  on every one of them and answered "ok: left and rejoined". The scenario's checks never ran.
- Fault 2 (host's bot): after `H stall 40` the joined copy counted the host lost (30 s), held, and came back by itself
  10 s later (attempt 2: "rejoin hold: back with the host after 10.1 s"), which is the behaviour the scenario checks.
  But the host's bot saw it gone before step 62 and ended the run ("the client left before step 62", "stopped early").
- The runner (`tools/fullsuite/fullsuite.py`) lists any run that is not "finished" as HUNG-OR-CRASHED for the scenario
  it stopped in, even when the host's bot wrote the reason; that is why this read as a host freeze.

Fixes (thread "hoststall"):
- `Hostfreeze.IsRejoinStep`: only a first word of exactly `rejoin` leaves and comes back (TestBot's client loop).
- `Hostfreeze.ClientAwayAfterStall`: a host `stall N` with N ≥ 25 s (near the joined copies' 30 s lost-host time) lets
  the joined copies be out of the session for 180 s after it (the bot's existing `_clientAwayUntil`), so their own
  reconnect is not a failure; a short stall gives none. The `PlayerCount < 2` check is unchanged, so on a table of 3-4
  the run still stops only when every joined copy is gone past the allowance.
- `fullsuite.py`: `stuck_state` makes the stopped-in scenario FAIL (with the bot's FAIL line) when the result file says
  "stopped early" and has a FAIL step of it; no result file, or the stall watch's "the host's game froze", stays a hang.
- `tests/scenarios/host-stall.txt` header: it has now run once in the game (not passed yet).

Tests: `tests/HostfreezeTest.cs` `RejoinVerb` and `HostStall` (two bots over TCP with the fake game: the host's frame
stops 40 s, the joined copy loses it, holds and reconnects 10 s after the host runs again, as in q940g001). Before the
fix it failed as on the PC (4 leaves; "the client left before step 4"; "stopped early"); after it the run finishes 7/0.
`fullsuite.py --selftest` 0 failed. Whole suite: see the PR. Not run in the game.

Rerun on the PC: host-stall (alone or after guard-detect); the PC's copy of `fullsuite.py` needs this one for the label.
