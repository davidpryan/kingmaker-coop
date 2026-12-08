# Hand-written level scripts: co-op risks read from the game code (2026-12-08)

First pass before any scene dump: the MonoBehaviours designers place in levels that carry their own C# logic, read
in the IL of the 2.1.7b Assembly-CSharp (ikdasm on the cloud machine). **Analysis only; nothing here has run in the
game and no mod behaviour changed.** Which areas hold these objects, and how often, comes from the `scene-tour` dump
(`docs/scenedump.md`). Spot-checked by hand: the `System.Random.Next` calls in `SadistMageZones` and the
`UnityEngine.Random.Range` call in `BanditAmbush`.

[IL] = read in the IL. [guess] = inferred. Several scripts below are public methods with no Unity message; they are called by designer UnityEvents or script-zone events, so who calls them is [guess].
Whole set: no coroutines or iterator classes (`<>d__`) found; no Time.time/deltaTime reads; Update() is empty in WagonScriptZone, Entrance and Backdoor. The only per-frame logic is LanternKingExpressionsRandom.Update.
Common pattern: `GameHelper.GetPlayerCharacter()` (reads the local main character), `UnitSpawner.Spawn()`, `UI.Bark(...)` (cosmetic), `BlueprintUnlockableFlag.Unlock()/set_Value`, `GameHelper.Quests.GiveObjective`.

