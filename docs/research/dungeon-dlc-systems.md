# Beneath the Stolen Lands: the other systems (shrines, rest, boons, vendors, run end, relics, stage and floor flags)

Read 2026-12-08 with Mono.Cecil from the 2.1.7b `Assembly-CSharp.dll` (namespace `Kingmaker.Dungeon` and what it calls),
plus the blueprint dumps in the project files (`bpdump-out2/random.jsonl.gz`, `areas.jsonl.gz`, `dlc-named.jsonl.gz`,
`flags.jsonl.gz`). Nothing here has run in the game. Tags: [IL] read in the code, [data] read in a blueprint dump,
[mod] read in this repository's source, [guess] not read. Follows `docs/research/dungeon-random.md` (stage making,
the seed, `dungeonkeep`); that is not repeated. "Joined copy" is every copy that is not the host (up to 3 of them);
the dungeon state is the party's (`Player.DungeonState`), never per player.

## What is saved, in one place

- `PlayerDungeonState` is `Player.DungeonState` [Json]. Saved: `m_Seed`, `m_IsBoonApplied`, `AvailableBoons`,
  `CurrentStats`, `Leaderboard` (fields) and, as properties, `Stage`, `PreviousGameStage`, `StageArea`, `ThemeType`,
  `StageCameraRotation`, `Boon`, `AdditionalMainVendorItemsCount`, `AdditionalDivineVendorItemsCount`,
  `DelveNumber`, `OriginalGameName`, `BoonClass`, `ImportedCompanions` [IL, property attributes]. Not saved: nothing
  that matters (`SettingsExceptCave` is static).
- Also saved elsewhere: `Player.SharedVendorTables` (the two dungeon vendor tables), `Player.ExperienceRatePercent`,
  the area state (map objects with their `SkillCheckData`, units with `UnitPartEndlessDungeon`), unlockable flags.
- The mod does not compare `PlayerDungeonState` anywhere: `GameBridge.StateHash.cs` hashes flags, inventory, camping,
  kingdom and `vendortables` but not `DungeonState`, `ExperienceRatePercent` or the boon; `dungeon-fingerprint` reads
  stage, area, seed, units, objects, traps (with DCs) and chest loot, not shrine DCs, boon, vendor counts or the
  leaderboard [mod, grep]. This is the common gap of every section below; a bot word `dungeon-state` is proposed once
  (see the end).

## 1. Shrines (BlueprintDungeonShrine, the skill-check altars)

- Made in `DungeonStageInitializer.SpawnShrine` (stage making, unseeded, see dungeon-random.md): the shrine blueprint is
  `LinqExtensions.Random` from `BlueprintDungeonRoot.SpecialObjects[setting].Shrines`; the check DC is
  `BlueprintDungeonRoot.GetSkillCheckDC(stage) + UnityEngine.Random.Range(..)` (`RandomizeSkillCheckDC`) and is stored
  in the object's `SkillCheckData.DCOverride`, an entity component, so it is saved with the area state [IL].
  `AdditionalShrineChance` is 20 [data]. A joined copy that makes its own stage gets other shrines and DCs.
- `BlueprintDungeonShrine.InitializeObjectView` copies `UseCondition`, `CheckPassedActions` and `CheckFailedActions`
  into the prefab's `InteractionSkillCheck` (Condition, CheckPassedActions, CheckFailedActions) [IL]. Which skill the
  check uses is on the prefab (not in any dump): the 16 altar blueprints are named
  `dungeon_altar_<taldor|dwarf|cyclop|barbarian>_<arcane|nature|religion|world>_procedural`, so the four skills are
  probably Knowledge (Arcana, Nature, Religion, World) [guess].
- Use: the interaction is `InteractionSkillCheck.OnInteract(user)`: `GameHelper.CheckSkillResult` (the user's roll,
  the game's rulebook dice) into `SkillCheckData.CheckPassed`, then the pass or fail list [IL, also `GameBridge.Hostlist.cs`
  header]. Pass list, all 16 altars [data]: one `RandomAction` with equal weights (7 to 11 branches); each branch is
  `PartyUnits(PartyCharacters)` then `AttachBuff` of a fixed buff for a fixed duration (50 or 300 `IntConstant`;
  unit of the duration not read), e.g. dwarf/religion: HealingBuff + BlessBuff, SacredProtectionBuff, OwlsWisdomBuff
  ...; the religion altars also have one `Conditional` on `ContextConditionAlignment`. Fail list: empty on all 16;
  `UseCondition` is null on all. So a shrine gives a party buff to every party character (all up to 4 players'
  characters and companions) for one random branch; on a failed check nothing.
