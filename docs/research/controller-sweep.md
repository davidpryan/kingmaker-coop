# Game controllers and namespaces the mod neither hooks nor names: a sweep (2026-12-18)

Question: the earlier sweeps went by save data (`never-synced.md`), by randomness and clocks (`unhooked-drift.md`) and by
level scripts (`scripted-actions.md`). Which parts of the game's *running* code are left: the controllers the game ticks
every frame, and whole namespaces the mod never touches?

Method (game-free, rerun with `tools/ctlscan/run.sh /mnt/project-files/gamelibs`): Mono.Cecil over the 2.1.7b
`Assembly-CSharp.dll` lists every `IController` (88), the game modes each is registered for (read from the IL of
`GameModesFactory.Initialize`), the hooks on it (`hooks/hooks-2.1.7b.txt`), whether `src/` names it, and what its
methods write (rules made, setters, events raised, facts, conditions and commands). The same tool counts, per game
namespace, the types `src/` names and the members it hooks. Each controller neither hooked nor named (47) was then read
in the IL (`tools/driftscan/run.sh <Managed> il <Type>::`) and its writes checked against the corrections the mod already
has. Game data: `bpdump-out2/cutscenes.jsonl.gz` and `scene-tour/scene-tour.jsonl.gz` in the project files. Tags:
**[IL]**, **[code]** (read in the mod), **[data]** (game data dump), **[guess]**. Nothing here was run in the game.

## Verdict

**No new High or Medium sync gap.** Every controller the mod does not hook either only touches the screen, or writes
unit state an existing correction already carries, or is dead in 2.1.7b's data. Three Low items and two dead paths are
listed so nobody reads them again. The improvement that came out of this round is unrelated to the game: the test
shards (below).

## Controllers that write game state, and what already carries it

