# 2026-12-10 triage: header-check failures (line -1) were invisible

**Step:** sort the 13 untriaged failures of the Dec 9 -> 10 round (sorting: project file `sorting/2026-12-10-failure-sort.md`).

**Found:** `tools/triage/triage.py` read `FAIL step N [scenario:line]` only with a line >= 0. A scenario's header checks
(fixture-chapter, the start-mode check) report line -1, so those FAILs were skipped: a scenario whose only FAIL was its
header check was not listed at all (5 of the 13 untriaged: camp-cutscene-interrupt, ch1-thornford-akiros,
gate-area-needs-companion, jaethal-quest-needs-party, prologue-join), and others were judged by a later cascade line.

**Changed (the check for this mistake):**
- line -1 is parsed; the `wrong-fixture` rule also matches `fixture-chapter N -> fail: chapter M`;
- a scenario that counts a failure but has no FAIL line is listed as `fail-line-missing` (never silent again);
- log fact `copies have different switches (switches.txt)` (the host's "must change: switch ..." line; rules-midsession in q15);
- testdata `full-2026-12-09-preamble.out` + 7 expected lines; 22 q886 expectations move to the header-check cause they
  had hidden (wrong-fixture, tutorial-esc-menu, mode-not-start; reload-state now shows its host-freeze line).

**Tests:** `tools/test-quiet.sh` 9646 ok, 0 failed; `triage.py --selftest` 103 scenarios, 0 wrong. No game code changed.
