# Chapter 6 research: House at the Edge of Time (HATEOT) and the First World

Game version 2.1.7b, read-only. Source: bpdump-out2 JSON (areas, dialog, cutscenes, quests, encounters, flags) plus blueprint-names.tsv.

How to read this file:
- "Fact" means read from a named blueprint component in the dump.
- "Guess" is marked as such.
- Not in the dump: Unity scene data (ScriptZone triggers, which zone plays which cutscene, entity placement), item/unit/activatable-ability blueprints, localised text.
  Everything that happens "when the party walks into a ScriptZone" is therefore only known by the zone's name and by the cutscenes/transitions that exist.

Method notes: all `UnlockFlag` actions with no `flagValue` in my printouts are raw `flagValue: 0` (verified in the raw JSON of NullMirror_HATEOT_dialog). A `LockFlag` action locks the flag (not unlocked).

## 0. Entry into the House

- Fact: `PortalToFW_BE` (BlueprintDialog), Answer_0008 (guid f45eda...) does the entry: it Unrecruits Linzi, Amiri, Valerie, Harrim, Octavia, Regongar, NokNok, Jubilost, Jaethal, Tristian and Ekun. Each gets `LostInPortal_<Name>=1` and an objective `Addendum_Fate<Name>`. It then fails open quests: `Quest_SecretsOfSuramgamin` (Obj_06_Fail), `quest_TheFirstCrown` (TheFirstCrown_HiddenFail) and others. The party goes to enter point `HouseAtTheEdgeOfTime_Enter`.
- Fact: the companions return to the party through the `*TOS_dialog` dialogs below. Each sets `TOF_Cleared_<Name>=1` and re-recruits the companion.
- Fact: the dev test presets show which flags a test needs. `HouseAtTheEdgeOfTime_Enter_Preset` and `_LessCompanions_Preset` (identical flag sets, Fighter level 10, TrueNeutral, enter point `HouseAtTheEdgeOfTime_Enter`) set these. The areas' own `DefaultPreset` is `HouseAtTheEdgeOfTime_Enter_Preset` and the same for the other two floors.
  - `AmiriQuestComplete=0`, `Amiri_NilakAlive=0`, `EkunTrustPlayer=0`, `TristianQuestComplete=0`, `TristianRomanceCounterValue=0`
  - `OctaviaRegongarQuestOutcome=1`, `ShykaWillHelp=1`, `HarrimQuestComplete=1`, `ValerieQuestComplete=1`, `NyrissaRomanceCounterValue=1`
  - `LostInPortal_*=1` for all 11 companions
  - `NokNokJesterFinal=1`, `TristianRomance_OurForeverPlayed=1`, `OctaviaStoryEnd=1`, `RegongarStoryEnd=1`
  - `JaethalQ3_Done=2`, `TristianStoryEnd=2`, `JaethalPersuadedToDie=1`, `NyrissaGiftFlag=1`
- Fact: `HouseAtTheEdgeOfTime_2ndFloor_Enter_Preset` sets `NyrissaRomanceUpperCutOff=100`, `NyrissaRomanceCounterValue=99`. `HouseAtTheEdgeOfTime_Basement_Enter_Preset` sets no flags. Enter points are `HouseAtTheEdgeOfTime_2ndFloor_Enter` and `HouseAtTheEdgeOfTime_L1B`.
- `HouseAtTheEdgeOfTime_Enter_BackupPreset` sets a pile of unrelated flags, including `FogClearedByNyrissa=1`. Question 1 lists `FogClearedByNyrissa` as a world-state candidate. It is not one: it is the Narlmarches overworld fog flag, used by about 60 lair areas, presets and random encounters, and nothing in the House uses it.

## 1. World State

### Mechanism (fact)

World State 0/1 in the walkthroughs is the unlockable flag **`Phase`** (guid db94ef89...). Values:
- 1 = state A, also the default when the flag is locked
- 2 = state B
- 3 = a transient value used only by the First World grotto cutscene `Transition_E1`

**The three House areas swap their "mechanics" scene on this flag.** `BlueprintArea.m_ChangeableDynamics` entries:

| Area | Scene loaded | Condition |
|---|---|---|
| HouseAtTheEdgeOfTime | HouseAtTheEdgeOfTime01_Mechanics | (Phase==1 OR Phase not unlocked) OR `FirstTimeEnter` not unlocked |
| HouseAtTheEdgeOfTime | HouseAtTheEdgeOfTime02_Mechanics | Phase==2 AND `FirstTimeEnter` unlocked |
| HouseAtTheEdgeOfTime_2ndFloor | HouseAtTheEdgeOfTime_2ndFloor01_Mechanics | Phase==1 OR Phase locked |
| HouseAtTheEdgeOfTime_2ndFloor | HouseAtTheEdgeOfTime_2ndFloor02_Mechanics | Phase==2 |
| HouseAtTheEdgeOfTime_Basement | HouseAtTheEdgeOfTime_Basement01_Mechanics | Phase==1 OR Phase locked |
| HouseAtTheEdgeOfTime_Basement | HouseAtTheEdgeOfTime_Basement02_Mechanics | Phase==2 |

