# Scripted actions and level scripts on player 2's copy

Audit of 2026-12-01 (researcher c2), against main 8cce6d3 and the 2.1.7b libraries. **Nothing here has run in the
game.** Each verdict comes from reading the game's IL (reflection over `Assembly-CSharp.dll`) and the mod's source.
No blueprint files were available, so this page cannot say which Kingmaker scenes use an action. It says only what
the action does and what the mod does about it.

Issues filed from this audit: #386 (bug), #387, #388, #389.

## Top risks

1. **Health and damage triggers never fire on player 2's copy (#386, bug).** `UnitHealthTrigger`,
   `EvaluatedUnitHealthTrigger`, `DamageTypeTrigger` and `DamageToMapObjectTrigger` listen to
   `IDamageHandler.HandleDamageDealt`. The only place that raises it is inside `RuleDealDamage.OnTrigger`, and the mod
   skips that call on a joined copy (`OutcomePrefix`). Boss-phase actions (a wave arrives, a cutscene plays, a wall
   breaks) happen on the host only. Hit points, sides, items, flags and quests come back through the corrections.
   Spawned units, cutscenes and hidden or destroyed things do not.
2. **Units made by scripts have no shared id (#389).** `Spawn`, `Summon`, `SummonUnitCopy`, `RecruitInactive`,
   `ShowExCompanion` and `ContextActionSpawnUnlinkedMonster` run on both copies and make units with a new random id
   on each. They are matched only in a fight, by blueprint within 20 m (`PairSummons`). Outside a fight the one-sided
   repair asks for a host save, at most 2 per session. A wave only the host spawned is never made on player 2's
   copy, so it stays invisible for the whole fight.
3. **Each copy rolls its own dice in scripted branches (#387).** `RandomAction`, `RollSkillCheck` and
   `RollPartySkillCheck` outside conversations, the random-target context actions and the kingdom rolls all use the
   copy's own dice. Only conversation skill checks use the host's result.
4. **Lists behind host-rolled objects run on the host only (#388).** These are skill-check objects, hidden caches,
   locks and traps. Player 2's copy takes over the object's state but never runs the list.
5. **Area changes from scripts are not guarded on player 2's copy.** `TeleportParty`, `EnterKingdomArea`,
   `CapitalExit` and the dungeon actions call `Game.LoadArea` on whichever copy runs them. Most of their triggers
   (conversations, cutscenes) run on both copies, so both travel and the host's travel save follows. A trigger that
   fired on player 2's copy only would move player 2 alone. Not filed: no trigger that fires on player 2's copy
   alone was found, apart from the dice branches in #387.

6. **Items and gold given by a list on player 2's copy were reported as pick-ups (#538, 2026-12-06).** The totals
   ("items/gold/XP" below) are the host's, but player 2's belongings tick took any gain for a pick-up there and
   the host took the same again from nearby loot. Switch `rewardhost` (on by default) leaves gains made inside an
   action list out of that report. Fake game only so far.

Lingering area spells (`ContextActionSpawnAreaEffect`) are not a new risk: each copy makes its own effect, its
damage is the host's, and its buffs are matched. Already covered by #221 (saves per copy, buff stacks and durations
in #324) and #262 (pits).

## How player 2's copy treats a scripted action

An action list (`ActionList.Run`) runs on player 2's copy whenever its trigger fires there. The mod does not skip
action lists as a whole. The autonomy log (`GameBridge.Autonomy.cs`, switch `autonomy`) only counts them. What the
mod does skip, or put right afterwards:

| What | On player 2's copy | Code |
|---|---|---|
| `RuleDealDamage` / `RuleHealDamage` (every damage or heal action) | `OnTrigger` skipped; hit points come from the host's snapshot | `OutcomePrefix` (`InstallCoreHooks`), `OutcomeLeftToHost`, `ApplySnapshot` |
| Ability damage and its healing (`RuleDealStatDamage`, `RuleHealStatDamage`) | skipped, host's values copied (#219) | `AbilOutcomePrefix`, `AbilLeftToHost` |
| `ContextActionSpawnMonster` (summons) | skipped; the host's summon is made here with the host's id | `SpawnMonsterPrefix`, `ActionLeftToHost`, `OnHostSummon` |
| `ContextActionKnockdownTarget`, `RuleCombatManeuver` | skipped only with the opt-in switch `prone` | `ProneKnockdownPrefix`, `ProneManeuverPrefix` |
| `DialogController.StartDialog` (the `StartDialog` action and click dialogs) | refused; the host's `dialog.start` opens the conversation; answers come from the host | `DialogStartPrefix`, `OnDialogStart`, `OnDialogAnswer` |
| `RuleSkillCheck` in Dialog mode | the host's pass/fail (`dialog.check`) | `BeforeSkillCheck` |
| Map-object use that would roll (trap, disarm, skill-check object, hidden cache, lock) | skipped; the host rolls; object state copied | `OnInteract`, `OnTriggerTrap`, `ApplyObject` |
| Perception of hidden objects | skipped; the host's reveal is applied and raises `OnEntityNoticed` here | `AllowPerceptionRoll`, `ApplyObject` |
| Kingdom day, world-map reveals, item identification, game-over check, camp encounters | host only | `LocalKingdomDayPrefix`, `LocalMapRevealPrefix`, `LocalIdentifyPrefix`, `GameOverPrefix`, camp hooks |
| Mercenary creation, respec | refused here | `PlayersCustomCompanionPrefix`, `PlayersRespecPrefix` |
| Non-party unit orders (`RunCommand`, `AttackCommand`, AI) in the default and pause modes | cancelled here; the host relays its own | `OnLocalRun` (cutscene and dialog modes are left alone) |

Afterwards, the host's state is written over player 2's copy as follows (these are the abbreviations in the
"Put right afterwards by" column):

- **HP**: hit points, death and revival, from every snapshot (`ApplySnapshot`).
- **position**: snapped to the host's when past the tolerance.
- **side**: faction, sent only while the unit is in combat; attack factions when they are not the blueprint's
  (`MatchCombat`, `MatchAttackFactions`).
- **combat**: in or out of combat.
- **buffs\***: buffs by blueprint, only for party members and units in combat (`MatchBuffs`; stacks and durations
  are not compared, #324).
- **items/gold/XP**: party inventory counts, gold and party experience, set to the host's totals (`ApplyInventory`).
- **flags**: story flags, copied in full (`ApplyFlags`).
- **story->save**: chapter, hours, levels, party, roster, quests and kingdom are story keys (`GetDigest`). A
  difference asks for the host's save at a quiet moment.
- **objects\***: map-object states the host sends (revealed, trap, unlocked, door, lever or device, hidden cache,
  skill-check object). An object's in-game state (`HideMapObject`) is not among them.
- **pair\***: a host unit with no local id is paired with a local unit of the same blueprint within 20 m, only while
  the host sends the blueprint (in combat or player faction) (`PairSummons`).
- **one-sided->save**: a living non-party unit on one copy only for 10 s asks for a host save, at most 2 per session,
  600 s apart (`Onesided`, `Session.OneSidedLastResort`).
- **host's travel save**: the save made in the host's loading screen (`Travelsave`).
- **n/a (local)**: has no state shared between copies.
- **none**: nothing puts it right.

## Entry points: does the trigger fire on player 2's copy?

Found as every caller of `ActionList.Run` and every type with an `ActionList` field in 2.1.7b.

| Entry point | Fires on player 2's copy? | Notes |
|---|---|---|
| `ScriptZone.OnUnitEnter/OnUnitExit`, `ScriptZoneTrigger`, `BlueprintScriptZone.EnterActions/ExitActions` | yes, from that copy's own unit positions; with switch `zonehost` (2026-12-07) no: the host's enters and exits (`ScriptZone.AddUnit/RemoveUnit`) run here once each | positions are close but not equal; an edge crossed only on one copy fires only there (without `zonehost`) |
| `AreaDidLoadTrigger.OnAreaActivated`, `BlueprintAreaPreset.StartGameActions` | yes, on player 2's own area load or save load | |
| `UnitDeathTrigger`, `AnyUnitDeathTrigger`, `EvaluatedUnitDeathTrigger`, `CompanionUnrecruitTrigger`, `DeathActions`, `UnitPartEndlessDungeon` | yes, a little later: the death comes from the host's correction | |
| **`UnitHealthTrigger`, `EvaluatedUnitHealthTrigger`, `DamageTypeTrigger`, `DamageToMapObjectTrigger` (via `InvisibleKittenComponent`)** | **never** on their own; with the opt-in switch `healthtrig` the host's firing (`trigger.fired`) runs the same list here once | #386 |
| `EvaluatedUnitCombatTrigger`, `CombatStateTrigger` | yes, when `MatchCombat` or the game puts the unit into or out of combat | |
| `ActivateTrigger`, `DeactivateTrigger`, `CustomEventTrigger`, `UIEventTrigger`, `TimeOfDayChangedTrigger`, `SummonPoolTrigger`, `CompanionRecruitTrigger` | yes | |
| `ItemTrigger`, `ItemInContainerTrigger`, `LootComponent.HandleItemsRemoved/OnLootClosed` | yes; on player 2's copy also when the inventory copy adds or removes items | |
| `GenericInteractionTrigger`, `DeviceInteractionTrigger`, `DoorInteractionViewTrigger`, `ActionsOnClick`, `SpawnerInteractionActions` | yes when the use runs here (own click, or the host's relayed order); door/lever of another player's character: no (`OnInteract`) | |
| **`InteractionSkillCheck.OnInteract`, `SkillCheckInteractionTrigger`, `TrapObjectView.TriggerTrap/Interact`, `BlueprintTrap.TrapActions/DisableActions`, hidden caches, locks** | **no, host only** | #388 |
| `MapObjectPerceptionTrigger`, `PerceptionTrigger.OnEntityNoticed` | yes, when the host's reveal is applied | `PerceptionTrigger.HandleUnitSpotted` comes from each copy's own stealth rolls (#216) |
| `SpellCastTrigger`, `ManeuverTrigger`, `ActionsOnBuffApply`, `AddFactContextActions`, `NewRoundTrigger`, `BuffSaveEachRound`, `AddIncoming/OutgoingDamageTrigger`, `AddInitiator*Trigger`, `AddTarget*Trigger`, `AbilityEffect*`, `AbilityAreaEffectRunAction`, `AreaEffectPit` | yes (each copy runs its own abilities and buffs) | damage, healing and summons inside them follow the table above; `OnEventDidTrigger` handlers of a skipped `RuleDealDamage` still run (Harmony skips only `OnTrigger`), so the rule's result fields are not filled in (read, not run) |
| Dialog: `BlueprintDialog.StartActions/FinishActions`, `BlueprintCue.OnShow/OnStop`, `BlueprintAnswer.OnSelect`, `BlueprintBookPage.OnShow`, `DialogOnClick.NoDialogActions` | yes: player 2's copy plays the host's conversation and answers | skill checks: host's result; any other dice: own (#387) |
| Cutscenes: `CommandAction.OnRun`, `CommandResolveRankUp`, `CommandCustomLoadingScreen` | yes: `PlayCutscene` runs on every copy that runs its trigger | the watcher only logs; catch-up is off (#364) |
| `QuestObjective.HandleTimePassed`, `QuestObjectiveCallback`, `TimedObjectiveTrigger`, `ObjectiveStatusTrigger` | yes | quests are a story key |
| `RestTrigger`, `AddRestTrigger`, `OverrideCampingAction`, `BlueprintCampingEncounter`, `RestController.Stop` | camp: host only (player 2's copy gets `rested` and the save after the camp); `FakePartyRest` from a conversation runs on both | |
| Kingdom: `KingdomEvent.Start/Resolve/RunFinalResults/RecurIfNeeded`, `KingdomBuff`, `EveryDayTrigger`, `BirthdayTrigger`, artisans, `KingdomAIRunner` | host only for the kingdom day (`LocalKingdomDayPrefix`); actions from conversations run on both | kingdom is a story key, held while the kingdom screen is open (#268) |
| `LocationData.Reveal`, `LocationRevealedTrigger` | world-map reveals are host only (#263); reveals from scripts run on both | |
| `UnitAggroFilter.ActionsOnAggro`, `UnitGuardController`, `UnitInPitController` | yes, from that copy's own unit state | |
| `AreaTransitionGroupCommand.ExecuteTransition` | host only (player 2's exit clicks are relayed, `RelayExit`) | |
| `UnitDescriptor.PostLoad`, `AddPostLoadActions`, `BlueprintPlayerUpgrader` | yes, on every load | |
| UI: `DetachGroupManager`, `TutorialWindow`, `RestCampController`, console UI contexts | on the copy whose window it is | |

## Every action type

All 319 `GameAction` subclasses in 2.1.7b, grouped by namespace. "Runs here too" means the action runs on player 2's
copy whenever its list runs there (see the entry points above). Risk words flag what the task asked about: creates
or removes units, changes sides, items, gold, experience, starts combat, moves units, changes area, cutscene,
dialog, rolls dice, party, damage or death, map objects. "What it does" is from the IL of `RunAction` (calls up to
three levels deep, read by hand for every flagged action). For unflagged presentation actions it is a summary.

| Action | What it does (IL) | On player 2's copy | Put right afterwards by | Risk |
|---|---|---|---|---|
| **Achievements** | | | | |
| `ActionAchievementIncrementCounter` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `ActionAchievementUnlock` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| **Assets.UnitLogic.Mechanics.Actions** | | | | |
| `ContextActionPlaySound` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `ContextActionResetAlignment` | alignment | runs here too | none (party: party.<bp> keys report only) |  |
| `ContextActionSwarmAttack` | per-unit mechanics Nested lists: `AttackActions`. | runs here too | partly (castcheck report; door #220) |  |
| `ContextActionSwitchDualCompanion` | dual companion swap (one in, one out) | runs here too | story->save (party) | **party** |
| **Designers.EventConditionActionSystem.Actions** | | | | |
| `ActionChangeAlignment` | alignment | runs here too | none (party: party.<bp> keys report only) |  |
| `AddCampingEncounter` | camp encounter list | runs here too | none (camp is host-only) |  |
| `AddDialogNotification` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `AddFact` | facts and buffs | runs here too | buffs* (party and units in combat; features: none) |  |
| `AddFatigue` | fatigue | runs here too | none |  |
| `AddItemsToVendor` | vendor stock/prices | runs here too | vendor stock copied when trading | **items** |
| `AddObjectiveStartTime` | quest book | runs here too | story->save (quests) |  |
| `AddPremiumReward` | DLC reward items (needs the DLC on each copy) Nested lists: `AdditionalActions`. | runs here too | items/gold/XP | **items** |
| `AddUnitToSummonPool` | summon-pool bookkeeping | runs here too | none |  |
| `AdvanceUnitLevel` | AdvanceExperienceTo on one unit | runs here too | items/gold/XP (XP), story->save (levels) | **experience** |
| `AlignmentSelector` | alignment | runs here too | none (party: party.<bp> keys report only) |  |
| `AnimatorSetIntVariable` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `AreaEntranceChange` | changes an area's entrance | runs here too | none |  |
| `AttachBuff` | facts and buffs | runs here too | buffs* (party and units in combat; features: none) |  |
| `AttachBuffDiceFormula` | buff with rolled duration | runs here too | buffs* (by blueprint, not duration: #324) | **rolls dice** |
| `AttackCommand` | adds attack faction, issues UnitAttack | runs here too (the order: kept only in cutscene/dialog mode; else the host's relayed order) | side, combat | **starts combat** |
| `CameraToPlayer` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `CameraToPosition` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `ChangeAreaAmbience` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `ChangeUnitName` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `ClearBlood` | view-only | runs here too | n/a (local) |  |
| `CloseDoor` | door state | runs here too | objects* | **map objects** |
| `Conditional` | control flow (runs nested actions) Nested lists: `IfTrue`, `IfFalse`. | runs here too | (nested) |  |
| `ControlCompanionList` | party split/merge | runs here too | story->save (party) | **party** |
| `CreateCustomCompanion` | Player.CreateCustomCompanion (mercenary, costs gold) Nested lists: `OnCreate`. | runs, but its effect is refused here (PlayersCustomCompanionPrefix; #312) | story->save | **party, gold** |
| `CreaturesAround` | runs nested actions on a set of units Nested lists: `Actions`. | runs here too | (nested) |  |
| `CustomEvent` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `DamageParty` | RuleDealDamage | runs here too (its rule results are host's) (OutcomePrefix skips RuleDealDamage.OnTrigger) | HP | **damage/death** |
| `DealDamage` | RuleDealDamage | runs here too (its rule results are host's) (OutcomePrefix skips RuleDealDamage.OnTrigger) | HP | **damage/death** |
| `DebugLog` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `DeleteUnitFromSummonPool` | summon-pool bookkeeping | runs here too | none |  |
| `Destroy` | removes a unit (party: RemoveCompanion) from the game | runs here too | one-sided->save / story->save (party) | **removes or hides units** |
| `DetachBuff` | facts and buffs | runs here too | buffs* (party and units in combat; features: none) |  |
| `DisableInteraction` | device/lock/interaction state | runs here too | objects* (some) | **map objects** |
| `DisableMapObjectInteraction` | device/lock/interaction state | runs here too | objects* (some) | **map objects** |
| `DoNotGiveExperienceOnDeath` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `EnableMapObjectInteraction` | device/lock/interaction state | runs here too | objects* (some) | **map objects** |
| `EnterKingdomArea` | Game.LoadArea / Teleport into or out of the capital Nested lists: `TriggerAfterAuto`. | runs here too (not blocked) | host's travel save | **changes area** |
| `EvaluatedTrapCastSpell` | RuleCastSpell (traps: the trap actor casts) | runs here too (traps: TriggerTrap is skipped here, so only on the host) | HP, buffs* | **rolls dice** |
| `FadeOutAndDestroy` | view-only | runs here too | n/a (local) |  |
| `FakePartyRest` | RestController.StartScripted (heals, restores) | runs here too | rests are copied from the host (AfterRest) |  |
| `FinishCutsceneCommand` | stops a cutscene | runs here too | none | **cutscene** |
| `GainExp` | GameHelper.GainExperience for the party | runs here too | items/gold/XP (XP) | **experience** |
| `GameOver` | Player.GameOver | runs here too | game-over screen -> asks the host's save |  |
| `GiveObjective` | quest book | runs here too | story->save (quests) |  |
| `GlobalMapTeleport` | moves the world-map party marker | runs here too | story.map (#214) | **moves units** |
| `GlobalMapTeleportLast` | moves the world-map party marker | runs here too | story.map (#214) | **moves units** |
| `HealCrippled` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `HealDamage` | RuleHealDamage | runs here too (its rule results are host's) (OutcomePrefix) | HP | **damage/death** |
| `HealParty` | RuleHealDamage | runs here too (its rule results are host's) (OutcomePrefix) | HP | **damage/death** |
| `HideEntityView` | view-only | runs here too | n/a (local) |  |
| `HideFogOfWar` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `HideMapObject` | MapObjectView.SetInGame | runs here too | none (not among the copied object states) | **map objects** |
| `HideUnit` | unit IsInGame on/off, interrupts its orders | runs here too | one-sided->save (living non-party) | **removes or hides units** |
| `HideWeapons` | view-only | runs here too | n/a (local) |  |
| `ImportSaveFromDLCCampaign` | DLC import of characters Nested lists: `OnImport`. | runs here too | story->save | **party, creates units** |
| `IncrementFlagValue` | unlockable flags | runs here too | flags |  |
| `InterruptAllActions` | interrupts a unit's orders | runs here too | none |  |
| `ItemAddVendorTable` | vendor stock/prices | runs here too | vendor stock copied when trading | **items** |
| `ItemGive` | creates an item into the player's inventory (may equip it) | runs here too | items/gold/XP | **items** |
| `ItemGiveToLoot` | adds items to a container | runs here too | none (each copy adds the same) | **items** |
| `ItemGiveToUnit` | adds an item to a unit's inventory | runs here too | items/gold/XP (party inventory only) | **items** |
| `ItemRemove` | removes items or spends money | runs here too | items/gold/XP | **items, gold** |
| `ItemRemoveFromLoot` | removes items from a container | runs here too | none | **items** |
| `ItemRemoveFromUnit` | removes or unequips items | runs here too | items/gold/XP, equipment | **items** |
| `ItemRemoveVendorItemsByCheck` | vendor stock/prices | runs here too | vendor stock copied when trading | **items** |
| `ItemRestoreValue` | item state | runs here too | items.state report | **items** |
| `ItemRestoreVendorValue` | item state | runs here too | items.state report | **items** |
| `ItemSetCharges` | item state | runs here too | items.state report | **items** |
| `ItemSwitch` | creates an item into the player's inventory (may equip it) | runs here too | items/gold/XP | **items** |
| `ItemUnequip` | removes or unequips items | runs here too | items/gold/XP, equipment | **items** |
| `Kill` | GameHelper.KillUnit (gives XP unless RemoveExp) | runs here too | dead, items/gold/XP (XP) | **damage/death, experience** |
| `LevelUpUnit` | AdvanceExperienceTo on one unit | runs here too | items/gold/XP (XP), story->save (levels) | **experience** |
| `LinkDualCompanions` | dual companion swap (one in, one out) | runs here too | story->save (party) | **party** |
| `LocalMapSetDirty` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `LockFlag` | unlockable flags | runs here too | flags |  |
| `MakeAutoSave` | Game.SaveGame into an autosave slot | runs here too (P2's own autosave; InGame is false while it saves) | none |  |
| `MakeItemNonRemovable` | item state | runs here too | items.state report | **items** |
| `MakePet` | sets a unit's master and faction | runs here too | side (in combat) | **changes sides** |
| `MakeServiceCaster` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `MarkAnswersSelected` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `MarkAreaFinished` | area state | runs here too | none |  |
| `MarkAreasFinishedAll` | area state | runs here too | none |  |
| `MarkCuesSeen` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `MarkLocationClosed` | world-map locations | runs here too | story.map (#214) |  |
| `MarkLocationExplored` | world-map locations | runs here too | story.map (#214) |  |
| `MarkLocationImportant` | world-map locations | runs here too | story.map (#214) |  |
| `MarkOnLocalMap` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `MarkUnitEssential` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `MeleeAttack` | RuleDealDamage | runs here too (its rule results are host's) (OutcomePrefix skips RuleDealDamage.OnTrigger) | HP | **damage/death** |
| `OpenDoor` | door state | runs here too | objects* | **map objects** |
| `OpenDoorEvaluated` | door state | runs here too | objects* | **map objects** |
| `OpenLootContainer` | InteractionComponent.Interact on a container | runs here too (a container that would roll is skipped: LocalInteractPrefix) | objects*, items/gold/XP | **items** |
| `OverrideRainIntesity` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `PartyMembersAttach` | party split/merge | runs here too | story->save (party) | **party** |
| `PartyMembersDetach` | party split/merge Nested lists: `AfterDetach`. | runs here too | story->save (party) | **party** |
| `PartyMembersDetachEvaluated` | party split/merge Nested lists: `AfterDetach`. | runs here too | story->save (party) | **party** |
| `PartyMembersSwapAttachedAndDetached` | party split/merge | runs here too | story->save (party) | **party** |
| `PartyUnits` | runs nested actions on a set of units Nested lists: `Actions`. | runs here too | (nested) |  |
| `PartyUseAbility` | party uses an ability (AbilitiesHelper) | runs here too | depends | **rolls dice** |
| `Play2DSound` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `Play3DSound` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `PlayAnimationOneShot` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `PlayCustomMusic` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `PlayCutscene` | CutscenePlayerView.Play (its commands run their own action lists) | runs here too | cutscene watcher (log only; catch-up off, #364) | **cutscene** |
| `RandomAction` | picks one weighted ActionList with UnityEngine.Random.Range | runs here too (own dice) | only what its branch changes that is corrected | **rolls dice** |
| `Recruit` | companion joins/leaves Nested lists: `OnRecruit`, `OnRecruitImmediate`. | runs here too | story->save (party, roster) | **party** |
| `RecruitInactive` | spawns a companion unit if needed, adds it to the roster Nested lists: `OnRecruit`. | runs here too | story->save (roster) | **creates units, party** |
| `ReloadMechanic` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `RelockInteraction` | device/lock/interaction state | runs here too | objects* (some) | **map objects** |
| `RemoveAmbush` | takes units out of stealth/ambush | runs here too | none (stealth: #216) | **starts combat** |
| `RemoveCampingEncounter` | camp encounter list | runs here too | none (camp is host-only) |  |
| `RemoveDuplicateItems` | removes or unequips items | runs here too | items/gold/XP, equipment | **items** |
| `RemoveFact` | facts and buffs | runs here too | buffs* (party and units in combat; features: none) |  |
| `RemoveItemsFromVendor` | vendor stock/prices | runs here too | vendor stock copied when trading | **items** |
| `ReplaceFeatureInProgression` | facts and buffs | runs here too | buffs* (party and units in combat; features: none) |  |
| `ResetLocationPerceptionCheck` | world-map locations | runs here too | story.map (#214) |  |
| `ResetQuestObjective` | quest book | runs here too | story->save (quests) |  |
| `RespecCompanion` | respec window (Player.RespecCompanion, costs gold) | runs, but its effect is refused here (PlayersRespecPrefix) | story->save | **party, gold** |
| `RiseDead` | raises dead units | runs here too | revive from snapshot | **damage/death** |
| `RollPartySkillCheck` | RuleSkillCheck, then OnSuccess/OnFailure Nested lists: `OnSuccess`, `OnFailure`. | runs here too (own dice; the host's result is used only in Dialog mode) | only what its branch changes that is corrected | **rolls dice** |
| `RollSkillCheck` | RuleSkillCheck, then OnSuccess/OnFailure Nested lists: `OnSuccess`, `OnFailure`. | runs here too (own dice; the host's result is used only in Dialog mode) | only what its branch changes that is corrected | **rolls dice** |
| `RomanceDecrease` | unlockable flags | runs here too | flags |  |
| `RomanceIncrease` | unlockable flags | runs here too | flags |  |
| `RomanceLock` | unlockable flags | runs here too | flags |  |
| `RomanceSetMaximum` | unlockable flags | runs here too | flags |  |
| `RomanceSetMinimum` | unlockable flags | runs here too | flags |  |
| `RunActionHolder` | control flow (runs nested actions) | runs here too | (nested) |  |
| `RunCommand` | UnitMoveTo for a unit | runs here too (order kept only in cutscene/dialog mode; else cancelled for non-party units, host relays) | position |  |
| `ScriptZoneActivate` | script zone on/off | runs here too | none |  |
| `ScriptZoneDeactivate` | script zone on/off | runs here too | none |  |
| `SellCollectibleItems` | sells collectibles for gold | runs here too | items/gold/XP | **items, gold** |
| `SetDeviceState` | device/lock/interaction state | runs here too | objects* (some) | **map objects** |
| `SetDialogPosition` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `SetDisableDevice` | device/lock/interaction state | runs here too | objects* (some) | **map objects** |
| `SetIgnoreFog` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `SetObjectiveStatus` | quest book | runs here too | story->save (quests) |  |
| `SetPortrait` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `SetStartDate` | calendar | runs here too | story->save (hours) |  |
| `SetUnitFreeformData` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `SetVendorPriceModifier` | vendor stock/prices | runs here too | vendor stock copied when trading | **items** |
| `SetVendorPriceModifierConditional` | vendor stock/prices | runs here too | vendor stock copied when trading | **items** |
| `ShowBark` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `ShowBarkShared` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `ShowDialogBox` | modal box; OnAccept/OnCancel run from this copy's click Nested lists: `OnAccept`, `OnCancel`. | runs here too | none (each player clicks their own) | **dialog** |
| `ShowEndlessStatistic` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `ShowExCompanion` | puts an ex-companion back in the game at a position | runs here too | one-sided->save | **creates units** |
| `ShowInFogOfWar` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `ShowMessageBox` | modal box; OnAccept/OnCancel run from this copy's click Nested lists: `OnClose`. | runs here too | none (each player clicks their own) | **dialog** |
| `ShowMultiMap` | multi-entrance map window | runs here too | none | **changes area** |
| `ShowPartySelection` | party screen (#310) | runs here too | story->save (party) | **party** |
| `ShowTutorial` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `ShowUIWarning` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `Spawn` | spawns a UnitSpawner's unit (EntityCreationController.SpawnUnit: new Guid per copy), runs ActionsOnSpawn Nested lists: `ActionsOnSpawn`. | runs here too | pair*, one-sided->save | **creates units** |
| `SpawnFx` | effects only | runs here too | n/a (local) |  |
| `SplitUnitGroup` | new group for a unit | runs here too | none | **changes sides** |
| `SpotMapObject` | reveals an object/unit | runs here too | objects* (revealed) |  |
| `SpotUnit` | reveals an object/unit | runs here too | objects* (revealed) |  |
| `StartCombat` | attack factions + memory + wakes units (starts a fight) | runs here too | side, combat | **starts combat** |
| `StartDialog` | DialogController.StartDialogWithUnit/WithoutTarget | runs, but its effect is refused here (DialogStartPrefix waits for the host's dialog.start) | host's conversation | **dialog** |
| `StartTrade` | opens a vendor | runs here too | vendor stock copied |  |
| `StatusEffect` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `StopCustomMusic` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `StopCutscene` | stops a cutscene | runs here too | none | **cutscene** |
| `Summon` | spawns a unit (SummonPoolsManager.Summon / EntityCreationController.SpawnUnit), runs OnSummmon Nested lists: `OnSummmon`. | runs here too | pair*, one-sided->save | **creates units** |
| `SummonPoolUnits` | runs nested actions on a set of units Nested lists: `Actions`. | runs here too | (nested) |  |
| `SummonUnitCopy` | makes a copy of a unit (new id), runs OnSummon Nested lists: `OnSummon`. | runs here too | pair*, one-sided->save | **creates units** |
| `SwitchBrain` | AI on/off | runs here too | none (AI is the host's in combat) |  |
| `SwitchChapter` | chapter number | runs here too | story->save (chapter) |  |
| `SwitchDualCompanion` | dual companion swap (one in, one out) | runs here too | story->save (party) | **party** |
| `SwitchFaction` | SwitchFactions on the group; new GroupId (Guid.NewGuid) per copy | runs here too | side (faction only while in combat), combat | **changes sides** |
| `SwitchRoaming` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `SwitchToEnemy` | adds attack factions to the group | runs here too | side (attack factions) | **changes sides** |
| `SwitchToNeutral` | removes attack factions; new GroupId per copy | runs here too | side | **changes sides** |
| `TeleportParty` | same area: Game.Teleport; other area: GameHelper.EnterToArea -> Game.LoadArea Nested lists: `AfterTeleport`. | runs here too (an area change here is not blocked) | host's travel save | **changes area** |
| `TimeSkip` | AdvanceGameTime, weariness | runs here too | story->save (hours) |  |
| `ToggleObjectFx` | effects only | runs here too | n/a (local) |  |
| `ToggleObjectMusic` | effects only | runs here too | n/a (local) |  |
| `TranslocatePlayer` | sets unit positions | runs here too | position | **moves units** |
| `TranslocateUnit` | sets unit positions | runs here too | position | **moves units** |
| `TrapCastSpell` | RuleCastSpell (traps: the trap actor casts) | runs here too (traps: TriggerTrap is skipped here, so only on the host) | HP, buffs* | **rolls dice** |
| `UnequipAllItems` | removes or unequips items | runs here too | items/gold/XP, equipment | **items** |
| `UnitLookAt` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `UnlinkDualCompanions` | dual companion swap (one in, one out) | runs here too | story->save (party) | **party** |
| `UnlockCompanionStory` | unlockable flags | runs here too | flags |  |
| `UnlockCookingRecipe` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `UnlockFlag` | unlockable flags | runs here too | flags |  |
| `UnlockLocation` | world-map locations | runs here too | story.map (#214) |  |
| `UnlockMapEdge` | world-map locations | runs here too | story.map (#214) |  |
| `UnmarkAnswersSelected` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `Unrecruit` | companion joins/leaves Nested lists: `OnUnrecruit`. | runs here too | story->save (party, roster) | **party** |
| **Designers.TempMapCode** | | | | |
| `ShowWinScreen` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| **Designers.TempMapCode.Capital** | | | | |
| `CapitalExit` | Game.LoadArea / Teleport into or out of the capital | runs here too (not blocked) | host's travel save | **changes area** |
| **Designers.TempMapCode.VordakaiTomb** | | | | |
| `SoulEaterMakePersonalEnemy` | one companion becomes a personal enemy (map-specific) Nested lists: `OnCompanionNotFound`. | runs here too | side, story->save | **changes sides** |
| **Dungeon.Actions** | | | | |
| `ActionCreateImportedCompanion` | DLC import of characters | runs here too | story->save | **party, creates units** |
| `ActionEnterToDungeon` | dungeon (DLC) area loads, XP | runs here too (not blocked) | host's travel save | **changes area, experience** |
| `ActionGoDeeperIntoDungeon` | dungeon (DLC) area loads, XP | runs here too (not blocked) | host's travel save | **changes area, experience** |
| `ActionIncreaseDungeonStage` | dungeon stage | runs here too | none |  |
| `ActionSetDungeonStage` | dungeon stage | runs here too | none |  |
| **Kingdom.Actions** | | | | |
| `KingdomActionActivateEventDeck` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionAddBPRandom` | kingdom change with a roll | runs here too (own dice) | story->save (kingdom) | **rolls dice** |
| `KingdomActionAddBuff` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionAddFreeBuilding` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionArtisanRequestHelp` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionCollectLoot` | kingdom loot/gifts into the inventory | runs here too | items/gold/XP, story->save (kingdom) | **items** |
| `KingdomActionConquerRegion` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionDisable` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionFillSettlement` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionFoundKingdom` | founds the kingdom (rolls) | runs here too | story->save (kingdom) | **rolls dice** |
| `KingdomActionGetArtisanGift` | kingdom loot/gifts into the inventory | runs here too | items/gold/XP, story->save (kingdom) | **items** |
| `KingdomActionGetArtisanGiftWithCertainTier` | kingdom change with a roll | runs here too (own dice) | story->save (kingdom) | **rolls dice** |
| `KingdomActionGiveLoot` | kingdom loot/gifts into the inventory | runs here too | items/gold/XP, story->save (kingdom) | **items** |
| `KingdomActionImproveSettlement` | kingdom change with a roll | runs here too (own dice) | story->save (kingdom) | **rolls dice** |
| `KingdomActionImproveStat` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionMakeRoll` | kingdom change with a roll Nested lists: `OnSuccess`, `OnFailure`. | runs here too (own dice) | story->save (kingdom) | **rolls dice** |
| `KingdomActionModifyBuildTime` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionModifyClaims` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionModifyEventDC` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionModifyLeaderBonus` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionModifyMapSpeed` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionModifyMapSpeedBySetting` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionModifyRE` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionModifyRankTime` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionModifyStatRandom` | kingdom change with a roll | runs here too (own dice) | story->save (kingdom) | **rolls dice** |
| `KingdomActionModifyStats` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionModifyUnrest` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionPullRankupChangesIntoDialog` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionRemoveBuff` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionRemoveEvent` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionRemoveEventDeck` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionRequestArtisanGift` | kingdom change with a roll | runs here too (own dice) | story->save (kingdom) | **rolls dice** |
| `KingdomActionResetRecurrence` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionResolveEvent` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionRestartEvent` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionRollbackRecurrence` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionSetAlignment` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionSetPossibleLeader` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionSetRegionalIncome` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| `KingdomActionStartEvent` | kingdom change with a roll | runs here too (own dice) | story->save (kingdom) | **rolls dice** |
| `KingdomActionUnlockArtisan` | kingdom state | runs here too when its trigger runs here (dialog, kingdom events: the kingdom day is the host's only) | story->save (kingdom; held while the kingdom screen is open, #268) |  |
| **Kingdom.Blueprints** | | | | |
| `KingdomAction` | (abstract base) | - | - |  |
| **UnitLogic.Buffs.Actions** | | | | |
| `BuffAction` | (abstract base) | - | - |  |
| `BuffActionAddStatBonus` | facts and buffs | runs here too | buffs* (party and units in combat; features: none) |  |
| **UnitLogic.Class.Kineticist.Actions** | | | | |
| `ContextActionAcceptBurn` | per-unit mechanics | runs here too | partly (castcheck report; door #220) |  |
| `ContextActionHealBurn` | per-unit mechanics | runs here too | partly (castcheck report; door #220) |  |
| **UnitLogic.Mechanics.Actions** | | | | |
| `ContextAction` | (abstract base) | - | - |  |
| `ContextActionAddFeature` | facts and buffs | runs here too | buffs* (party and units in combat; features: none) |  |
| `ContextActionApplyBuff` | buff with rolled duration | runs here too | buffs* (by blueprint, not duration: #324) | **rolls dice** |
| `ContextActionBatteringBlast` | per-unit mechanics | runs here too | partly (castcheck report; door #220) |  |
| `ContextActionBreakFree` | rolls, then branches Nested lists: `Success`, `Failure`. | runs here too (own dice) | buffs*/HP via corrections | **rolls dice** |
| `ContextActionBreathOfLife` | resurrection / heal rule | runs here too (its rule results are host's) | HP, dead | **damage/death** |
| `ContextActionCastSpell` | RuleCastSpell (traps: the trap actor casts) | runs here too (traps: TriggerTrap is skipped here, so only on the host) | HP, buffs* | **rolls dice** |
| `ContextActionChangeSharedValue` | per-unit mechanics | runs here too | partly (castcheck report; door #220) |  |
| `ContextActionClearSummonPool` | summon-pool bookkeeping | runs here too | none |  |
| `ContextActionCombatManeuver` | RuleCombatManeuver Nested lists: `OnSuccess`. | runs here too; skipped with 'prone' (ProneManeuverPrefix) | buffs* | **rolls dice** |
| `ContextActionCombatManeuverCustom` | RuleCombatManeuver Nested lists: `Success`, `Failure`. | runs here too; skipped with 'prone' (ProneManeuverPrefix) | buffs* | **rolls dice** |
| `ContextActionConditionalSaved` | rolls, then branches Nested lists: `Succeed`, `Failed`. | runs here too (own dice) | buffs*/HP via corrections | **rolls dice** |
| `ContextActionDealDamage` | RuleDealDamage | runs here too (its rule results are host's) (OutcomePrefix skips RuleDealDamage.OnTrigger) | HP | **damage/death** |
| `ContextActionDealWeaponDamage` | RuleDealDamage | runs here too (its rule results are host's) (OutcomePrefix skips RuleDealDamage.OnTrigger) | HP | **damage/death** |
| `ContextActionDetectSecretDoors` | per-unit mechanics | runs here too | partly (castcheck report; door #220) |  |
| `ContextActionDisarm` | RuleCombatManeuver-like disarm | runs here too | equipment | **rolls dice, items** |
| `ContextActionDispelMagic` | RuleDispelMagic, then branches Nested lists: `OnSuccess`, `OnFail`. | runs here too (own dice) | buffs* | **rolls dice** |
| `ContextActionDropItems` | drops a unit's loot (DropLootToGround, hooked: bag ids) | runs here too | loot bag ids | **items, rolls dice** |
| `ContextActionEnchantWornItem` | temporary enchantment | runs here too | none |  |
| `ContextActionForEachSwallowedUnit` | runs nested actions on a set of units Nested lists: `Action`. | runs here too | (nested) |  |
| `ContextActionGiveExperience` | XP for a killed enemy | runs here too | items/gold/XP (XP) | **experience** |
| `ContextActionGrapple` | grapple / swallow (buffs and positions) | runs here too | buffs*, position |  |
| `ContextActionHealEnergyDrain` | negative levels | runs here too | none (#221 item 5) | **damage/death** |
| `ContextActionHealStatDamage` | RuleHealStatDamage | runs here too (its rule results are host's) (AbilOutcomePrefix, #219) | ability scores (abil) | **damage/death** |
| `ContextActionHealTarget` | RuleHealDamage | runs here too (its rule results are host's) (OutcomePrefix) | HP | **damage/death** |
| `ContextActionHideInPlainSight` | class features with rolls | runs here too (own dice) | buffs* | **rolls dice** |
| `ContextActionKillTarget` | marks the target for death | runs here too | HP / dead | **damage/death** |
| `ContextActionKnockdownTarget` | knocks prone | runs here too; skipped with the opt-in switch 'prone' (ProneKnockdownPrefix) | prone copied with the switch | **rolls dice** |
| `ContextActionMeleeAttack` | RuleDealDamage | runs here too (its rule results are host's) (OutcomePrefix skips RuleDealDamage.OnTrigger) | HP | **damage/death** |
| `ContextActionOnContextCaster` | runs nested actions on a set of units Nested lists: `Actions`. | runs here too | (nested) |  |
| `ContextActionOnRandomAreaTarget` | random choice of actions or targets Nested lists: `Actions`. | runs here too (own dice) | depends on the branch | **rolls dice** |
| `ContextActionOnRandomTargetsAround` | random choice of actions or targets Nested lists: `Actions`. | runs here too (own dice) | depends on the branch | **rolls dice** |
| `ContextActionOnSwarmTargets` | runs nested actions on a set of units Nested lists: `Actions`. | runs here too | (nested) |  |
| `ContextActionPartyMembers` | runs nested actions on a set of units Nested lists: `Action`. | runs here too | (nested) |  |
| `ContextActionProjectileFx` | effects only | runs here too | n/a (local) |  |
| `ContextActionProvokeAttackFromCaster` | per-unit mechanics | runs here too | partly (castcheck report; door #220) |  |
| `ContextActionProvokeAttackOfOpportunity` | per-unit mechanics | runs here too | partly (castcheck report; door #220) |  |
| `ContextActionPush` | pushes a unit | runs here too | position | **moves units** |
| `ContextActionRandomize` | random choice of actions or targets | runs here too (own dice) | depends on the branch | **rolls dice** |
| `ContextActionReduceBuffDuration` | buff with rolled duration | runs here too | buffs* (by blueprint, not duration: #324) | **rolls dice** |
| `ContextActionRemoveBuff` | facts and buffs | runs here too | buffs* (party and units in combat; features: none) |  |
| `ContextActionRemoveBuffSingleStack` | facts and buffs | runs here too | buffs* (party and units in combat; features: none) |  |
| `ContextActionRemoveBuffsByDescriptor` | facts and buffs | runs here too | buffs* (party and units in combat; features: none) |  |
| `ContextActionRemoveDeathDoor` | per-unit mechanics | runs here too | partly (castcheck report; door #220) |  |
| `ContextActionRemoveSelf` | facts and buffs | runs here too | buffs* (party and units in combat; features: none) |  |
| `ContextActionRepeatedActions` | class features with rolls Nested lists: `Actions`. | runs here too (own dice) | buffs* | **rolls dice** |
| `ContextActionResurrect` | resurrection / heal rule | runs here too (its rule results are host's) | HP, dead | **damage/death** |
| `ContextActionRunAnimationClip` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `ContextActionSavingThrow` | rolls, then branches Nested lists: `Actions`. | runs here too (own dice) | buffs*/HP via corrections | **rolls dice** |
| `ContextActionSelectByValue` | control flow (runs nested actions) | runs here too | (nested) |  |
| `ContextActionShowBark` | presentation, bookkeeping or per-unit setting | runs here too | n/a (local) / none |  |
| `ContextActionSkillCheck` | rolls, then branches Nested lists: `Success`, `Failure`. | runs here too (own dice) | buffs*/HP via corrections | **rolls dice** |
| `ContextActionSpawnAreaEffect` | creates a lingering area effect (each copy its own entity, rounds and saves) | runs here too | buffs*, HP | **rolls dice** |
| `ContextActionSpawnFx` | effects only | runs here too | n/a (local) |  |
| `ContextActionSpawnMonster` | summon (RuleSummonUnit) Nested lists: `AfterSpawn`. | skipped by the mod (SpawnMonsterPrefix; host's summon is made here with the host's id) | host copy made here |  |
| `ContextActionSpawnUnlinkedMonster` | spawns a unit with EntityCreationController.SpawnUnit, no RuleSummonUnit (not hooked) | runs here too | pair*, one-sided->save | **creates units, rolls dice** |
| `ContextActionSpendAttackOfOpportunity` | per-unit mechanics | runs here too | partly (castcheck report; door #220) |  |
| `ContextActionSwallowWhole` | grapple / swallow (buffs and positions) | runs here too | buffs*, position |  |
| `ContextActionSwarmTarget` | per-unit mechanics | runs here too | partly (castcheck report; door #220) |  |
| `ContextActionTranslocate` | sets unit positions | runs here too | position | **moves units** |
| `ContextActionUnsummon` | removes a summon's fact (it vanishes) | runs here too | one-sided->save | **removes or hides units** |
| `ContextActionWeaponEnchantPool` | class features with rolls | runs here too (own dice) | buffs* | **rolls dice** |
| `ContextActionsOnPet` | runs nested actions on a set of units Nested lists: `Actions`. | runs here too | (nested) |  |
| `ContextSpendResource` | per-unit mechanics | runs here too | partly (castcheck report; door #220) |  |
| `Demoralize` | class features with rolls | runs here too (own dice) | buffs* | **rolls dice** |
| `MagicFang` | class features with rolls | runs here too (own dice) | buffs* | **rolls dice** |
| `SwordlordAdaptiveTacticsAdd` | class features with rolls | runs here too (own dice) | buffs* | **rolls dice** |
| `SwordlordAdaptiveTacticsClear` | per-unit mechanics | runs here too | partly (castcheck report; door #220) |  |

## How this was made

- Game side: a reflection tool (not committed) loads `Assembly-CSharp.dll` from the 2.1.7b `Managed` folder, lists
  every subclass of `Kingmaker.ElementsSystem.GameAction`, every type with an `ActionList` field, and every
  caller of `ActionList.Run`, `EntityCreationController.SpawnUnit`, `RuleSummonUnit..ctor`, `Game.LoadArea` and
  `IDamageHandler.HandleDamageDealt` (IL call operands resolved with `Module.ResolveMethod`). The IL reader is the
  same as the one in `tools/coretypes/CoreTypes.cs`. Each flagged action's `RunAction` was then read call by call.
- Mod side: `src/Main.cs` (every `Hook(...)`), `GameBridge.Blocked.cs`, `GameBridge.Autonomy.cs`, `GameBridge.cs`
  (snapshot, inventory, flags, dialogs, skill checks, cutscenes), `GameBridge.Local.cs`, `GameBridge.Ids.cs`,
  `GameBridge.Onesided.cs`, `GameBridge.Travelsave.cs`, `Session.cs` (one-sided limits, story keys).
- Not checked: which blueprints use which action (no content files here); what happens on Windows builds; anything
  in the game.

To redo it on a new game build, list the `GameAction` subclasses again and compare them with the table. A new
type that creates units, changes area or rolls dice needs a row and a decision.