- Which copy runs it: the host. A joined copy skips `InteractionComponent.Interact` when the component would roll
  (`RollKind` "skill check") and asks the host; the host reports "skill-check object used" in `local.objects` and
  runs the lists; its `HostlistSkillCheckPostfix` names the action types [mod: `GameBridge.Local.cs`,
  `GameBridge.Hostlist.cs`]. The `RandomAction` therefore runs once, on the host, with its own dice (and would go
  through the `scriptrolls` decision channel if a joined copy ran it). The buffs reach the others as buff
  corrections (`AttachBuff` "buffs*" in scripted-actions.md; `buffends`, `buffstacks`, `buffparams`).
- Random source: `UnityEngine.Random` (stage making, DC) and the user's check dice plus `RandomAction`'s
  `UnityEngine.Random.Range` (use). Saved: DC override, "used up" state of the object, the buffs (buff durations).
- Co-op risk (joined copy rolls or acts on its own): **yes only when the host's stage did not arrive** (own stage:
  other altar, other DC); **no for the use**, as long as the local-roll guard is on (`GameBridge.ClientWaitsForHostRolls`,
  default true, a static flag and not a `FeatureSwitches` name [mod]).
- Existing switch: `dungeonkeep` + `scripttravel` + `travelsave` (stage arrival, see dungeon-random.md); `hostlists`
  (pass list runs on host only; its two lines about hiding objects do not apply here); the local-roll guard above;
  `scriptrolls` (RandomAction by the host); buff switches for the result.
- Not read: the skill, the DC range (`GetSkillCheckDC` table), the buff durations' unit, whether a joined copy's
  re-created view calls `InitializeObjectView` again after a load (the view settings `MapObjectViewSettings` are
  saved, so probably yes) [guess].
- Bot scenario: fixture `dungeon-stage` (as `dungeon-deeper`), a stage with a shrine. Words that exist:
  `H objects 40` (lists `rolls:skill check` objects with ids), `H pick <member> <part of the object's name>` (the
  member uses the nearest such object; from a joined copy it is relayed), `H/C buffs <member> [part]`, `H/C get-flag`,
  `expect-same`, `expect-with-host`, `retry`. Compare after the use: the buff names on every member 0..3 on host and
  all joined copies (`buffs` per member), and that the object is used up on both (`objects`). Needed: a word
  `dungeon-shrines` (id, blueprint name, `SkillCheckData.DCOverride`, used) and `dungeon-fingerprint` extended with
  shrine DCs.

## 2. Rest table in the hub (once per stage) and the pack's rest icon

- Hub rest table: area `DungeonStartHub_Roguelike`, map object "Rest" next to "TableWithFood" / "TableWithoutFood"
  [data]. Once per stage is the flag `RestFlagRoguelike`: the hub's first area trigger and the area transition `Deeper`
  (the one with `ActionGoDeeperIntoDungeon`) both do `UnlockFlag RestFlagRoguelike` (value 0) and unhide the table
  and "Rest"; the rest cutscene `DungeonStartHub_Rest` does `LockFlag RestFlagRoguelike` [data].
