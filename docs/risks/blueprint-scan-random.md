# Blueprint scan: dice and random picks (2026-12-08)

Scan of the blueprint dumps the PC made (`areas`, `flags`, `curse`, `dlc-named`; project files folder) for anything that
rolls or picks at random, checked against what the mod already puts under the host (`docs/generated/features.md`,
`docs/research/rng.md`, `src/`). **Analysis only. Nothing here ran in the game and no mod code changed.** Tags as in
`docs/game/README.md`: **[data]** counted in the dumps, **[code]** read in `src/` (a grep, so "not found" means no
mention, not proven unhandled), **[IL]** from `docs/research/rng.md` (already read in the game's code), **[guess]**.

## What was scanned, and how far it reaches

The dumps hold 2,618 area blueprints (areas, enter points, presets, area effects, dungeon areas), 2,108 flags, 476
curse-related blueprints (traps, buffs, abilities, items, quests) and 64 DLC ones: about 540 distinct node types. They
are a **sample, not the library**. Every `RandomAction` in them (33) is a tenth of the 383 the earlier count found, because
scene-level scripts are not in the dumps. Counts below are "in the dumps"; scale with care. Method: every JSON node was
walked, nodes of random-looking types and fields (name matches `rand|roll|dice|chance|weight|miss|crit|seed`) were
listed with their blueprint, and each family was looked up in `src/` and the switch list. Two Haiku helpers did the grep
side (the two coverage tables); their rows were spot-checked here for ModifyD20, CueSelection and camping tasks.

Random-looking node types found **[data]**: `RandomAction` 33, `ContextActionRandomize` 10, `ContextActionOnRandomAreaTarget`
5, `ContextActionSkillCheck` 1, `ModifyD20` 8 (all Lantern King curse), `AbilityEffectMiss` 4, `RollPartySkillCheck` 5,
`RollSkillCheck` 1, `CueSelection` 10 (all strategy `First`), `RandomConsideration` 2 (AI), `CommandDelay` 9 (all
`Random: false`), `RandomEncounterSettings` 517 and `CampingSettings` 517 (one per area), `AddLoot` 7, `LootEntry` 8,
traps 203 (`BlueprintTrap`, dungeon DLC), dungeon root weights and chances (one root), 16 kingdom projects with `SkipRoll`.
No `CueSelection` with a random strategy and no `CommandDelay` with `Random: true` is in the sample.

## Ranked new risks

"Covered" values follow the handoff format: Covered, Partial, Gap (nothing found by grep). Risk is likelihood in normal
play times how hard it is to notice.

| # | Mechanic [data] | Handled today [code] | Covered | Risk | Suggested scenario |
|---|---|---|---|---|---|
| 1 | **Lantern King curse rewrites d20s with a chance.** `ModifyD20` on `LanternKingCursePartyEffectBuffStack1..4` (`Roll` 1, chance 10/20/30/40 %) and `LanternKingCurseEnemiesEffectBuffStack1..4` (`Roll` 20, same chances), `Rule` = attack, skill, save, initiative, maneuver, spell resistance. Each d20 draws a separate percentage check. | `src/` never names `ModifyD20`, `Reroll`, `RuleRollD20.Override` or `m_PreRolledResult`. `attackhost` replays the host's dice per attack; whether the buff's chance draw runs before or after that replay, and with whose random number, is not known. Damage and HP stay the host's. | **Gap**, fix written 2026-12-08 (switch `d20chance`, never run in the game) | **Medium** (chapter 7 final fight: every roll of every unit, 4 stacks) | `lantern-curse-rolls`: give a party member and an enemy `...PartyEffectBuffStack4` / `...EnemiesEffectBuffStack4` on both copies, run 30 attacks and 10 saves (bot), compare natural-1 and natural-20 counts and hit/miss per attack in the combat log (`clog`). Fix idea: host sends the chance outcome with the attack's dice, or the joined copy skips the component's chance draw while `attackhost` is on. |
| 2 | **`RandomAction` inside area-effect rounds.** `WildGazeAreaEffect` (2 branches). The host sends each pick keyed by element name plus a count of runs on each copy (`src/Scriptroll.cs`). An area effect's round runs on each copy on its own clock. | If one copy runs the round one more or fewer times, every later pick for that element is paired with the wrong run, and nothing says so (the key is the same, only the count drifted). The same holds for any scene script one copy runs and the other does not (zones, row 1 of the game data scan). Also `Varnhold` and `VarnholdBefore` share two element names (the dump lists 2+2 blocks with identical ids), so their counts mix. | **Partial** (`scriptrolls`, never run) | **Medium-low** | `gaze-random-pick`: a Wild Gaze caster next to a party member with a unit walking in and out of the area on one copy only; read the log lines "host decision script ...#n" on both copies; assert the same branch each round and that the occurrence numbers stay equal. Cheap check first: log a warning when a "script" decision arrives for an occurrence the joined copy has already passed. |
| 3 | **Random-encounter area scripts roll their composition.** 18 of the 33 `RandomAction`s are in `RE_*` areas (forest, trader and bandit encounters): 2 to 3 branches that `Spawn`, `Summon` or `SwitchToEnemy`; `RE_TraderForest/Hills/Plains` also pick one of 3 `AttachBuff` on `PlayerCharacter` (a random boon or curse on the party). | `encounterfollow` sends what the host's game rolled so the joined copy enters the same encounter; `scriptrolls` pairs the picks, `scriptunits` gives the spawned units the host's ids. All three are default-on and none has run in the game. | **Covered** (never run) | **Medium** (random encounters are frequent) | `re-trader-pick`: bot starts the three trader encounters from the world map ten times each with the joined copy following; assert the spawned units, their sides and the party buffs match after each. Reuse `script-roll` and `encounter-follow` if they already do part of this. |
| 4 | **Camping tasks roll skills.** 517 areas carry `CampingSettings` (`HuntingDC` and `BuildingDC`: 228 areas 15/10, 22 areas 25/20, 12 areas 26/21, 11 areas 21/16; 80 do not allow camping). The hunt, build and cook results of a camp are skill rolls. | No hit for `HuntingDC` or `BuildingDC` in `src/`. Camp is host-only and the joined copy takes the host's save afterwards (`campnote`, `rested`), so the numbers should arrive with the save. [guess] | **Gap** (by grep) | **Low-medium** | `camp-hunt-roll`: host camps with a hunter and a cook assigned, player 2's own character is the cook; assert the food, items and fatigue of the party match on both copies after the camp and that no second roll appears in player 2's log. |
| 5 | **Rules with a roll and no hook of their own.** Single-target spell resistance (`RuleSpellResistanceCheck`), `RuleDispelMagic`, real-time initiative and tie-break, arcane spell failure, displacement, stabilization at negative HP, disease saves, vorpal and percent-chance weapon procs (`AddInitiatorAttackWithWeaponTrigger`: 3 in the dumps, 260 in the library). | Their consequences are mostly the host's (damage and death: `OutcomePrefix`; buffs: the host's correction). A buff or spell removed or kept by a dispel or an SR roll shows on a joined copy only after the next correction. | **Partial** | **Medium-low** (visible as a flicker, then repaired) | `dispel-sr-roll`: host casts dispel magic and a single-target spell at an SR creature; assert buffs and spell result on both copies within 3 s. `stabilize-roll`: a party member at negative HP for 10 rounds; assert dead/stable on both. |
| 6 | **Random area-effect picks that do more than buffs.** `ContextActionRandomize` in 7 gaze and storm areas (`AzataGhaelGaze`, `BalefulGaze`, `MedusaPetrifyingGaze`, `ScarecrowGaze`, `ThanadaemonFearGaze`, `PlagueStormCall`, `RiftOfRuin`), `ContextActionOnRandomAreaTarget` in 5 (`StormCall`, `PlagueStormCall`, `PoisonStormCall`, `CorruptionEnrage`, `EnchantmentDominate`), `ContextActionSkillCheck` in `TsunamiArea`, `ContextActionKnockdownTarget` in `RiftOfRuin` and `CaveFangsStalagmites`. | `savebuffhost` leaves buff changes inside such a pick to the host; damage is the host's. Fx, floating text and a nested `ContextActionCastSpell` (Storm Call's lightning) still follow the joined copy's own pick (`src/Savebuff.cs` says so). Knockdown is `pronehost`. | **Partial** | **Low** (display) | `storm-call-pick`: a Storm Call area over the party; compare which unit the bolt animation hits and which unit the host damaged, on both copies. |
| 7 | **Dialogue random picks.** `CueSelection` has a random strategy in the library (the sample's 10 all use `First`); `CharacterSelection` picks a random party member to speak; barks and banters (`PartyBantersController`). | No `CueSelection`, `CharacterSelection` (outside a bot file) or banter hook in `src/`. Documents say the host drives conversations with `dialog.*` messages (`rng.md` row "Dialog random cues"), so a joined copy should show the host's cue. [guess] | **Partial** | **Low** (checks are covered by `dlgdecide`) | `dialog-random-cue`: after the full dump, find 3 dialogs with a random `CueSelection` and a `CharacterSelection` of `Random`; run each ten times with the host leading; assert the cue ids and speaker on both copies. |
| 8 | **Loot rolled on the joined copy.** `AddLoot` on units (doombringing wolves, smilodon) with `BlueprintUnitLoot`; 23 `ItemGiveToLoot`. Dungeon loot chances (`LootChance` 5 to 100, `MagicItemChance`, `BigTableChance`) belong to the dungeon DLC. | The joined copy's own `AddLoot` roll is not blocked (`GameBridge.Loot.cs`); `lootlists` then replaces the lists with the host's. | **Partial** | **Low** (window waits for the host: `lootwait`) | `spawned-body-loot`: kill a spawned body whose id both copies know; open it on player 2 before and after the host's list arrives; assert one list only and no flicker. |
| 9 | **Dungeon DLC's own random source.** `BlueprintDungeonRoot DungeonDLC3`: weighted pack counts and sizes, `StageCRBonus`, 9 loot setting rows, shrine, locked chest, secret encounter, corrupted unit and final boss chances; 203 trap blueprints with `PerceptionDC` and `DisableDC`. | No `DungeonRandom` or `m_Seed` in `src/`. NOTES (2026-12-07): seed and boons are in the save, a stage rolls only on its first load, so the host's save should carry it. [guess until run] | **Gap** (by grep), guess says fine | **Low-medium** (DLC only) | `dungeon-deeper`: host goes one stage deeper with the joined copy following; assert room count, pack sizes, traps (`DisableDC`) and chest contents match on both. |
| 10 | **Non-party movement rolls.** `UnitRoamingController.RollNextPoint`, `UnitFearController.GetPointForMove` [IL]; dungeon `RoamingUnitSettings` (radius 3, idle 2.5 to 5 s). | Not found in `src/`. Unit positions come from snapshots four times a second, so a roaming unit follows the host's. | **Partial** | **Low** | None needed beyond the snapshot check; add roaming units to `glide` if not there. |
| 11 | **Kingdom rolls.** 16 projects with `SkipRoll`, event outcomes by `EventFinalResults` margins (26 in the dumps), `KingdomStatCheck` (7 conditions). | The joined copy skips the kingdom's day; resolution by a leader on the joined copy rolls on that copy (`KingdomEvent.Resolve` with a null margin = the game rolls) and is repaired from the host's save. Scenario `kingdom-roll` exists (never run). | **Partial** | **Medium** (many loads in the kingdom chapters, already row 7 of the data scan) | Run `kingdom-roll` and `kingdom-projects`; add `kingdom-resolve-p2`: player 2 resolves an event with the kingdom window; assert margin, stats and the number of save loads. |

Already **covered** by a switch and not re-ranked (from the rows checked): damage and healing dice (`OutcomePrefix`),
attack, critical and concealment dice (`attackhost`, Partial until run), saving throws of buffs and areas
(`savebuffhost`, `roundsavehost`, `areahost` for area SR), concentration (`fizzlehost`), mirror image (`mirrorhost`),
confusion (`confusionhost`), prone (`pronehost`), stealth (`stealthhost`), pit saves (`pithost`), knowledge checks
(`inspecthost`), weather (`weather`), identify, locks, traps and perception (blocked on the joined copy, results from the
host), cutscene waits (`scenesteps`), dialog checks (`dlgdecide`). AI scores (`RandomConsideration`) run on the host;
only the design notes say so, there is no code gate [code].

## Dumps to ask for (`bp-dump`)

1. Every `RandomAction`, `RollSkillCheck`, `RollPartySkillCheck` and `RandomPartyUnit` in **scene** data (about 350 more
   `RandomAction`s), with the owning area and object name: needed to check element-name uniqueness (row 2).
2. All `CueSelection` and `CharacterSelection` nodes with their `Strategy`, and `BlueprintBarkBanter` with its actions.
3. `BlueprintKingdomEvent`, `BlueprintKingdomProject` (all fields: `SkipRoll`, DCs, solutions) and `KingdomEventModifier`.
4. `BlueprintCampingEncounter`, `BlueprintRandomEncounter` (all), `BlueprintUnitLoot`, `BlueprintLoot`,
   `LootItemsPackVariable` and `LootRandomItem` components.
5. `BlueprintAbility` and `BlueprintBuff` in full (the dumps hold 321 and 670; the library has 1,722 and 2,027) to
   count `ContextActionRandomize`, `ModifyD20`, `AbilityEffectMiss`, weapon enchant procs and `DeflectArrows` users.
6. `BlueprintItemEnchantment` / `BlueprintWeaponEnchantment` with percent-chance triggers.

## Not covered by this scan

Timers, copy-local conditions and UI-only paths (another thread). Cosmetic draws (barks, idle animations, projectile
miss paths, `SelectMissReason`): they do not change state [IL]. Anything only in scene data (see above).
