# Scene scan: what designers placed in the levels, ranked as co-op risks (2026-12-08)

A sweep of the `scene-tour` dump (`docs/scenedump.md`): every component the default filter keeps in each area's loaded
scenes, one JSON line each, for **Pathfinder: Kingmaker 2.1.7b**. The aim is the same as the blueprint scans
(`docs/risks/game-data-scan.md`, `blueprint-scan-state.md`): find level content that each copy can run on its own
and end differently on the host and on a joined copy, and say what the mod already does about it.

**Analysis only. Nothing here has run in co-op, and no mod behaviour was changed.** The dump is **one copy, one save, the
scene as loaded once** (the tour loads each area through its first enter point, waits 4 s, and dumps). Values a script
changed before the dump show changed. Scenes that load only under a condition (`AdditionalDynamicEntry`, blueprint scan
S1) are in it only when the condition held in that save. Tags: **[data]** counted in the dump with short Python walks
(scratch scripts, not committed), **[code]** read in `src/`, **[guess]** inferred, not read or run.

## 1. What was read [data]

- `scene-tour.jsonl`: 151,893 component lines from **369 areas** (`ok` in `scene-tour.tour.tsv`, last line per area).
  91,499 of the lines are `ApplyPrefabAtRuntime`; the other 60,394 are 103 component kinds. The largest area is 2,979
  lines (`LostlarnKeep_Level2`), well under the tour's cap of 20,000, so no area was cut short.
- **34 areas failed** and were not read. 26 never finished loading and 2 hung the host's load (`Area 52`, `Area512`).
  6 have no enter point. Real game areas among them: `TheWoundwyrmsLair`, `VarnholdVanished`, `VarnholdBefore` (no enter
  point), `DwarvenDungeonCampaign_1` to `_5`, `DwarvenIllusionWalls`, `ArmagsTomb_Level1`, `OTP_FirstFloor`,
  `OTP_SecondFloor`, `RE_NewPlainsRiver`, `RoadAndRiver`, `TrollLair_ExteriorPeacefull`, `GenericSquare_Village`,
  `CampingCutscene`, `Octavia_Valerie_Barbarian`, `AreaMassCombat`, `AreaAvoidance`, `CyclopWallFXScene`. The rest are
  developer, trailer and marketing maps (`Capital_Trailer`, `Marketing_*`, six `Trailer_*`, `Performance_map`,
  `TempGlobalMapsEvents`).
- The largest kinds: `UnitEntityView` 8,389, `UnitSpawner` 8,129, `MapObjectView` 5,800, `LootComponent` 2,237,
  `PerceptionCheckComponent` 1,114, `SpawnerInteractionActions` 1,088, `ScriptZone` 985 (+ 1,190 shape parts),
  `FactHolder` 941, `CutscenePlayerView` 761, `InteractionSkillCheck` 570, `TrapObjectView` 385, `SpawnerInteractionBark`
  341, `SpawnerInteractionDialog` 263, `AreaEffectView` 262. The first summary is made by `tools/scene-scan/scan.py <scene-tour.jsonl> <blueprint-names.tsv>`.
- **Direct and Approach uses are now known** (the open question of game-data-scan row 3): of 4,352 interaction
  components with a `Type`, 4,033 are `Approach` (walk up, a relayed order). Only **319 are `Direct`**: 271 skill-check
  objects (they roll, so they already go to the host), 24 `StandardButton` (`Puzzle04` 5, `SadisticMage_Exterior` 5,
  `ArmagsTomb` 2, ...), 19 `ShowBark`, 4 `RestInteraction`, 1 `ShowDialog`. Every door (553) and loot container (2,237)
  is Approach.
- Unity events with persistent calls: only **94 calls of 7 kinds** in the whole dump, all to hand-written scripts (row 13).

## 2. The ranked list

Risk is how likely the copies end up different, times how bad that is, times how much content uses it.

