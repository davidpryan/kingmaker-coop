## 2026-12-13 — PC queue: jobs batched into one run, builds reused; tables wait for their pair version

- Review of the test pipeline (owner's ask: speed first, then resume the cadence). The PC queue ran one job at a time,
  each with its own build and its own boots, so a two-scenario job left the second pair idle; 16 jobs were queued, two pairs
  of them with the same scenario lists.
- `tools/pcqueue/pcqueue.py`: ready scenario jobs with the same ref, table size, prelude, environment and time limit run as one
  batch (one build, one fullsuite run over the union of their scenarios, up to 40); each job keeps its own `RESULT.json`
  (new field `batch`), a `done.tsv` cut to its scenarios and a state from those alone. `min_sha_after` is checked per job.
  A commit already built is reused from `local/pcqueue/builds/<sha>/` (newest four kept). Off: `batchJobs` / `reuseBuilds` false.
- `tools/fullsuite/fullsuite.py` `pair_first()`: in a non-full run a table port (`x-4`, `x-3`) waits while its pair version
  runs in the same run. Evidence (progress files 12-07..12-11): of 12 real bugs with a known copy count, pairs found 5, tables 7
  (hostlag, remote-keepqueue, summonids, rejoinunits, reload-state freeze, soak #744/#745), both 1. Tables do find bugs pairs
  cannot, so they are not dropped: only a table whose pair is failing waits (6 of the 28 not-clean tables today).
  `--full`/`KC_TIER=full` and `KC_PAIR_FIRST=0` run both.
- Tests: `pcqueue.py --selftest` ok (new batch and build-reuse checks), `fullsuite.py --selftest` 0 failed, whole suite
  `tools/test-quiet.sh --par 4` 10077 ok, 0 failed (cloud). Not yet run on the PC: takes effect when the runner's
  tools checkout is updated.
