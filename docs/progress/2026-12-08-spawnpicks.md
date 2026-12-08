# 2026-12-08 spawnpicks: random picks in a spawner's actions pair by spawner

Scene scan row 3 (docs/risks/scene-scan.md, Medium). The Lostlarn Keep spawners run a `RandomAction` in their own
`SpawnActions` that puts one of the illusion shapes on the new unit. 31 of them make the later FakeMaegarGroup waves,
and 20 share one name. With "scriptrolls", a roll outside an area round was paired by the element's name in the area
plus a count of runs. Every spawner with that list shares the element, so a wave whose spawners ran in another order on
a joined copy took each other's picks.

What changed (switch `spawnpicks`, on by default, must match on every copy; acts only with `scriptrolls` on):
- `src/Spawnpick.cs` (game-free): the subject of a roll inside a spawner's actions is the plain subject plus the
  spawner's scene id, so each spawner has its own count. Too long falls back to the plain count.
- `src/Game/GameBridge.Spawnpick.cs`: prefix and postfix on `UnitSpawner.Spawn()` (2.1.7b IL: it runs `SpawnActions`
  synchronously, under a `SpawnedUnitData` context) open a scope with the spawner's id. `ScriptSiteFor`
  (`GameBridge.Arearound.cs`) uses it outside area rounds.
- Bot words `spawnpick-state`, `spawnpick-run`, `spawnpick-buffs`; scenario `tests/scenarios/lostlarn-illusion.txt`
  (host in scene-id order, joined copy in reverse).

Ran: `tools/build-mcs.sh` (`coretypes: ok`), whole suite (see the PR). Never run in the game.