- Always loaded: static scene `<Area>_Static`, dynamic scene `<Area>_Mechanics`. The `01`/`02` scenes hold the encounters, containers and mirrors for each world state.
- The `FirstTimeEnter` flag appears only in the main area's conditions. Its setter is not in the dump (it is set by scene scripts, guess). Until it is unlocked, the main House always loads scene 01.
- There is no AreaPart switch. The `m_Parts` of the main area (FB, CC, SR, L4, Courtyard) and the 2nd floor (L4) are not conditional. The Basement has no parts.
- The mechanics scene is re-evaluated by the **`ReloadMechanic`** action (`ClearFx=true`), which every flipper runs right after changing `Phase`. Teleporting without `ReloadMechanic` keeps the old scene.
- Loot differs between the states. Containers exist twice with `#1` / `#2` / `#3` blueprint suffixes, for example `FirstWorld_PoorLoot01#1`, `#2` in the main House and `#1`..`#3` on the 2nd floor and Basement. This matches the two mechanics scenes. That the suffix means the world state is a guess, but the duplication is a fact.
- The fog navmesh objects `FogNavmeshCutRootA` (Phase 1), `FogNavmeshCutRootB` (Phase 2) and `FogNavmeshCutRootCommon` exist in all three areas. They are unhidden when the player enters combat and hidden when it ends (`EvaluatedUnitCombatTrigger` on PlayerCharacter in each area blueprint). So during a fight the fog walls block the AI.

### What flips Phase (all in the dump)

- Cutscene **`FogTransition`** (guid 3e42b41c...):
  - Fade out and lock controls.
  - If Phase==1, set 2; else if Phase==2, set 1 (with `LocalMapSetDirty`).
  - Delay, `ReloadMechanic`, then `TeleportParty` to enter point **`FBEntrance`** (area HouseAtTheEdgeOfTime, `AutoSaveMode=BeforeExit`).
  - No lantern condition inside it. Nothing in the dump references this cutscene, so the ScriptZone (or map object) that plays it is in the scene.
- The two wells, `BlueprintAreaTransition` **`Well1_BAT`** and **`Well2_BAT`** (identical logic):
  - If `FakeLantern` has value 0 or is locked (no lantern): flip Phase (1 to 2, else to 1), `ReloadMechanic`, `TeleportParty` to **`Well12`** (area HouseAtTheEdgeOfTime).
  - Else (lantern active): `TeleportParty` to **`Well13`** (area HouseAtTheEdgeOfTime_Basement), with no Phase change.
  - In `Well1_BAT`, after either teleport, `ShowPartySelection` runs if any of `TOF_Cleared_Amiri`, `_Tristian`, `_Ekun`, `_Harrim`, `_Jaethal`, `_Jubilost`, `_NokNok`, `_Octavia`, `_Regongar`, `_Twins`, `_Valerie` or `AnorielInDaHouse` is unlocked.
- `GateInside` / `GateOutside` (`BlueprintAreaTransition`, same names as enter points):
  - Teleport between the enter points `GateOutside` and `GateInside`.
  - `GateInside` also sets `OneSidedDoorF1=1` and, when Phase==1, runs an action holder that places non-recruited "Proto" copies of Amiri, Tristian, Jaethal, Regongar and others.
- Cutscenes `TransitionA1`, `TransitionA2`, `Transition_B1`, `_B2`, `_C1`, `_C2`, `_F1`, `_F2` and `DrippingClockSmash`:
  - These are First World (`SilverstepGrotto_FirstWorld`) mist crossings. They flip Phase 1 and 2 the same way.
  - Each ends in `TeleportParty` to `SilverstepGrotto_Transition_<A1..F2>`.
- **`Transition_E1`** is the only `RandomAction`: Phase==1 or 2 becomes 3. If Phase is 3, a RandomAction with equal weights sets Phase to 1 or 2, then it teleports to `SilverstepGrotto_Transition_E1`. This is in the Silverstep Grotto First World, not the House, but it uses the same flag. A guess is that it is entered twice.
- `FirstWorldLantern_Buff` reads Phase: Phase 1 attaches `FirstWorldLantern_GlowBuff`, otherwise `_GlowBuff02`. It does not set Phase.
- The Silverstep area `SilverstepGrotto_FirstWorld` sets Phase=1 on every activation (`ActivateTrigger`). Its preset `SilverstepGrotto_FirstWorld_Default_Preset` carries `UnlockValuePair Phase=1`.
- `SilverstepGrottoCave` (area transition): if `FinalTeleports` is not unlocked, sets Phase=1 and starts `Bookevent_Portal`; otherwise it teleports to `SilverstepGrotto_Cave_06`.
- Dialog `Pludock_HATEOT_dialog` is started by `DrippingClockSmash`, whose path depends on Phase==1 versus not. The `Phase` locked case is handled separately.

