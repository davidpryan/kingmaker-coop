## 2026-12-15 — dungeon-shrine: walk to the stage's altar (pick takes a distance); scenariolint pick-random-area, triage no-object-near

PC fixture job 2026-12-15-build-fixtures3 (main 3627e180; dungeon-stage now builds, dungeon-deeper and dungeon-pack-loot
pass): dungeon-shrine failed at `C pick {mine} altar -> fail: no usable object named like 'altar' within 40 m of Valerie`.

Cause: scenario set-up. The fixture is the first stage the seed picks (Area_Dwarf_1 in that run); the stage areas keep a
`DungeonLocator` "Shrine" per room (areas dump, some empty), so the altar is in a room of its own and need not be within the
bot's fixed 40 m of where the party arrives. Not a sync bug.

- Fix: the bot's object pick takes a distance, `pick <member> <name> [metres 1-400] [or-none]` (game-free
  `Pickobject.StripMetres`, 8 new checks in PickobjectTest; the game part only reads the number). The scenario clears the
  stage's enemies (`H clear-enemies 300`, `retry 60 H cleanup fight`), lists objects within 300 m and has the joined player's
  character walk to the nearest altar (`C pick {mine} altar 300`, `wait 60`). A stage with no altar at all FAILs at the pick,
  a set-up fault. Guessed: that one stage holds an altar often enough; that 60 s covers the walk.
- Checks: scenariolint `pick-random-area` (an object pick with no distance on a fixture whose manifest area is `*`; it flags
  the old scenario, 3 selftest cases) and triage label `no-object-near` (class setup; chunk in tools/triage/testdata).
- Ran: PickobjectTest; scenariolint selftest 0 wrong, 0 findings; triage selftest 0 wrong; preflight full (gamelibs, real
  build) on the scenario 0 findings; whole suite (see the commit).
- The clear-enemies gets `always H cleanup` (BotTest #323: what a scenario changes is put back by an always line).
- PC: rerun dungeon-shrine (fixture dungeon-stage).
