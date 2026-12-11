# Drift in game code the mod does not hook: a sweep (2026-12-11)

Question: outside the 238 hooked game methods (and the save data, `never-synced.md`), what game code can make a joined
copy's game state differ from the host's: its own random rolls, clocks and frame counts, hash ordering?

Method (game-free, rerun with `tools/driftscan/run.sh /mnt/project-files/gamelibs`): Mono.Cecil over the 2.1.7b
`Assembly-CSharp.dll` lists every method that calls `UnityEngine.Random`, `System.Random`,
`LinqExtensions.Random/Shuffle/WeightedRandom`, the rules' `Dice`, `UnityEngine.Time`, `DateTime.Now`, `Stopwatch` or
`Guid.NewGuid`, whether `hooks/hooks-2.1.7b.txt` hooks it, and the hooked methods up to five calls above it. Then the
creators of the rules that roll (`RuleSavingThrow`, `RuleSkillCheck`, `RuleCastSpell`, `RuleRollDice`, `RuleRollD20`,
`RuleConcealmentCheck`, `RuleCheckConcentration`, `RuleCheckCastingDefensively`) were listed the same way
(`run.sh <Managed> callers <Type::.ctor>`). Result: 362 methods, 216 outside UI, visuals, sound and tools. Those not
hooked and not already settled in `rng.md`, `spell-rule-rolls.md`, `re-script-rolls.md`, `camp-rolls.md`,
`dungeon-random.md`, `dungeon-dialog-loot-rolls.md` or `scripted-actions.md` were read in the IL in four groups and
checked against `src/`. Tags: **[IL]**, **[code]**, **[guess]**. Nothing here was run in the game.

## Verdict

**No High or Medium gap.** Every site either does not run on a joined copy, or its result is state that an existing
correction already carries (snapshots, `MatchBuffs` + `buffends`, `castwait`/`fizzlehost`, `turns.init`, `scriptunits`/
`summonids`, `areafollow`, loot lists, `kingdom`/`kingdomdeep`, weather, `scenesteps`, `stealthhost`, `neglsync`).
So no fix was built from this sweep. The Low rows below are what is left, in order of risk.

## Low residuals, ranked

| # | Site | What can differ | Why only Low |
|---|---|---|---|
| 1 | **Fixed 2026-12-11 (switch `combatentry`, `src/Combatentry.cs`): seen in kept PC logs, not Low.** `UnitCombatJoinController.TickUnit` (not hooked) [IL] | A joined copy can start a fight on its own a moment before the host's snapshot says `InCombat`, from positions up to ~0.25 s old | The host's combat state follows within a snapshot; leaving combat waits for the host. [guess] a fight one copy starts and the host never does. Belongs to the combat-state drift work; smallest fix if a run shows it: skip `TickUnit` for non-party units on a joined copy and let the host's `InCombat` be the only entry. |
| 2 | (2026-12-11: no sign in kept PC logs; see `docs/progress/2026-12-11-combatentry-deepstep.md`) `RuleCastSpell` for **host-owned and AI casters** replayed on a joined copy [IL][code] | Its own arcane spell failure / Use Magic Device roll: the copy may drop or keep the effects differently | `castwait` answers only for joined players' casters (`CastWait.HostAnswers`, twin `castwait_host_answers_own`). Damage is skipped, summons are the host's, buffs come back by `MatchBuffs`, positions by snapshots: the difference is temporary. Fix if ever needed: the host already knows its verdict before the copy replays the order, so the copy could apply a stored answer without holding. |
| 3 | `ContextDurationValue` dice (`ContextValueHelper.CalculateDiceValue`) in `ContextActionApplyBuff` and others [IL] | Each copy rolls its own buff length (e.g. 2d4 rounds); a shorter roll ends the buff here and runs its end actions here | `buffends` pulls the end to the host's (6 s tolerance, 2 looks); `MatchBuffs` re-adds a buff the host still has. A flicker at most. |
| 4 | `ContextActionSpawnAreaEffect` rolled duration [IL] | An area outlasts or ends before the host's | `areafollow` pairs areas by blueprint, caster and position and ends strays after its grace period. |
| 5 | `RuleDrainEnergy` level count [IL][code] | Own dice for the number of negative levels, for ~1 s | `neglsync` sets the host's count every second. [guess] only a drain reaching the character's level could kill on the copy first. |
| 6 | Saves and checks in single-blueprint components: `BuffSaveEachRound`, `ArmagsBladeEnrage`, `WeaponDebuffOnAttack`, `BuffSleeping`, `SwordlordAdaptiveTacticsAdd`, `BuffStatPenaltyDice` [IL] | Own save or check; pass/fail actions run here | One blueprint each (`docs/risks/game-data-types.md`); the buffs they change come back by `MatchBuffs`. `BuffStatPenaltyDice` keeps its own rolled penalty value (no use count found). |
| 7 | `AbilityCustomOverrun` (3 blueprints) | Each copy's own `RuleCombatManeuver` for units on the path, so a trip may differ | `prone` switch; positions by snapshots. |
| 8 | Kingdom actions from dialogs: `KingdomActionImproveSettlement`, `AddBPRandom`, `ModifyStatRandom`, `StartEvent` with `RandomRegion`, `Artisan.CollectExtraGiftWithTier` | Own dice for a building, BP, stat, region or gift | `kingdom` patches plain values, `kingdomdeep` buildings, events and artisans; the cost is a host-save reload where neither fits. [guess] how many of `StartEvent`'s 1,430 uses set `RandomRegion`. |
| 9 | `CombatEncounterInitializer.OnAreaDidLoad` [IL] | A different random trap per spawner in a world-map encounter arena | Traps fire on the host only (`traps.fired`); [guess] only the marker differs. |
| 10 | `CommandDelay`, `CommandUnitPlayCutsceneAnimation` random delays | Parallel cutscene tracks finishing in a different order | `scenesteps` sends the host's values (never run in the game). |

