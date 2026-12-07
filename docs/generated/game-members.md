<!-- Made by tools/gen-docs.py from the repository; do not edit by hand. Rerun it after a change. -->

# Game members the mod touches, by subsystem (game 2.1.7b)

Read this before opening decompiled game code: it names each member the mod hooks, patches as a rule or
looks up by reflection, which feature switch owns it, and what goes wrong without it. What the game does
at these points is summarised in `docs/game/README.md`. Source: `hooks/hooks-2.1.7b.txt`; `tools/hook-inventory/inventory.txt`
gives the line in `src/Main.cs` or `src/Game/` that installs each hook.

Kinds: **hook** = Harmony prefix/postfix (handlers named), **rule hook** = `OnTrigger` of a rule patched by
the client-autonomy log, **lookup** = a member read or called by name through reflection.

| Subsystem | hooks | rule hooks | lookups |
|---|---|---|---|
| [Turn-based combat](#turn-based-combat) | 5 | 0 | 15 |
| [Kingdom](#kingdom) | 24 | 3 | 1 |
| [Saves and loading](#saves-and-loading) | 15 | 0 | 2 |
| [Areas, travel, world map, dungeon](#areas-travel-world-map-dungeon) | 15 | 0 | 1 |
| [Rest and camp](#rest-and-camp) | 7 | 0 | 5 |
| [Dice and randomness](#dice-and-randomness) | 4 | 2 | 4 |
| [Story: dialog, cutscenes, quests, scripted actions](#story-dialog-cutscenes-quests-scripted-actions) | 34 | 0 | 7 |
| [Items, loot, vendors, DLC](#items-loot-vendors-dlc) | 16 | 1 | 5 |
| [Party, level-up, companions](#party-level-up-companions) | 8 | 0 | 5 |
| [Spells, abilities, buffs, area effects](#spells-abilities-buffs-area-effects) | 32 | 10 | 9 |
| [Rules: attacks, damage, checks, stealth](#rules-attacks-damage-checks-stealth) | 12 | 31 | 1 |
| [Units: orders, life, AI, conditions](#units-orders-life-ai-conditions) | 28 | 0 | 6 |
| [Map objects and traps](#map-objects-and-traps) | 3 | 0 | 2 |
| [UI, pause, game modes, logs](#ui-pause-game-modes-logs) | 7 | 0 | 3 |
| [Platform (Steam, Unity Mod Manager)](#platform-steam-unity-mod-manager) | 0 | 0 | 1 |

## Turn-based combat

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| hook | turns | `CombatController::ChooseNextUnit()` | turn-based: next unit (a client would choose its own next turn) | TurnsChooseNextPrefix |
| hook | turns | `CombatController::HandleDelayTurn(UnitEntityData, UnitEntityData)` | turn-based: delay carried out (other players would not see a delay) | TbmoreDelayDonePostfix |
| hook | turns | `CombatController::StartTurn(UnitEntityData)` | turn-based: turn start (a client would start turns the host has not) | TurnsStartTurnPrefix / TurnsStartTurnPostfix |
| hook | turns | `TurnController::DelayInitiaive(UnitEntityData)` | turn-based: delay (a delay would change the order on one copy only) | TurnsDelayPrefix |
| hook | turns | `TurnController::ToEnd()` | turn-based: turn end (a client would end the host's turns on its own) | TurnsToEndPrefix |
| lookup | turns | `CombatController+TBUnitInfo` | TbInfoType |  |
| lookup | turns | `CombatController+TBUnitInfo::ActingInSurpriseRound` | TbInfoActingSurprise |  |
| lookup | turns | `CombatController+TBUnitInfo::InitiativeOverride` | TbInfoOverride |  |
| lookup | turns | `CombatController+TBUnitInfo::InitiativeSequence` | TbInfoSequence |  |
| lookup | turns | `CombatController+TBUnitInfo::Surprised` | TbInfoSurprised |  |
| lookup | turns | `CombatController+TBUnitInfo::Surprising` | TbInfoSurprising |  |
| lookup | turns | `CombatController+TBUnitInfo::Unit` | TbInfoUnit |  |
| lookup | turns | `CombatController::RoundNumber` | TbRoundNumber |  |
| lookup | turns | `CombatController::SortUnits(String)` | TbSortUnits |  |
| lookup | turns | `CombatController::StartRound()` | TbStartRound |  |
| lookup | turns | `CombatController::m_HasSurpriseRound` | TbHasSurprise |  |
| lookup | turns | `CombatController::m_KnownInitiative` | TbKnownInitiative |  |
| lookup | turns | `CombatController::m_NextUnit` | TbNextUnit |  |
| lookup | turns | `CombatController::m_NextUnitChosenThisTick` | TbNextChosen |  |
| lookup | turns | `CombatController::m_Units` | TbUnits |  |

## Kingdom

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| hook | scripttravel | `EnterKingdomArea::RunAction()` | story entry to the kingdom (a joined copy waits for the host) | ScripttravelPrefix |
| hook | storybox | `EnterKingdomArea::RunAction()` | kingdom 'spend time' box (a joined copy would run a kingdom day by itself) | StoryBoxKingdomPrefix / StoryBoxActionPostfix |
| hook | scripttravel | `CapitalExit::RunAction()` | story exit from the capital (a joined copy waits for the host's save) | ScripttravelPrefix |
| hook | core | `KingdomState::SetKingdomName(String)` | kingdom: name the kingdom | KingdomAlwaysPrefix |
| hook | core | `KingdomState::SkipTime()` | kingdom: skip a day | KingdomAlwaysPrefix |
| hook | core | `KingdomTimelineManager::UpdateTimeline()` | kingdom day (a client would roll its own kingdom events) | LocalKingdomDayPrefix / LocalKingdomDayPostfix |
| hook | rng | `KingdomTimelineManager::UpdateTimelineOneDay()` | rng diagnostics: kingdom day (report only) | RngGenKingdomPrefix / RngGenPostfix |
| hook | core | `LeaderState::SetLeaderSelection(LeaderState+Leader)` | kingdom: choose an advisor | KingdomAlwaysPrefix |
| hook | core | `RegionState::FoundSettlement(RegionSettlementLocation, String)` | kingdom: found a settlement | KingdomAlwaysPrefix |
| hook | core | `SettlementState::Build(BlueprintSettlementBuilding, SettlementGridTopology+Slot, Boolean)` | kingdom: build | KingdomScreenPrefix |
| hook | core | `SettlementState::LevelUp()` | kingdom: upgrade a settlement | KingdomScreenPrefix |
| hook | core | `SettlementState::Sell(SettlementBuilding)` | kingdom: sell a building | KingdomAlwaysPrefix |
| hook | core | `SettlementState::UpgradeBuilding(SettlementBuilding)` | kingdom: upgrade a building | KingdomAlwaysPrefix |
| hook | core | `SettlementState::set_Name(String)` | kingdom: rename a settlement | KingdomRenamePrefix |
| hook | core | `KingdomTask::Cancel()` | kingdom: cancel an event | KingdomScreenPrefix |
| hook | core | `KingdomTask::CancelLeader(Boolean)` | kingdom: take an advisor off an event | KingdomScreenPrefix |
| hook | core | `KingdomTask::HandleByLeader(LeaderState)` | kingdom: assign an advisor to an event | KingdomScreenPrefix |
| hook | core | `KingdomTask::IgnoreTask(Boolean)` | kingdom: ignore an event | KingdomAlwaysPrefix |
| hook | core | `KingdomTask::Start(Boolean)` | kingdom: start an event or project | KingdomAlwaysPrefix |
| hook | core | `KingdomTaskEvent::IgnoreTask(Boolean)` | kingdom: ignore an event (event override) | KingdomAlwaysPrefix |
| hook | core | `KingdomTaskEvent::Start(Boolean)` | kingdom: start an event (event override) | KingdomAlwaysPrefix |
| hook | core | `KingdomEventUIView::UnignoreTask(Boolean)` | kingdom: take back an ignored event | KingdomAlwaysPrefix |
| hook | core | `KingdomRegionUIView::StartClaimProject()` | kingdom: start a region claim | KingdomAlwaysPrefix |
| hook | core | `KingdomPurchaseBuildPoint::OnConfirmClick()` | kingdom: buy build points | KingdomAlwaysPrefix |
| lookup | kingdom | `KingdomState::Unrest` | KingdomUnrestSetter |  |
| rule hook | autonomy | `RuleCalculateBPGain::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCalculateBuildingCost::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleMakeRoll::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |

## Saves and loading

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| hook | dlcimporthost | `DlcRoot+DlcImportSettings::DoImport(SaveInfo)` | DLC import (player 2 could import from their own saves alone) | DlcDoImportPrefix |
| hook | core | `SaveManager::PrepareSave(SaveInfo)` | save folder, new saves | NewSaveFix |
| hook | core | `SaveManager::UpdateSaveListAsync()` | save folder, list refresh | SaveListFix |
| hook | core | `SaveManager::UpdateSaveListTask()` | save folder, list task | SaveListFix |
| hook | cloudskip | `SteamSavesReplicator::DeleteSave(SaveInfo)` | Steam Cloud delete of the mod's co-op saves | CloudDeletePrefix |
| hook | cloudskip | `SteamSavesReplicator::PullUpdates()` | Steam Cloud download on a test copy | CloudPullPrefix |
| hook | cloudskip | `SteamSavesReplicator::RegisterSave(SaveInfo)` | Steam Cloud upload of the mod's co-op saves | CloudRegisterPrefix |
| hook | skipautosave | `Game::LoadArea(BlueprintArea, BlueprintAreaEnterPoint, AutoSaveMode, Boolean, SaveInfo)` | the game's area-change autosave on a joined copy (skipped with skipautosave) | OwnsaveLoadAreaPrefix |
| hook | travelsave | `Game::LoadArea(BlueprintArea, BlueprintAreaEnterPoint, AutoSaveMode, Boolean, SaveInfo)` | area change begins (travel save in the loading screen) | TravelsaveLoadAreaPrefix |
| hook | core | `Game::LoadGame(SaveInfo)` | game load (a soak could not tell which save it runs on) | SoakLoadPrefix |
| hook | core | `Game::LoadGame(SaveInfo)` | loading a save (a client's own load, F9 included, would put it out of step) | PlayersLoadPrefix |
| hook | core | `Game::LoadGame(SaveInfo)` | loaded save (old co-op saves are not tidied without it) | LeaveLoadGamePrefix |
| hook | skipautosave | `Game::SaveGame(SaveInfo, Action)` | the game's autosaves on a joined copy (skipped with skipautosave) | OwnsaveSaveGamePrefix |
| hook | dlcimporthost | `SaveInjectorInGameViewModel::HandleImportFromDLC(DlcType, List`1<SaveInfo>)` | DLC import window (player 2 could import from their own saves alone) | DlcOfferPrefix |
| hook | dlcimporthost | `InGameUiStaticPartContext::HandleImportFromDLC(DlcType, List`1<SaveInfo>)` | DLC import window, console layout (player 2 could import from their own saves alone) | DlcOfferPrefix |
| lookup | core | `SaveManager::m_SavePath` | SavePathField |  |
| lookup | core | `SteamSavesReplicator` | rep |  |

## Areas, travel, world map, dungeon

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| hook | core | `LocationRevealController::Tick()` | world-map location reveals (a client would roll its own) | LocalMapRevealPrefix |
| hook | scripttravel | `TeleportParty::RunAction()` | story teleport to another area (a joined copy waits for the host's save) | ScripttravelPrefix |
| hook | scripttravel | `ActionEnterToDungeon::RunAction()` | story entry to the dungeon (a joined copy waits for the host's save) | ScripttravelPrefix |
| hook | scripttravel | `ActionGoDeeperIntoDungeon::RunAction()` | story step deeper into the dungeon (a joined copy waits for the host's save) | ScripttravelPrefix |
| hook | floors | `Game::Teleport(BlueprintAreaEnterPoint)` | area part change (another player's copy would stay on the old floor, in darkness) | PartsTeleportPostfix |
| hook | core | `GlobalMapRules::EnterEncounter()` | world map: enter an encounter | MapEncounterPrefix |
| hook | core | `GlobalMapRules::EnterLocation()` | world map: enter a location | MapEnterPrefix |
| hook | core | `GlobalMapRules::GoToLocationRevealed(GlobalMapLocation)` | world map: travel to a location (a client's travel would split the clock) | MapGoToLocationPrefix |
| hook | core | `GlobalMapRules::GoToMarker(GlobalMapUiDirectionMarker)` | world map: travel to a marker | MapGoToMarkerPrefix |
| hook | core | `GlobalMapRules::OnBreak()` | world map: pause or continue travel | MapBreakPrefix |
| hook | core | `GlobalMapRules::TravelByDirection(GlobalMapLocation)` | world map: travel by compass direction | MapDirectionPrefix |
| hook | core | `GlobalMapRules::TravelToMapPosition(MapPosition)` | world map: travel to a position (console UI) | MapPositionPrefix |
| hook | core | `GlobalMapUI::OnStop()` | world map: stop button | MapStopPrefix |
| hook | core | `LocationData::ClaimResource()` | world map: claim a resource | MapClaimPrefix |
| hook | core | `TeleportModel::Go()` | world map: teleport circle | MapTeleportPrefix |
| lookup | core | `TeleportModel::m_Destination` | TeleportDestination |  |

## Rest and camp

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| hook | core | `RestController::ApplyRest(UnitDescriptor)` | rests (clients will keep used spells after the host rests) | RestPostfix |
| hook | core | `RestController::SpawnCampPlace(Vector3)` | camp marker (a client could camp on its own) | SpawnCampPlacePrefix |
| hook | core | `RestController::Start(CampPlaceView)` | camp start | RestStartPrefix / RestStartPostfix |
| hook | core | `RestController::StartRandomEncounter(Boolean)` | camp encounter | CampEncounterPrefix / CampEncounterPostfix |
| hook | core | `RestController::Stop()` | camp end (no save is sent after the host camps) | RestStopPostfix |
| hook | rng | `RestController::TryRollRandomEncounter()` | rng diagnostics: camp encounter roll (report only) | RngGenCampPrefix / RngGenPostfix |
| hook | core | `RestInteraction::OnInteract(UnitEntityData)` | camp fire (a client could camp on its own) | RestInteractPrefix |
| lookup | campnote | `CampingState::Builders` | _campBuilders |  |
| lookup | campnote | `CampingState::Cookers` | _campCookers |  |
| lookup | campnote | `CampingState::Guards` | _campGuards |  |
| lookup | campnote | `CampingState::Hunters` | _campHunters |  |
| lookup | campnote | `CampingState::Special` | _campSpecial |  |

## Dice and randomness

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| hook | scriptrolls | `RandomAction::RunAction()` | scripted random branches (each copy will pick its own) | ScriptRandomPrefix |
| hook | scriptrolls | `RandomPartyUnit::GetValue()` | random party member in scripts (each copy will pick its own) | ScriptPartyUnitPrefix / ScriptPartyUnitPostfix |
| hook | attackhost | `RulebookEvent+Dice::D(Int32, DiceType)` | attack dice (each copy will roll its own attacks) | AttackDicePrefix / AttackDicePostfix |
| hook | rng | `RulebookEvent+Dice::D(Int32, DiceType)` | rng diagnostics: dice (report only) | RngDicePrefix |
| rule hook | autonomy | `RuleInitiativeRoll::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleRollDice::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| lookup | rng | `Random+State::s0` |  |  |
| lookup | rng | `Random+State::s1` |  |  |
| lookup | rng | `Random+State::s2` |  |  |
| lookup | rng | `Random+State::s3` |  |  |

## Story: dialog, cutscenes, quests, scripted actions

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| hook | core | `CutscenePlayerData::Start(Boolean)` | cutscene start | CutsceneStartPostfix |
| hook | core | `CutscenePlayerData::Stop()` | cutscene stopped | CutsceneStopPostfix |
| hook | core | `CutscenePlayerData::set_IsFinished(Boolean)` | cutscene finished | CutsceneFinishedPostfix |
| hook | questclock | `QuestObjective::Fail()` | quest deadline fails (not logged, the host's check not made urgent) | QuestFailPostfix |
| hook | partywipe | `GameOverController::Tick()` | game over (a client's own game would end on its own) | GameOverPrefix |
| hook | core | `DialogController::SelectAnswer(BlueprintAnswer, UnitEntityData)` | conversation answer run (a client could play an answer before the host's skill-check results arrive) | DialogAnsweredPostfix |
| hook | core | `DialogController::SelectAnswer(BlueprintAnswer, UnitEntityData)` | conversation answers (conversations will not be shared) | DialogAnswerPrefix |
| hook | core | `DialogController::StartDialog(BlueprintDialog, UnitEntityData, UnitEntityData, MapObjectView, LocalizedString)` | conversation start (conversations will not be shared) | DialogStartPrefix |
| hook | core | `DialogController::StartScheduledDialogImmediately()` | conversation begins | DialogBeganPostfix |
| hook | core | `DialogController::StopDialog()` | conversation end | DialogStopPrefix |
| hook | questclock | `TimedQuestController::Tick()` | quest deadlines (each copy will run its own) | QuestTickPrefix / QuestTickPostfix |
| hook | hostgameover | `GameOver::RunAction()` | story game-over action (a joined copy's game would end on its own) | GameOverActionPrefix |
| hook | scriptunits | `RecruitInactive::RunAction()` | script recruit of an inactive companion (paired with the host's id) | ScriptunitsPrefix / ScriptunitsPostfix |
| hook | scriptrolls | `RollPartySkillCheck::RunAction()` | scripted party skill checks (each copy will roll its own outside conversations) | ScriptPartyActionPrefix / ScriptCheckPostfix |
| hook | scriptrolls | `RollSkillCheck::RunAction()` | scripted skill checks (each copy will roll its own outside conversations) | ScriptCheckPrefix / ScriptCheckPostfix |
| hook | storybox | `ShowDialogBox::RunAction()` | story yes/no boxes (each player answers their own) | StoryBoxDialogPrefix / StoryBoxActionPostfix |
| hook | storybox | `ShowMessageBox::RunAction()` | story message boxes (each player closes their own) | StoryBoxMessagePrefix / StoryBoxActionPostfix |
| hook | scriptunits | `Spawn::RunAction()` | script spawn (units from a level script get the host's ids) | ScriptunitsPrefix / ScriptunitsPostfix |
| hook | scriptunits | `Summon::RunAction()` | script summon (units from a level script get the host's ids) | ScriptunitsPrefix / ScriptunitsPostfix |
| hook | scriptunits | `SummonUnitCopy::RunAction()` | script unit copy (units from a level script get the host's ids) | ScriptunitsPrefix / ScriptunitsPostfix |
| hook | healthtrig | `DamageToMapObjectTrigger::Trigger(RuleDealDamage)` | damage to map objects (a wall broken on the host would stand on the others) | HealthtrigPrefix / HealthtrigPostfix |
| hook | healthtrig | `DamageTypeTrigger::HandleDamageDealt(RuleDealDamage)` | damage type triggers (their actions on the host would not happen on the others) | HealthtrigPrefix / HealthtrigPostfix |
| hook | clickhost | `DeviceInteractionTrigger::OnInteract(UnitEntityData, InteractionComponent)` | clickhost: DeviceInteractionTrigger of a loot container opened by a joined player | ClickhostTriggerPrefix |
| hook | clickhost | `DeviceInteractionTrigger::OnInteractionRestricted(UnitEntityData, InteractionComponent)` | clickhost: DeviceInteractionTrigger (restricted) of a loot container opened by a joined player | ClickhostRestrictedPrefix |
| hook | clickhost | `DoorInteractionViewTrigger::OnInteract(UnitEntityData, InteractionComponent)` | clickhost: DoorInteractionViewTrigger of a loot container opened by a joined player | ClickhostTriggerPrefix |
| hook | clickhost | `DoorInteractionViewTrigger::OnInteractionRestricted(UnitEntityData, InteractionComponent)` | clickhost: DoorInteractionViewTrigger (restricted) of a loot container opened by a joined player | ClickhostRestrictedPrefix |
| hook | healthtrig | `EvaluatedUnitHealthTrigger::HandleDamageDealt(RuleDealDamage)` | health triggers, evaluated unit (a boss phase on the host would not happen on the others) | HealthtrigPrefix / HealthtrigPostfix |
| hook | clickhost | `GenericInteractionTrigger::OnInteract(UnitEntityData, InteractionComponent)` | clickhost: GenericInteractionTrigger of a loot container opened by a joined player | ClickhostTriggerPrefix |
| hook | clickhost | `GenericInteractionTrigger::OnInteractionRestricted(UnitEntityData, InteractionComponent)` | clickhost: GenericInteractionTrigger (restricted) of a loot container opened by a joined player | ClickhostRestrictedPrefix |
| hook | healthtrig | `UnitHealthTrigger::HandleDamageDealt(RuleDealDamage)` | health triggers (a boss phase on the host would not happen on the others) | HealthtrigPrefix / HealthtrigPostfix |
| hook | autonomy | `ActionList::Run()` | client-autonomy log: scripted actions | AutonomyActionsPrefix / AutonomyActionsPostfix |
| hook | healthtrig | `ActionList::Run()` | health triggers, their action lists (a boss phase on the host would not happen on the others) | HealthtrigListPrefix |
| hook | rewardhost | `ActionList::Run()` | scripted rewards on a joined copy (each would be reported to the host as a pick-up) | RewardListPrefix / RewardListPostfix |
| hook | storybox | `UIUtility::ShowMessageBox(String, DialogMessageBoxBase+BoxType, Action`1<DialogMessageBoxBase+BoxButton>, Action`1<TMP_LinkInfo>)` | message boxes of story actions (not relayed) | StoryBoxShowPrefix |
| lookup | repair | `Quest::m_NextObjectiveOrder` | QuestNextOrderField |  |
| lookup | repair | `Quest::m_State` | QuestStateField |  |
| lookup | repair | `QuestObjective::m_IsVisible` | ObjectiveVisibleField |  |
| lookup | repair | `QuestObjective::m_ObjectiveStartTime` | ObjectiveStartField |  |
| lookup | repair | `QuestObjective::m_State` | ObjectiveStateField |  |
| lookup | core | `DialogController::StartDialog(BlueprintDialog, UnitEntityData, UnitEntityData, MapObjectView, LocalizedString)` | StartDialogExact |  |
| lookup | mercask | `CharacterBuildController::OnHideDialogAnswer(DialogMessageBoxBase+BoxButton)` | MercHideAnswer |  |

## Items, loot, vendors, DLC

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| hook | copyitem | `CopyItem::Copy(ItemEntity, UnitEntityData)` | copy a scroll or recipe (a player's copied spell would stay on their copy and be lost with the host's next save) | CopyitemCopyPrefix |
| hook | dlcimporthost | `DlcRoot+DlcImportSettings::CancelImport()` | DLC import declined (player 2's copy alone would remember it) | DlcCancelImportPrefix |
| hook | core | `ItemEntity::SpendCharges(UnitDescriptor)` | item charges (a client's used potion flickers back for a second) | SpendChargesPostfix |
| hook | core | `ItemEntity::TryIdentify(UnitReference, Int32)` | item identification (a client would roll its own) | LocalIdentifyPrefix |
| hook | core | `ItemEntity::TryUseFromInventory(UnitEntityData, TargetWrapper)` | inventory use (a client's potion from the inventory only works on its own copy) | UseFromInventoryPrefix |
| hook | core | `ItemsCollection::DropItem(ItemEntity)` | dropping an item (a client's dropped item would be copied back) | PlayersDropPrefix |
| hook | stash | `ItemsCollection::Transfer(ItemEntity, Int32, ItemsCollection, Boolean)` | moving items into the stash or a container (a client's item came back into its inventory) | StashTransferPrefix / StashTransferPostfix |
| hook | vendorstock | `VendorLogic::BeginTrading(UnitEntityData)` | vendor window opened (a vendor's goods are not copied from the host) | VendorBeginTradingPostfix |
| hook | core | `VendorLogic::Deal()` | vendor deals, after (a client's deal is sent before the game has made it) | DealPostfix |
| hook | core | `VendorLogic::Deal()` | vendor deals (a client's purchases will not reach the host) | DealPrefix |
| hook | vendorstock | `VendorLogic::Deal()` | vendor deals, host (the host's purchases do not reach the other players' vendors) | VendorDealPostfix |
| hook | core | `LootWindowController::HandleLootInterraction(UnitEntityData, ItemsCollection, String)` | loot window (another player's chest opened the window on every copy) | LootWindowItemsPrefix |
| hook | core | `LootWindowController::HandleLootInterraction(UnitEntityData, EntityViewBase[], LootContainerType, Action)` | loot window, containers (another player's chest opened the window on every copy) | LootWindowObjectsPrefix |
| hook | orderorigin | `MechanicActionBarSlotItem::OnClick()` | order origin: action bar click (MechanicActionBarSlotItem) | OrderoriginClickPrefix / OrderoriginClickPostfix |
| hook | toggles | `MechanicActionBarSlotItem::OnClick()` | toggle abilities, item slot | TogglesClickPrefix / TogglesClickPostfix |
| hook | rng | `AddLoot::OnEntityCreated(UnitEntityData)` | rng diagnostics: spawned loot (report only) | RngGenLootPrefix / RngGenPostfix |
| lookup | dlcitems | `DlcRoot+DlcData::m_Enabled` | DlcsaveEnabledField |  |
| rule hook | autonomy | `RuleIdentifyItem::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| lookup | lootrefresh | `LootWindowController::RefreshAllSlots()` | LootwinRefreshAllSlots |  |
| lookup | lootrefresh | `LootWindowController::m_Collector` | LootwinCollectorField |  |
| lookup | vendorstock | `VendorUI::UpdatePlayerMoneyAndInventoryWeight()` | money |  |
| lookup | lootlists | `LootComponent+LootPersistentData::Unit` | LootwinUnitField |  |

## Party, level-up, companions

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| hook | core | `Player::CreateCustomCompanion(Action, Nullable`1<Int32>, Boolean)` | hiring a mercenary (a client would create its own) | PlayersCustomCompanionPrefix |
| hook | core | `Player::RespecCompanion(UnitEntityData, Action)` | respec (a client would rebuild a character on its own copy) | PlayersRespecPrefix |
| hook | core | `GroupManager::SetGroup(List`1<UnitReference>)` | party screen confirm (a client's party choice would not reach the host) | PlayersSetGroupPrefix |
| hook | core | `GroupManager::Show(Boolean)` | party screen open or closed | PlayersGroupShowPostfix |
| hook | core | `GroupManagerBase::DismissCompanion(UnitReference)` | dismissing a companion (a client could dismiss one on its own copy) | PlayersDismissPrefix |
| hook | mercask | `CharacterBuildController::Commit()` | mercenary window done (a joined player's mercenary would be made on its own copy only) | MercCommitPrefix |
| hook | levelcheck | `CharacterBuildController::HandleLevelUpStart(UnitDescriptor, JToken, Action, LevelUpState+CharBuildMode)` | level-up check (a joined player could open the level-up window for a level-up the host refuses) | LevelCheckPrefix |
| hook | core | `LevelUpController::Commit()` | level-ups (a client's level-up will be replaced by the host's save) | LevelUpCommitPrefix / LevelUpCommitPostfix |
| lookup | core | `UnitPartImportableCompanion` | ImportableCompanionType |  |
| lookup | core | `UnitPartImportableCompanion::Levels` | ImportableCompanionLevels |  |
| lookup | mercask | `LevelUpController::AddAction(ILevelUpAction, Boolean)` | MercAddAction |  |
| lookup | core | `LevelUpController::m_PlanChanged` | PlanChangedField |  |
| lookup | core | `UnitProgressionData::Experience` | ExperienceSetter |  |

## Spells, abilities, buffs, area effects

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| hook | orderorigin | `ClickWithSelectedAbilityHandler::OnClick(GameObject, Vector3, Int32, Boolean, Boolean)` | order origin: ability click | OrderoriginClickPrefix / OrderoriginClickPostfix |
| hook | roundsavehost | `BuffSaveOrDieEachRound::OnNewRound()` | per-round save-or-die (each copy will roll its own and kill on its own) | RoundsaveDiePrefix |
| hook | roundsavehost | `BuffStatusCondition::OnNewRound()` | per-round saves of conditions (each copy will roll its own, against DC 11 once the host's buff is copied) | RoundsaveStatusPrefix |
| hook | areafollow | `AreaEffectEntityData::ShouldUnitBeInside(UnitEntityData)` | who is inside area effects (each copy will decide from its own positions) | AreaInsidePostfix |
| hook | areahost | `AreaEffectEntityData::TryOvercomeSpellResistance(UnitEntityData)` | area spell resistance (each copy will roll its own) | AreaSrPrefix / AreaSrPostfix |
| hook | core | `RuleSummonUnit::OnTrigger(RulebookEventContext)` | summons, host (clients will not see the host's summons) | SummonPostfix |
| hook | orderorigin | `MechanicActionBarSlot::OnClick()` | order origin: action bar click (MechanicActionBarSlot) | OrderoriginClickPrefix / OrderoriginClickPostfix |
| hook | orderorigin | `MechanicActionBarSlotAbility::OnClick()` | order origin: action bar click (MechanicActionBarSlotAbility) | OrderoriginClickPrefix / OrderoriginClickPostfix |
| hook | toggles | `MechanicActionBarSlotActivableAbility::OnClick()` | toggle abilities, action bar (a player's Power Attack, Rage or performance would not reach the host) | TogglesClickPrefix / TogglesClickPostfix |
| hook | orderorigin | `MechanicActionBarSlotMemorizedSpell::OnClick()` | order origin: action bar click (MechanicActionBarSlotMemorizedSpell) | OrderoriginClickPrefix / OrderoriginClickPostfix |
| hook | orderorigin | `MechanicActionBarSlotSpontaneusConvertedSpell::OnClick()` | order origin: action bar click (MechanicActionBarSlotSpontaneusConvertedSpell) | OrderoriginClickPrefix / OrderoriginClickPostfix |
| hook | orderorigin | `MechanicActionBarSlotSpontaneusSpell::OnClick()` | order origin: action bar click (MechanicActionBarSlotSpontaneusSpell) | OrderoriginClickPrefix / OrderoriginClickPostfix |
| hook | toggles | `ActivatableAbility::set_IsOn(Boolean)` | toggle abilities, switching (a player's toggle would not reach the host) | TogglesSetPrefix |
| hook | visiblehold | `BuffCollection::TriggerRuleApplyBuff(BlueprintBuff, MechanicsContext, Nullable`1<TimeSpan>)` | buffs held until the host agrees (a buff rolled here shows at once) | VholdBuffPrefix |
| hook | fizzlehost | `UnitUseAbility::MakeConcentrationCheck(RuleDealDamage)` | concentration while casting (each copy will roll its own) | FizzleCheckPrefix |
| hook | fizzlehost | `UnitUseAbility::MakeConcentrationCheckIfCastingIsDifficult()` | concentration for a difficult cast (each copy will roll its own) | FizzleDifficultPrefix |
| hook | savebuffhost | `ContextActionApplyBuff::RunAction()` | buffs applied (each copy will apply its own save's buffs) | SavebuffApplyPrefix |
| hook | savebuffhost | `ContextActionConditionalSaved::RunAction()` | save branches (buffs a saving throw decides cannot be told apart) | SavebuffBranchPrefix / SavebuffBranchPostfix |
| hook | killhost | `ContextActionKillTarget::RunAction()` | save-or-die kills (each copy will kill by its own save, a unit can die on one copy only) | KillhostPrefix |
| hook | pronehost | `ContextActionKnockdownTarget::RunAction()` | knockdowns (each copy will knock down on its own) | ProneKnockdownPrefix |
| hook | savebuffhost | `ContextActionOnRandomAreaTarget::RunAction()` | random target in an area (buffs on another unit than the host's) | SavebuffRandomPrefix / SavebuffRandomPostfix |
| hook | savebuffhost | `ContextActionOnRandomTargetsAround::RunAction()` | random targets around (buffs on other units than the host's) | SavebuffRandomPrefix / SavebuffRandomPostfix |
| hook | savebuffhost | `ContextActionRandomize::RunAction()` | random branches in spells (buffs of another branch than the host's) | SavebuffRandomPrefix / SavebuffRandomPostfix |
| hook | savebuffhost | `ContextActionRemoveBuff::RunAction()` | buffs removed (each copy will remove by its own save) | SavebuffRemovePrefix |
| hook | core | `ContextActionSpawnMonster::RunAction()` | summons, clients (each copy would make its own summons, the enemy's not at all) | SpawnMonsterPrefix |
| hook | scriptunits | `ContextActionSpawnUnlinkedMonster::RunAction()` | unlinked monster spawn (units from a level script get the host's ids) | ScriptunitsPrefix / ScriptunitsPostfix |
| hook | mirrorhost | `UnitPartMirrorImage::TryAbsorbHit(Boolean)` | mirror images (each copy will pop its own on every attack) | MirrorAbsorbPrefix |
| hook | spellprep | `Spellbook::AddCustomSpell(AbilityData)` | spell preparation, metamagic spell written | SpellprepCustomAddPostfix |
| hook | spellprep | `Spellbook::ForgetMemorized(SpellSlot)` | spell preparation, forget | SpellprepForgetPostfix |
| hook | spellprep | `Spellbook::Memorize(AbilityData, SpellSlot)` | spell preparation, memorize (a player's prepared spells would stay on their copy) | SpellprepMemorizePostfix |
| hook | spellprep | `Spellbook::RemoveCustomSpell(AbilityData)` | spell preparation, metamagic spell removed | SpellprepCustomRemovePostfix |
| hook | spellprep | `Spellbook::SwapSlots(SpellSlot, SpellSlot)` | spell preparation, move to another slot | SpellprepSwapPostfix |
| lookup | combatcheck | `AreaEffectEntityData::m_CreationTime` | _combatcheckCreated |  |
| lookup | combatcheck | `AreaEffectEntityData::m_Duration` | _combatcheckDuration |  |
| rule hook | autonomy | `RuleCalculateAbilityParams::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCalculateArcaneSpellFailureChance::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCastSpell::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCheckCastingDefensively::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCheckConcentration::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleApplyBuff::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleApplyMetamagic::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCollectMetamagic::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleDispelMagic::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleSummonUnit::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| lookup | fizzlehost | `UnitUseAbility::ConcentrationCheckFailed` | p |  |
| lookup | killhost | `ContextAction::Target` | _killhostTarget |  |
| lookup | core | `ContextActionOnRandomAreaTarget` | randomArea |  |
| lookup | core | `ContextActionOnRandomTargetsAround` | randomAround |  |
| lookup | core | `ContextActionRandomize` | randomize |  |
| lookup | buffparams | `MechanicsContext::SpellLevel` | _buffparamsSpellLevel |  |
| lookup | buffparams | `MechanicsContext::m_Params` | _buffparamsParamsField |  |

## Rules: attacks, damage, checks, stealth

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| hook | core | `AutoPauseController::OnEventDidTrigger(RuleDealDamage)` | auto-pause on damage (a joined player's 'weapon is ineffective' pause would stop everyone on every hit) | AutopauseDamagePrefix |
| hook | core | `RuleDealDamage::OnTrigger(RulebookEventContext)` | damage (clients will apply their own damage) | OutcomePrefix |
| hook | core | `RuleHealDamage::OnTrigger(RulebookEventContext)` | healing (clients will apply their own healing) | OutcomePrefix |
| hook | attackhost | `RuleAttackRoll::OnTrigger(RulebookEventContext)` | attack rolls (each copy will roll its own attacks) | AttackRollPrefix / AttackRollPostfix |
| hook | pronehost | `RuleCombatManeuver::OnTrigger(RulebookEventContext)` | trips and combat maneuvers (each copy will roll its own, a character can be prone on one copy only) | ProneManeuverPrefix |
| hook | statdamage | `RuleDealStatDamage::OnTrigger(RulebookEventContext)` | ability damage and drain (each copy will roll its own) | AbilOutcomePrefix / AbilOutcomePostfix |
| hook | statdamage | `RuleHealStatDamage::OnTrigger(RulebookEventContext)` | ability damage healing (each copy will heal its own) | AbilOutcomePrefix / AbilOutcomePostfix |
| hook | scriptrolls | `RulePartySkillCheck::OnTrigger(RulebookEventContext)` | party skill check result (each copy will roll its own outside conversations) | ScriptPartyRulePrefix / ScriptPartyRulePostfix |
| hook | core | `RuleSkillCheck::OnTrigger(RulebookEventContext)` | skill checks in conversations | SkillCheckPrefix / SkillCheckPostfix |
| hook | clogquiet | `CombatTextManager::HandleAttackHitRoll(RuleAttackRoll)` | floating miss texts (a joined player would see their own dice) | ClogTextAttackPrefix |
| hook | clogquiet | `CombatTextManager::OnEventDidTrigger(RuleSavingThrow)` | floating saving-throw texts (a joined player would see their own dice) | ClogTextSavePrefix |
| hook | clogquiet | `BattleLogManager::HandleAttackHitRoll(RuleAttackRoll)` | attack lines in the combat log (a joined player would see their own dice) | ClogLogAttackPrefix |
| rule hook | autonomy | `RuleCalculateDamage::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleDealDamage::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleHealDamage::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RulePrepareDamage::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleAttackRoll::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| lookup | attackhost | `RuleAttackRoll::Result` | _atkSetResult |  |
| rule hook | autonomy | `RuleAttackWithWeapon::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleAttackWithWeaponResolve::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCachedPerceptionCheck::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCalculateAC::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCalculateArmorCheckPenalty::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCalculateArmorMaxDexBonusLimit::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCalculateAttackBonus::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCalculateAttackBonusWithoutTarget::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCalculateAttacksCount::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCalculateBaseCMB::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCalculateBaseCMD::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCalculateCMB::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCalculateCMD::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCalculateWeaponStats::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCheckTargetFlatFooted::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleCombatManeuver::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleConcealmentCheck::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleDealStatDamage::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleDrainEnergy::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleEnterStealth::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleHealEnergyDrain::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleHealStatDamage::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RulePartySkillCheck::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleSavingThrow::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleSkillCheck::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |
| rule hook | autonomy | `RuleSpellResistanceCheck::OnTrigger(RulebookEventContext)` | client-autonomy log (report only) |  |

## Units: orders, life, AI, conditions

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| hook | autopausehost | `AutoPauseController::Pause(Boolean, UnitEntityData)` | auto-pause from the host's game (a joined copy's own auto-pause options would pause everyone on copies of the host's events) | AutopauseHostPrefix |
| hook | whopaused | `AutoPauseController::Pause(Boolean, UnitEntityData)` | auto-pause named (the others' pause line will not say it was the game's auto-pause) | AutopausePausePostfix |
| hook | turns | `AiBrainController::TickBrain(UnitEntityData)` | turn-based: AI brain on a held turn (a client would plan the enemy's turn every frame) | TbmoreTickBrainPrefix |
| hook | clickhost | `ClickMapObjectHandler::TryInteract(InteractionComponent, List`1<UnitEntityData>, Boolean)` | clickhost: a click on a map object | ClickhostClickPrefix / ClickhostClickPostfix |
| hook | lootlists | `EntityCreationController::SpawnEntityWithView(EntityViewBase, SceneEntitiesState)` | loot bag ids (a bag made for the host gets its own id) | LootwinSpawnViewPrefix |
| hook | summonids | `EntityCreationController::SpawnEntityWithView(EntityViewBase, SceneEntitiesState)` | unit ids (a summon made for the host gets its own id, and is matched by kind and distance) | IdsSpawnViewPrefix |
| hook | core | `PartyPerceptionController::RollPerception(UnitEntityData, StaticEntityData)` | perception of hidden objects (a client would roll its own) | LocalPerceptionPrefix |
| hook | confusionhost | `UnitConfusionController::TickOnUnit(UnitEntityData)` | confusion rounds (each copy will roll its own) | ConfuseTickPrefix / ConfuseTickPostfix |
| hook | orderorigin | `UnitFearController::TickOnUnit(UnitEntityData)` | order origin: fear controller | OrderoriginFearPrefix / OrderoriginFearPostfix |
| hook | pithost | `UnitInPitController::ReflexCheck(UnitPartInPit)` | pit Reflex save (each copy will roll its own) | PitReflexPrefix |
| hook | pithost | `UnitInPitController::TickOnUnit(UnitEntityData)` | pit creatures (the host's saves and climbs) | PitTickPrefix / PitTickPostfix |
| hook | pithost | `UnitInPitController::TryClimbOut(UnitPartInPit)` | pit climb (each copy will roll its own) | PitClimbPrefix |
| hook | visiblehold | `UnitLifeController::TickOnUnit(UnitEntityData)` | deaths held until the host agrees (a death rolled here shows at once) | VholdLifePrefix |
| hook | stealthhost | `UnitStealthController::TickUnit(UnitEntityData)` | stealth rolls (each copy would roll its own stealth and spotting) | StealthTickUnitPrefix |
| hook | lootlists | `UnitEntityData::DropLootToGround(Boolean, Nullable`1<Vector3>)` | loot bags from units (a client's bag would get its own id and its own items) | LootwinDropLootPrefix / LootwinDropLootPostfix |
| hook | inspecthost | `InspectUnitsManager::TryMakeKnowledgeCheck(UnitEntityData)` | knowledge checks on monsters (each copy will roll its own and show different enemy info) | InspectPrefix |
| hook | core | `StealthSwitchButton::SetStealthEnabled(UnitEntityData, Boolean)` | stealth button (a client's stealth would not reach the host) | PlayersStealthPrefix |
| hook | orderorigin | `UnitCommands::AddToQueueFirst(UnitCommand)` | order origin: follow-up orders | OrderoriginFollowUpPrefix |
| hook | core | `UnitCommands::Run(UnitCommand)` | unit orders (co-op cannot work without this) | RunPrefix |
| hook | core | `UnitCommands::Run(UnitCommand, Boolean, Boolean)` | unit orders, inner | RunPrefix |
| hook | core | `InteractionComponent::Interact(UnitEntityData)` | map-object use (a client would pick locks, disarm traps and search on its own) | LocalInteractPrefix |
| hook | hostlists | `InteractionSkillCheck::OnInteract(UnitEntityData)` | host lists: skill-check objects (a joined copy would not hear what the host's object did) | HostlistSkillCheckPostfix |
| hook | hostlists | `TrapObjectView::Interact(UnitEntityData)` | host lists: traps disarmed | HostlistDisarmPrefix / HostlistDisarmPostfix |
| hook | core | `TrapObjectView::TriggerTrap(UnitEntityData)` | trap trigger (a client's traps would go off on their own) | LocalTriggerTrapPrefix |
| hook | hostlists | `TrapObjectView::TriggerTrap(UnitEntityData)` | host lists: traps going off | HostlistTrapPostfix |
| hook | traps | `TrapObjectView::TriggerTrap(UnitEntityData)` | trap went off (clients would not see the host's traps go off) | TrapsTriggerPrefix / TrapsTriggerPostfix |
| hook | stophold | `SelectionManagerBase::Hold()` | Hold key and button (would hold a character on this copy only) | StopholdHoldPrefix |
| hook | stophold | `SelectionManagerBase::Stop()` | Stop key and button (would stop a character on this copy only) | StopholdStopPrefix |
| lookup | clickhost | `ClickMapObjectHandler::TryInteract(InteractionComponent, List`1<UnitEntityData>, Boolean)` |  |  |
| lookup | mercask | `UnitEntityData::Ensure()` | MercEnsure |  |
| lookup | core | `StealthSwitchButton::SetStealthEnabled(UnitEntityData, Boolean)` | StealthSetter |  |
| lookup | core | `UnitPartInteractions::m_Interactions` | InteractionsField |  |
| lookup | core | `UnitDescriptor::Get()` | ImportableCompanionGet |  |
| lookup | traps | `TrapObjectView::TriggerTrap(UnitEntityData)` | TriggerTrapMethod |  |

## Map objects and traps

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| hook | clickhost | `InteractiveObjectOvertipController::OnClick()` | clickhost: a click on a map object's overtip | ClickhostClickPrefix / ClickhostClickPostfix |
| hook | orderorigin | `InteractiveObjectOvertipController::OnClick()` | order origin: map object click | OrderoriginClickPrefix / OrderoriginClickPostfix |
| hook | clickhost | `EntityOvertipVM::Interact(InteractionComponent)` | clickhost: a console overtip's use | ClickhostClickPrefix / ClickhostClickPostfix |
| lookup | core | `HiddenComponent::SetHidden(Boolean)` | SetHiddenMethod |  |
| lookup | core | `InteractionComponent::m_Restrictions` | RestrictionsField |  |

## UI, pause, game modes, logs

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| hook | autopausehost | `AutoPauseController::OnApplicationFocusChanged(Boolean)` | auto-pause on focus loss kept as the player's own (with 'Auto-pause from the host's game' on, a joined player's window losing focus would no longer pause) | AutopauseFocusPrefix |
| hook | holdslow | `UnpauseController::Tick()` | hold-to-play speed (another player's hold-to-play key will not slow this copy) | HoldslowTickPostfix |
| hook | travelsave | `Game::AreaLoadingComplete()` | area change, last step (travel save in the loading screen) | TravelsaveAreaCompletePrefix |
| hook | turns | `Game::PauseBind()` | turn-based: end-turn key (a player could end another player's turn) | TurnsPauseBindPrefix |
| hook | autonomy | `GameMode::Tick()` | client-autonomy log: controller loop | AutonomyModeTickPrefix / AutonomyModeTickPostfix |
| hook | toggles | `QuickBarButton+<>c__DisplayClass20_0::<InitActivableAbilityButton>b__0()` | toggle abilities, quick bar | TogglesClickPrefix / TogglesClickPostfix |
| hook | tbhost | `IngameMenuController::OnTBMToggle()` | turn-based: mode button and key (a joined player would switch only their own copy's mode mid-fight) | TbhostTogglePrefix |
| lookup | autonomy | `GameMode::m_Controllers` | _autoControllersField |  |
| lookup | inspecthost | `InspectUnitsManager::m_UnitInfos` | _inspectListField |  |
| lookup | toggles | `QuickBarButton+<>c__DisplayClass20_0` | togglesQuickBar |  |

## Platform (Steam, Unity Mod Manager)

| kind | switch | member | what it is for | handler |
|---|---|---|---|---|
| lookup | core | `SteamManager::s_instance` | DlcsaveSteamInstance |  |