### ScriptZones and enter points of the mist (names only, mapping NOT in the dump)

- ScriptZone blueprints that exist (names from blueprint-names.tsv):
  - `Transition_FogWallB05SideA/B`, `B07SideA/B`, `B4E`, `B4N`, `B4S`
  - `Transition_FogWallF02SideA/B`, `FL4E`, `FL4N`, `FL4S`, `FL4W`
  - `Transition_FogWallG03SideA/B`, `G04SideA/B`, `G4E`, `G4N`, `G4S`, `G4W`, `GSR`
  - `Transition_B01`..`B04`, `F01`, `F03`, `F04`, `G01`, `G02`
  - Also `FogZone1`, `FogZone2`, `FogZone3` and `Fog`. These are 541 ScriptZone blueprints in total, and none has a dumped body.
- House enter points by floor:
  - Ground (HouseAtTheEdgeOfTime): `FBEntrance`, `FogWallG01`, `FogWallG02`, `FogWallG4E`, `FogWallG4W`, `FogWallSwitch01SideA/B`, `FogWallSwitch02SideA/B`, `Well12`, `GateInside`, `GateOutside`, `L1G`, `L2G`, `L4G`, `L4ThroneRoom`, `TwinsStart`, `MBLEntrance`, `ExitFromFB`, `ExitFromMBL`, `HouseAtTheEdgeOfTime_Enter`.
  - 2nd floor: `FogWallF01`, `F03`, `F04`, `FL4E`, `FL4S`, `FogWallSwitchF01SideA/B`, `Final_PartyPlace`, `NyrPlace`, `L3F`, `L4F`.
  - Basement: `FogWallB01`..`B04`, `FogWallB4N`, `FogWallSwitchB05SideA/B`, `FogWallSwitchB07SideA/B`, `Well13`, `KW`, `L3B`, `L4B`, `B4Library`.
- Guess: ScriptZones named `...SideA/SideB` pair with the enter points `FogWallSwitch...SideB/A`, and they are the "Switch" walls that flip Phase and play `FogTransition`-style cutscenes. The plain `Transition_FogWallXnn` zones pair with plain `FogWallXnn` enter points and are probably non-flipping teleports (or flips with the lantern off). The lantern gating of the walls is not visible.
- The exact "mist without a lantern teleports and flips the world" behaviour of the walls is therefore only supported for the wells (fact) and `FogTransition` (fact, the flip plus teleport). The lantern check for walls is not found.

## 2. Magic Lantern

- Fact: items are `FirstWorldLantern` (BlueprintItemEquipmentHandSimple, guid 54b95e10...) and `FirstWorldLanternNew` (BlueprintItemEquipmentUsable, da0b70ce...). `FirstWorldLanternNew` is given in `SilverstepGrotto_FirstWorld_LanternKing` (Cue_0040, Cue_0056), in `EvindraFW_c61_dialog` (Cue_0010) and sold by `C71_IssiliVendorTable`. Where `FirstWorldLantern` is given is not in the dump.
- Fact (chain): `FirstWorldLantern_Enchantment` (`AddUnitFactEquipment`) gives `FirstWorldLantern_Ability` (BlueprintActivatableAbility). `FirstWorldLantern_Feature` also `AddFacts` that ability. The ability and its buff target are not dumped. The `FirstWorldLantern_Buff` blueprint is dumped, and it is the real hook:
  - On activation (`AddFactContextActions.Activated`): `UnlockFlag FakeLantern = 1`, then attach `FirstWorldLantern_GlowBuff` (if Phase==1) or `_GlowBuff02` to the party.
  - On deactivation: `UnlockFlag FakeLantern = 0` (value 0, still "unlocked" with value 0) and detach both glow buffs from everyone.
  - Buff flags: HiddenInUi, StayOnDeath.
- **There is no "item equipped" condition type in the House logic.** The game checks the flag `FakeLantern` (guid 3a10fdff...). The checks use `FlagUnlocked(FakeLantern)`, with `SpecifiedValues=[0]` or a `Not`, meaning "no lantern active". The generic condition types that exist in the dump are only `ItemsEnough`, `AbilityRequirementHasItemInHands`, `ContextConditionIsWeaponEquipped` and `ContextConditionIsShieldEquipped`, none used for the lantern.
- Consumers of `FakeLantern`:
  - `Well1_BAT` and `Well2_BAT` (the "no lantern: flip + Well12, lantern: Well13" gate).
  - `SilverstepGrotto_FirstWorld` (area triggers that show or hide the `TransitionA1`..`A2` map objects when FakeLantern is unset or 0).
  - `SilverstepGrotto_FirstWorld_FakeLanternSwitcher` (BlueprintDialog): a switch object that toggles FakeLantern between 1 and 0 with a bark. It is a debug/puzzle toggle.
  - `NyrissaHide_Default_Preset` (sets `FakeLantern=0`).
