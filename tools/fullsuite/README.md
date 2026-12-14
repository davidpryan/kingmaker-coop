# Full in-game suite on the Windows test PC

`fullsuite.py` runs every scenario on `origin/main` in the game, on the PC's test copies (`docs/test-pairs.md`,
`docs/test-tables.md`): pair chunks on pairs 1-3 (copies a/b, c/d, e/f), table scenarios on copies a-d. It came from the
PC's own `local/fullsuite.py`, `onepair.ps1` and `tablerun.ps1` (first full run 2026-12-09) and is kept here so that
changes to it are reviewed and tested like the rest.

```
python tools/fullsuite/fullsuite.py --selftest                     the planning and blame rules, no game (also in the cloud)
python tools/fullsuite/fullsuite.py <dll> --plan                   what would run, in which chunks, and the estimated time
python tools/fullsuite/fullsuite.py <dll>                          a fast run, the default (stable tier on; results in local/fullsuite/)
python tools/fullsuite/fullsuite.py <dll> --full                   every scenario (before each release, and about weekly)
set KC_MAX_COPIES=6 & set KC_PAIRS=1,2,3 & python ...             six copies: pair 3 beside the table
```

```
python3 tools/fullsuite/fullsuite.py --affected <base> [<ref>]   the scenarios a change needs (cloud or PC), or ALL
python tools/fullsuite/fullsuite.py --seed-history / --stable     fill the pass history from old results / list the stable tier
set KC_TIER=full & python tools/fullsuite/fullsuite.py <dll>       same as --full
set KC_REF=origin/<branch> & set KC_ONLY=sr-roll,sr-wait & python ... <branch dll>   a PR's scenarios with its DLL (no history)
set KC_TABLE=4 & set KC_PRELUDE=feature srwait on & ...          every KC_ONLY scenario as a table of 4, after those lines
set KC_SELECT=changed & python tools/fullsuite/fullsuite.py <dll> only those since the last full run (tested-ref.txt)
set KC_TESTFX=fps 30;quality 0;shadows off;audio off           lighter graphics on every copy (autotest/testfx.txt)
```

### Cloud checks first, then only the failures (2026-12-10)

- **Preflight gate.** Before any copy starts, a run calls `tools/preflight/run.sh --static` (and the full preflight with
  `KC_MANAGED=<Managed folder>`) through bash and mono when the PC has them. A scenario with a finding is left out, with
  the finding as its reason in `summary.md`: it would FAIL in any save and cost a chunk. `KC_PREFLIGHT=off` skips the gate;
  without bash or mono it prints that and goes on. With `KC_DATA=<folder with blueprint-names.tsv and bpdump-out2/>`
  the gate also runs `tools/datacheck/check.py` (names of areas, units, blueprints and quests checked against the game
  data dumps; Python only).
- **`--rerun-failed [<done.tsv>]`.** After fixes land, run only the scenarios whose last state in the last run's
  `done.tsv` was FAIL, HUNG-OR-CRASHED or NO-STEPS, each in a chunk of its own after its fixture-load (a cascade from a
  neighbour does not repeat), with results in `<KC_OUT>-rerun/`. Minutes instead of hours to confirm a batch of fixes.
- **Chunk script shape (q886x030).** The ps1 files sent a script without a line break as `scenarios: <text>`, so a
  one-scenario chunk with no fixture-load line ("include dungeon-run-end"; its fixture comes from its own header) made
  the bot look for a scenario named "include". `script()` now always ends with a line break, the ps1 files take only a
  bare name list as a list, `script_problem()` refuses a misreadable script before it is written (its scenarios are
  recorded NO-STEPS with the reason), and `--plan` checks every chunk's script.
- **Settings guard and environment check (2026-12-10).** q886: a tb-* scenario left turn-based combat on in the copy's own
  settings and every later fight ran turn-based. Now every chunk starts with `H settings-guard reset` / `C* settings-guard reset`
  and the same runs at every scenario boundary: options that differ from `autotest/settings-baseline.txt` (else the game's
  defaults; write it once on a known-good copy with `H settings-guard learn`) are set back, read again, and a reset that does not
  take FAILs naming the option. "settings drift reset: ..." in a result names what the scenario before left changed. Before any
  copy starts, `envcheck.py` checks the copies are there with the mod installed, pair ids and ports agree and differ between
  pairs, no leftover `autotest/lag.txt|slow.txt|table.txt` (`KC_ALLOW_STRAY=lag.txt` for a lag run), `savefolder.txt` inside its
  copy; a problem stops the run (`KC_ENVCHECK=off` skips). Fixtures against the manifest are the existing fixture gate.
