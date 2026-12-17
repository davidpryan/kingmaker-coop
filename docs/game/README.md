# How the game works where the mod touches it (Pathfinder: Kingmaker 2.1.7b)

A summary of the game's own code, by subsystem, so a session can plan a change without opening decompiled code.
Everything here was collected from `NOTES.md`, `docs/research/`, `docs/design/` and the "what the game does" comments
in `src/Game/`. It is a map, not the evidence: each line says where the evidence is.

Tags: **[run]** seen in a game run (date in `NOTES.md`), **[IL]** read from the game's code or member lists, not seen
running, **[guess]** not checked. Keep these tags when you edit; move a line from [IL] or [guess] to [run] only after a
run showed it, and change `NOTES.md` in the same commit (AGENTS.md).

Where to go next:
- Every member the mod hooks or looks up, with its switch: `docs/generated/game-members.md`.
- The mod's file for each part and the line numbers of its game notes: `docs/generated/codemap.md` ("game notes at").
- Only then the decompiled game. The game files are never committed; work on a copy (AGENTS.md).

## The frame and the authority model

- The game ticks controllers per game mode: `GameMode.m_Controllers` is a fixed `IController[]` per mode (Default,
  Pause, Dialog, Cutscene, GlobalMap, Kingdom, ...). Unit lists are `HashSet`s with identity hashing, so tick order
  can differ between copies. [IL] (`docs/research/rng.md` section 2)
- `TimeController.Tick` advances `Player.GameTime` by `min(deltaTime, timescale/12)` in Default and Cutscene modes;
  turn-based combat sets it in `CombatController.TickTime`. Unity Mod Manager's `OnUpdate` gets game time, zero while
  paused; `Time.unscaledDeltaTime` keeps running. [IL] [run 2026-11-27]
- Consequence the whole mod is built on: nothing in the game is deterministic between two copies (shared random
  stream, wall-clock AI timing, animation-timed hits, threaded pathing). The **host is the truth**; a joined copy
  relays its own player's orders and is corrected towards the host. Seeding cannot fix this. [IL] (`docs/research/rng.md`)

## Units and orders

- Every unit order passes through `UnitCommands.Run(UnitCommand)`, which forwards to a non-public
  `Run(UnitCommand, bool, bool)`; that inner overload is the one hooked (also reached from
  `RemoveFinishedAndUpdateQueue` and `TryUseCustomHandler`). [IL, compiler 2026-11-27]
- `UnitCommand.Tick` acts (sets `m_IsAnimationActHandled`, calls `OnAction`) when the command's animation has acted, or
  it finished without acting (an error is logged and it acts anyway), or `IsOneFrameCommand`, or there is no animation
  handle and the private `m_PretendActTime` (above 0) has passed, or the protected `HasAnimation` flag is off. Only `Tick`
  calls `OnAction`. [IL 2026-12-10, round h attack-wait]
- 18 order types exist. Relayed by the owner: MoveTo, Attack, UseAbility, InteractWithObject, LootUnit,
  ActivateAbility, SwitchHandEquipmentSet. Host-decided and replayed: AttackOfOpportunity, RunAway, SelfHarm,
  DoNothing. The rest are host only. [run 2026-11-27]
- AI runs on the host only; a joined copy cancels non-party orders in Default and Pause modes and replays the host's
  (cutscene and dialog modes are left alone). AI think time is `Time.time + 0.3 + Random.Range(0, 0.1)`. [IL]
  Enemy AI and scripted NPC orders all going through `UnitCommands.Run`: [guess].
- Units created after load get a fresh random id per copy (`SpawnUnit` writes a new Guid into the prefab's
  UniqueId), so the mod pairs them (host ids sent; fallback: same blueprint within 20 m). [IL] (`NOTES.md` 2026-11-29)
- Combat is entered through `UnitCombatJoinController.TickUnit` from the unit group's remembered enemies; a fight
  started by a conversation on the host does not start on a joined copy by itself. [run 2026-11-27]
- Mod: `src/Game/GameBridge.cs` (orders, snapshots), `Orderorigin`, `Motion`, `Clickfeel`, `Stophold`; rules in
  `src/Session.cs`. Design: `docs/design/order-origin.md`, `docs/design/motion.md`.