- Named in the task but not found: `FogClearedByNyrissa` has no relation (see section 0).
- Test hint: setting `FakeLantern=1` is equivalent to the lantern being lit for the wells. Setting 0 or locking it is equivalent to "no lantern".

## 3. Mirrors

- Flag `MirrorOrder` (guid 865711e7...), values 0..2. Mirror dialogs only act while quest `WhatTheMirrorsMemorize` is Started. They are started by the Nyrissa/Evindra hub dialogs: `NullMirror_HATEOT_dialog` Answer_0017 gives objective `01_FindThreeMirrors`. `EvindraFW_c61_dialog` Answer_0035 reads the flag too.
- Per mirror, the dialog `Conditions` are the "right order" test. When they fail, `ReplaceActions` runs instead.

| Dialog | Conditions to run | FinishActions | If the order is wrong |
|---|---|---|---|
| `FirstMirror_HATEOT_dialog` | MirrorOrder==0 AND quest Started | MirrorOrder=1, give objective `Addendum_Mirror1` | if MirrorOrder in {0,1} and quest Started: bark "wizard froze... right track" and MirrorOrder=1; otherwise MirrorOrder=0 and a failure bark |
| `SecondMirror_HATEOT_dialog` | MirrorOrder==1 AND quest Started | MirrorOrder=2, give objective `Addendum_Mirror2` | MirrorOrder=0 (ripple bark) |
| `ThirdMirror_HATEOT_dialog` | MirrorOrder==2 AND quest Started | no flag change | MirrorOrder=0 (ripple bark) |
| `NullMirror_HATEOT_dialog` | no condition | StartActions: MirrorOrder=0 | bark only; Answer_0017 gives objective `01_FindThreeMirrors` |

- Third mirror success path:
  - Cue_0010, when `WrigglingManState` is not 2: objective `Addendum_Mirror3`, plays cutscene `3rdMirror` on map object `Mirror03_broken`, and awards exp.
  - Cue_0011, when `WrigglingManState`==2: objective `HiddenFinishQuest`, completes `01_FindThreeMirrors` and `HiddenFinishQuest`, plays `3rdMirror` on `Mirror03_broken_noLoot`.
  - So the third mirror is the one that yields the loot `Forest_Mirror03_broken` (container `Mirror03_broken` in HouseAtTheEdgeOfTime_Basement, item key `MirrorShard`, count 1). Killing the Wriggling Man first removes the shard.
- What resets the order: any wrong mirror in `ReplaceActions`, and `NullMirror_HATEOT_dialog` StartActions. Nothing else was found, and the flag is never set to 3.
- Not tested: whether the mirror dialogs run once per party or per player. The dialogs are plain `BlueprintDialog` conditions, so shared state would follow the flag (flags are global in a co-op session, guess).

## 4. Keys, Knurly Witch, Wriggling Man

- Items (all `BlueprintItemKey` unless stated): `KWDoorKey` (ad08e90f...), `KnurlyWitchKey` (d80d79e6...), `WrigglingManKey` (7a5e6bba...), `ThirdNyrissaKey` (e50eb543..., no reference found), `MirrorShard` (79609810...). `TheFirstCrown` (`BlueprintItemEquipmentHead`) is checked by the witch dialog (`ItemsEnough TheFirstCrown`).
- Where the keys come from:
  - `KWDoorKey` is given by `KnurlyWitch_HATEOT` Cue_0030 (OnShow). On stop she teleports away (`KW_TPAway01`, DimensionDoor_Cutscene spell plus `KnurlyWitchCombatBuffs` fact).
  - `KnurlyWitchKey` is given in Cue_0071 of the same dialog, with 3x PotionOfDisplacement, 5x PotionOfCureSeriousWounds and Boss exp (CR 20): the "witch killed or beaten" reward.
  - `WrigglingManKey`: giver not in the dump (guess: a unit loot on the Wriggling Man; unit loot blueprints are not dumped).
- Objectives `Addendum_ThreeKeys`, `Addendum_KillWrigglingMan`, `Addendum_KillTheWitch` and `HiddenFinishQuest` are given in these dialogs.
- Flags:

