# Blueprint scan: timers, clocks and copy-local state (2026-12-08)

A sweep of the game's own blueprint contents (the `bp-dump` files: `areas.jsonl.gz` 2,618 blueprints of the area kinds,
`flags.jsonl.gz` 2,108 flags, `dlc-named.jsonl.gz` 64, `curse.jsonl.gz` 476, `dlc-settings.json.gz`, plus the type list
`types.tsv`) for logic that **each copy decides on its own** from a clock, a counter, or something that is local to one
game install, and so could end differently on the host and on player 2. Dice and random picks are another thread's job
and are only named here where one condition gates a roll.

**Analysis only. Nothing here has run in the game, and no mod behaviour was changed.** Tags: **[data]** counted in the
dumps above, **[code]** read in the mod's source (CONTEXT.md, `docs/research/scripted-actions.md`, `src/Game/`),
**[guess]**. The dumps cover areas and their nested actions and conditions, flags by name, DLC-named content and a
curse subset. They do **not** hold scene components, the 2,027 buffs, the kingdom events and projects, quests, camping
encounters, or the 20,000 cues: the last section lists what to dump next.

How to rerun the counts: every number below came from walking the `$type` tree of the jsonl lines (an `ActionList`
holds `Actions`, a `ConditionsChecker` holds `Conditions`). The helper lived in a scratch folder; the walk is twenty
lines of Python (recursive descent, count by `$type`, print the enclosing trigger).

## What the mod already does about clocks and local state [code]

- The joined copy's game clock follows the host's (`clock`, `clockjump`): forward only, a copy that is ahead is never
  stepped back (buffs, area effects and "time since" readers would last longer).
- Kingdom day, camp, rest results and kingdom events are the host's; the joined copy gets `rested`, a save, and plain
  kingdom values repaired in place (`kingdom`, `GameBridge.Kingdom.cs`). Weather is sent by the host (`weather`).
- Buff end times of party and fighting units are corrected towards the host's (`buffends`). Quest timers are the host's
  (`questclock`). DLC lists are read, exchanged and warned about (`dlcsave`); DLC imports are the host's (`dlcimporthost`).
- Script zone enter and exit are the host's (`zonehost`); map objects hidden by a script follow the host's list (`hostlists`).
- Not named anywhere in `src/`: `AdditionalDynamicEntry`, `ChangeableDynamicIsLoaded`, `TimeOfDayChangedTrigger`,
  `DayTime`, `DayOfTheMonth`, `IsDLCEnabled` (the DLC list is exchanged, but no rule follows what it changes in area
  content), `CompanionInParty`, `CurrentPartySize`, `UIEventTrigger`, `ShowPartySelection`, `PerceptionTrigger`,
  `TimeSkip`, `OverrideCampingAction`, `CueSeen`, `DialogSeen`, `AnswerSelected` [code, grep of `src/` and `tests/`].

## The ranked list

Risk is how likely two copies end up different, times how bad that is, times how much content uses it.

