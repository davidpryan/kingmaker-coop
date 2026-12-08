# Beneath the Stolen Lands: where a dungeon stage gets its random numbers (COVERAGE row R9)

Read 2026-12-08 with Mono.Cecil from the 2.1.7b `Assembly-CSharp.dll` (namespace `Kingmaker.Dungeon`). [IL] unless
marked; nothing here has run in the game. The risk row: `docs/risks/blueprint-scan-random.md` row 9 (branch of #654).

## Two random sources

- **Seeded: `DungeonRandom`** (`Kingmaker.Dungeon.Utils.DungeonRandom`, a struct with its own generator).
  `PlayerDungeonState.Seed` returns `m_Seed`, and when it is 0 makes one from `Guid.NewGuid().GetHashCode()` and keeps
  it. `m_Seed` is `[JsonProperty]`, so it is in the save; `Player.DungeonState` is a fresh `PlayerDungeonState` in
  `Player..ctor` (seed 0). From `(seed, stage)`: the stage's area (`GetStageEnterPoint`: setting by `"setting"`
  generator, area by a `"target_area"` shuffle of `BlueprintDungeonRoot.EnterPoints`), and in `DungeonGenerator.Stage`
  the rooms, the enemy packs (`GenerateEnemies`, `RandomizeUnits`, `DungeonArmySettings.GetRandomUnitInternal`) and the
  chest loot lists (`GenerateLoot`, `RandomizeMainChestLoot`, `RandomizeLoot`, `RandomizeItem`). Same seed and stage
  number: the same result on every copy.
- **Unseeded: `UnityEngine.Random`** in `DungeonStageInitializer`: `Initialize` shuffles the trap places
  (`LinqExtensions.Shuffle`) and hides the ones not used; `SpawnTrap` picks the trap (`LinqExtensions.Random`), spawns it
  with a new `Guid`, and rolls its perception and disable DC (`RandomizeSkillCheckDC`: `Random.Range`);
  `SetupSecretDoors` shuffles which doors are secret; `InitializeLoot` shuffles chest places, picks loot carriers
  (`Random`, `Random.Range`); `SpawnShrine` and `SpawnChest` pick their blueprints by `Random`. Two copies that each run
  `Initialize` get different traps, DCs, secret doors, shrines and chests even with the same seed, and different ids.
- Also unseeded, not part of stage making: `UnitPartEndlessDungeon.HandleUnitBecameFinallyDead` (when a pack's last
  unit dies: vendor slots `AddItemsToVendors`, the final boss portal, and the pack loot `PackSpawnLoot` entries chosen
  with `Random.value` and spawned as map objects). It runs on a joined copy when the death correction kills the unit.
  Not changed here; listed for a later row.

## When a stage is made, and on which copy

- `Game.LoadArea` (private) queues `OnAreaLoaded` as a step, before `MatchTimeOfDay`, the game's after-entry autosave and
  `AreaLoadingComplete`. `OnAreaLoaded` calls `DungeonStageInitializer.HandleAreaLoaded`: in a `BlueprintDungeonArea`
  and only while `PlayerDungeonState.StageArea` is not the loaded area, it calls `Initialize` (which reads `Stage` and
  `Seed`) and `EnterStage` (sets `StageArea`, theme, camera). So a stage is made once, on its first load.
- `ActionGoDeeperIntoDungeon.RunAction`: experience, drops the current area's saved state, `NextStage` (`Stage + 1`,
  `StageArea = null`), `Game.LoadAreaForce(GetCurrentStageEnterPoint(), 2)`. `ActionEnterToDungeon` sets `Stage` and
  loads `GetCurrentStageEnterPoint()`.

## What the mod already did (main, 2026-12-08)

- `scripttravel` (on by default): the joined copy's own `ActionEnterToDungeon` / `ActionGoDeeperIntoDungeon` are left to
  the host (prefix in `GameBridge.Scripttravel.cs`), so it does not load the next stage itself.
- `travelsave`: the host's co-op save is queued in the prefix of `AreaLoadingComplete`, i.e. after the `OnAreaLoaded`
  step, so it holds the made stage (seed, stage number, `StageArea`, spawned units, traps, chests). The joined copy loads
  it; `StageArea` equals the loaded area there, so `Initialize` does not run again [IL + code; not run].
- The gap: when the host's game refuses that save (IsSaveAllowed false in the loading screen) the host tells the others
  the enter point after 8 s and `travelfollow` makes them load it by themselves (`FollowHost`). Into a dungeon stage that
  load ran `Initialize` on the joined copy, with its old stage number (the go-deeper was left to the host) and its own
  random numbers: a different stage, other ids, so the host's object and unit corrections found nothing to apply until
  the host could save.
- Earlier notes: NOTES.md (2026-12-07 dungeon line), `docs/research/data-scan-rows-4-14.md` row 14,
  `docs/research/rng.md` (DungeonRandom row).

## Change (switch `dungeonkeep`, client, on by default as the other opt-ins)

`FollowHost` asks `DungeonkeepRefuses` (`src/Game/GameBridge.Dungeonkeep.cs`, rule in `src/Dungeonkeep.cs`): into a
`BlueprintDungeonArea` this copy has not made (its `StageArea` is another), it does not follow and waits for the host's
save; the session's existing line "Could not follow the host into ... ; you stay here until the host's save comes" is
shown. Off: it follows and logs that it plays its own version of the stage. No new hook.

Scenario `dungeon-deeper` (fixture `dungeon-stage`, needs the DLC on both copies) compares a stage fingerprint
(bot word `dungeon-fingerprint`: stage, area, seed, hashes of units, map objects in or out of the game, traps with
their DCs, loot) before and after the host goes one stage deeper (`dungeon-deeper`).

## Open

- Whether the host's arrival save is ever refused on entering a stage (only then does the change matter) [guess: rare].
- With `scripttravel` off the joined copy runs go-deeper itself and makes its own stage until the host's save comes:
  that switch's off behaviour, left as it is.
- The pack-death loot and vendor slots above.
