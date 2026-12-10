## 2026-12-10 — Readiness scorecard by game area, every day (tools/scorecard)

Owner's ask: a data-based scorecard of how close co-op is to playable for 2 and 4 players, by game area, one per day
with an archive and a summary over time. `tools/scorecard/scorecard.py` builds it from the PC result history, the
failure triage of the fixer pull requests and the merged pull requests (README there); pages for 2026-11-27 to
2026-12-09 are in the project files (`scorecards/`). Nothing here ran in the game; the numbers are counts and stated
formulas over earlier game runs. Ran: `python3 -I tools/scorecard/scorecard.py --selftest` (ok) and `tools/test-quiet.sh`
(whole suite: 9377 ok, 0 failed, 241 suites).