| # | Mechanism | Uses [data] | Handled today [code] | Risk | Suggested scenario |
|---|---|---|---|---|---|
| S1 | **Scene sets chosen per copy at area load.** An area's `AdditionalDynamicEntry` list loads extra scenes (units, objects, vendors, triggers) when its condition holds *on that copy at that moment*. | 251 entries. Condition types besides flags (171), objectives (98) and quests (32): `IsDLCEnabled` 7, `CompanionInParty` 6, `KingdomRegionIsConquered` 6, `CurrentPartySize` 2, `ItemsEnough` 1, `CueSeen` 2, `AnswerSelected` 1, `KingdomLeaderIs` 1, `FlagInRange` 2 | Nothing names the type. Flags, objectives and quests are corrected towards the host, but an area's scene set is fixed at load, before any correction. A scene one copy loaded and the other did not has no co-op id for its units. | **High** for the DLC and party cases; Medium for the rest | `dynscene-dlc` and `dynscene-companion` (below) |
| S2 | **DLC ownership read by area, kingdom and upgrade logic.** Each copy answers from its own store (owned and installed) [IL, `GameBridge.Dlcsave.cs`]. | Areas: `JamandisMansion`, `TrollLair_SecondLevel`, `AbandonedKeep_Interior`, `IrovettiPalace` (Varnhold mimic scenes), `RestovThroneRoom` (Tieflings scene + `ActivateTrigger` cutscene `DLC1_TieflingIDLE`), `CapitalSquare` and `CapitalSquareVillage` (Arcane scroll vendor scene). `AddPremiumReward` 24 (8 each in `OlegsTradingPost`, `CapitalThroneRoom`, `CapitalThroneRoom_Stone`). DLC-named: 7 kingdom events (Tieflings 2, Varnhold 1, Endless 4), upgrader `PF-47692_BuildingsForDLC` (sets flag `AviaryUnlock` when Relations >= 3 and Tieflings). | The list is exchanged and the mod window warns (`dlcsave`); DLC items keep the host's item (`dlcitems`); rewards are measured so a joined copy's own run is not reported as a pick-up (`rewardhost`). Nothing follows the DLC difference into scene sets, the cutscene trigger, or the upgrader flag. Kingdom events fire on the host only, so the kingdom events (PR 639) are the host's DLC. | **High when the guest lacks a DLC the host has; Low when both own the same** | `dynscene-dlc` |
| S3 | **TimeSkip run by each copy.** `TimeSkip` advances this copy's game clock by minutes or to a time of day (`NoFatigue`, `MatchTimeOfDay`). | 3: `KamelandsSafari` (leaving Ekun's quest: 480 minutes), `RushlightFestivalCamp` (to Day), preset `VarnholdDLC2_KingQuest_Preset` (to Morning). More in dialogs and book pages (the library not dumped). | The clock follows the host forward only. If a skip runs on one copy only, or on both from different starting minutes, the client can end *ahead* (hours): the follow rule never steps it back, so buffs, meal buffs, quest timers and "day" readers on that copy lag the host by that many hours until the host catches up (up to the skip's length). `clock-jump` tests only the behind direction. | **Medium** (rare; large when it happens) | `clock-client-ahead` (below; needs `clock-ahead` allowed on a joined copy) |
| S4 | **Time-of-day triggers fire when each copy's own clock crosses the hour.** `TimeOfDayChangedTrigger` runs a Conditional on `DayTime`; `DayTime` and `DayOfTheMonth` also gate triggers at area load. | `TrollLair_FirstLevel`: Korgad: at night hide a map object and deactivate 3 script zones, by day the reverse. `GlobalMapArea`: `DayTime` Morning/Day in a `DeactivateTrigger` that clears flag `TristianQ1_RightDaytime` (Tristian's gathering visit). `CapitalTavern_Indoor`: two triggers, `DayOfTheMonth` 24 hides or shows a unit. | The clock follows the host within seconds, so the crossing is seconds apart, not wrong. What is not covered: the script zone on/off state (`ScriptZoneActivate` 61, `ScriptZoneDeactivate` 71 in areas) is not compared by the state check (map-object hiding is, by `hostlists`); and a copy that loads the area after the crossing relies on the trigger's area-load pass. | **Low-Medium** | `zone-night` and `tavern-24` (below) |
| S5 | **Area-load triggers read state before the copy has caught up.** `ActivateTrigger` with `m_AlsoOnAreaLoad` runs its conditions the moment the area loads, on each copy. | 25 triggers in 24 areas (16 repeat, 9 once). With conditions on dialog history (`CueSeen`, `AnswerSelected`, `DialogSeen`: `JamandisMansion`, `BigOutdoorArea`, `Brineheart`, `CultistsVillage_cave`, `GoblinShrines`), companions (`GoblinShrines`), summon pools (`TrollLair_Exterior`). Actions that change state: `ItemGiveToUnit` of `PieceOfPuzzle3` (`BigOutdoorArea`), `SummonPoolUnits` (`OldSycamoreOutdoor`), `GiveObjective` + `ScriptZoneActivate` (`JamandisMansion`), `DetachBuff` `NPC_Immortality` (`Brineheart`), flag writes, 8 village "Market Visual Selection" lists, `Destroy` x5 in dungeon campaign areas. Dialog history conditions overall are far more numerous (`CueSeen` 2,449 in the library). | Flags, objectives and quests arrive by snapshots and saves; `once` triggers keep their own "done" state per copy. The dialog history (cues seen, answers chosen) is not named in `src/` nor in the state check [code]; it is part of the host's save only. | **Medium** (an item or unit made by a trigger that fired on one copy only) | `seen-cues` (needs a bot word) |
| S6 | **Rest and camp scripted per area.** `OverrideCampingAction` replaces the camp with area actions; `RestTrigger` reacts to a finished rest. | `OverrideCampingAction` 19 (Capital throne room, square and village, Oleg's, Nettle's Crossing, Secluded Lodge, Varnhold, Pitax, Varnhold DLC2 and the Narlmarch and Kamelands villages): `FakePartyRest` 14, `TeleportParty` 8, flags 12, cutscenes 3. `RestTrigger` 2: `SilverstepGrotto_FirstWorld` (swap Bird for BirdsBones, flag `BirdInserted`), `NomenTribe` (dialog while objective `Obj_31_rest` runs). `ShowUIWarning` `RestOnThisZoneImpossible` (Oleg's). Flags `FreeRest`, `DisableRest`, `RestFlagRoguelike`. | Camp is host-only; `FakePartyRest` from a conversation runs on both and its rest is copied from the host (`AfterRest`) [code]. The town camps are the new part: the host's camp runs the override, its `TeleportParty` is the host's travel (`scripttravel`), the loot swap in the grotto is a host run only. Whether a joined player can start a camp, or sees the "impossible here" warning, is not read. | **Medium-Low** | `camp-town` (needs a save in the Capital or Oleg's) |
| S7 | **Area effects with per-round and enter/exit actions, and "permanent while inside" buffs.** | 184 area-effect blueprints in the dump: `Round` actions 65, `UnitEnter` 105, `UnitExit` 46, `UnitMove` 3; 145 `ContextActionApplyBuff` of which 86 are `Permanent` (they last while the unit is inside), 27 end after Rounds, 3 after Minutes, 29 name no duration. | Each copy makes its own entity with its own round clock and its own save rolls (`docs/research/scripted-actions.md` line 39); who is inside the lingering area is the host's list on a joined copy (`areafollow`, `areahost`), the round saves are `savebuffhost`. Not read: a `Permanent` area buff on a unit whose copy places it a step outside the area edge. | **Medium-Low** | extend `area-follow` with a `Permanent` buff area (Inspire-style) and a step out and back in |
| S8 | **Conditions on things this copy sees.** `PerceptionTrigger`, `CheckUnitSeeUnit`, `UnitIsHidden`, `CheckLos`. | `PerceptionTrigger` 4 (`OldSycamoreDungeon_SecondLevel` x3, `NewDunswardOutdoor`); `CheckUnitSeeUnit` 3 (`C31_OldCaveDungeon`, all on the same barbarian archer); `CheckLos` 137 in the curse subset (AI and trap targeting). | Perception results are rolls (other thread). The *trigger* fires per copy from each copy's own unit state; map-object reveals follow `hostlists`. | **Low-Medium** | `perception-trigger` |
| S9 | **Local UI and presentation inside game actions.** | `UIEventTrigger` `InventoryOpen` (`JamandisMansion`: shows tutorial hint 5_2 and locks flag `InventoryTutorialCase`); `ShowTutorial` 30 (`KingdomArea` 12, `JamandisMansion` 8) and tutorial flags (`Tutorial4WasShown`, `RestTutorialShown`, `VendorTutorialShown`, ...); `ShowPartySelection` 3 (`GateOutside` after `TeleportParty`, `Well1_BAT` twice); `CameraToPosition` 4; `ShowDialogBox` 1; `HideFogOfWar` 4, `ShowInFogOfWar` 8, `LocalMapSetDirty` 2; `ShowEndlessStatistic` 1. | Window actions run on the copy whose window it is (`scripted-actions.md` line 113). A flag set by a window on one copy is overwritten by the host's value, so a tutorial can show again on that copy: harmless. `ShowPartySelection` chooses the party and is *not* harmless on a copy that is not the host: it opens on whichever copy runs the action list that holds it (after `TeleportParty`, a host action when `scripttravel` is on). | **Low**, except `ShowPartySelection`: **Medium-Low** | `party-selection-gate` (needs the two transitions' saves) |
| S10 | **Kingdom-day conditions in area triggers.** | 16 uses in 5 areas: `KingdomArea` (tutorial buffs at days 31, 45, 60: `KingdomActionAddBuff` / `RemoveBuff` + `ShowTutorial`), `GlobalMapArea` (day 31 tutorial), `RE_TraderForest`, `RE_TraderHills`, `RE_TraderPlains` (day bands <=490, 491 to 690, >=691, each followed by a `RandomAction`). | The kingdom day is the host's; joined values are repaired. The `KingdomArea` tutorial triggers add and remove *kingdom buffs*, which come only by the host's save: if the joined player's copy runs the kingdom area triggers, the buff set differs until the next save load. Whether the joined player's copy opens the kingdom area at all is held by `kingdomhold` and `hostwindows` [code]. | **Low** | check `kingdom-screen` for tutorial buffs: add `buffs-kingdom` report |
| S11 | **Group size and companion checks.** `CompanionInParty` (247 in area data; 13 in trigger conditions across 12 areas; flags `MatchWhenActive`, `MatchWhenDetached`, `MatchWhenRemote`) and `CurrentPartySize` (4). | `GoblinShrines` uses both to pick which of two scenes loads (NokNok alone or not), `AbandonedKeepOutdoor` gives an objective on "nobody there", Linzi, Harrim and Tristian scenes. | The joined copy's party list is the host's (`repairroster`); an in-between state (a companion just detached, a summon not yet counted) could differ for the moment an area loads. PR 651 (dead summons in party lists) touches this. | **Low-Medium** | part of `dynscene-companion` |
| S12 | **Settings and difficulty.** | None found: the area, flag and DLC dumps hold no `Difficulty`, option or setting condition. The difficulty lives in `BlueprintGameDifficulty` (10) and `BlueprintDifficultyList`, not in area logic. | Difficulty is part of the join check (`Session.cs`, `Precheck`). | **None found in this data** | none |

