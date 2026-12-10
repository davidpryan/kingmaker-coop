## 2026-12-10 — game-free checks from run logs and from the game's data (fast-verification gaps B and A)

Two cloud-only checks, built because 9 of 10 combat failures of q886 and the objects-same / reports failures were explainable
from logs and data without a rerun.

- **Run-log fixtures** (`tools/runlog/places.py`, `src/Runlog.cs`, `tests/RunlogTest.cs`, `tests/fixtures/runlogs/q886-reports-places.txt`):
  the 12 distinct state-check differences of q886's logs, replayed against today's state-hash rules. The Vector3 `$type` places
  (the `reports` failure) are hidden by the PR 901 rule (and differ without it); only the buff's `NextTickTime`/`RoundNumber`
  are left open, as the combat entry says. A rule change that opens or closes a place changes that expectation.
- **Game-data checks** (`tools/datacheck/`): every guid, unit, area, buff name and header claim in the 513 scenarios against
  `blueprint-names.tsv`, the dumps and `areas.jsonl.gz`; `# assume:` header lines for facts such as "this buff has
  AttackNearest". 0 findings on main; the selftest (17 cases, made-up data) runs without the data. berserk-round got its two `# assume:` lines.
Not run in the game. Needs: PC reruns unchanged. Next: wire `datacheck/selftest.py` into CI (hangs thread owns tests.yml);
extend savediff after PR 906 merges.
