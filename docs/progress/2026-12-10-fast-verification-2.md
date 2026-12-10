## 2026-12-10 — Fast verification, round 2: replay corpus, replay host fix, time budget, save diff

Owner's ask: build items 1-4 of the survey (docs/fast-verification.md), investigate 5 and 6 (separate threads).

- **Replay tool fixed** (`tools/replay/Replay.cs`): a replayed host refused every recorded player ("game version differs
  (2.1.7b, the host has 2.1.7)": the fake game's made-up version), so host replays of PC recordings sent 1 message of
  thousands. The replayed copy now takes game, mod, DLC and mod lists from the header: 3280 of 3349 for one recording.
- **Replay corpus** (`tools/replay/corpus.sh`): replays every recording under a folder; `--update` stores normalized
  outputs, `--check` diffs against them. Corpus of 8 PC recordings (2026-12-08/09) in `/mnt/project-files/replay-corpus`
  (not in git: recordings may hold player names); ~2 s. A one-word change to a `Session.cs` log line showed as a diff.
  The 2 joined-copy recordings whose replayed state checks disagreed were traced: both replay gaps, no co-op bug.
  (1) The replay stepped 50 ms at a time and let the bot's "play on" unpause come before the menu pause it answered
  (#251); it now lands a step where `Session.MenuPauseDueAt` says the pause falls due. (2) `DigestFeed` handed out one
  recorded own state summary per ask and fell behind; it now hands out the latest whose time has come. Result: 12 -> 56
  of 57 and 18 -> 22 of 22 checks match; the one left (#48) is a "still settling" count. `SwitchesAsRecorded` sets the
  replayed copy's switches from the header. `corpus.sh --check` no longer stops at the first changed recording.
- **Time budget** (`tools/fullsuite/fullsuite.py`): `worst_seconds()`, `time_limit()` covers the slowest scenario
  failing in full (at most 90 min), `--budget` lists the 26 scenarios the old limit did not cover. `--selftest` covers it.
- **Save diff** (`tools/savediff/`): two `.zks` compared file by file with `StateHashRules.Default()`; 0.3 s on a real
  fixture; `--selftest` in CI.
- **Checklist** (`docs/sync-lessons.md`): repro test first, replay the run's recordings, corpus check for sync PRs.
- **Static preflight** (`tools/preflight/run.sh --static`, `Static.cs`): waited-for log lines still printed by `src/`,
  fixture build/check agreement and header chapters (from the q886 party group's notes). No game files; <1 s; 0
  findings on main and three earlier states (it guards, it did not find old faults). Self-tests in `--selftest`.
- **CI**: shard 0 runs `--static` and `fullsuite.py --budget HEAD --strict` (fails when a scenario's worst case is over
  the 90 min cap).
- **PC runner**: preflight gate before copies start (`KC_PREFLIGHT`, `KC_MANAGED`); `--rerun-failed [<done.tsv>]` runs
  only the last run's failures, each alone after its fixture, into `<KC_OUT>-rerun`. Not yet run on the PC.
- **CONTEXT.md**: "cloud first" paragraph and the new commands; checklist lines in `docs/sync-lessons.md`.
- Not run in the game (nothing here runs in it). Tests: see the commit.