## Life, death, conditions

- `UnitLifeController.TickOnUnit` decides death each tick (not in Pause): `Damage >= HP + Con` is dead; party
  members only fall unconscious unless `ForceKill` or the true-death setting; out of combat the game stands them back
  up. `GameHelper.KillUnit` sets `ForceKill`. [IL 2026-11-28]
- `MarkedForDeath` on a party member out of combat (no "true death") is undone at once: stood up with 1 hit point and
  `RecentlyDeadBuff`; only `ForceKill` (`GameHelper.KillUnit`) makes it `IsFinallyDead` (`OnUnitDeath`). [IL + run 906b 2026-12-10]
- `Player.GameOver(Won)` goes to the main menu (`Game.ResetToMainMenu`), never the GameOver mode; other reasons start
  mode GameOver. [IL + run 906b 2026-12-10]
- Sleeping units: `UnitLifeController` (like every `BaseUnitController` with `TickSleeping` false) ticks only
  `Game.State.AwakeUnits`. `SleepingUnitsController.ShouldBeSleeping` puts a unit to sleep while it is in the fog of
  war, out of combat, with no orders and no cutscene keeping it awake, unless `AwakeTimer >= 0` (counts down; public
  get/set) or `Sleepless`. So `ForceKill` or `MarkedForDeath` on a sleeping unit waits until it wakes. A joined copy
  wakes such a unit (`AwakeTimer`) and sets it dead at once (switch `sleepdeath`). [IL 2026-12-08; the fix not yet run]
- A unit with `IsInGame` false is always asleep (`ShouldBeSleeping` returns true first); putting it back in the game does
  not wake it, so a `ForceKill` in the same frame waits like any sleeping unit's. Seen: PC job 2026-12-16-rerun-round10b,
  hour-of-rage-late, a hidden gate defender put back and killed by the bot stayed alive and in its pool. [IL + run]
