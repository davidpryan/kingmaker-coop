## 2026-12-16 — hour-of-rage-late: kill-pool woke no one, so an unhidden defender out of sight never died; check killwake

PC job 2026-12-16-rerun-round10b (main b891e99f): hour-of-rage-late failed at `retry 20 H pool-state BarbarianGateDefenders
expect 0 -> the pool holds 1 (living in game 1, hidden 0, dead 0); members 1 dd3c2896`. Before the kill the pool held
dd3c2896 and f8d0d524 (living in game 1, hidden 1); `kill-pool ... with-hidden` "killed 2 (1 hidden)". The joined copy then
reported `units.oneSided: host only dd3c2896`: the joined copy still has that unit hidden, so dd3c2896 is the fixture's
hidden defender that kill-pool put back in the game, and f8d0d524 (the bot's neutral pool-summon, on both copies) died.

Cause (bot tool fault, not a sync bug): [IL 2.1.7b] GameHelper.KillUnit only sets ForceKill; UnitLifeController ticks only
Game.State.AwakeUnits; SleepingUnitsController.ShouldBeSleeping returns true for every unit with IsInGame false and for a unit
in the fog of war, out of combat, with no orders, unless AwakeTimer >= 0. Setting IsInGame true does not wake it. The gate
defender stood out of sight, so it slept with its mark and never died; the pool stayed at 1 and the area's trigger never ran.
kill-pool was the one bot kill that did not call `BotWakeForDeath` (the full suite 2026-12-09 fix for cleanup/clear-enemies).

- Fix: kill-pool calls `BotWakeForDeath(u)` after each kill; the bot's `summon-kill` too (a summon out of sight would sleep).
- Check: `src/Killwake.cs` + `tests/KillwakeTest.cs`: every `GameHelper.KillUnit(` in src/Game must be followed within 3 lines
  by `BotWakeForDeath(` or an `AwakeTimer`, or carry `// awake: <why>` on its line (party members; the joined copy's death
  path, woken by sleepdeath). Before the fix it listed 6 calls; 4 got a marker, 2 a wake.
- docs/game/README.md: a unit with IsInGame false is always asleep; putting it back does not wake it [IL + run].
- Verified (IL, gamelibs 2.1.7b): GameHelper.KillUnit, UnitLifeController.TickOnUnit/ShouldTickOnUnit,
  SleepingUnitsController.Tick/ShouldBeSleeping, EntityDataBase.set_IsInGame. Guessed: that 5 s awake is enough for the tick to
  apply the kill out of sight (it is for cleanup and clear-enemies, full suite 2026-12-09); which member is which (from the
  oneSided line, not printed by id per state).
- Ran: KillwakeTest 10 ok (1 FAIL before the fix); preflight (gamelibs, real build incl. coretypes) hour-of-rage-late 0 findings;
  whole suite (see the PR).
- PC: rerun hour-of-rage-late, then hour-of-rage-late-4. Bring back:
  `pool-state|kill-pool|LebedaSceneShown|EvilLebedaComes|cutscene|Story flag|oneSided`.
