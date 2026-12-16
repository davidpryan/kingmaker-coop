## 2026-12-16 — loot-body none; spawnpick-run matches parent groups (hollow68: ch5-irovetti-revive, lostlarn-illusion)

PC run 2026-12-16 (job hollow68, main d968183c), both test-side causes:
- ch5-irovetti-revive (20/0/29): `C loot-body {mine} -> skip: no body with anything on it` was the EXPECTED answer (Irovetti at
  1 hit point is not a body), but a skip skips the rest: 29 steps never ran. New `loot-body <m> none` (`src/Lootnone.cs`): no
  body with loot is ok, a body with loot is a FAIL naming it. The scenario uses it.
- lostlarn-illusion (6/0/13): `spawnpick-run FakeMaegar -> skip: no spawner named like 'FakeMaegar'`. The 15 wave spawners in
  LostlarnKeep_Level2 are named after their units (Varn_SatyrMiniboss, ...); FakeMaegarGroup_ActualCR13_ is their parent (scene
  tour). spawnpick-run now matches the spawner's transform path (`Spawnpick.PathMatches`); the trip goes to Level2 only (Level1
  has none of them).

Checks: `tests/LootnoneTest.cs` (also asserts the scenario says `none`), a PathMatches case in `tests/SpawnpickTest.cs`. Real build
+ coretypes ok; preflight on both scenarios 0 findings; datacheck 0. Game members: Transform.parent/.name (Unity), already-used
UnitSpawner/UnitEntityData members only. Not run in the game. PC rerun: ch5-irovetti-revive lostlarn-illusion. Guess to watch:
whether the FakeMaegar spawners are in the scene loaded by `goto-area LostlarnKeep_Level2` (the run's spawnpick-run line says).