### What the sweep did **not** find

- No flag in the 2,108 holds a real-time value; the flags that look like timers (`KingdomTurnCutsceneCooldown`,
  `NettleCooldown`, `NyrissaAttackDayCounter`, `BirthdaysCounter`) are set and cleared by game actions (`LockFlag`,
  `UnlockValuePair`), not by a wall clock. `NettleCooldown` is locked twice in `NettlesCrossing`; the other three are used
  outside the dumped kinds (kingdom events, the Hodag presets, the House at the Edge of Time backup preset).
- No area trigger reads the camera, the selected unit or a UI window except `UIEventTrigger` (S9).
- `PlayerCharacter` (263 uses in area data) and `AlignmentCheck` (8) read the main character and its alignment; both are the
  save's, the same on both copies. Alignment is already checked by `dialog-story-state`.
- Kingdom timers (`KingdomDay` 16 uses in areas) are in S10; the kingdom events' own time fields are in the next section.

## Suggested scenarios

Written (existing bot words only; **never run in the game**): `tests/scenarios/dlc-scene-capital.txt` for S1 and S2, the top item:
the joined copy is told it lacks the Arcane DLC, both copies go to the Capital square, and the scene-dependent zones and
units are printed side by side. It reads the result by eye (there is no word that lists loaded scenes yet).

