## 2026-12-10 — Fast verification, round 2: replay corpus, replay host fix, time budget, save diff

Owner's ask: build items 1-4 of the survey (docs/fast-verification.md), investigate 5 and 6 (separate threads).

- **Replay tool fixed** (`tools/replay/Replay.cs`): a replayed host refused every recorded player ("game version differs
  (2.1.7b, the host has 2.1.7)": the fake game's made-up version), so host replays of PC recordings sent 1 message of
  thousands. The replayed copy now takes game, mod, DLC and mod lists from the header: 3280 of 3349 for one recording.
- **Replay corpus** (`tools/replay/corpus.sh`): replays every recording under a folder; `--update` stores normalized
  outputs, `--check` diffs against them. Corpus of 8 PC recordings (2026-12-08/09) in `/mnt/project-files/replay-corpus`
  (not in git: recordings may hold player names); ~2 s. A one-word change to a `Session.cs` log line showed as a diff.
  Seen: in 2 of 4 joined-copy recordings, replayed state checks disagree with the recorded ones; not traced.
- **Time budget** (`tools/fullsuite/fullsuite.py`): `worst_seconds()`, `time_limit()` covers the slowest scenario
  failing in full (at most 90 min), `--budget` lists the 26 scenarios the old limit did not cover. `--selftest` covers it.
- **Save diff** (`tools/savediff/`): two `.zks` compared file by file with `StateHashRules.Default()`; 0.3 s on a real
  fixture; `--selftest` in CI.
- **Checklist** (`docs/sync-lessons.md`): repro test first, replay the run's recordings, corpus check for sync PRs.
- Not run in the game (nothing here runs in it). Tests: see the commit.
