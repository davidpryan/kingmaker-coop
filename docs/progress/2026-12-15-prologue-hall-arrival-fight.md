## 2026-12-15 — build-prologue-hall: end the mansion's arrival fight before the save; scenariolint arrival-fight, triage save-in-combat

PC fixture job 2026-12-15-build-fixtures3 (main 3627e180): `retry 30 H fixture-save prologue-hall` failed 15 tries with
"the game cannot be saved now (... game mode Pause, the game's own save check says not allowed; in combat True ...)".
After `goto-area JamandisMansion_Enter` the party is in a fight the area starts, and the game refuses every save in combat.
prologue-hallway-trap was SKIPPED for want of this fixture.

Cause: fixture recipe (set-up). Not a sync bug.

- Fix: after arrival the host kills the enemies near the party (`H clear-enemies 80`, the game's own kill) and the bot's
  cleanup ends the fight (`retry 60 H cleanup fight`) before `expect-instep` and the save. The header says so (the fixture is
  no longer "no fight ran"). Guessed: that the trap corridor's traps are untouched by the kill (they are map objects).
- Checks: scenariolint `arrival-fight` (a save after `goto-area` into a place listed as starting a fight on arrival, with no
  `clear-enemies` / `cleanup fight` between; 3 selftest cases; it found this recipe and nothing else in 560 scenarios) and
  triage label `save-in-combat` (class setup; the chunk is in tools/triage/testdata, selftest 109 scenarios 0 wrong).
- Ran: scenariolint selftest 0 wrong, 0 findings; preflight --static and full preflight (gamelibs) on the recipe, 0 findings;
  datacheck 0 findings; whole suite (see the commit).
- `always H cleanup` added (BotTest #323: a scenario that kills with clear-enemies puts back with an always line).
- PC: a fixtures job with build-prologue-hall, then prologue-hallway-trap.