Not written, because they need a bot word or a save the project does not have yet:

0. **`clock-client-ahead` (S3).** `clock-ahead` is host-only today (`GameBridge.Time.cs`: "only the host moves its clock ahead").
   Allow it on a joined copy (three lines), then: `C clock-ahead 3000`, wait a minute, `C clock-offset`. The finding is whether the
   offset is still about +3000 s after a minute (the follow rule never steps back) and what a meal buff or `rest-state` shows meanwhile.

1. **`dynscene-dlc` (S1, S2, top).** Needs `scenes-print` (list the loaded scene names of the area, the way `zone-list` lists
   zones) and a save outside the Capital square or in front of one. Steps: `C dlc-off Arcane`, `H dlc-print`, `C dlc-print`;
   both copies enter `CapitalSquare`; `H scenes-print`, `C scenes-print`, `expect-same scenes`. Expect a difference: the host has
   `CapitalSquare_TemporaryScrollVendor` and the guest does not. The finding to look for is whether the joined copy then
   has units the host lacks, repeats a load, or shows the host's vendor as an empty crowd. Repeat with `Varnhold` in
   `JamandisMansion` (the DLC mimic scene) and with `Tieflings` in `RestovThroneRoom` (scene plus the idle cutscene).
2. **`dynscene-companion` (S1, S11).** Same `scenes-print`; enter `GoblinShrines` once with NokNok in the party and once
   without. Compare `GoblinShrines_GoblinsQ3` and `GoblinShrines_GoblinsQ3_NotAlone` on both copies, with the joined copy
   entering the area one second before the host and one second after.
