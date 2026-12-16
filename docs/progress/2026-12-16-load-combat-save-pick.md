## 2026-12-16 — load-combat-save: the re-pick after the load could only skip (scenario fault); lint pick-owned-taken

PC job 2026-12-16-rerun-round11 (main 3ed859bc) left load-combat-save hollow at its first step after the load:
"H pick mine 0 owned H -> skip: no party member like '0' controlled by the host (party: Vyleen=C, ...)". Line 30 picks
member 0 and line 31 gives it to the joined player; the load keeps the owners (the run's party line shows Vyleen=C after
it), so a second pick of member 0 "owned H" can never match. A scenario fault from PR 1080, not a sync bug.

- `tests/scenarios/load-combat-save.txt`: the second pick is gone; {mine} from line 30 stays in force (its `.owner` is H
  for the always line, which a re-pick would have changed to C), and `H assign {mine} C` after the load stays.
- Check added: scenariolint `pick-owned-taken` (4 selftest cases). It finds this line and nothing else in the 560 scenarios.
- Tests: scenariolint selftest 162 cases 0 wrong; lint 560 files 0 findings; preflight --static ok; whole suite `test-quiet: 10583 ok, 0 failed, exit 0, 279 s`.
- PC rerun: load-combat-save.