## Ranking
| Risk | Class | Area [guess] | Why |
|---|---|---|---|
| High | SadistMageZones, SadisticMage.Fake_Trap | Sadistic Mage dungeon (SadisticMage) | `new System.Random().Next(...)` picks which spawner fires (Fake_Trap: `Next(0,2)` -> Blue x2 or Red). Each copy has its own unseeded Random, so different units spawn per copy. Spawn() is not routed through the host. |
| High | BanditAmbush | Bandit ambush on the road (BOA = Bandits of Auriel?) | `UnityEngine.Random.Range(0,10)` gates (`>5`-ish) whether the ambush fires; then Unlock flag, then Spawn() on every UnitSpawner whose TempEntityGroups contains "BaitBandits". Roll differs per copy; each copy may or may not spawn bandits and set the flag. |
| High | Backdoor | Secret-door examination (name only; area unknown) | OnPointerClick (Unity UI click, so it only runs on the copy whose player clicked) calls `GameHelper.CheckSkillResult(GetPlayerCharacter(), ..., 20, 20, 3)`, a dice roll. The result goes into the plain fields `resultCheck`/`alreadyExaminated`, which are not saved or synced. Only the clicking copy gets the result and bark. |
| High | Capital.CapitalCompanionLogic | Capital (royal court) | AreaLogic component. Rewrites the party: AttachParty/RemoveCompanionFromParty, IsInGame=false, SwitchFactions, set_GroupId, Game.LoadArea (ExitCapital), HealAndApplyRest using TimeController.GameTime, `SelectionManager.SelectUnit` and `IGroupChangerHandler` events. It handles IPartyHandler, ISceneHandler and IUnlockHandler, all of which fire on every copy. The party change must be identical everywhere, and SelectUnit is local-only UI. |
| High | Capital.CapitalExit (GameAction) | Capital exit | `Game.Teleport` / `GameHelper.EnterToArea` plus `CapitalCompanionLogic.ExitCapital`. This is a scene change, so it must be host-driven on a joined copy. |
| Medium | Ambush.FakeTraderAcidFlask | Trader ambush quest (Ambush) | Buff logic, ITickEachRound: `new Random().Next` plus summon-pool lookup, then RemoveBuff. A per-copy random decides when the buff is removed. |
| Medium | Ambush.Fake_SecondTroll, Fake_TrollDeath | Ambush quest (trolls) | IUnitHandler. Fake_SecondTroll calls `GameHelper.GetUnitSpawner(ref).Spawn()` when the first troll appears. Fake_TrollDeath calls `Unlock()` on the flag on HandleUnitDeath. Fire on each copy that sees the event; Spawn() would be duplicated if the joined copy does not skip it. |
| Medium | Ambush.AmbushQuest | Ambush quest | OnTriggerEnter (physics trigger, runs per copy): if the entering unit's CharacterName == "Player", `GiveObjective`, `ApplyBuff`, and `SetActive(false)` on itself. Name-string check; GameObject deactivation is not a saved state [guess]. |
| Medium | Ambush.LifeGuard, Fake_TraderImmortality, VordakaiTomb.NPC_HealthGuard | Ambush / Vordakai tomb | Rule components on RuleDealDamage/RuleCalculateDamage that set `descriptor.Damage` to avoid death or `DamageBundle.Clear()`. They only affect outcomes if the damage rule runs on that copy. A joined copy that skips outcomes should still match the host. Low alone, but they change HP. |
| Medium | Ambush.BuffOnEntityCreated | Ambush | IHandleEntityComponent: `ApplyBuff` on entity creation. Runs on each copy for the created unit; fine if the unit is host-created. |
| Medium | RiverFord.FreeformDataOnSummonPool | River Ford | OnSceneInit: `if !spawner.HasSpawned then Spawn()`, then sets FreeformData "PonyIsUnbinded". Scene init runs on every copy, so the spawn could double up or race with the host's spawn. |
| Medium | RiverFord.WaveSpawnLogic | River Ford (waves) | `Spawn()` loops over List<UnitSpawner> and spawns all. Called by a UnityEvent [guess]. |
| Medium | Quests.VSQuests.Ambush.SpawnCommon | VS quests (ambush) | `Spawn()` calls UnitSpawner.Spawn() on a list. Same pattern as WaveSpawnLogic. |
| Medium | RiverFord.WagonScriptZone | River Ford (wagon) | OnTriggerEnter: if the entering unit is `GetPlayerCharacter()`, GiveObjective and SetActive(false). Local main character only; a second player's character will not match. |
| Medium | NobleFromRiverKingdomEvents | River Kingdom noble (quest) | MapObjectComponent; ICustomActionHandler and ISummonPoolHandler. When the NobleAndGuards summon pool event arrives, sets flag NobleStatus.Value = 2. Reacts to summon-pool events on every copy. |
| Medium | ImpactsOnSpawn | Spawned enemies (generic) | `AttackFactions.Remove`, `ApplyBuff`, and a `UnitMoveTo(GetPlayerCharacter().Position)` command. Faction and command changes on a unit, aimed at the local main character. Runs per copy. |
| Medium | SadistMageZones (other ops) | Sadistic Mage | AddFlag/AddObjective/AttachBuff/AddQuestObjective plus Bark; flags, objectives and buffs. See High above for the random spawn. |
| Medium | UnitLogic.Interaction.SpawnerInteractionDialog / Actions | Any NPC with a UnitSpawner | `DialogController.StartDialogWithUnit` / `ActionList.Run()` on interaction. Starts dialogs per interacting copy. SpawnerInteraction (base) adds the interaction to UnitPartInteractions and checks Conditions on the local copy. |
| Medium | Trigger_LoserAmbush, TrollLairLevel1HragulkaScriptZone | Loser ambush; Troll Lair level 1 | `StartDialogWithUnit(dialog, First(pool.Units))` from a script-zone event [guess]. Dialog start is local unless synced. |
| Medium | Designers.EventConditionActionSystem.Events.DoorInteractionViewTrigger | Doors (any area) | IInteractionHandler.OnInteract / OnInteractionRestricted: checks StandardDoor.IsOpen and `ActionList.Run()` (designer actions: could be anything). |
| Medium | UnlockableFlagTrigger | Any (flag-driven map object) | IUnlockHandler/IAreaActivationHandler; invokes a UnityEvent when the flag unlocks; persistent `IsTriggered`. Synced if flags are synced; the UnityEvent target is arbitrary. |
| Medium | Blueprints.Area.FactHolder | Any (area fact) | OnEnable: `new Fact(blueprint)` + Activate; OnDisable: Dispose. Fact activation on each copy; any fact components fire per copy. |
| Low | CapitalDisappear_ScriptZone | Capital | IScriptZoneHandler: `GameHelper.DestroyUnit` on units in OlegPool, DoomsayerPool, StefanoPool when a zone is entered. Deterministic, but runs wherever the zone event fires. |
| Low | AggroButton (InteractionComponent) | Arena/aggro puzzle | OnInteract toggles persisted `Activated`; add/removes a faction in AttackFactions of every unit in a summon pool; Bark. Deterministic and persisted; only the interact path matters. |
| Low | TrollLairLevel1.GiveUnlockOnDeviceState | Troll Lair 1 | IUnlockableFlagReference; reads StandardDevice.GetState, `flag.set_Value` / `Unlock()`. |
| Low | TrollLairLevel1.SecretDoorButton | Troll Lair 1 | `OnButtonClick`: StandardDoor.Open(). |
| Low | TrollLairLevel1.DialogLogic.HragulkaDialogLogic | Troll Lair 1 | OnExit: DealDirectDamage when object name is "Statue"/"StatueCrushed", then FindObjectsOfType + SetInGame. |
| Low | SadisticMage.Fake_Trap01 | Sadistic Mage | Bark only. |
| Low | TrollhoundVsWolves, TVSW_SetFactions | Trollhound vs wolves encounter | StartFight / SetFactions add or remove AttackFactions on the first unit of a summon pool. Deterministic. |
| Low | WolfTrigger, WolfTriggerGreet | Grim ranger and wolf | WolfGoTo1: `UnitMoveTo(transform.position)` command; WolfGreetsPlayer: Bark. |
| Low | TestPlayerEmpowerTrigger | Test only | ApplyBuff x2 on GetPlayerCharacter, UberDebug.Log. Test content. |
| Low | LanternKingExpressionsRandom | Lantern King (cosmetic) | Update() each frame: `UnityEngine.Random.Range(0,10)` into Animator.SetInteger("random"). Visual only; Animator parameter, not game state. |
| Low | Entrance, Capital.CapitalCompanionSpawnPlace | n/a / Capital | Entrance: Start/Update are empty. CapitalCompanionSpawnPlace: static list in OnEnable/OnDisable plus a companion blueprint (data). |
| None | TempEntityGroups, PerceptionCheckComponent | n/a | Data only: `List<string> groups`; `int DC`, `float Radius`. No logic. |
| None | Designers.TempMapCode.ShowWinScreen, VordakaiTomb.SoulEaterMakePersonalEnemy | Win screen; Vordakai tomb | GameActions. ShowWinScreen: `UI.Canvas.ShowWinScreen()` (UI only). SoulEaterMakePersonalEnemy: `Ensure<UnitPartPersonalEnemy>().Init(...)` on the main character or a controllable unit. Low-Medium, state is per unit. |