## Checked and found covered (no gap)

- **Rules:** `RuleCastSpell` for a joined player's own caster (`castwait`, `fizzlehost`, `castfix`); concentration
  (hooked); initiative (`turns.init`); identify (`LocalIdentifyPrefix`); dialog checks (`dlgdecide`); hidden caches and
  disable device (`clickhost`, `objcheck`, Local part); permanent negative-level saves (`neglsync` copies the host's time);
  attacks of opportunity (host-decided order kind, attack tape); casting defensively (its only effect is an AoO).
- **Dice in effects:** heal, poison, stat-damage amounts (outcomes skipped on a joined copy); summon counts
  (`SpawnMonster` skipped, `summonids`); mirror image count (`Mirrorwire`).
- **Fresh ids (`Guid.NewGuid`):** spawned units (`scriptunits`, `summonids`, pairing by blueprint and distance), area
  effects (paired without ids), unit groups and factions (no id crosses copies; `npccheck`), custom companions and
  mercenaries (refused on a joined copy).
- **Loot:** spawned bodies and vendors (`loot.ask`/`loot.all`, `vendor.stock`; the keyed swap of `rng.md` was not needed),
  dungeon trash loot (DLC, `dungeonkeep`).
- **World and time:** weather (host's `CurrentWeather`, the copy never rolls); roaming, follow, fear and slow-down points
  (orders cancelled on the copy, positions by snapshots); visibility spread over frames (`stealthhost`, perception hooked,
  `autopausehost`); `Time.time` in fly, overrun and tongue-grab delivery (loop guards; fixed paths); polymorph transition
  (visual only); variable time step (`buffends`, `clockback`, `roundsavehost`); identity-hashed set order (only ties, and
  the results they feed are the host's).
- **Not in any loaded scene:** `BanditAmbush`, `SadistMageZones`, `Fake_Trap` (`docs/progress/2026-12-08-scene-scan.md`).

## PC scenarios this suggests

None is needed for a fix (none was built). Worth adding to a run that already exists, to turn guesses into observations:
a fight started by walking into enemies with 3-4 copies (row 1: does any joined copy log combat before the host?), and
an armoured caster or a scroll read by the host's own character (row 2). `scenesteps` and `buffends` scenarios cover rows
3 and 10 once they run.