3. **`zone-night` (S4).** Needs a save at `TrollLair_FirstLevel`. `H clock-ahead` to just before dusk (the `clock-ahead` word
   moves the clock), cross the boundary, then `zone-list` and `zone-state` on both copies: the three zones and the map object
   must agree. Run it once with the client's clock 5 s behind and once 30 s behind.
4. **`tavern-24` (S4).** Needs `calendar-jump` to a day-of-the-month of 24 (the word exists for kingdom ladders; the
   month calendar is a different counter, so a small new word `date-set` is needed). Enter `CapitalTavern_Indoor`, compare the unit that
   `DayOfTheMonth 24` shows (a unit list print on both (no such word yet)).
5. **`camp-town` (S6).** In `CapitalSquare` or `OlegsTradingPost`: `camp-start`, `camp-go`; compare `rest-state`,
   position and flags (`flags-print`) on both copies afterwards; then in `SilverstepGrotto_FirstWorld` the `BirdInserted`
   swap (compare the party's items by hand).
6. **`party-selection-gate` (S9).** Walk the party through `GateOutside` or `Well1_BAT`: the joined copy must not open the
   party selection window, and the party it ends with is the host's. Needs the saves.
7. **`seen-cues` (S5).** After `dialog-story-state`, print the count of cues seen, answers selected and dialogs seen
   (`Player.Dialog`) on both copies and compare. Needs a bot word (`dialoghist-print`).
8. **`perception-trigger` (S8).** `OldSycamoreDungeon_SecondLevel`: walk next to a hidden object; compare the object's
   revealed state on both copies.

## What to dump next (`bp-dump`)

The dumps above hold the area kinds only. Timers and local-state conditions in the rest of the game need:

| Type (count in `types.tsv`) | Why |
|---|---|
| `BlueprintBuff` (2,027) and `BlueprintFeature` (3,484) | buff durations, per-round and per-rest components, "ends when" components; the `buffends` rule was written without a list of which buffs tick |
| `BlueprintKingdomEvent` (681), `BlueprintKingdomProject` (369), `BlueprintKingdomBuff` (191), `BlueprintKingdomUpgrade` (31) | event recurrence, resolve-by days, trigger conditions on day and DLC, project durations: the kingdom clock is the single biggest timer source and is only sampled here |
| `BlueprintQuestObjective` (982), `BlueprintQuest` (161) | time-limited objectives (the `questclock` rule has no list) |
| `BlueprintCue` (20,399), `BlueprintAnswer` (10,086), `BlueprintCheck` (616), `BlueprintDialog` (1,281): only those whose condition trees hold `DayTime`, `DayOfTheMonth`, `KingdomDay`, `IsDLCEnabled`, `CurrentPartySize`, `CompanionInParty`, `CheckUnitSeeUnit`, `UnitInScriptZone` | dialog gates on the copy's own state |
| `BlueprintCampingEncounter` (26), `BlueprintRandomEncounter` (228), `BlueprintLocation` (706), `BlueprintMapEdge` (925) | rest and map-travel timers (the dice parts belong to the other thread) |
| `Cutscene` (1,998) and `Gate` (4,518): only the command types `CommandDelay`, `CommandWaitForTime` (if any), `CommandAction` that hold `TimeSkip`, `DayTime` | cutscene timing across copies |
| `BlueprintTimeOfDaySettings` (2), `BlueprintRomanceCounter` (8), `BlueprintCompanionStory` (67) | day-of-time and romance cut-offs |

The scene components (`TimeOfDay` object toggles, `ScriptZone` shapes, `UnitSpawner` conditions) are not blueprints: they need
the Unity scene scan (`tools/game-data-scan`), not `bp-dump`.