- Damage and healing are applied in `RuleDealDamage.OnTrigger` / `RuleHealDamage.OnTrigger`; a joined copy skips them
  and takes hit points from the host's snapshot. Side effect: `IDamageHandler.HandleDamageDealt` is raised only inside
  `RuleDealDamage.OnTrigger`, so health and damage triggers (boss phases) never fire on a joined copy (#386). [IL]
- Death's door, confusion, fear, pits, prone, stealth, mirror images: each copy runs its own controller
  (`UnitConfusionController`, `UnitInPitController`, `UnitStealthController`, ...) with its own dice; the mod moves
  each to the host behind a switch (several opt-in). Pit and stealth details: comments at the top of
  `GameBridge.Pit.cs`, `GameBridge.Stealth.cs`. [IL]; confusion and deaths-door scenarios passed [run 2026-12-02].
- A dismembering death: `UnitEntityView.PlayDeathEffect` calls `UnitEntityData.DropLootToGround(true)` (every item with
  `IsLootable` and not `NeedSkinningForCollect` moves into a new `DroppedLoot` bag) and then `EntityDataBase.Destroy()`
  (sets `ShouldBeDestroyed`). Whether a death dismembers depends on the copy's own `LastHandledDamage`. [IL 2026-12-10]
- The `Destroy` script action (`Kingmaker.Designers.EventConditionActionSystem.Actions.Destroy.RunAction`) on a unit not of the
  player's faction calls `GameHelper.DestroyUnit(unit)`; on a companion it removes it from the party lists and sets `IsInGame`
  false. BrevoyBorderlandsOutdoor's gate trigger (SummonPoolTrigger BarbarianGateDefenders) runs `Spawn Nilak` and, unless
  `AmiriLeftForHerQuest`, `Destroy Nilak` in the same action list, so a unit can be made and destroyed in one frame. [IL and
  areas dump 2026-12-16]
- A loot bag made without taking an item (bot `fill-container`, host only, when no container stands within 40 m):
  `ItemsCollection.DropItem(ItemEntity)` is `Game.Instance.EntityCreator.SpawnEntityView<DroppedLoot>(BlueprintRoot.Instance.Prefabs.DroppedLootBag,
  unit.Position, unit.View.transform.rotation, Game.State.LoadedAreaState.MainState)`, then `bag.Loot = new ItemsCollection()`,
  `bag.IsDroppedByPlayer = true`, then `Transfer(item, bag.Loot)` (reuses an existing bag of the player, found by `FindObjectsOfType<DroppedLoot>()`
  and a filter on the main character). The bot makes the bag the same way and adds items with `ItemsCollection.Add(BlueprintItem, int)` instead of Transfer. [IL 2026-12-17]; not run in the game.
- `DroppedLoot.EntityData.m_SavedPosition` (also `CampPlaceData`, `DynamicMapObjectView.EntityData`) is written only by
  `PreSave` and read only by `CreateViewForData` (a load). `UnitEntityData.m_IsDeathRevealed` is set only by the view
  (`HandleDeath`, `OnVisibilityChanged`). [IL 2026-12-10]

## Rules and dice

- Every rules die goes through private static `RulebookEvent.Dice.D(int rolls, DiceType)`, one
  `UnityEngine.Random.Range` per die. That stream is shared with ~90 cosmetic users (idle animations, barks,
  weather, lights) and is never seeded or saved. [IL] (`docs/research/rng.md`)
- Ways to inject a known roll: `RuleRollD20.m_PreRolledResult`, `RuleRollDice.Override(int)`. [IL]
- Rules the mod moves to the host so far: damage, heal, stat damage, attack rolls (`attackhost`), saving throws in
  some contexts, conversation skill checks (`dlgdecide`), spell resistance in area spells (`areahost`) and single-target spells
  (`srhost`; a joined copy's effect on a target with spell resistance waits for the host's result: `srwait`), dispels
  (`dispelhost`), trips and knockdowns (`pronehost`). The host-decisions channel is `src/Decisions.cs`; design `docs/design/host-decisions.md`.
- Still rolled per copy: scripted `RandomAction`, `RollSkillCheck`, `RollPartySkillCheck` outside conversations,
  random-target context actions, kingdom rolls (#387, #370). [IL]

## Spells, abilities, buffs

- Casting: `UnitUseAbility` (order) → `RuleCastSpell`; concentration, defensive casting, arcane failure are rules
  rolled where the cast runs. Spontaneous conversion, variants and metamagic are separate action-bar slot types
  (`MechanicActionBarSlot*`); a joined player's casts lost them on the host until castfix (#16). [IL]
- Spell preparation is not an order: the spellbook window calls `Spellbook.Memorize / ForgetMemorized / SwapSlots /
  AddCustomSpell / RemoveCustomSpell` directly, so it stays on that copy (switches `spellprep`, `spellprepfix`;
  notes at the top of `GameBridge.Spellprep.cs`). [IL]
- Buffs: `BuffCollection.AddBuff(blueprint, caster, duration)`; the mod matches buffs by blueprint for party members
  and units in combat; stacks and durations are not compared (#324). Lingering area spells
  (`ContextActionSpawnAreaEffect` → `AreaEffectEntityData`) are made on each copy. [IL] Each area runs its `Round`
  actions for every unit inside once per 6 s of its own game clock (`BlueprintAbilityAreaEffect.HandleRound`; round 0
  on its first tick), so a random pick there is paired by area, unit and round number (src/Arearound.cs). [IL]
- Summons: `ContextActionSpawnMonster` is skipped on a joined copy, which makes the host's summon with the host's id.

## Story: conversations, cutscenes, scripts, quests, flags

- Conversations: private `DialogController.StartDialog(dialog, initiator, unit, mapObject, customSpeakerName)`,
  `SelectAnswer(answer, manualUnitSelection)`, `StopDialog()`. Starting the same conversation on a joined copy by
  reflection and feeding the host's answers keeps both at the same cue; "Continue" is an answer
  (`DialogRoot.ContinueAnswer`). [run 2026-11-27]
- Cutscenes: `CutscenePlayerData.Start(bool) / set_IsFinished / Stop()` are hooked to watch them. [IL]
- Cutscene steps: tracks run commands one at a time through the private `TrackData.StartNextCommand()`; gates open
  with `GateData.Activate()` and keep one track with `StopExtraTracksOnStart()` (FirstTrack/RandomTrack). Random per
  copy: `CommandDelay` waits, `CommandUnitPlayCutsceneAnimation` loop times, the RandomTrack pick. "scenestep" hooks
  these three (details at the top of `src/Game/GameBridge.Scenestep.cs`). [IL, compiler; not run]
- Conversations in cutscenes: `CommandStartDialog.OnRun` starts the conversation (`StartDialogWithUnit` /
  `StartDialogWithoutTarget`), then subscribes a private nested `Finisher` (`IDialogFinishHandler`) and the track waits
  until it is Finished. `HandleDialogFinished` is raised by `DialogController.Stop()` (any conversation ending) and by
  `StartScheduledDialogImmediately` when a scheduled one cannot start; the only other handler is `GlobalMapRules` (clears
  a world-map encounter). So a cancelled start leaves the cutscene waiting until some conversation ends. `CurrentMode`
  is the top of the mode stack: Cutscene while a locking cutscene plays, Dialog once a conversation is open. [IL]
  ("scenetalk", `src/Scenetalk.cs`)
- Scripted actions (`ActionList.Run`) run on every copy whose trigger fires; the mod does not skip lists as a whole.
  Script-made units (`Spawn`, `Summon`, `RecruitInactive`, ...) get random ids per copy (#389, `scriptunits`); script
  area changes (`TeleportParty`, `EnterKingdomArea`, dungeon actions) call `Game.LoadArea` on whichever copy runs
  them (`scripttravel`). Full table of every action type and what puts it right: `docs/research/scripted-actions.md`.
- Story fingerprint (chapter, hours, levels, party, roster, quests, unlocked flags, kingdom) is the mod's "story key";
  equal after the same save and stable through ordinary play, except that opening a container once added a flag on
  the client only. [run 2026-11-27] Repairs in place instead of a save load: `src/Storyfix.cs`, `GameBridge.Storyfix.cs`.
- Flags: `UnlockableFlagsManager.Unlock / Lock / SetFlagValue`; side effects beyond the flag: [guess] none.
- Counter flags: `IncrementFlagValue.RunAction()` unlocks the flag if locked, then `Flag.Value = Flag.Value + Value.GetValue()`
  [IL 2.1.7b]. An `EvaluatedUnitCombatTrigger` that increments one fires on every copy whose unit goes into combat, so a
  joined copy that already took the host's raise counted it twice (VarnholdStockade `AlarmFlag`: 2 spawns more spriggans)
  [run q886 2026-12-09]. Switch `flagecho` skips such an echo (`src/Flagecho.cs`) [not run in the game].
- Quest deadlines run per copy (`TimedQuestController`); `questclock` leaves them to the host. Game over is a story
  action (`GameOver`) and a controller (`GameOverController`); `hostgameover`.

## Saves and loading

- A save is Newtonsoft JSON of `Game.Instance.Player` (party in `party.json` via `CrossSceneState`, one file per area)
  with TypeNameHandling.Auto and PreserveReferencesHandling.Objects; zipped as `.zks` under
  `Application.persistentDataPath/Saved Games`. [IL] (`docs/research/statehash.md`)
- The game refuses to save in combat, conversations, cutscenes, game over, a world-map encounter
  (`SaveManager.IsSaveAllowed`). A save taken just before a fight loads straight into it. [run + IL]
- `Game.SaveGame` runs through `LoadingProcess`, so "in game" is false for about 4 s during a save. "Loaded" is taken
  from `LoadingProcess`, not from objects existing. [IL + run]
- `SaveManager` is replaced when a save loads (a changed `m_SavePath` is lost); `SaveRoutine` replaces the SaveInfo
  before `PrepareSave`. `MainMenu.LoadGame` on a save works from the main menu; loads took 10–40 s in front, up to
  160 s in the background on the test Mac. [run 2026-11-27]
- Steam Cloud uploads every save, co-op and test ones too (`SteamSavesReplicator`, #351); the test copies run with
  cloud off (#355).
- Mod: `src/Session.cs` (handoff rules), `SaveDelta`, `Saveroom`, `Ownsave`, `Roundsave`, `GameBridge.Travelsave.cs`, `GameBridge.BotSaves.cs`.
- A load disposes each unit's data (`EntityDataBase.Dispose`: `View.Data = null`, `View = null`) before its view is
  disabled; the view's movement agent stays enabled until `SceneLoader.UnloadEntitiesCoroutine` destroys `DynamicRoot`
  and `CrossSceneRoot`. Each agent's `OnDisable` calls `ObstaclesHelper.RemoveFromGroup`, which pairs the old group's
  other members with `TryConnectUnits` (void); that reads `o1.Unit?.EntityData.Descriptor.Faction` with only `Unit`
  checked, so a member whose data is gone throws a NullReferenceException at IL_0051 (seen on joined copies only, 6 in
  the 6-hour soak, each while the host's save loaded). `RemoveFromGroup` callers: the three `OnDisable`s,
  `UnitMovementAgent.OnPathComplete`, `UnitEntityView.EnterProneState`; `ConnectToGroups` callers: `UnitMovementAgent.Stop`,
  `UnitMovementAgentContinious.Stop`, `UnitEntityView.LeaveProneState`, `UnitMoveController.Activate`. The mod's glide
  (`MoveChecked`, `TraceAlongNavmesh`) reaches none of them. Mod: switch "obstacleguard" skips the call for a torn-down
  unit (`src/Obstacleguard.cs`). [IL 2026-12-17]

## Areas, travel, world map, dungeon

- A save load also runs the private `Game.LoadArea(..., saveInfo)` with `saveInfo` set; the travel save's prefix treats
  that as no travel. Before run 906b it kept the save made in an earlier area change's loading screen, and
  `ArrivalSavePath` gave it again once the host was back in that area (load-varnhold-save); a load now forgets it, and
  the session never uses a loading-screen save for an area change that came with a host's load (`Session.HostLoadStarted`). [IL] [run 906b for the bug]

- An exit click runs `AreaTransitionGroupCommand` plus one `UnitAreaTransition` per member; it starts when all are
  within 6 m and ends in `Game.LoadArea(BlueprintAreaEnterPoint, AutoSaveMode)`. [IL 2026-11-28]
- Stairs are not a load: `LoadArea` with an enter point of the current area calls `Game.Teleport`, which queues
  `TeleportParty` and matches scenes by `LocalMapArea.CameraBounds`. [IL]
- The world map is an area in mode `GlobalMap`, state in `Player.GlobalMap`; random encounters are rolled per tick
  while travelling (frame-dependent), so only the host travels. Notes: `GameBridge.Maptravel.cs`,
  `GameBridge.Travelsave.cs` (line 24 onward: the steps of `LoadArea`), `GameBridge.Encounter.cs`. [IL]
- A journey stops at a waypoint on the way when that location has more than one road not yet explored from its end
  (`GlobalMapLocation.OpenOutgoingEdges`, called by `MapMovementController.MoveAlongEdge` on arrival with the next
  location; `MapEdgeData.IsExplored` reads `Explored1` from the edge's `Location1` end, `Explored2` from the other, against
  `GlobalMapRoot.ExploreDistance / spline length`): it explores them and, with `GlobalMapRules.StopWhenRevealingNewEdges`
  (on by default; cutscene `CommandMoveOnGlobalMap` turns it off), sets `TravelData = null`. Run 906b: the bot's opened
  road stopped at its first waypoint; `BotMap.RoadExplore` now marks those ends. [IL]
- Shortcuts the bot uses to get anywhere from the early save: `GameHelper.EnterToArea(... GlobalMapEnterPoint ...)`
  (the `tp2globalmap` cheat route), `GlobalMapRules.EnterLocation`, a direct `Game.LoadArea(enterPoint,
  AutoSaveMode.None)` for field trips (`GameBridge.Fieldtrip.cs`, `GameBridge.BotMap.cs`).
- Beneath the Stolen Lands dungeon: layout from `DungeonRandom` seeded by `PlayerDungeonState.m_Seed`, so mostly
  deterministic. [IL]
  Traps, their DCs, secret doors, shrines and chests come from unseeded `UnityEngine.Random` in
  `DungeonStageInitializer.Initialize`, run on a stage's first load (`StageArea` not the loaded area) on whichever copy
  loads it; a joined copy must get the stage in the host's save (`dungeonkeep`, `docs/research/dungeon-random.md`). [IL]

## Rest and camp

- `RestController.Start(CampPlaceView)` / `Stop()`; camp encounters `TryRollRandomEncounter` (the night's roll, one
  per rest; on a hit it spawns attackers through `SpawnCampRandomEncounter`, places them and starts combat itself) and
  `StartRandomEncounter(bool)` (the hunting critical fail only, same spawn). Both are hooked; `src/Catchpath.cs` checks
  every caller of the spawn is. [IL 2026-12-10] `Game.RestController.StartScripted(immediate)` rests at once with no camp, rations, encounter or clock
  change; `RestController.ApplyRest(unit)` is the per-character part. [IL 2026-11-28]
- Camping is the host's; a joined copy is told (`campnote`) and gets the ambush units (`campunits`, notes at the top
  of `GameBridge.Campunits.cs`).

## Party, level-up, companions

- Party screen: `GroupManager.Show(bool)`, private `SetGroup(List<UnitReference>)`; dismiss
  `GroupManagerBase.DismissCompanion`. Story-opened party screens show on both copies (#310). [IL]
- Story party screen: `ShowPartySelection.RunAction()` raises `IGroupChangerHandler.HandleCall(go, null, true)` and
  returns (the action list does not wait). `GroupManager.Go()` (isCapital: an overloaded party is refused) runs
  `SetGroup`, `Show(false)`, then `go`, which brings party members with `IsInGame` false into play beside the main
  character; `Close()` changes nothing (no close callback). With "partysel" a joined copy skips the action. [IL 2026-12-08]
- Experience alone never levels anyone. Windowless level-up: `LevelUpController.StartWithoutAssigningStaticInstance
  (unit, instantCommit, unitJson, onSuccess, mode)`, then the calls `AddClassLevels` makes. [IL 2026-11-28]
- `Player.GainPartyExperience(int)`; `partyxp` sets each character's experience to the host's figure.
- Mercenaries: `Player.CreateCustomCompanion(Action, int?, bool)`; respec `Player.RespecCompanion`; the level-up
  window's `CharacterBuildController.Commit()` (`mercask`). [IL]

## Items, loot, vendors, DLC

- Chest contents come from fixed loot tables when the object's data is first made; bodies roll their loot when created
  (`AddLoot.OnEntityCreated`). [IL]
- `ItemsCollection.Transfer(item, to)`, `ItemSlot.InsertItem / RemoveItem`; `ItemEntity.SpendCharges`,
  `TryUseFromInventory` are hooked so a joined player's potion is the host's call. [run 2026-11-27 for looting]
- Vendors: goods live in `UnitPartVendor.Inventory` or a shared table (`Player.SharedVendorTables`); no timed restock;
  `VendorLogic.BeginTrading` runs `CleanupStoreItems`; `VendorLogic.Deal()` is hooked. `ItemEntity.SellTime` (set by Deal on sold goods)
  is read only by `CleanupStoreItems` (drops sold trash older than `CleanupStoreItemsFrequency`) [IL]; Notes at the top of
  `GameBridge.Vendor.cs`. [IL]
- `VendorLogic.BeginTrading(vendor)` identifies every item of the vendor's stock and, when the vendor's
  `UnitPartVendor.AutoIdentifyPlayersInventory` is set, every item of `Player.Inventory` (`ItemEntity.Identify()`, no
  roll). A joined player's trade window did it on their copy only (run 906b spawn-vendor); the host now repeats it on
  `vendor.ask` (`GameBridge.VendorIdentifyAsPlayer`). [IL]
- DLC items: `DlcData.Enabled` asks the store (`SteamManager.Initialized && BIsDlcInstalled`); restricted items become a
  stand-in on a copy without the DLC. [IL]
- Map objects (locks, traps, hidden caches, skill-check objects) are reached through `InteractionComponent.Interact`;
  a joined copy skips the ones that would roll and takes the host's state (`GameBridge.Local.cs` line 48 onward). [IL]
- A click uses a Direct map object at once (`ClickMapObjectHandler.TryInteract` -> `Interact(user)`, no order); an
  Approach one becomes a relayed `UnitInteractWithObject` order. The object's story triggers listen on
  `IInteractionHandler` (Generic/Device/DoorInteractionView triggers). With "clickhost" a joined player's Direct click
  that does not roll is run by the host (loot containers: window here, triggers on the host). [IL] (`src/Clickhost.cs`)

## Kingdom

- The kingdom's day (`KingdomTimelineManager.UpdateTimelineOneDay`, random events, AI runner) runs once per game day;
  a joined copy does not run it and copies plain kingdom values in place (`KingdomPatch` in `src/Session.cs`; member
  list at the top of `GameBridge.Kingdom.cs`). [IL]
- The kingdom screen and settlement screens are areas (`BlueprintRoot.Kingdom.EntryPoint`, each region's
  `SettlementBuildArea`), entered with `GameHelper.EnterKingdomArea` (`GameBridge.Kingdomscreen.cs`). [IL]
- A kingdom day passes only while the party's world-map place is a claimed region's settlement:
  `KingdomTimelineManager.CanAdvanceTime()` is `PartyLocation != null && Regions.Any(r => r.IsClaimed &&
  r.Settlement?.Location == PartyLocation)`. The founding call (`KingdomStarter.FoundKingdom`) claims
  `KingdomRoot.BlueprintRegionCapital`, whose prebuilt settlement's `Location` is the region's
  `SettlementGlobalmapLocations[0]`. Off the world map, the game's own `GlobalMapTeleport` action only sets
  `Player.GlobalMap.PartyPosition = new MapPosition(location)`; the bot's `kingdom-capital` does the same. [IL]
- A kingdom day on the host also ends kingdom buffs (`EndsOnDay`), updates artisans (`Artisan.Update`; a help project
  moves `ProductionEndsOn` every day), draws the event decks at a month's start (`RollRandomEvents`) and stores timeline
  history; none of it was in the story fingerprint before switch `kingdomdeep` (`src/Kingdomdeep.cs`), which copies buffs
  that ran out, decks and timeline in place and leaves the rest to the host's save. [IL]
- No kingdom scenario has passed in the game yet; each kingdom scenario must run last (it founds a kingdom); go back
  with `H backup-load beforekingdom`.

## Turn-based mode (2.1 "Enhanced Edition", `TurnBased.Controllers`)

- Each copy rolls its own initiative (`RuleInitiativeRoll` in `UnitCombatPrepareController.Tick`), picks its own next
  unit (`CombatController.ChooseNextUnit`) and ends an idle AI turn itself (`TurnController.ContinueActing`); the
  host sends turn starts and the order (`turns`). [IL]
- The mode switch is `IngameMenuController.OnTBMToggle()` → `SettingsRoot.EnableTurnBasedMode` → `CombatController
  .Enable/Disable`, with no combat check; the host's setting wins (`tbhost`, notes at the top of
  `GameBridge.Tbhost.cs`). [IL]
- Only `CombatController.HandleCombatStart` sets a fight up (fills `m_Units` with every unit whose `IsInCombat`, sets
  `RoundNumber` and `Initialized`), reached from `Reset(true, ...)` by `Enable` (setting on; a no-op when `m_Enabled` is
  already true) or `HandlePartyCombatStateChanged`. Both are EventBus events, and `CombatController` is registered only
  in the modes Default and Cutscene: under Pause (or any other mode on top) it hears neither, and `Activate` on return
  only calls `Enable`/`Disable`. The EventBus swallows a subscriber's exception into the game's own log. In turn-based
  combat `Game.DoStartMode(Pause)` refuses, so nothing heals a missed set-up; `src/Tbstart.cs` (q931x001) runs
  `Reset(true, false)` on any copy whose fight has no units for 1 s. [IL]

## UI, pause, auto-pause

- Pause is the game mode `Pause`; `Game.PauseBind()` is the key; auto-pause is `AutoPauseController`. A joined copy
  leaves auto-pauses to the host (#217). [run, partly failing on 0.8.9: #450]
- `Game.IsPaused` is `IsModeActive(Pause)`; setting it true calls `StartMode(Pause)` (deferred to before the next tick while
  the game ticks or switches modes), and `DoStartMode` refuses Pause unless the current mode is `Default` (also in
  turn-based combat): on the world map, in a conversation or a cutscene `IsPaused = true` does nothing. [IL 2.1.7b, 2026-12-14]
- The mod's own window is Unity Mod Manager's (Ctrl+F10); on-screen lines go to the combat log (`BattleLogManager`).

## UI windows driven by the test bot (issue #1114)

Read from the IL of Assembly-CSharp.dll 2.1.7b and compiled against it (tools/build-mcs.sh, `coretypes: ok`) on 2026-12-16; none of it has run in the game.
- [IL] `UI.ServiceWindow.ItemSlot.StartDrag()` only fades the icon and raises `ISlotsController.HandleSlotDragStart(slot)`; nothing moves while the mouse is held. `EndDrag(PointerEventData)` reads the static `DragNDropManager.DropTarget` (null: cancel, icon faded back) else raises `ISlotsController.HandleSlotDragEnd(from, targetSlot)`. The mutation is in `InventorySlotsController.HandleSlotDragEnd` (RemoveItem on the holding slot, InsertItem on the target, TryMerge, RefreshSlots), which uses the widget's current `Item`: a redraw between begin and drop changes what is moved.
- [IL] `ServiceWindowController.HandleOpenInventory()` / `HandleOpenSpellbook()` are public; `Inventory` (UIWindow: `IsShow`, `Stash`, `Doll.GetSlotList()`, `Doll.CurrentUnit`). `GroupController.Instance.SelectUnit(unit)` is the portrait click.
- [IL] Level-up window: `CharSLevel.LevelUp` raises `ILevelUpInitiateUIHandler.HandleLevelUpStart(descriptor, null, null, CharBuildMode)`; `CharacterBuildController.HandleLevelUpStart` returns unless `LevelUpController.CanLevelUp`, then `LevelUpController.Start` + `Show(true)`. Confirm = `CharacterBuildController.Commit()` (-> `LevelUpController.Commit`, then `ILevelUpCompleteUIHandler`). Choices: `SetClass`, `SpendAttributePoint(stat, bool)`, `SpendSkillPoint`, `SetFeature`.
- [IL] Spellbook window: `SpellBookController.PosibleMemorize/MemorizeWithSound(spell, slot)` call `CurrentSpellbook.Memorize`; `SpellSlotItem.TryForgetSpell()` calls `ForgetMemorized` on its private `m_SpellMechanicSlotData` then `OnChangeMemorizePanel()`.
- [IL] Vendor window: the conversation action `StartTrade` raises `IVendorUIHandler.HandleTradeStarted(vendor)`; `VendorUI` posts the open to the main thread. `VendorUI.Deal()` (Deal button) calls `VendorLogic.Deal` and redraws; `HandleTradeExit()` closes.
- [guess] Whether the windows' slot widgets exist in the frame after the open (the bot words answer "fail" and the scenarios `retry`); whether a correction redraws the stash while a drag is held.

## Platform: Steam, Unity Mod Manager, Harmony

- Steamworks.NET 11.0.0 (SDK 1.41) in `Assembly-CSharp-firstpass.dll`; the game starts Steam itself; a
  `steam_appid.txt` lets a copy started outside Steam sign in, and two copies at once both did. [run 2026-11-27]
- Unity Mod Manager 0.33.3, Assembly method; mods in `<game dir>/Mods`; `[EnableReloading]` + `OnUnload` lets its
  Reload button (or `ModEntry.Reload` by reflection) reload this mod in a running game. [run 2026-11-27]
- Its `0Harmony12.dll` wraps Harmony 2.0.1: when one prefix returns false the original is skipped but every other
  prefix and postfix still run, so a prefix must check for itself whether another blocked the call. [run offline]
- A missing type in a class-level field or an mcs lambda cache field fails the whole class at load, which is why the
  coretypes check exists (`tools/coretypes/CoreTypes.cs`). [run offline on Mono 6.8; guessed for Unity's Mono]