| Flag | Values / use |
|---|---|
| `KnurlyWitchState` | StartActions of `KnurlyWitch_HATEOT` set it to 1. The area `HouseAtTheEdgeOfTime_Basement` trigger sets it to 2 on death of unit `KnurlyWitch` (entity 291ed0b9...), also `ScriptZoneDeactivate KW_Cellar02`, and fades out the `FirstCrownSummons` pool. Read by `WrigglingMan_HATEOT_dialog` (2 means done, plus 0/unset checks). |
| `WrigglingManState` | `WrigglingMan_HATEOT_dialog` StartActions set it to 1. The 2nd floor area sets it to 2 on death of unit `WrigglingMan` (entity 8e374ab9...). Read by `KnurlyWitch_HATEOT` (1 or 2) and `ThirdMirror_HATEOT_dialog` (==2). |
| `CellarVisited` | witch Cue_0029 sets 2 and opens the door (`OpenDoor Unlock` on `HouseAtTheEdgeOfTimeBasementDoor_KW_Door` entity 01b3c6d4, `ScriptZoneDeactivate KW_Cellar02`, plays `KW_TPAway02`). Gates Cue_0033 and Cue_0060. Setter of value 1 is not in the dump. |
| `GotAllKeys` | a flag (guid 98d18f52...) and a ScriptZone of the same name (guid 67359982...) both exist. No dumped blueprint references either. Guess: the `GotAllKeys` ScriptZone sets the flag when all three keys are in inventory. |
| `KeyToRooms` | exists, referenced by no dumped blueprint. Set by scene scripts. Values unknown. |
| `GotCrownByBluff` | set to 1 in `Dialogue_KnurlyAgents` Cue_0018 (a different, earlier quest). The witch dialog Cue_0014 shows a line when it is set. |
| `ShykaWillHelp` | locks (`LockFlag`) after the witch/Wriggling Man combat starts and 3 ghostly guards (`CR13_GhostlyGuardStandard`) are summoned into pool `FirstCrownSummons` (faction NeutralGuards). The preset sets it to 1. |

- The witch fight is started by the dialog itself (Cues 0069 and 0072 `OnStop`: `SwitchToEnemy` on `KnurlyWitch`, `StartCombat`), not by a loot trigger. The Wriggling Man is the same: `WrigglingMan_HATEOT_dialog` `OnSelect`/`OnStop` do `SwitchToEnemy` and `StartCombat` on entity `WrigglingMan`. In the dumped areas there is no `LootTrigger`/`ItemTrigger`. Only the `ScriptZone KW_Cellar02` (cellar, Basement) is named as the area script that starts the witch encounter, and that start script is scene data (not found).
- Locked door: `HouseAtTheEdgeOfTimeBasementDoor_KW_Door` (entity name in the Basement scene), unlocked by the witch dialog. This is consistent with `KWDoorKey`, but how the door lock uses the key is in the scene.
- The cutscene `WitchAppear` is another encounter's (swamp witch) and is not part of HATEOT. The flag values 1 and 2 for the witch and Wriggling Man are in the area and dialog actions above.

## 5. Companion fates in the House

All mapped to "TOF" (the companion trials). The cutscenes `<Name>_TOF` fade, set up ghosts or copies and bark. Each dialog ends by recruiting the companion and setting `TOF_Cleared_<Name>=1`. A dead companion gets `CompanionDiedInTOF=1`, `UnequipAllItems` and the objective `Addendum_Fate<Name>` set to complete.

