# 2026-12-18 - gap close-out: stale gap list checked, lag-four-home-4 ran without lag, nightly goes through the queue

The gap list handed to this round was older than the PC history. Checked against `pc-queue` results:
- **ui-inv-drag**: PASS 25/0/0 on 2026-12-17 (job 2026-12-17-gap-rerun3, main e88d931b, after #1129). The earlier "still worn"
  failures were the drop aimed at a full or refilled stash slot (TEST-FAULT), not a game or mod bug. Ruled out.
- **vendor, traps, fight**: PASS with every step on 12-13 (vendor, traps) and 12-09/12-15 (fight). The 12-08 skips and the four
  "no living enemy" failures are fixed set-up faults.
- **Nightly**: the Task Scheduler task KingmakerCoopOvernight was disabled on purpose on 12-10 (it does not know the queue and
  could drive the same copies). Nightly runs are queue jobs (`kind suite`, stable tier). None had been submitted since 12-15, which is
  why no report appeared; `local\overnight\latest.md` is only written by the old task. Submitted 2026-12-18-nightly.
- **Never run in the game**: negl-drainwake (guard of switch drainwake; submitted, after the nightly) and lag-four-home-4.

## Fault found: lag-four-home-4 ran without lag (SETUP-ERROR)
Its header says "lag.txt on the HOST copy", but `lag_of` only matched "on both/every copy", and `tablerun.ps1` had no `-Lag`. A table
chunk therefore never wrote lag.txt and the scenario only repeated its three included scenarios on a fast link.
Fix: `lag_of` also reads "the HOST copy"; fullsuite passes `-Lag` to a one-scenario table chunk; `tablerun.ps1` writes lag.txt into the
shared autotest folder (every copy reads it at session start) and removes it in `finally` and when no lag is asked.
Check that would have caught it: fullsuite selftest line "a table scenario that names the HOST copy gets its line too".

Ran: fullsuite --selftest 0 failed; scenariolint 584 files 0 findings; whole suite `tools/test-quiet.sh --par 4` 10856 ok, 0 failed.
Not run in the game. Next: queue lag-four-home-4 (table 4) once this is on main; castcheck still SKIPs (Vyleen has no ability resource on
the early fixture).

## Nightly every night
`.github/workflows/nightly-submit.yml` (08:30 UTC daily, or by hand) writes `jobs/<date>-nightly.json` (kind suite, stable tier, main)
to `pc-queue` with `pcqueue.py submit`; the PC runner takes it when idle. It replaces the disabled Task Scheduler task, which did not
know the queue. First scheduled run: the night after this merges (2026-12-18's job was submitted by hand). Not run yet: check
`pcqueue.py status` tomorrow for `2026-12-19-nightly`.