| # | Mechanism | Uses [data] | Handled today [code] | Risk | Suggested scenario |
|---|---|---|---|---|---|
| 1 | **Loot containers whose own action lists run when an item is taken or the window closes** (`LootComponent.m_ItemTakenTrigger`, `m_OnClosedTrigger`). | 10 taken, 10 closed, in 7 areas. `FinalDungeon2` `Loot/Cup2_loot`, `Loot/Loot_1_2lvl` and `FinalDungeon3` `Loot/Loot_5_3lvl`: `Spawn` + `StartCombat` + cutscene. `OldSycamoreDungeon_SecondLevel` `Loot/Loot_1`: `SummonPoolUnits` + `SwitchToEnemy`. `LostlarnKeep_Level1` `Mechanic/Loot/Superloot/secret_chamber`: `StartCombat`, `SwitchToEnemy`, `ScriptZoneDeactivate`. `LostlarnKeep_Level2` `Containers/Other/MagicGemObject`: `GainExp`, `PlayCutscene`, `HideMapObject`. `IrovettiPalace` `Containers/SpecialObjects/PuzzleRoomSpecialChest1`-`3` on close: `ItemRemoveFromLoot`, `IncrementFlagValue`, `HideMapObject`. `BigNarlmarches` `Backpack_TaldarMemento_Food2` on close: `StartCombat`. | The loot window opens on the joined copy (`Loot`, `Clickhost` "loot container: opened here"). Only the container's `IInteractionHandler` triggers are held back there and run on the host. Takes go to the host (`loot.take`). Neither `ItemTakenTrigger` nor `OnClosedTrigger` is named anywhere in `src/`. | **High** (few objects, but a spawn or a fight starts on one copy only [guess]: the lists fire on the copy whose window it is; whether the host's `TakeLoot` fires them is not read) | `loot-trigger-p2` |
| 2 | **Map-object skill checks that teleport or hurt the party, many of them repeatable.** | 570 `InteractionSkillCheck` in the dump. 156 name a real skill; 414 are `Unknown` (trigger objects). 439 `OnlyCheckOnce`, 42 `TriggerActionsEveryClick`. 62 use the built-in `m_TeleportOnSuccess`/`OnFail`, in 19 areas: `OldSycamoreOutdoor` 10, `AbandonedKeepOutdoor` 6 (`MapObjects/JumpRight`, Mobility DC 20), `BigNarlmarches` 6 (`Other/SkillcheckBridge1..3`), `CastleOfKnives` 6 (`Mechanics/Transitions/ToTowerA`, Athletics DC 30, a fail goes to `TowerSecret_A_fail`), `BigOutdoorArea` 4, `CandlemereTower`, `SilverstepLake_Outdoor`, `TaldorTower` 4 each. The action lists hold 47 `TeleportParty`, 37 `DamageParty` and 10 `DealDamage`. 44 repeatable real checks have such an effect. | A joined copy never rolls them: `GameBridge.Local` sends the use to the host, and `local.objects` carries "used up". The host's postfix (`hostlists`) names the list's action types. `TeleportParty` is in `Hostlist.SaveTypes`, so **every host run of such a list makes each joined copy ask for the host's save** at the next quiet moment. The built-in teleport is `Game.Teleport`, which `parts.enter` follows. Damage comes back through HP corrections. | **Medium-High**: a failed climb (by anyone) reloads the save on every joined copy, and a teleport moves the whole party, including the other player's characters. | `climb-fail-p2` |
| 3 | **Scene `RandomAction`**: a weighted pick on each copy. | 864 in 50 areas, but only **54 distinct element names** (prefab action lists are shared). 671 `ShowBark` + 107 `ShowBarkShared` in click actions (cosmetic). 63 `AttachBuff` in `UnitSpawner.SpawnActions` in `LostlarnKeep_Level1`/`_2`: illusion shapes `RichMan1..6_IllusionShape*`, `RichWoman1..6_IllusionShape*` and `LostlarnKeep_IllusionInitiative`. 31 of those spawners are not spawned at scene init (`Spawners/ThirdPart/FakeMaegarGroup_ActualCR13_/...`), and 20 spawners share one name. 23 random party buffs on dungeon altars (`CaveDungeonCampaign_6` `Shrines/dungeon_altar_taldor_religion`, 22 Beneath the Stolen Lands campaign levels). | `scriptroll` hooks `RandomAction.RunAction`: the host's pick goes by element name plus a run count (`Scriptroll.cs`: "two elements with one name share one count, which still pairs as long as both copies run them in the same order"). `triggerhold` holds area-load scripts until the picks arrive. Altar lists are skill-check lists, so they run on the host only (row 2). | **Medium** for the Lostlarn waves: a wave spawned in a different order on the joined copy gets other picks, so units look different and may carry a different buff [guess]. Barks are Low, but a bark run on one copy only shifts that name's count [guess]. | `lostlarn-illusion` |
| 4 | **Guards that act when they detect the party** (`UnitGuardSettings.OnDetect`). | 14 guards in 4 areas. `RushlightFestivalCamp` `IROVETTI_TENT/Mobs/IrovettiTent_Guard (1)`..`(10)` and the gate guards: `StartDialog` 11. `AxiomiteLair` `Mobs/AxiomiteLairBoss`, `LostlarnKeep_Level1` `.../SecretGolem/Lostlarn_SecretGolemIron`, `ShrineOfLamashtuFW` `Spawners/ShrineOfLamashtuFW_Tsanna`: `StartCombat`, plus `SummonPoolUnits` at Tsanna. | Not named in `src/`. A conversation that wants to start on a joined copy is refused there and waits for the host's (`GameBridge.OnDialogStart`). `stealthhost` decides who is hidden. A `StartCombat` or pool action run on detection is the copy's own [guess]. | **Medium** (the tent's sneaking mission) | `guard-detect` |
| 5 | **Spawn actions and ambush spawners.** | 5,378 spawners spawn at scene init, in 259 areas; 1,558 have non-empty `SpawnActions`. For spawners that are **not** spawned at scene init: `StartCombat` 124 (`RE_HillsCamp` 24, `RE_HillsRoad` 13, `RE_NewHillsRoad` 13), `SwitchFaction` 64 (`CityGatesHub`, `VarnholdFW`, `Dreamscape`, `CastleOfKnives`), `RandomAction` 31 (row 3), `StartDialog` 1 (`WhiteRoseAbbey` `Spawners/Evindra`). At scene init: `Kill` 46 (`VordakaiTombLevel2` 22, `DunswardOutdoor` 12), `SwitchFaction` 47, `HideUnit` 26, `PlayCutscene` 623 (idle animations). 426 `m_Ambush` spawners in 54 areas (`LostlarnKeep_Level2` 69, `CastleOfKnives` 40, `IrovettiPalace` 36); 322 of them spawn at scene init. | Scene-init spawns happen at the first load. On travel a joined copy loads the host's arrival save (`travelsave`, NOTES 2026-11-30), so it gets the host's units and the results of their actions [code + guess on the timing]. For later spawns, `scriptunits` pairs the units by the host's ids, and the joined copy's spawner still runs `ActionsOnSpawn` (`GameBridge.Scriptunits.cs`). Ambush hiding is the host's (`stealthhost`). | **Medium** (fight or faction on one copy for a moment; random-encounter maps) | extend `ambush-wave` with a real `RE_HillsCamp` load |
| 6 | **Unit interactions that fire on approach** (`TriggerOnApproach`, run by `UnitsProximityController` on each copy). | 276 `SpawnerInteractionActions`: `PlayCutscene` 270 (`CapitalSquare` 67, `PitaxTown` 28, village squares). 28 `SpawnerInteractionDialog`: pre-fight and story conversations such as `HouseAtTheEdgeOfTime` `Spawners&Others/TOF_Objects/*` (11, with `CueSeen` conditions), `IrovettiPalaceFW` `.../IrovettiFinal`, `VordakaiTombLevel2` `Spawners/MegarVarn_*`, `NaturesWrath` `Spawners/Druids/DruidBoss`, `TechnicLeagueEncampment` `Spawners/O&R/Octavia`. | Conversations start on the host only (above). Cutscenes follow the host's steps (`scenesteps`). Proximity itself is not named in `src/` (only a comment in `Clickhost.cs`). Dialog history (`CueSeen`) is the save's, per copy (blueprint scan S5). | **Medium-Low** | `approach-dialog` (HATEOT save) |
| 7 | **Unit click actions** (`SpawnerInteractionActions` 1,088, `SpawnerInteractionDialog` 263, `SpawnerInteractionBark` 341; 812 click-only). | Not cosmetic: `UnlockFlag` 56 (`LostlarnKeep_Level2` 48), `StartTrade` + `ItemRestoreVendorValue` 17 each (9 village traders, `Spawners/Trader/*`), `ItemAddVendorTable` 10 (`CapitalSquare` `ScrollTrader_TN`), `ItemGive` 7 (`CapitalSquare` `BardsFromPitax/BardFromPitax1`-`3`), `StartCombat` 6 (`Dreamscape` `Mechanics/Scene05/1_Angel_Clone`...), `SwitchToEnemy` 7, `IncrementFlagValue` 2, `StopCutscene` 2. | `UnitInteractWithUnit` is relayed (`CommandKind.InteractUnit`); orders are replayed on the other copies (NOTES 2026-11-27), so the list runs on each copy [guess for this order kind]. Then flags and quests are corrected, rewards are measured (`rewardhost`), vendor stock is the host's (`vendor`), and conversations go through the host. | **Medium-Low** (a vendor table added twice, or a fight started on one copy [guess]) | `unit-click-p2` |
| 8 | **Script zones**, mainly those not limited to players. | 985 zones: 705 once-only; **94 not players-only** (77 repeating, 17 once). Once and not players-only: `SadisticMage_Exterior` 15 trap poly zones (`Lvl05_FireballSpellTrapPolyZone`, `SummonMonsterTrapZone`), `ManticoreLair2` `ScriptZones/ManticoreAppears`, `OldSycamoreOutdoor` `.../ConversationKoboldMiteKings`. Repeating: `C31_ShieldKeep_Outdoor` `ScriptZones/CutsceneGolemStopZone1`-`4`, `CityGatesHub` `ScriptZones/ParadeStart`, `BloodFurrows` `ScriptZones/buletteatack_zone`. One Unity event: `BigOutdoorArea` `Mechanics/Triggers/TrollhoundVsWolves` `OnUnitEntered` calls `TrollhoundVsWolves.StartFight`. | `zonehost`: only the host decides enters and exits. A joined copy runs the host's events through the game's own `AddUnit`/`RemoveUnit` (so `OnUnitEntered` and once-only switch-off run too) and fixes `m_Inside` drift. | **Low-Medium**: an NPC's enter needs that unit paired on the joined copy (a cutscene walker, a spawned monster) [guess] | `zone-fight` exists; add an NPC zone (`C31_ShieldKeep_Outdoor` golem) |
| 9 | **`TimeSkip` in skill-check failure lists.** | 2, of 240 minutes each: `StagLordFort` `InteractiveObjects/BoxesAndBarreslToClear` (Athletics DC 18, once) and `WhiteRoseAbbey` `InteractiveObjects/nerissa_house_water_clock` (Strength DC 20, `TriggerActionsEveryClick`: on every failure). | The list runs on the host only (row 2), so a joined copy is **4 hours behind**. `clockjump` fills only gaps from a minute to an hour; above that `story.hours` differs, and `RepairHours` (capped) or the host's save puts it right (`Clockjump.cs`). | **Low-Medium** | `timeskip-object` |
| 10 | **`ShowPartySelection` placed in a scene.** | 1 object: `DungeonStartHub_Roguelike` `GroupManager` (an `Approach` skill-check object with skill `Unknown`; the action is in both lists). It is not among the three blueprint uses `Partysel.cs` lists. | `partysel` hooks the action itself, so it opens on the host only and the joined copy takes the host's party. An Approach click by player 2 runs on the host's arrival, so the screen opens **on the host's machine** [guess]. | **Low-Medium** (DLC roguelike hub) | `party-selection-gate` in the hub |
| 11 | **Perception checks** (`PerceptionCheckComponent`: DC and radius only). | 1,114 in 144 areas (`AbandonedKeep_Interior` 40, `VordakaiTombLevel1` 40, `ArmagsTomb_Level2` 28). They sit on loot (368), traps (307), skill-check objects (157), doors (38), buttons (15, including `TrollLair_FirstLevel` `MapObjects/SecretDoorButton`) and area transitions (2). DC 999: 56 (revealed only by a script); DC 1: 164. | `RollPerception` is hooked: a joined copy rolls none of its own, and the host's game rolls for every party member at the host's positions. "revealed" comes in `local.objects` twice a second (`GameBridge.Local`). The `PerceptionCheckComponent` type itself is used only by the bot (`BotChecks`). | **Low** (a reveal shows about half a second later on player 2's screen; player 2's character is judged where the host sees it) | `perception-trigger` exists |
| 12 | **`FactHolder` facts made per copy** (`OnEnable`: a new `Fact` is activated). | 941: 414 `BlueprintTrap` (on traps), 425 `BlueprintScriptZone`, 99 `BlueprintLogicConnector`. Examples of the last: `CapitalSquare` `KanerahRomanceInitialEventStartDialog`, `C31_ShieldKeep_Outdoor` `HarrimQ2_StartFight`, `StagLordFort` `GateBanditsAttack`, `GoblinKingFort` `FreePrisoner02`-`06`, `OctQ3_DellaFiorniMansion` `OctQ3_FireDamage`. | Traps fire on the host only, and a joined copy plays their effects (`GameBridge.Traps`). Zone facts follow `zonehost`. Health and item triggers of facts are host-run (`healthtrig`, `itemtrig`). The logic connectors' other components are not read. | **Low-Medium** | none new; read the 99 connectors' components in the blueprint dump first |
| 13 | **Hand-written scripts that are placed** (`docs/risks/scene-scripts-il.md`). | `ImpactsOnSpawn` 87 in 10 areas, through `UnitSpawner.OnSpawned`: `RemoveAggro` 77, `ApplyBuff` 7, `AddDamageTrigger` 1. **`MoveToPlayer` is wired nowhere.** 76 of the spawners spawn at scene init; the 11 that do not are in `TrollLair_SecondLevel` (10 of 32), `LizardfolksVillage` (2 of 9) and `CapitalSquareOwlbearAttack` (2 of 3). `TVSW_SetFactions` 8 and `TrollhoundVsWolves` 1 (`BigOutdoorArea`). `NobleFromRiverKingdomEvents` 1 and `SpawnCommon` 1 (`NobleFromRiverKingdoms`): their 5 `OnSpawned` calls have no target and no method. `GiveUnlockOnDeviceState` 2 (`TrollLair_FirstLevel` `MapObjects/Moon/Moon`, `MapObjects/Sun/Sun`, a device callback). `SecretDoorButton` 1. `CapitalCompanionSpawnPlace` 85 in 11 areas (data only). `LanternKingExpressionsRandom` 3 (cosmetic, on effect clones). `DoorInteractionViewTrigger` 8 in 5 areas (`JamandisMansion` `Doors/Palace_Wall_01_Door_12` opens a conversation). | No name in `src/` besides `Scenedump.cs`. Scene-init spawns come with the host's save (row 5). Later spawns run `OnSpawned` on each copy, which is deterministic. Device, button and door uses go to the host (`clickhost`, `local.objects`). | **Low** (the IL's High items are not placed: section 3) | none |
| 14 | **Cutscenes placed in scenes** (`CutscenePlayerView`). | 761 in 90 areas, 147 cutscenes, almost all idle loops (`GenericTalkingAnimationSolo` 231, `GenericGuardStanding` 195, `ZombiesSitting` 32). | `scenesteps` (the host's steps and random waits). | **Low** | none |
| 15 | **Area effects in the loaded state** (`AreaEffectView`). | 262 in 62 areas, 27 blueprints. Monster auras and swarms from the save: `WildLink_ScoutAreaEffect` 57, `DoombringingAura` 39, `TreantAura` 30, `SpiderSwarmDamageArea` 15. | `areafollow`, `areahost`, `savebuffhost` (blueprint scan S7). | **Low** | none |

### Notes on the top rows

- Row 1 is new: no earlier scan could see these lists, because they are fields of a scene component, not of a blueprint.
  `OldSycamoreDungeon_SecondLevel` is early in chapter 1, so a test save exists or is cheap to make.
- Row 2 has two paths that both act on a joined copy: the built-in teleport (`parts.enter`) and the list's
  `TeleportParty` (a save request). When both are in one object (`AbandonedKeepOutdoor` `MapObjects/JumpRight`:
  teleport on success, `TeleportParty` + `DamageParty` on failure), each failure costs player 2 a save load.
  `OnlyCheckOnce` false on 131 objects means that cost repeats every attempt [code, `Hostlist.cs`].
- Row 3: `Scriptroll` counts per name on each copy. Click barks are replayed on both copies, so their counts move
  together. What would separate the counts is a run on one copy only: an approach bark, or a Lostlarn wave whose units
  spawn in another order [guess].

## 3. Not found in any loaded scene [data]

Searched by class name in all 151,893 lines. None of these MonoBehaviours from `scene-scripts-il.md` is placed in a
scene that loaded, although the areas they were guessed for did load (`SadisticMage_Exterior`, `SadisticMage_Basement`,
`RiverFord`, `LoserAmbush`, `AttackedTrader`, `TrollLair_FirstLevel`, `Capital`, `CapitalSquare`):

- **High in the IL doc:** `SadistMageZones`, `SadisticMage.Fake_Trap` (and `Fake_Trap01`), `BanditAmbush`, `Backdoor`.
- **Medium:** `WagonScriptZone`, `WaveSpawnLogic`, `FreeformDataOnSummonPool`, `AmbushQuest`, `Trigger_LoserAmbush`,
  `TrollLairLevel1HragulkaScriptZone`, `UnlockableFlagTrigger`.
- **Low:** `CapitalDisappear_ScriptZone`, `AggroButton`, `WolfTrigger`, `WolfTriggerGreet`, `Entrance`,
  `TestPlayerEmpowerTrigger`, `HragulkaDialogLogic`, `TempEntityGroups`.
- **Not scene objects, so not expected here:** `CapitalCompanionLogic` (an area blueprint component), `CapitalExit` (a
  game action), and the buff and rule components `FakeTraderAcidFlask`, `Fake_SecondTroll`, `Fake_TrollDeath`,
  `LifeGuard`, `Fake_TraderImmortality`, `NPC_HealthGuard`, `BuffOnEntityCreated`. Those need the blueprint dump (buffs).
- `SpawnCommon` and `NobleFromRiverKingdomEvents` **are** placed (row 13), but nothing wired calls `Spawn()`.

**Caveats.** "Not found" holds only for what loaded:

- scenes that load under a condition (`AdditionalDynamicEntry`), where the condition did not hold in the tour's save;
- the 34 failed areas (section 1), among them the `DwarvenDungeonCampaign` levels, `TheWoundwyrmsLair`, the two Varnhold
  states and `TrollLair_ExteriorPeacefull`;
- Beneath the Stolen Lands levels built from a seed (the tour leaves them out unless `dungeons` is given);
- objects made later from a prefab (a cutscene's or a script's spawn).

The likeliest reading is that these scripts are left over from development [guess]. A tour with a later save (Capital
built, chapter 3 and later) would settle the conditional scenes.

## 4. Suggested scenarios (prose; no files written)

In the style of `tests/scenarios/*.txt`: `H` is the host, `C` a joined copy, and `expect-same` compares one word. Each
needs the save named. Bot words that do not exist yet are marked *new*.

1. **`loot-trigger-p2` (row 1).** Save in `OldSycamoreDungeon_SecondLevel`, with player 2's character next to
   `Loot/Loot_1`. `H ambush-state mark`, `C ambush-state mark`, `H pool-state`, `C pool-state`. Player 2's character
   opens the container and takes everything (`C loot-chest`, then `take-all`). Wait 5. `H ambush-state`, `C ambush-state`,
   `expect-same units`, `expect-same newnames`; `H combat-print`, `C combat-print`; `C spawn-check` (no one-sided unit).
   Expect: the summoned pool turns hostile on both copies under the host's ids, and the fight starts on both. Repeat
   with `IrovettiPalace` `PuzzleRoomSpecialChest1`: close the window, then `flags-print` on both, and compare the flag
   the close action increments.
2. **`climb-fail-p2` (row 2).** Save in `AbandonedKeepOutdoor` near `MapObjects/JumpRight` (or `OldSycamoreOutdoor`).
   Lower player 2's character's Mobility (a debuff with `buff-add`) so it fails. `C walkup JumpRight` (*new*: use a named
   map object), wait 10, then `H hostlists` and `C hostlists` (save requests), `C travel-stats`, `H where`, `C where`.
   Expect at most one save load on the joined copy, the same area part on both (`areapart`), the party at the
   failure point on both, and the same HP after `wait 5`. Then a success: both copies at the success enter point
   without a save load.
3. **`lostlarn-illusion` (row 3).** Save in `LostlarnKeep_Level2` before the `ThirdPart` `FakeMaegarGroup` wave. Run
   the wave's trigger (walk in, or `set-flag` its flag), then `H script-rolls`, `C script-rolls`, and for each new unit
   `H buff-list <id>` and `C buff-list <id>`: the same `*_IllusionShape*` buff by host id. Expect `script-rolls` on
   the joined copy to show host picks used, and none rolled locally or late.
4. **`guard-detect` (row 4).** Save in `RushlightFestivalCamp` outside the Irovetti tent. Player 2's character goes in
   sneaking (`toggle` stealth) toward `IrovettiTent_Guard (1)`. When it is detected: `H dialog-state`, `C dialog-state`,
   `expect-same dialog`; a single conversation, started on the host. Second part, `AxiomiteLair`: walk into
   `AxiomiteLairBoss`'s range, then `H combat-print`, `C combat-print`, `expect-same combat`. Expect no fight on one copy only.
5. **`timeskip-object` (row 9).** Save in `WhiteRoseAbbey` near `InteractiveObjects/nerissa_house_water_clock`.
   Player 2's character uses it until a failure. `H calendar-print`, `C calendar-print` at once and again after 30 s;
   `C clock-offset`. Expect the joined copy 4 h behind at first, then put right by `RepairHours` or the host's save.
   The finding is which of the two happens, and what a meal buff shows in between.

Rows 5 to 8 have partial bot cover already (`ambush-wave`, `zone-fight`, `perception-trigger`, `party-selection-gate`
in the blueprint scan). Their next step is a real area load named in the table instead of the bot's stand-ins.