| Companion | Deciding flags / conditions (fact) | Real combat or script |
|---|---|---|
| Valerie | `HouseAtTheEdgeOfTime` area triggers: `EvaluatedUnitHealthTrigger` on `Valerie_Companion` at 1% (and a death trigger on the first unit of pool `ValerieEvilCopy`) fire only if `TOF_Cleared_Valerie` is locked: they destroy the evil copy and start `ValerieTOS_dialog`. In the dialog Cue_0007 (OnStop) recruits her and sets `TOF_Cleared_Valerie=1`. Cue choice uses `ValerieQuestComplete`, alignment (`PlayerAlignmentIs`) and `ValerieRomance_NOweddingPlanned/WeddingPlanned`. | **Real combat** (health and death triggers). Guess: Valerie's own unit and the summoned `ValerieEvilCopy` fight each other or the party. |
| Harrim | `HarrimTOS_dialog`: Cue_0001 OnShow sets `TOF_Cleared_Harrim=1`, Cue_0007 recruits. `HarrimQ3_Done` (0 versus 1,2) picks the line only. `Harrim_TOF` barks depend on `HarrimQ3_Done==0` and Lawful alignment. | Dialog only, no fight found. |
| Nok-Nok | `NokNok_TOF` end gate: if `NokNokJesterFinal` or `NokNokHeroFinal` is set, `RiseDead` and `SwitchBrain`; otherwise `CompanionDiedInTOF=1` and `UnequipAllItems`. `NokNokTOS_dialgue` Answer_0004 recruits and sets `TOF_Cleared_NokNok=1`. | Scripted. |
| Jubilost | `JubilostTOS_dialog`: Cue_0001 if `JubilostQuestComplete`; Cue_0002 if not complete and not `JubilostDead`. Recruit and `TOF_Cleared_Jubilost=1` in Cue_0010. The `Jubilost_TOF` end gate: if `JubilostQuestComplete` is not set, spawn and `CompanionDiedInTOF=1`; else if `JubilostTOFNotAlive`, died; else `RiseDead`. In the area, a death trigger on Jubilost switches his faction to Player. `JubilostImmortalityGift` (value 3 means `JubilostTOFNotAlive=1`) and `FirstWorldConnectionFeature` come from Cue_0056. | **Real combat** possible: Answer_0019 / Cue_0020 `OnSelect`/`OnStop` do `SwitchFaction Mobs`, `SwitchToEnemy Player` and `StartCombat` for `Ex_Jubilost_Companion` and `Jubi_HATEOT_GhostlyGuard`. Cue_0034 and Answer_0051 start combat with pool `CrazyGnomeGroup`. |
| Tristian / Jaethal | `JaethalTristianTOS_after_dialog` with `QuestStatus Q2_SavingGrace_Quest`, `JaethalQ3_Done` (2 = both live), `TristianRomance_OurForeverPlayed`, `JaethalPersuadedToDie`, alignment. Answer_0007 recruits both and sets `TOF_Cleared_Jaethal=1` and `_Tristian=1` if `JaethalQ3_Done==2` and Q2 completed, else Jaethal only. `TristianTOF_01` end gate: if the quests `Q3_Reveal_My_Destiny` and `Q2_SavingGrace_Quest` are both not completed and `TristianRomance_OurForeverPlayed` is not set, both die (`Kill`, `CompanionDiedInTOF=1`). | Scripted. Jaethal attacks an elf (`CommandUnitAttack` then `Kill`) in a cutscene. |
| Octavia / Regongar | Flags `OctaviaStoryEnd`, `RegongarStoryEnd`, `OctaviaRomanceCounterValue`/`RegongarRomanceCounterValue`==100, `OctaviaRegongarQuestOutcome`. `Octavia_TOF` end gate computes `OctaviaTOF_Outcome` (values 0..6, 6 = both killed when neither `OctaviaStoryEnd` nor `RegongarStoryEnd`). `OctaviaRegongarTOS_after_dialog` branches on it and recruits Octavia, Regongar or both. | Scripted (`Kill` actions in the cutscene gate). |
| Amiri | `AmiriTOS_dialog`: recruit (Cue_0007) and `TOF_Cleared_Amiri=1` only if `AmiriQuestComplete` and `Amiri_NilakAlive`. Cue_0008 (quest not complete) and Cue_0009 (Nilak dead) attach `NPC_Untargetable`, set `CompanionDiedInTOF=1` and play `CompanionLeaves`. | Dialog only. |
| Ekun | `EkunTOS_dialog` Answer_0004 sets `TOF_Cleared_Ekun=1`. `Ekun_TOF` movement and kill depend on `EkunQ2_Done` (not unlocked: Ekun and his dog die and `CompanionDiedInTOF=1`; Cue_0014 needs `EkunQ2_Done` in [0,2]). `EkunTrustPlayer` is only in the presets. | Scripted. |
| Twins (Kalikke/Kanerah) | `TwinsTOS_dialog` recruits both and sets `TOF_Cleared_Twins=1`; started by cutscene `Twins_TOF` (teleports to `TwinsStart`). Gate `DLC1_AlignmentChoice_Q2=2` in one answer. | Dialog. |
| Linzi | `LinziTOS_Final_BE` is played by the area trigger (`SummonPoolTrigger HornedHunterAlly` descending). | Dialog only. |
| Anoriel | `Anoriel_HATEOT_dialog` recruits `LastChaptersPregenFighterUnit`, `...RangerUnit`, `...BardUnit`, `...ClericUnit`. Cutscene `AnorielAppears` sets `AnorielInDaHouse=1`. | Dialog. |

- Evil copies and fights: only Valerie (health or death trigger on `ValerieEvilCopy` pool) and Jubilost (faction swap plus `StartCombat`) are real fights in the dumped data. The others are cutscene kills (`Kill` actions with `DisableBattleLog`/`RemoveExp`).
- The Horned Hunter fight: `HornedHunter_HATEOT_Boss_dialog` summons `HornedHunterAllySmall` and `StartCombat`. The area triggers at 20% health play `HornedHunter_Run`.

## 6. Nyrissa finale

