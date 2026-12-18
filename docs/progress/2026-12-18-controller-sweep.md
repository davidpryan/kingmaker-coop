## 2026-12-18 — Controller and namespace sweep (no new sync gap); test shard 0 now takes suites (--par 4: 298 s -> 236 s)

Audit asked by the owner ("check if any parts of the game code haven't been covered"), on top of the save-data,
randomness and level-script sweeps. New tool `tools/ctlscan/run.sh <Managed>` (Mono.Cecil, game-free): every game
`IController` (88) with its game modes from `GameModesFactory.Initialize`, its hooks, whether `src/` names it and what it
writes; and per game namespace, named types and hooked members. The 47 controllers neither hooked nor named were read in
the IL. Result in `docs/research/controller-sweep.md`: **no new High or Medium gap**; each writes either screen-only
state or unit state an existing correction carries. Dead in 2.1.7b's data: the Stalker spawn (all 2,594 `BecameStalker`
values false) and `UnlockableFlagTrigger` (in no scene). Low and left: the April Fools' load joke (1 April, 3rd-6th
in-game load of a quick or Iron Man save waits for a click; the mod's own loads are manual saves), achievements per
copy, inspection rolls and NPC looks. Nothing here was run in the game.

Test speed: with `COOP_TEST_SHARD` (CI and `tools/test-quiet.sh --par`), shard 0 ran only LoopbackTest's own checks and
then sat idle (84 s locally, 240 s in CI) while the other shards ran 220-320 s. `Suites.AssignShards` now gives shard 0
its share too, starting from `LoopbackOwnWeight` (+ `CiToolsWeight` when `CI=true`, for the tool checks only CI runs on
shard 0). New suite `ShardsTest`: every suite on exactly one shard for 2-15 shards, local and CI, the same split from any
order, shard 0 takes suites, the slowest shard no heavier than before (by weight). Measured in a cloud container:
`--par 4` whole suite 298 s -> 236 s, 10869 ok, 0 failed. `docs/ci.md` updated.

Also: issue #495 is fixed on main (`Botsteam.OwnBotLine`, `{newcomer}` in `party-ask.txt`) but still open.