## Per-class notes (Unity messages and interfaces) [IL]
- AggroButton: `InteractionComponent`; OnInteract, CreateInteractionData; nested AggroButtonData (`Activated`, JSON-persisted).
- BanditAmbush: MonoBehaviour; `FakePerceptionCheck()` (public, UnityEvent target [guess]); `Random.Range(0,10)`; GetPlayerCharacter bark "I spotted bandits!"; spawns via TempEntityGroups group "BaitBandits".
- Backdoor: IPointerClickHandler; Start/Update empty; OnPointerClick; skill-check params 20,20,3.
- Entrance: Start/Update empty (`ret`).
- ImpactsOnSpawn: RemoveAggro / ApplyBuff / MoveToPlayer (public, no Unity messages).
- NobleFromRiverKingdomEvents: HandleUnitAdded/Removed/LastUnitRemoved (ISummonPoolHandler), HandleCustomEventRun (ICustomActionHandler); IGlobalSubscriber.
- CapitalDisappear_ScriptZone: IScriptZoneHandler (OnUnitEnteredScriptZone / OnUnitExitedScriptZone), IGlobalSubscriber.
- CapitalCompanionLogic: extends AreaLogicComponent; IPartyHandler (HandleAddCompanion/CompanionActivated/CompanionRemoved), ISceneHandler (OnAreaBeginUnloading/OnAreaDidLoad), IUnlockHandler (HandleUnlock); nested OverrideDialogInteraction (IUnitInteraction -> StartDialogWithUnit) and OverrideBarkInteraction (Bark).
- Fake_SecondTroll, Fake_TrollDeath: BuffLogic + IUnitHandler (HandleUnitSpawned/Destroyed/Death). FakeTraderAcidFlask: BuffLogic + ITickEachRound (OnNewRound).
- WagonScriptZone, AmbushQuest: OnTriggerEnter. FreeformDataOnSummonPool: `GameBehaviourBase.OnSceneInit`.
- UnlockableFlagTrigger: OnEnable, OnAreaActivated, HandleUnlock/HandleLock; DoorInteractionViewTrigger: OnInteract/OnInteractionRestricted; FactHolder: OnEnable/OnDisable.
- SpawnerInteraction*: MonoBehaviour + IUnitInteraction + IUnitInitializer (needs a UnitSpawner on the same object); fields Conditions, TriggerOnApproach, TriggerOnParty, m_OverrideDistance.

## Top risks for the mod
1. System.Random / UnityEngine.Random choosing spawns or whether an ambush fires: SadistMageZones, Fake_Trap, BanditAmbush, FakeTraderAcidFlask. Fix idea: let only the host run these methods, and send the result (which spawner, or flag) to the joined copies.
2. CapitalCompanionLogic / CapitalExit: party rewrite, Game.LoadArea / Teleport, SelectUnit; must be host-driven.
3. Backdoor: dice roll on a local click, stored in non-persistent fields.
4. Spawn() on every copy (FreeformDataOnSummonPool OnSceneInit, WaveSpawnLogic, SpawnCommon, Fake_SecondTroll): joined copy must skip, or spawn must be the host's.
5. GetPlayerCharacter()-based triggers (WagonScriptZone, ImpactsOnSpawn, AmbushQuest name check "Player"): local main character, so a second player's units never match.