- Flow (fact): in `HouseAtTheEdgeOfTime_2ndFloor` the death of unit `Nyrissa_HouseAtTheEdgeOfTime` (entity 430fd54a...) plays `NyrissaFinal` (queued) and sets `NyrissaDefeated=1`. A second trigger, when combat ends and `NyrissaDefeated==1`, sets it to 2 and plays `NyrissaFinal` again. `NyrissaBeforeBattle_HH_HATEOT_dialog` OnSelect sets `NyrissaDefeated=3`, `HornedHunterKilled=1` (plays `KillHim`) or starts the fight (`SwitchToEnemy`, `StartCombat` on Nyrissa) and plays `NyrissaFinal`.
- The cutscene `NyrissaFinal` teleports to `Final_PartyPlace` (immediate), summons `Nyrissa_HouseAtTheEdgeOfTime` into pool `NyrissaFinal`, ends combat and starts `NyrissaFinal_HATEOT_dialog`.
- `NyrissaFinal_HATEOT_dialog` (guid 9de531a9...); the answer text is not available, so I name answers by blueprint:
  - Answer_0006 leads to Cue_0020. OnStop: play `NyrissaGoAway`, set **`PlayerLetGoNyrissa=1`**, play `LanternKingAppears`. OnSelect: `RomanceLock NyrissaRomanceCounter`.
  - Answer_0007 (only while Cue_0022 not seen) leads to Cue_0021. OnStop: play `PlayerKillsNyrissa`, set **`PlayerKilledNyrissa=1`**. OnSelect: `RomanceLock`. No `LanternKingAppears` here.
  - Answer_0005 leads to AnswersList_0024: Answer_0025 leads to Cue_0028, which sets **`NyrissaInAlliance=1`** and plays `LanternKingAppears`. Answer_0026 loops back.
  - Answer_0004 (only with item `Briar`) leads to the briar branch: Cue_0008 (`NyrissaRomanceCounterValue` 80..100 and none of Regongar, Octavia, Tristian or Valerie at 100) takes the briar (`ItemRemove Briar`, exp), plays `NyrissaAbsorbsBriar` and sets `NyrissaAbsorbedBriar=1`. The romance branch (Answers 0033..0043, 0039 `RomanceSetMaximum 90` plus `RomanceIncrease 10`) ends in `LanternKingAppears` (Cue_0041, Cue_0042).
- **`LanternKingRevealed=1`** is set in the StartActions of `LanternKing_HATEOT_dialog` (and also of `NyrissaIfAlive_dialog`, which is reached via `ReplaceActions` when `NyrissaFinal_HATEOT_dialog` is re-triggered; it needs `LanternKingRevealed` to be unlocked). `LanternKingAppears` plays `LanternKing_HATEOT_dialog` with the `HornedHunterFinal` summon (summon is conditional on `HornedHunterKilled`).
- What ends the chapter (fact):
  - In `LanternKing_HATEOT_dialog` FinishActions: if Cue_0011 was seen (reached when Cue_0003 was seen, i.e. `PlayerLetGoNyrissa` is NOT set: Nyrissa killed or allied), play `LanternKingGoAway`. If Cue_0012 was seen (Cue_0004 seen, `PlayerLetGoNyrissa` set), play `Chapter6_Endgame`.
  - Cue_0012 OnStop sets **`Chapter6_Finale=1`**, increments `TricksOfTimeAchevementsFlag` and `ForCountingLeftoverSavedCompanions`. Cue_0015 (neither killed nor let go) increments `FoesNoMoreAchevementsFlag`.
  - `NyrissaIfAlive_dialog` FinishActions: complete objective `04_DealWithNyrissa`, give `05_ReturnToGolarion`. Cue_0044 sets `AcceptedTruEndingAtTheEdge`.
  - The chapter switch is not in the House. `CapitalSquareFW`'s `ActivateTrigger` (m_Once) does `StartDialog c7_before` then `SwitchChapter Chapter=71`. That area's enter point is `CapitalSquareFW_Enter`. How the party reaches it from the House is not in the dump (the only reference is `CapitalSquareFW_Enter_Preset`).
  - Game over (`GameOver` action) only appears in `Epilogues` (dialog), the `*DoomCounter*` objectives and kingdom-destroyed events.
  - Nothing in these blueprints is a hard "ends the game" action. Everything runs through the Epilogue dialog (guess, from `Chapter6_Finale` being read by epilogue book pages).

## 7. First Crown, Suramgamin

- These are NOT in the House or First World. They belong to the Castle of Knives and Suramgamin quests, which `PortalToFW_BE` fails on entry (`TheFirstCrown_HiddenFail`, `Obj_06_Fail`). The House only reads their flags and items.
- Crown items: `TheFirstCrown_shard1`, `_shard2`, `_shard3` (BlueprintItem, collected in `CastleOfKnives`) and `TheFirstCrown` (`BlueprintItemEquipmentHead`, d5f20700...).
  - Area `CastleOfKnives` has an `ItemTrigger` per shard. When all three are held, it plays `FirstCrownAssembled`, which removes the three shards and gives `TheFirstCrown`.
  - `LastCrownPart` (flag 0836275f...) is set by the shard trigger: shard1 gives 2, shard2 gives 3, shard3 gives 1 (the value names the shard that was picked last, guess). Each is set only when the other two are held.