- What the cutscene does [data]: `CommandLockControls`, `CommandFadeout`, delay 0.5 s, then one `CommandAction`:
  `FakePartyRest(Immediate)`, `TimeSkip` 480 minutes (morning, with fatigue), `PartyUnits(ActiveUnits)` with
  `HealDamage(ToFullHP)` and `ContextActionRemoveDeathDoor`, hides "Rest" and the food table, unhides the table
  without food, `LockFlag RestFlagRoguelike`, `HealCrippled`. Who starts the cutscene (an interaction component on
  the scene object, not a blueprint in the dumps) is not read [guess: a cutscene-on-interact component on "Rest";
  it is not the area's `GenericInteractionTrigger`, which only exists for "Statistic"].
- Which copy: the cutscene runs where the interaction is used; cutscenes run on both copies with the host's order
  (`cutscene*` features) [mod docs, not re-read]. `FakePartyRest` ends in `RestController.StartScripted`, which the
  mod stops on a joined copy (`RestScriptedPrefix`, "a client's FakePartyRest would roll its own hunting, cooking and
  building" [mod, `game-members.md`]); the rest is copied from the host (`AfterRest`). `TimeSkip` moves the game clock
  (story key "hours", host's). `HealDamage` on `ActiveUnits` on both copies is corrected by the host's snapshots.
- Random source: none read in the cutscene's actions; `FakePartyRest` rolls in `StartScripted` only on the host.
  Saved: flag value, hidden/shown state of the three map objects, the clock.
- The pack's rest icon: `BlueprintDungeonRoot.PackSpawnLoot` is `GenericPackSpawners` (`BlueprintGenericPackLoot`,
  entries: `PackType`, `Chance`, `Spawn` (a `BlueprintDungeonSpawnable`), `SpawnFX`, `AdditionalActions`); the rest
  icon is the spawnable `loot_spawnable_rest`, of type `BlueprintDungeonShrine` (name list), so it is an
  interaction object whose `CheckPassedActions` an `InteractionSkillCheck` (or the prefab's own component) runs [IL
  for the type; blueprint contents not in any dump]. What using it does is not read; the same hub cutscene is not
  referenced from it [guess: heals the party; compare the shrines' buff lists above].
  Spawning is `HandleUnitBecameFinallyDead` (yours); the object gets `Guid.NewGuid()` as `UniqueId`.
- Co-op risk: hub rest **low-medium** (host's `FakePartyRest` guard exists; the clock and heal are corrections); pack rest
  icon: **yes** (the spawn is the joined copy's own, with its own id, until your change), its use goes through
  `InteractionComponent.Interact` as any object [mod].
- Existing switch: `campnote`/core rest hooks (`RestStartPrefix`, `RestScriptedPrefix`, `RestInteractPrefix` are
  "core" hooks, no switch name), `hostlists` (if the pack icon's list is a skill-check list), none
  specific.
- Bot scenario: fixture `dlc3-hub` or `dlc3-endless` (both exist; they are synthetic). `H pick 0 Rest`, then on
  every copy: `rest-state`, `get-flag RestFlagRoguelike`, `buffs`/`party-print` (hit points), `calendar-print` /
  `expect-same` on the clock; `expect-same` of `rest-state` host vs joined; second use must be refused on all
  copies (flag locked). Words that exist: `pick`, `rest-state`, `get-flag`, `set-flag`, `calendar-print`,
  `party-print`, `camp-stats`. Needed: none for the hub; the pack icon needs the same `dungeon-objects` listing as
  shrines and a kill of a pack (`kill-enemy`).

## 3. Boons

- Offer: not made in the dungeon. `PlayerDungeonState.Import(previousState)` (called from `BoonSelectorView.Show`
  and `NewGamePhaseBoonSelectorVm.UpdateInternal`, i.e. in the new-game flow when the game starts from an import
  save of the Endless campaign (`NeedToShow`: `Game.ImportSave` set, preset is the Endless `StartGamePreset`, a boon
  with `MinStage <= previous stage` exists)) [IL]. It takes the previous run's seed through the seeded generator
  (`previousState.Random.Next("__import__")`, so the new seed is a function of the old), shuffles the root's boons
  (`DungeonRandom` generator `"shuffle_boons"`) and keeps `BoonsPoolSize` (4) as `AvailableBoons`; it also copies
  `PreviousGameStage` (= the last run's stage), `DelveNumber`, `OriginalGameName`, the two vendor counts and the
  leaderboard (the old `CurrentStats` is appended) [IL, data: pool size 4, 49 boons].
- Chosen: by the player in that UI (`BoonSelectorView.Accept` -> `PlayerDungeonState.SelectBoon`, an error line if
  the boon is not in `AvailableBoons`; the console UI `NewGamePhaseBoonSelectorVm.SelectBoon`) [IL]. No game
  action; no random. One chooser: the one who sits at the new-game screen (the host in co-op).
- Applied: `ApplyBoon(unit)`: called with `null` at the top of every `DungeonStageInitializer.HandleAreaLoaded` (every
  area load, dungeon or not) and with the unit in `HandleUnitSpawned` for every player-faction unit [IL]. If the boon's
  logic is `Once` and `m_IsBoonApplied` is set it returns; otherwise `BlueprintDungeonBoon.Apply(PreviousGameStage,
  unit)` (error when the unit is not player-faction or the stage is below `MinStage`), then `m_IsBoonApplied = true`.
  `MainCharacterOnly` logics get the main character (or `unit` when it is the main character); others every
  character in `Player.AllCharacters` (or the one `unit`) [IL].
  - `BoonLogicGold`, `BoonLogicItem`, `BoonLogicExperience`, `BoonLogicExperienceRate`: `Once` true, main character
    only: coins into the main character's inventory, one item (random-by-type items use `Random.Next(<boon name>, ..)`
    from `PlayerDungeonState.Random`, deterministic), `UnitProgressionData.GainExperience`, `Player.ExperienceRatePercent
    +=` [IL].
  - `BoonLogicPartyBuff`: `Once` false, `OnlyRandomCharacterClass` optional (class chosen with the same seeded
    generator, stored in `BoonClass`, saved). It adds a buff to every character unless the unit already has the fact
    (`HasFact` check), with the value in the mechanics context, so it is re-applied on every area load and on every new
    party unit [IL].
- Random source: `DungeonRandom` only (seeded, in the save). The `Seed` getter makes a Guid-based seed when it is 0.
- Saved: `AvailableBoons`, `Boon`, `m_IsBoonApplied`, `BoonClass`, `ExperienceRatePercent`, items and coins in the
  inventory.
- Co-op risk: the offer and choice are in the main menu, outside a joined session (a joined copy loads the host's
  new save) [guess: how a co-op session starts a new Endless delve is not read; `fixture-preset` in the bot starts one
  from the game's own start preset]. The application can double on a joined copy: the first area load of a new run
  applies the one-time boons on whichever copy loads first; a joined copy that loads an area before it has the host's
  save (`travelfollow`, rejoin, a late load) has `m_IsBoonApplied` false and gives its own main character the gold or
  item again until the host's inventory correction arrives. Party-buff boons are added by each copy itself at every load
  and spawn (equal result, own buff instance; the existing buff corrections match them). **Low-medium.**
- Existing switch: none for boons. Indirect: `travelsave`/`scripttravel` (a joined copy loads the host's save),
  `itemtrig`, `rewardhost` (gains inside action lists are not reported as pick-ups; `ApplyBoon` is not an action list),
  the buff switches.
- Bot scenario: fixture `dlc3-endless` (a new game from `DungeonStartHub_Roguelike_Enter_Preset`; no boon, because
  there is no import save). With a boon: needs an import save (a game over of an Endless run) and a boon pick. Compare
  on host and each joined copy: `get-flag`, `buffs <member>` for a party-buff boon (members 0..3), inventory/gold
  (`party-print` or `loot-stats`), `statehash-now` (inventory section). Needed: `dungeon-state` (boon name,
  `m_IsBoonApplied`, `BoonClass`, `ExperienceRatePercent`, seed, previous stage); `dungeon-boon <name>` to set the
  boon without the menu (the way `fixture-set` edits state) for a synthetic test.

## 4. Vendors

- Two shared vendor tables, `RogueLike_NPCVendorTable` (`MainVendorTable`, "Honest Guy") and `RogueLike_DragonVendorTable`
  (`DivineVendorTable`, silver dragon) [data]. Each has one `DungeonVendorItemsComponent` (main: `BigTable` true,
  `MinCR` 4, `Count` 20; divine: `BigTable` false, `MinCR` 4, `Count` 10) among fixed items [data].
- `DungeonVendorItemsComponent.GetItems` (reached from `BlueprintLootComponent.AddItemsTo` when a vendor's shared
  table is first filled, `SharedVendorTables.GetTable/AddLoot`): `Count` plus `AdditionalMainVendorItemsCount` or
  `AdditionalDivineVendorItemsCount`, items chosen with `PlayerDungeonState.Random.Next("randomize_vendor_items", ..)`,
  `"type"`, `"item"`: seeded, so the same table on every copy for the same seed and counts [IL].
- `PlayerDungeonState.AddItemsToVendors(stage, custom)`: generator `"new_vendor_items"` mixed with the two counts;
  picks one equipment item for the main table (and one for the divine table) with `GetRandomItem` over the root's
  item lists filtered by stage, `ItemsCollection.Add(BlueprintItem)` into `Player.SharedVendorTables.GetTable(..)`,
  then raises the two counts (saved) and `UpdateHonestLootingAchievementState` [IL]. Called from
  `UnitPartEndlessDungeon.HandleUnitBecameFinallyDead` when `ExtendVendorTableOnDeath` (a saved flag of the unit part;
  `Custom` for named bosses) [IL]. Deterministic, but a state change on every copy that runs it: the table gets the
  item and the counts go up on each copy separately; if one copy misses the event or runs it twice they differ.
- Saved: the tables (`Player.SharedVendorTables`) and the two counts. Not saved by anything else.
- Co-op risk: **medium**. Same seed and counts give the same items, but the death event is local to each copy (the
  joined copy's comes from the death correction) and each copy adds to its table and bumps the counts; the `vendortables`
  section of the state hash compares the tables (not the counts), and `vendorstock` makes the host's list the one a
  joined player trades with [mod].
- Existing switch: `vendorstock` (client: goods from the host when you trade), `vendorprice` (host checks the price),
  the state-hash section `vendortables` (report). Nothing keeps a joined copy from running `AddItemsToVendors`.
- Bot scenario: fixture `dungeon-stage` (or `dlc3-hub` for the vendors alone), kill a pack with
  `ExtendVendorTableOnDeath` (`kill-enemy` on the host) and compare `vendor-stock nearest`/`vendor-stock <name>`
  (the hub's two vendors) on host and joined copies before and after, and `statehash-now`. Words that exist:
  `vendor-stock`, `kill-enemy`, `buy`, `sell`, `close-trade`, `statehash-now`, `expect-same`. Needed: the two counts
  in `dungeon-state`.

## 5. Run end: party death (endless), `ShowEndlessStatistic`, the hub's other exit

- Party death: `GameOverController` (hooked by `partywipe`: a joined copy's own check is off; the host's game ends the
  game) calls `Player.GameOver(reason)` [mod]. In the game: reason `Won` (4) goes to `Game.ResetToMainMenu` and nothing
  else; for any other reason, when `StartPreset.DlcCampaign` is Endless (3): `DungeonState.HandleGameOver()` (sets
  `OriginalGameName` to the main character's name, `UpdateLeaderboardStats` fills `CurrentStats` from the stage, the
  boon, `Player.AllCharacters` with their `UnitPartDungeonCharacterStats`, equipment cost, dead or alive, and unlocks an
  achievement), then `SaveManager.GetSpecialImportSlot()` gets `EndlessDelveNumber = DelveNumber` and
  `Game.SaveGame(slot)`; then `GameOverReason` is set and `GameModeType.GameOver` starts [IL]. The screen
  (`EndlessGameOverView.PreShow`, `EndlessGameOverVm`) shows the statistics (calls `UpdateLeaderboardStats` again),
  the boon and the load buttons [IL]. The next run is a new game from that import save (system 3), outside the session.
- Leaderboard bookkeeping: `DungeonLeaderboardController` (a per-copy game controller) adds `Duration` from the
  unscaled frame time while in a dungeon stage, `DefeatedEnemiesCount`, `SpottedChestsCount`, per-character damage
  dealt and received from `RuleDealDamage` events, the death time of party members and the `Killer` blueprint at game over
  [IL]. A joined copy skips its own damage and gets hit points by corrections, so its `UnitPartDungeonCharacterStats` and
  its `Duration` differ from the host's (it plays frames differently); the saved `CurrentStats` is only a display.
  Real leaderboard upload: not found in the code that was read (the record is a local list) [guess].
- Joined copy at game over: `showgameover` (client) calls `Player.GameOver(reason)` on the joined copy with the host's
  reason [mod: `GameBridge.Showgameover.cs`]. With the Endless preset (saved in the host's save, so the same on the joined
  copy) that runs `HandleGameOver` and writes the joined copy's own special import slot (its own
  `CurrentStats`, its own save of the party). Harmless for the host; whether a joined player can later start a delve
  from it is the open question (see the end).
- `ShowEndlessStatistic` (action in the hub's `GenericInteractionTrigger` for the object "Statistic" [data]): opens the
  statistics window, local presentation; both copies open their own (scripted-actions.md: "runs here too (n/a local)").
- The hub's other way out, `MapExit_RestartAdventure` (an area transition in the hub's exits) [data]: `ShowDialogBox`
  "...retire your current character and begin anew... Do you wish to retire your character?"; on accept
  `PartyUnits(ActiveUnits)` -> `Kill` (killer: the party, `RemoveExp`, no battle log) and `HideUnit`. The text says the
  silver dragon and the Honest Guy keep the number of items they can sell (`AdditionalMainVendorItemsCount` and the
  divine one, carried by `Import`) and that a boon is chosen for the next run. It ends the run by killing the party, so
  the normal game-over path above follows. [data + IL]
- Co-op risk: **medium-high, unproven**. (a) The box's text key is empty in the dump (`"$key": ""`), so `storybox` can only
  match it by action type (`ShowDialogBox`), oldest first (`Storybox.Key`); the host's answer runs the joined copy's own
  `OnAccept`, i.e. its own `Kill`/`HideUnit` on its copy, then the host's wipe and `showgameover`. (b) `Kill` runs on the
  joined copy too (scripted-actions.md: "runs here too", damage/death). (c) `Player.GameOver` on the joined copy writes
  the import slot (above). (d) The new run is a new game: not a session feature.
- Existing switch: `partywipe`, `hostgameover` (story game-over action), `showgameover`, `storybox` (needs both
  copies), `dlcimporthost` (DLC import offers).
- Bot scenario: fixture `dlc3-endless` or `dungeon-stage`, 2 to 4 copies. Words that exist: `party-wipe confirm` (host:
  marks every standing member for death, so the game's own controller ends the game), `game-over-shown` (joined copies:
  ok when this copy ended its game for the host's), `gameover-try`, `expect-host-activity`, `load-save`/`backup-load`
  to come back, `dlc-print`, `dlc-import-state`. For the retire exit: `H pick 0 <exit name part>` into the transition
  needs the hub fixture (the exit is an area transition; `goto-area`/`pick` on its trigger), then `H/C game-over-shown`
  and, afterwards, on every copy the special import slot (needed: a bot word `dungeon-import-slot`: exists, delve
  number, character name). Compare `OriginalGameName`, `DelveNumber`, `CurrentStats` counts through `dungeon-state`.

## 6. Relics, final boss, ImportableCompanion

- Final boss portal: `UnitPartEndlessDungeon.HandleUnitBecameFinallyDead` with `OpenPortalOnDeath` spawns
  `BlueprintDungeonRoot.FinalBossPortal` (`dungeon_portal_procedural`, a `BlueprintDungeonShrine`) at the dead unit's
  position, with `Guid.NewGuid()` as id (yours). The chance to give a pack that flag is `FinalBossPortalChance` 25 (a
  generator input, `DungeonGenerator.Stage`, seeded) [IL + data]. The portal's own actions are not in the dumps [guess:
  teleports to the final-boss area].
- Custom bosses: `BlueprintDungeonRoot.CustomBosses` (stage 15 = `BossGodEmperor` ... in the dump) through
  `PlayerDungeonState.GetCustomBossPack` (`DungeonRandom.Seed(..).Next("custom_boss", ..)`, seeded) [IL + data].
  Quest-item carriers: `UnitsWithQuestItems` (a summon pool) filled in `InitializeEnemies` for packs with
  `ContainsQuestItem` (`QuestItemPerStageChance` 6) [IL + data]. These are inside stage making: covered by the stage
  arriving from the host.
- Relics / lore: the hub's three `DLC3ImportTrigger` components give notes (`Duo_Item1`, `FallenPriest_FinalItem`,
  `GodEmperor_FinalItem`, `RivelsLullaby_Item`, and `*_Text1..4`) into hub containers (`ItemGiveToLoot`) when the story
  campaign's flags `Boss1_DuoIsDead` ... `Boss4_WickedChanterIsDead` are set and the matching `*_Received` flag is not;
  they lock and set the `RovagugDefeated*_Roguelike` flags [data]. Area trigger actions: both copies run them; the item
  placing is matched by `lootlists`, the flags are story keys.
- ImportableCompanion: `DlcSaveImporter.ImportDLC3Save` (the game's DLC import window, `dlcimporthost` keeps a joined
  copy from making one) collects each imported old companion's `UnitPartImportableCompanion.Levels` into
  `PlayerDungeonState.ImportedCompanions` (`ImportableCompanionData`: name, `DollData`, level plans) [IL].
  `ActionCreateImportedCompanion(Index)` (a story action; `GameAction`) takes that entry, calls
  `Player.CreateImportedCompanion(levels, doll)`, then `SpendMoney(GetCustomCompanionCost())` [IL]. The unit is made with
  `Game.CreateUnitVacuum(blueprint, name)` (a new unit id), level plans are applied with `LevelUpController`
  (no random read). `Player.CreateImportedCompanion` is NOT hooked (only `CreateCustomCompanion`, the mercenary, is,
  `PlayersCustomCompanionPrefix` [mod]). On a joined copy `ImportedCompanions` is empty unless the host's save brought it
  (it is saved), so the action logs "No imported companion for index" and does nothing there [IL; guess for the empty list];
  if the list came in the host's save, the joined copy would make its own unit with its own id and spend gold again.
- Co-op risk: portal spawn **yes** (yours). Quest items, custom bosses, stage making: no when the stage arrives from the
  host. Lore items: low. Imported companion: **low-medium** (party and roster are story keys repaired from the host's save;
  not hooked; own id possible).
- Existing switch: `dlcimporthost`, `scripttravel`, `lootlists`, `rewardhost`; `ActionCreateImportedCompanion` has no
  switch (scripted-actions.md row: "story->save").
- Bot scenario: for the lore items, `dlc3-hub` fixture plus `set-flag Boss1_DuoIsDead 1` on the host, reload the hub,
  `loot-contents`/`objects` on all copies. For the companion: needs an import save with old companions (not buildable
  with `fixture-set`); words: `dlc-import-state`, `dlc-import-offer`, `party-print`, `expect-same`. Needed: a bot word
  that runs `ActionCreateImportedCompanion <index>` on the host (as `dungeon-deeper` runs `ActionGoDeeper`).

## 7. `ActionIncreaseDungeonStage` / `ActionSetDungeonStage` and the depth unlocks

- `ActionSetDungeonStage(Stage)`: `PlayerDungeonState.Stage = Stage`. `ActionIncreaseDungeonStage`: `Stage + 1` [IL]. No
  random. Used in the story campaign's hub `DungeonStartHub` (an `ActivateTrigger` with `m_Once` true that sets stage 12) and
  in the start preset `DungeonStartHub_Enter_Preset` (`StartGameActions`: stage 12, companions at level 7, 35000 XP) [data];
  `ActionIncreaseDungeonStage` is on 12 blueprints (`docs/risks/game-data-scan.md` row 14) which are not in the dumps read
  here. Not hooked: area triggers run on both copies, so both set the same value (idempotent); the one that differs is a
  trigger that fires on one copy only, where the joined copy's `Stage` is stale until the host's save [guess].
  `ActionEnterToDungeon(FirstStage)` sets `Stage` to the larger of the two, raises `IGroupChangerHandler.HandleCall` (the
  party-choice window) and loads `GetCurrentStageEnterPoint()`; `ActionGoDeeperIntoDungeon` is in dungeon-random.md
  (`scripttravel` leaves both to the host, so their XP (`ExperienceRewardForCompleteStageStart`/`Step`, 500 each) and area
  loads happen once). The two area transitions `EnterTheGungeon` (`ActionEnterToDungeon`, FirstStage 1) and `Deeper`
  (`ActionGoDeeperIntoDungeon`, then `UnlockFlag RestFlagRoguelike`, two achievement counters) [data]: the flag and the
  achievement actions in the same list are not guarded and run on both.
- Floor unlock flags: `DLC3-FirstDepthUnlockFlag`, `DLC3-SecondDepthUnlockFlag`, `DLC3-ThirdDepthUnlockFlag`
  (`BlueprintUnlockableFlag`) are set by three kingdom events `DLC3-FirstDepthUnlock`, `DLC3-SecondDepthUnlock`,
  `DLC3-ThirdDepthUnlock`: `ResolutionTime` 1 (day), `ResolveAutomatically`, trigger condition `IsDLCEnabled(Endless)`, result
  `UnlockFlag` (value 1) plus completing the quest objective `Addendum_1block/2block/3block` [data]. They are started by
  `KingdomActionStartEvent` in quest objectives of the main story (e.g. objective `07_RecoverFromBeastOutrage` for the first)
  [data]. The floors (`New_*_DungeonCampaign_NN` areas, 104 `BlueprintDungeonArea`) read the flags in `ActivateTrigger`s
  (`FlagUnlocked` -> `HideMapObject` of a barrier) [data]. So the "timer" is the kingdom day, which only the host runs
  (`LocalNote("kingdom-day")` [mod]); the flag value is a story key ("flags" in the state hash) and reaches the joined copy
  by correction or save; the barrier's hidden state is in `local.objects`/`hostlists` (`HideMapObject` state).
- Other DLC flags seen: `DLC3_Boss1Killed_DungeonCampaign` ... `Boss4`, `DLC3_KTC_Started`, `RovagugDefeated*_Roguelike`,
  `DragonCutsceneLaunched_Roguelike`, `*InFinalDungeon` (14 NPCs) [data]. All story flags.
- Co-op risk: unlock timers **no** (host's kingdom day); stage actions **low** (idempotent on both copies; stale only if
  triggered on one copy).
- Existing switch: `scripttravel` (enter / deeper), `kingdomdeep`/kingdom hold, flags story key, `hostlists` (barrier
  hide/show). None for the stage actions.
- Bot scenario: `dlc3-hub` fixture (floors 1-4 open as built; the fixture recipe sets the flags directly). Words that
  exist: `kingdom-event list DLC3`, `kingdom-day`/`kingdom-days`, `kingdom-event`, `get-flag DLC3-FirstDepthUnlockFlag`,
  `fixture-state`, `expect-same flags`, `objects` near the barrier, `travel-stats`, `script-travel-stats`. Steps: on the
  host `kingdom-day` until the event resolves, then on all copies `get-flag` for the three flags and `objects` for the
  barrier's in-game state; `expect-same`. Needed: none.

## Ranked by co-op risk (summary)

1. Pack-death spawns in `HandleUnitBecameFinallyDead` (rest icon, final boss portal): own `Guid`, own `Random.value`,
   runs on the joined copy (yours).
2. Run end (system 5): retire box + `Kill` on both copies, `showgameover` runs `Player.GameOver` on the joined copy (writes its
   own import slot), `storybox` key without text key. Unproven.
3. Vendor slots (`AddItemsToVendors`): seeded but a state change on each copy; counts not compared by any check.
4. Shrines: roll and buff list are host-only through existing guards; risk is only a joined copy's own stage.
5. Boons: one-time boons can be applied a second time by a copy that loads an area before the host's save; party buffs are
   re-applied by each copy.
6. Hub rest table and imported companion: guarded by the camp hooks / the DLC import switch; not read in full.
7. Depth unlock flags and stage-set actions: host's kingdom day and idempotent actions.

## Open (not read)

- Shrine skill and DC table; buff duration unit; the prefabs' interaction components (rest table, pack rest icon, portal).
- `loot_spawnable_rest` and `dungeon_portal_procedural` blueprint contents (not in the dumps).
- How a co-op session starts a new Endless delve (menu, import slot, boon screen) and whether the joined copies follow.
- Whether any real online leaderboard exists (none found in the code read).
- Proposed bot words: `dungeon-state` (seed, stage, previous stage, boon, `m_IsBoonApplied`, `BoonClass`, the two vendor
  counts, delve number, imported companion count, `ExperienceRatePercent`, `RestFlagRoguelike`), `dungeon-shrines`
  (id, blueprint, DC override, used), a `dungeon-state` section in the state hash, and a way to run
  `ActionCreateImportedCompanion` and the retire exit on the host.