| Controller | Writes [IL] | Carried by [code] |
|---|---|---|
| `UnitActionController`, `UnitCombatCooldownsController`, `TurnBasedCommandCancelController` | action cooldowns, `PreviousCommand`, command start/interrupt; TB: interrupts a party unit's attack or cast on an offensive action outside a turn-based fight | orders are relayed and their outcomes are the host's; the host's turn-based setting wins (#379) |
| `UnitTicksController`, `UnitBuffsController`, `ItemsEnchantmentController` | each unit's round tick, buff ticks and ends, timed enchantments | `buffends`, `MatchBuffs`, `itemenchant`, `factdata` (round counters) |
| `UnitActivatableAbilitiesController` | toggles' `TimeToNextRound`, start/stop | `toggles`; ability uses by `castcheck`/`castfix` |
| `MagusController`, `TouchSpellsController` | spell combat / spellstrike buffs, `RuleCastSpell` of a held touch, `UnitPartMagus` times | the attack order runs on both copies, its outcomes are the host's; buffs by `MatchBuffs`. The held touch charge is `never-synced.md` row 7 (Low) |
| `UnitHelplessController`, `UnitSwallowWholeController`, `UnitGrappleController` (named only), `UnitForceMoveController` | Helpless condition from the unit's state, swallow/grapple conditions, forced-move positions | `buildcheck` conditions, `factdata` "hold.*" keys, snapshots for positions |
| `UnitMemoryController` | attack factions, group memory, surprise time | snapshot `AttackFactions`; combat entry is the host's (`combatentry`) |
| `SummonedUnitsController` | summons follow their master, `ForceKill` when the summon's time is up | `summonids`, snapshots, deaths from the host |
| `PartyEncumbranceController` | `Player.Encumbrance`, each unit's encumbrance (from items) | inventory corrections; `buildcheck` compares encumbrance |
| `RegionalBuffController` | kingdom region buffs on the party on the world map (`RegionBasedPartyBuff`, `LocationRadiusBuff`) | `MatchBuffs`; the kingdom state itself by `kingdom`/`kingdomdeep` |
| `AllUnitsSleepingController` | `IsSleeping` on the world map and kingdom screens | `sleepdeath` for the one case where it matters |
| `UnitValidationController` | repairs a party member's group id and an item's holding slot; otherwise only logs | same repair on every copy (it reads the copy's own state) |
| `GameOverIronmanController` | deletes the Iron Man save on game over | co-op in an Iron Man game already gets a warning (`src/Ironman.cs`) |
| `DungeonLeaderboardController` | Beneath the Stolen Lands score (damage, kills, chests, time) | per copy, by design: each player's own score. Damage the copy skips is not counted there [guess: cosmetic] |

Screen, camera, sound and input only (no game state): `AreaTransitionsController` (transition visibility),
`EntityVisibilityForPlayerController`, `InteractionHighlightController`, `MapObjectProximityController`,
`UnitAnimationController`, `UnitHandEquipmentController` (weapon models), `UnitLineOfSightCacheController`,
`UnitMimicController` (hides the mimic's chest model), `ProjectileHitController`, `CutsceneUIHideController*`,
`CameraController`, `KingdomCameraController`, `PointerController*`, `RealtimeLightsController`, `TbmPauseController`,
`OffensiveActionsController` (raises an event only), `UnitConcentrationController`, `UnitWearinessController` and
`UnitCombatEngagementController` (tick parts whose results the corrections above carry). `KingdomController`,
`CutsceneController`, `EntityDestructionController`, `PartyBantersController`, `GroupCommandsController` and
`AbilityExecutionController` are covered through the members the mod hooks inside them (kingdom days, cutscene start
and end, unit destruction, dialogs, commands, ability outcomes), not by name.

## Dead in 2.1.7b's data

- **Stalker** (`StalkerUnitController`, `Player.Stalker`): after a random-encounter fight, a unit that ran away earlier is
  spawned at an area exit and attacks a random party member (own `SpawnUnit`, own `LinqExtensions.Random`, no
  `scriptunits` pairing) [IL]. The only writer is `UnitRunAway.DoRunAway` when the cutscene command `CommandMoveUnit` has
  `BecameStalker`; all 2,594 `BecameStalker` values in the cutscene dump are `false` [data]. Nothing to do.
- **`UnlockableFlagTrigger`** (`Kingmaker.View.Triggers`, a map-object component that fires a scene event when a story
  flag is unlocked): in no scene of the scene tour (0 of the tour's components) [data]. A joined copy that takes the
  host's flags by correction would never fire it, but nothing uses it.

## Low items left as they are

| # | Item | What can happen | Why left |
|---|---|---|---|
| 1 | **April Fools' load joke** (`FirstAprilJokeModel`) | On 1 April (the computer's local date), from the 3rd to 6th in-game load of a **quick or Iron Man save** in one game run, `Game.LoadGame` does not load: it shows a joke window and loads only when it is clicked [IL] | The mod's own loads use manual saves (`CreateNewSave`), so a joined copy's catch-up never meets it. Only the host's own F9 loads and the bot's `load-save quick` can, and only on that day. If an unattended run is planned for 1 April, keep `load-quicksave` out of it or expect one held load |
| 2 | Achievements (`Kingmaker.Achievements.Logic`) | Each copy unlocks achievements from what its own game sees; a copy that skips an outcome may miss one, or get one the host did not | Steam achievements are each player's own; cosmetic |
| 3 | Inspection knowledge rolls (`InspectUnitsController`), random NPC looks (`UnitLogic.Customization`), formations (`Kingmaker.Formations`) | Different per copy | Screen only, or each player's own choice (formations, `never-synced.md` row 16) |

## Namespaces with no hook and no named type (game code only, 8+ methods)

`View.Roaming` (positions by snapshots), `TurnBasedMode.Controllers` (`CombatAction`, the turn-based action bar's
bookkeeping; the turns themselves are hooked in `TurnBased.Controllers`), `Achievements.Logic` (Low 2),
`TurnBased.Utility` (zero-delta-time scopes), `Dungeon.Leaderboard` (above), `UnitLogic.StatusEffect` (status icons),
`Kingdom.Rules` (`RuleMakeRoll`, `RuleCalculateBPGain`, `RuleCalculateBuildingCost`: kingdom days run on the host,
`kingdom`/`kingdomdeep`), `FirstAprilJoke` (Low 1), `UnitLogic.Customization` and `Formations` (Low 3),
`View.Triggers` (dead, above). None needs a fix.

## Also found this round (not game code)

- **Test shards:** `tools/test-quiet.sh --par 4` left shard 0 idle after LoopbackTest's own checks (84 s) while the
  other three ran 217-294 s. Shard 0 now takes its share of the suites (`Suites.AssignShards`, `tests/ShardsTest.cs`):
  the whole suite went from 298 s to 236 s in a cloud container; CI's seven shards are also split over all seven.
- **Issue #495** (bot `log-seen` matching its own failure line; `party-ask` with a fixed party index) is fixed on main
  (`Botsteam.OwnBotLine`, `{newcomer}` in `party-ask.txt`) but still open.