- **Time budget in CI.** `fullsuite.py --budget HEAD --strict` fails a pull request whose scenario could need more than the
  90 minutes a chunk can get when it fails (its retries and waits summed); split it or shorten its waits.

Set `KC_RESTORE_DLL` to the standing build that the copies should get back after each chunk (the PC's old scripts
put a fixed worktree build back). Without it the chunk's build stays installed.

## Where the time went on 2026-12-09, and what changed

The first full run (main 9b326b9, 423 scenarios, two pairs, then the tables) took 11.9 h from the first chunk to the
last: 1334 chunk-minutes in 97 chunks. Measured from the chunk files' times and the copies' logs:

| Loss | Chunk time | Change here |
|---|---|---|
| Chunks waiting out their time limit with a frozen host (log silent 3-8 min in, limit 32-52 min) | ~290 min | `watchdog.ps1`: stop when a copy's log is silent for 6 min, when a copy closes, or 60 s after a joined copy's bot gave up (`done-<id>-*.txt` says "stopped early") |
| The same freeze blamed on the wrong scenario and run five times: reload-state froze the host each time, but with no result file the chunk's first scenario (rejoin-dialogue, rejoin-fight, ...) was marked hung and the rest requeued | (inside the line above) | `blame()`: without a result file the host's log names the scenario (`BOT scenario <name>`) and gives the steps that passed |
| Fixed waits after loads: `fixture-load` + `wait 60` idle ~40 s, `backup-load` + `wait 45` ~25 s, ~285 such waits | ~120 min | the bot ends such a wait once every copy is back in step (`QuickSettle` in `src/TestBot.cs`, its own PR) |
| 33 one-scenario chunks, because a new fixture started a new chunk; each chunk boots and closes its copies (~1.5 min) | ~50 min | one chunk loads several fixtures in turn (`chunks()`, `script()`) |
| Pair 3 (e/f) idle all run; copies e/f also idle during the 59 min of tables at the end | ~1/3 of the wall clock | `KC_MAX_COPIES` (default 4, owner's cap 2026-12-09: two pairs, or the table alone); with 6 and `KC_PAIRS=1,2,3` pair 3 runs beside the table |
| Long chunks started late (a 42 min chunk began 3 h before the end) | tail of the run | longest first, from `times.tsv` (the result files' `SCENARIOTIME` lines) |
| 20 s pause after boot, 12 s before killing the copies | ~8 min | 10 s and 8 s |

Expected with all of it, at the default cap of 4 copies (two pairs, the tables alone): about 8-8.5 h for the same 423
scenarios (from 11.9 h): ~2 h from the watchdog and the right blame, ~1 h from the shorter waits, ~0.5 h from fewer
restarts. With 6 copies (`KC_MAX_COPIES=6`, `KC_PAIRS=1,2,3`) about 5.5-6.5 h. Less again when the hangs and set-up
faults of `fullsuite/full-suite-result-2026-12-09.md` are fixed. Not yet measured in a run: the first run on this
runner should note its own total in its summary.

## Selective runs (test impact analysis)

`affected()` maps the files changed since a base to scenarios: a changed scenario (and those that include it); a
rule or game file by the switches and threads it names (`switch "x"`, `Thread "x"`), its own name and the bot verbs it
handles (`w[0] == "verb"`), against each scenario's `# features:` line, name and verbs. A core file (`Session.cs`,
`TestBot.cs`, `Main.cs`, `GameBridge.cs`, `src/Net/`, ...) or a file that maps to nothing selects everything, and a
smoke set (`precheck`, `hookcheck`, `save-load-cross`, `n-join`) always runs. Docs, tests, tools and the generated hook
list select nothing beyond the smoke set. On the eight merges before 2026-12-09 21:00 it picked 4-5 scenarios for two of
them and everything for six (core files or unmapped ones): it is a per-PR check, not a replacement for the nightly
full run.

## Stable tier (owner's ask, 2026-12-09)

Fast runs are the default since 2026-12-09 (owner's ask): the tier is on unless `--full` or `KC_TIER=full` is given.
It leaves out most scenarios that keep passing. Every run appends each scenario's result to
`local/test-history.tsv` (`--seed-history` fills it once from the result files already in `local/autotest*/`). A
scenario is **stable** when its last `KC_STABLE_RUNS` (1 since 2026-12-10, owner's rule: "don't rerun ones that pass
in the previous round"; it was 3) results are all a clean PASS: no failed and no skipped step. In a run with the tier on:

- failed, hung, no-steps, skipping and new scenarios always run, so a default run is mostly a rerun of the failures;
- the 1/`KC_STABLE_EVERY` (1/5) of the passed ones that ran longest ago run, so each comes back at least every fifth run;
- drift guards: a passed scenario that the change since the last full run touches (`affected()`) runs, and so does one
  whose last result is older than `KC_STABLE_DAYS` (7) days. A core-file change (`Session.cs`, ...) selects no extra
  ones (it would select all of them every time); the rotation and the age limit cover it.

`python tools/fullsuite/fullsuite.py --stable` lists the passed set. With 183 clean passes in the run of 2026-12-09
(~190 scenario-minutes), the next default run leaves out about four fifths of them (~150 scenario-minutes).

Risk: a regression in a passed scenario that no change selection names (a core file) is found up to four runs or seven
days later. Run `--full` before each release and about weekly.

## Pair first (owner's ask, 2026-12-13)

In the game runs of 2026-12-07..12, most real bugs were found by two-copy pair scenarios; the tables found the bugs
that need three or four copies (host frame lag on dice waits, remote cast queues, summon ids, the 4-copy soak's
one-sided deaths). A table holds all four copies while it runs, so in a non-full run a table port (`x-4`, `x-3`) waits
while its pair version `x` is in the same run: the fix is checked on the pair first, and the table comes back in the
next run after the pair passes (its failing history keeps it selected). Tables with no pair version (`n-*`, `turns-4`)
and tables whose pair passed run as before. `--full` / `KC_TIER=full` (a queue job's `--force`) runs both; `KC_PAIR_FIRST=0`
turns the rule off. Under the cap of 4 the pair chunks also run before the tables (`KC_TABLES_LAST`, default 1), so
the pair results come back first; the total time is the same. 4-player coverage stays: failing tables without a pair twin every run, passed tables in the 1-in-5
rotation and after 7 days, everything in the weekly full run.

## Lighter graphics (to measure)

`KC_TESTFX` writes `autotest/testfx.txt` before the copies start; a copy with the bot on caps its frame rate (vsync
off), sets the quality level, turns shadows and sound off, and puts them back every 5 s if the game changes them
(`src/Testfx.cs`, `src/Game/GameBridge.Testfx.cs`). In the 2026-12-09 logs each copy drew about 90 frames a second;
six copies share one GPU. Not yet run in the game. A cheap A/B: `KC_TESTFX_PAIRS=2` gives it to pair 2 only, so one
run compares the two pairs' minutes per scenario (`times.tsv`, the chunk `.out` times) before using it everywhere.

## Rules

- Never the owner's real install or saves: only the test copies under `local/` (AGENTS.md).
- A chunk restarts its copies, so a scenario that leaves the game in a bad state harms only the rest of its chunk;
  `switches-master.txt` is copied into every copy before each chunk for the same reason.
- `LAST` scenarios (they end the game) and `LONG` ones run in chunks of their own.
- A scenario whose header asks for `autotest/lag.txt` ("... lag.txt on both copies containing: 400 150 10 256":
  lag-heavy, lag-moderate, gaze-random-pick) runs alone on a pair with that lag.txt written (`onepair.ps1 -Lag`), and
  the steps of the scenarios it includes count under its own name. Before 2026-12-10 (q886) they ran in normal chunks
  without lag and were listed as "no steps".
- `# Needs: ONE copy` (scene-tour, a dump tool of several hours) is left out of the suite; run it by hand.

## Recordings of failing chunks (2026-12-10)

A chunk with a FAIL or a hang keeps its copies' session recordings: `save_recordings()` copies every
`Mods/KingmakerCoop/logs/recordings/rec-*.bbx` written during the chunk into `<KC_OUT>/rec/<chunk>/<copy>/` (the copies
keep only their newest five, so the next chunks would push them out). Replay them in the cloud with `tools/replay`
(`docs/fast-verification.md`, item 2). Checked by `--selftest`; not yet seen in a PC run.

## Time budget (2026-12-10)

`worst_seconds()` adds up a scenario's waits, whole retry windows and `expect-instep` limits (and those of what it
includes): how long it runs when it fails slowly. `time_limit()` now gives a chunk at least its slowest scenario's worst
case beside the others' known times (at most 90 min), so a chunk that is only failing slowly is not cut off and blamed
as a hang. `python3 tools/fullsuite/fullsuite.py --budget [<ref>]` (cloud or PC, no game) lists the scenarios the old
limit did not cover (26 on 2026-12-10).
