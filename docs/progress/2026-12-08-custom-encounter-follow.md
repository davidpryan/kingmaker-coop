## 2026-12-08 — Custom world-map encounters (RE_Trader*) are followed as a first visit

PC run of `re-trader-pick` (PR 706 / `rolls-stats`): on the host the trader area ran 12 area scripts (one with a random
pick); the joined copy ran 1 and none with a pick. [IL] `GlobalMapRules.EnterEncounter` for `IsCustom` removes the area's
saved state and then `LoadArea(blueprint.AreaEntrance)`, so the area's own `ActivateTrigger`s all run as a first
visit. The joined copy only followed by a plain area change (the old `Describe` sent nothing for custom encounters), so
with the area's saved state present only the `AlsoOnAreaLoad` scripts ran there.
Fix (`GameBridge.Encounter.cs`): `Describe` sends a note with the entrance and no spawns for a custom encounter;
`Rebuild` makes the data from the blueprint; `Enter` removes the saved area state, loads the entrance and does not call
`InitializeOnAreaLoaded` (no spawner data). Switch `encounterfollow`. Not run in the game.
