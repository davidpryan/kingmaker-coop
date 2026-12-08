## 2026-12-08 — Dungeon DLC stages stay the host's (COVERAGE row R9, switch dungeonkeep)

- Read the Beneath the Stolen Lands stage code with Cecil (`docs/research/dungeon-random.md`): layout, packs and chest
  loot come from `DungeonRandom` seeded by the saved `PlayerDungeonState.m_Seed`; traps, their DCs, secret doors, shrines
  and chests from unseeded `UnityEngine.Random` in `DungeonStageInitializer.Initialize`, which runs on the first load of
  a stage on whichever copy loads it. `scripttravel` + `travelsave` already give the joined copy the host's made stage;
  the gap was `travelfollow` (the host could not save on arrival) making the joined copy build its own stage.
- New switch `dungeonkeep` (client, opt-in list, on): `FollowHost` does not follow into a dungeon stage this copy has not
  made and waits for the host's save. Rule `src/Dungeonkeep.cs` + `tests/DungeonkeepTest.cs`, game part
  `src/Game/GameBridge.Dungeonkeep.cs` (no new hook), one line in `GameBridge.Travelsave.cs`.
- Bot words `dungeon-fingerprint` (read-only) and `dungeon-deeper`; scenario `tests/scenarios/dungeon-deeper.txt`
  (fixture `dungeon-stage`, needs the DLC on both copies; SKIPs without).
- Not changed: the pack-death loot / vendor slots of `UnitPartEndlessDungeon` (unseeded, runs on the joined copy).
- Tests: whole suite with COOP_TEST_PORT_OFFSET=6000 (result in the commit message); real build with coretypes: ok.
  Never run in the game.

Review follow-up (same day): "made here" compared only the stage's area, but the DLC uses one area for several stages.
A stage now counts as made here only when the area AND the stage number are the host's; the host sends its stage with
the travel note ("stage", from the optional `Dungeonkeep.IDungeonStageGame`), and an unknown host stage is never taken
as made here. Twin `dungeonkeep_area_only` caught; LifeTest checks the stage reaches the client's game. Not run in the game.
