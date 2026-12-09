# 2026-12-09 — fast runs are the default in the PC runner

Owner's ask: "just do fast runs going forward, with the skipped ones". `tools/fullsuite/fullsuite.py` now runs with the
stable tier on unless `--full` or `KC_TIER=full` is given (before it needed `KC_TIER=stable`). The run prints which
kind it is. Full runs stay for each release and about weekly. Selftest has a case for the default and both overrides.

Ran: `python3 tools/fullsuite/fullsuite.py --selftest` (0 failed) and `tools/test-quiet.sh` (whole suite; see the PR). Not a game run.

Same PR, for the PC thread:
- `tools/overnight/overnight.ps1` runs the scenarios through `fullsuite.py` (fast run each night, `--full` on
  `fullsuiteFullDay`, default Sunday, or with `-Full`) before it starts the soak table; red when the runner's
  summary lists a FAIL or HUNG-OR-CRASHED scenario or it did not finish. `"suite": "table"` keeps the old way. Not run
  on the PC yet, and PowerShell was not available in the cloud to parse it.
- `KC_REF` lets a job plan a PR branch's scenario files (e.g. the spell-resistance and summon table jobs), and such a
  run leaves the pass history and tested-ref.txt alone.
- `classify()` now reads `# players: N`: box-speaker, ch5-dream-party and dlc2-hire-4 went to a pair before and were
  skipped there by the bot ("needs N players").
