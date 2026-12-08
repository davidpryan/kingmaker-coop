## 2026-12-08 — Drophold save checks follow per-recipient cursors (main was red)

- **What**: `DropholdTest` (savecut, savesilent, joinpair; added by #831) was written while the whole save went at the
  slowest recipient's pace. With #774 (n-edge C2) each recipient has its own cursor, so the free recipient can finish
  before the check, and Ann and Cy load before Bo's copy has seen the cut. Both PRs passed alone; together main failed 4
  checks. The checks now ask only that the held recipient's part is unfinished, and wait until Bo's copy has seen the
  cut before checking it keeps no part file. Test-only; no behaviour change.
- **Tests**: whole suite, see the PR. Not a game run.