- `ShykaHasTheFirstCrown` is set by `Dialogue_Resolution` Cue_0027 (quest_TheFirstCrown). `Shyka_HATEOT_dialog` (answer shown if `ShykaHasTheFirstCrown`, or `ItemsEnough TheFirstCrown`) uses it, plus `MetShykaBefore`. `ShykaAchevementsFlag` is incremented.
- `GotCrownByBluff`: `Dialogue_KnurlyAgents` Cue_0018 sets it. `KnurlyWitch_HATEOT` Cue_0014 reads it.
- Suramgamin: quest `Quest_SecretsOfSuramgamin` with trial objectives `Obj_01_TrialPhoenix` (Kamala), `Obj_02_TrialUnicorn` (Visaka), `Obj_03_TrialWolf` (Puja), `Obj_04_TrialLion` (Vidya), `Obj_05_Verdict`, `Obj_06_Fail`.
  - `SuramgaminTestsPassed` is incremented only in `Dialogue_FinalVerdict`: one `IncrementFlagValue` per passed test (`PhoenixTrailCompleted`, `UnicornTestCompleted`, `WolfTestCompleted`, `LionTestCompleted` and `ChameleonTestCompleted` from `ChameleonPoints`). Cue_0023 checks `==5`, which gives the reward (necklace `SecretsOfSuramgaminNecklaceItem`, `HelmetOfTheDuskItem`).
  - Trial areas: `CastleOfKnives`, `TempleOfTheElk` (Visaka, flags `TrialFinished`, `TrialCreatureDamaged` from buff `TrialDamageTrigger`), `TalonPeak` (Puja).
  - **The "no rest" trial: not found.** I found no rest trigger, `FakePartyRest` or `RestTrigger` tied to these trials (the area `RestTrigger`s in the dump belong to `SilverstepGrotto_FirstWorld` and `NomenTribe`). Visaka's test checks `TrialCreatureDamaged` not set. Puja's wolf test uses `PujaWolfSprintBuff`. Vidya's lion test counts `VidyaLionTest` (reaches 3 to succeed; `IncrementFlagValue VidyaLionTest` appears 9 times).
  - **Random questions:** `Dialogue_Vidya` has 3 `CueSelection Strategy="Random"` selections (Cue_0016, 17, 18; 9 cues each) and `Dialogue_Kamala_Final` / `Dialogue_ShykaGivesQuest` reach the shared random hub `CueSequence_0165` (Cue_0137, 6 cues). That matches `standins/random-cue-dialogs.md`.

## 8. Random components (anything that would differ per copy)

- In the 25 random cue selections in all dialogs, none is in a HATEOT dialog. Only `Dialogue_Vidya`, `Dialogue_Kamala_Final`, `Dialogue_ShykaGivesQuest` (hub 0165) and `NyrissaGhost_SLOH_Dialog` are near this story; none is in the House.
- `RandomAction`:
  - `Transition_E1` (cutscene): Phase 3 becomes 1 or 2 with equal weight. Silverstep Grotto First World only.
  - `TwinsCompanion_dialog`: 3 `RandomAction` barks (Kanerah). Cosmetic.
- Dice: `Pludock_HATEOT_dialog` has one skill check (`CheckDiplomacy` DC 40). In Dialogue_Kamala_Trial there are several checks: Diplomacy 30 and 32, Bluff 30 and 27, Intimidate 20, `SaveWill` 30, Lore (Religion) 25 in `Dialogue_Kamala_StartQuest`. A check rolls on the host (guess: the game rolls where the dialog runs), so two copies would only diverge if each rolled locally.
- `RandomEncounterSettings` on all three House areas (tags Fey, Undead, MagicalBeast). They apply to camping or overland, not to the dungeon scripts.
- Everything else in the House scripts (mirror order, Phase flip, keys, companion fates) is deterministic given the flags in section 0. The only unknown-not-found items are listed below.

## Not found

- The ScriptZone to cutscene/transition wiring for the fog walls and for the witch/Wriggling Man ambush (scene data).
- The setters of `FirstTimeEnter`, `KeyToRooms` and `GotAllKeys`, and the value-1 setter of `CellarVisited`.
- Any "lantern equipped" condition type. The game uses the `FakeLantern` flag set by the `FirstWorldLantern_Buff`.
- The activatable ability `FirstWorldLantern_Ability`, the Wriggling Man's key drop, unit blueprints and loot owned by units.
- The "no rest" Suramgamin trial, and any rest-triggered flag in these areas.
- The route from the House end to `CapitalSquareFW`.
