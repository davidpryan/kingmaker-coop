## 2026-12-14 — key-companion-death: the failing step was the cleanup "always H revive", not the revive

PC rerun 2026-12-14 (main 93506679), chunk q763451541005: `key-companion-death` 25 passed, 1 failed, "FAIL step 72
[key-companion-death:23]: H revive 1 -> fail: Valerie is not down". The tag's number is the index among the scenario's
non-comment lines (TestBot.Expand, counted from 0): index 23 is `always H revive {fallen}`, the cleanup line, not the
scenario's own `H revive` (index 15). So PR 1001's waits worked: the kill took (`retry 20 H life ... expect Dead` passed),
the revive took (`expect Conscious` passed), both copies agreed and were in step; then the cleanup's revive found her
standing and failed the run. A scenario fault, no mod bug.

- Removed `always H revive {fallen}`: `always H cleanup` already stands up every member the bot downed, dead for good
  included (`GameBridge.Botcleanup.cs`, step 4: ResurrectAndFullRestore / MakeUnitConscious).
- Check: scenariolint `always-revive-after-revive` (an `always H revive <m>` after the scenario's own `H revive <m>`);
  selftest cases always-revive-after / cleanup-only; on the old scenario it gives 1 finding, on all 560 files now 0.
  Triage `revive-not-down` hint names this second cause; docs/scenario-rules.md has the row.
Rerun on the PC: key-companion-death. Not run in the game.
