# 2026-12-10 hollow passes count as not passing

**Why:** five scenarios "passed" on the PC (2026-12-10, main 9e3c674a) while skipping their main steps
(prologue-join, camp-cutscene-interrupt, ch1-thornford-akiros, jaethal-quest-needs-party, gate-area-needs-companion), and the
scorecard counted them as playable passes. Same with ch1-end-chapter-switch (PR 949).

**Changed:**
- `tools/scorecard/scorecard.py`: a latest result PASS-SKIPS is **hollow**: it counts as not passing in Playable 2p/4p
  (in the denominator, like an untriaged failure), has its own column and headline row, and is listed under "Failing now".
  Selftest: a hollow pass halves an area of one clean pass.
- `tools/fullsuite/fullsuite.py`: summary.md lists passes with skipped steps under "HOLLOW" (history already kept them
  as PASS-SKIPS, which never counts as stable).
- With `claude/hollow-setups` (docs/progress/2026-12-10-hollow-setups.md): set-up fixes for 3 of the 5, datacheck rules.
