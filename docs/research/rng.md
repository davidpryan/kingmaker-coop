# Randomness and self-driven decisions in Pathfinder: Kingmaker (research thread "rng")

Question: could a joined copy reach the host's results by itself, seeded from the host, instead of being corrected
afterwards (snapshots, object states, loot lists, save loads)?

Game: Pathfinder: Kingmaker 2.1.7b, Unity 2018.4, Mono. Everything below was read in the game's assemblies
(Assembly-CSharp, Assembly-CSharp-firstpass, UnityEngine.CoreModule) with the IL tools. Nothing here was seen
running in the game.
**Observed** means read in the IL or in the type metadata. **Guessed** means worked out from general Unity/.NET
behaviour or from how the code looks. Each guess says what would confirm it.

## Short answer

- The rules' dice and about 90 other places in the game draw from **one stream: `UnityEngine.Random`** (process-wide,
  Xorshift128). Most of those other places are cosmetic, and how often they draw depends on the frame rate and the
  camera: idle-animation variants, barks, weather, flickering lights, critters, projectile miss paths, and
  post-processing grain. Nothing in the game seeds this stream and it is not in the save. Two copies that start from
  the same seed would part at the first cosmetic draw that one copy makes and the other does not, which means within
  the first frames. **Seeding the shared stream from the host cannot work.**
- Giving the dice their own stream would not help much either. The two copies do not make the same rules calls in the
  same order:
  - AI runs only on the host;
  - when an attack lands is set by animation events;
  - AI think times come from `Time.time` (wall clock) plus random jitter;
  - movement is integrated with a variable frame time, and paths come back from A* worker threads.
- What can work is a **keyed state swap** around a generator that runs in one go, like a body's loot or the kingdom's
  day: save `Random.state`, set a state made from (host's session seed, a key both copies agree on), run the
  generator, then put the old state back. Cosmetic draws are untouched, and the result depends only on the key and
  the game state. This only pays off where the game state going in is already the same on both copies. The existing
  correction has to stay as a safety net.

## 1. Random sources

| Source | Where seeded | Who draws (callers tool, Assembly-CSharp unless noted) | In the save? | Shared with cosmetics? | Status |
|---|---|---|---|---|---|
| `UnityEngine.Random` (Range, value, insideUnitCircle, insideUnitSphere, onUnitSphere) | Nowhere in managed code: no caller of `InitState`, `set_state` or `set_seed` in Assembly-CSharp, firstpass, Kingmaker.Import, UniRx or DOTween. So Unity's engine seeds it at startup. | 92 methods call `Range` and 26 call `value` in Assembly-CSharp; 14 + 7 in firstpass; 3 in DOTween. See the list below. | No (`Kingmaker.Player` has no seed or random field) | **Yes, one stream for everything** | Observed. That the engine seeds it from the time at startup is guessed (standard Unity). |
| `RulebookEvent.Dice` (D2…D100, `D(DiceFormula)`, private `D(int rolls, DiceType dice)`) | n/a | `D(int,DiceType)` loops `rolls` times over `UnityEngine.Random.Range(1, sides+1)`. Callers: all the rule events (RuleAttackRoll, RuleCalculateDamage.Roll, RuleSavingThrow, RuleSkillCheck.RollD20, RuleInitiativeRoll, RuleCombatManeuver, RuleConcealmentCheck, RuleDispelMagic, RuleSpellResistanceCheck, RuleCheckConcentration, RuleCastSpell, RuleHealDamage, RuleDealStatDamage, RuleEnterStealth, RuleCachedPerceptionCheck, RuleRollD20/RuleRollDice). Also CombatAiData.UseAction (AI cooldown dice), kingdom (RuleMakeRoll, RollRandomEvents, KingdomActionAddBPRandom, KingdomActionModifyStatRandom, KingdomEventModifier, Artisan.ScheduleProoduction). | No | Yes (it is the Unity stream) | Observed |
| `RuleRollD20.m_PreRolledResult`, `RuleRollDice.m_ResultOverride` / `Override(int)` | n/a | The game's own ways to fix a roll in advance (`PreRollDice`, rerolls; `Override` is called by ModifyD20 and the cheat `CheatedDice`) | No | n/a | Observed. A ready-made point to inject a host's roll. |
| Direct `UnityEngine.Random` use in gameplay outside `Dice` | n/a | RuleSkillCheck.OnTrigger (sets D20 from `Range` on one branch), AiBrainController.SelectAction (think-time jitter), RandomConsideration.Score (AI scoring noise), UnitCommand.TickApproaching (0.2–0.6 s delay), AttackHandInfo..ctor (which hand animates), ModifiableValueArmorClass.SelectMissReason, UnitPartMirrorImage.TryAbsorbHit, ContextActionRandomize, RandomAction, RandomPartyUnit, ContextActionOnRandomTargetsAround/AreaTarget, LootRandomItem / LootItemsPackVariable.AddItemsTo, UnitEntityData.DropLootToGround, RandomEncountersController.RollTravelEncounter / RollCampingEncounter, RandomEncounterUnitSelector.*, RestController.TryRollRandomEncounter / AddEnemiesBuff / PerformSpecialOnRandomEncounter, KingdomTimelineManager.RollRandomEvents, KingdomAIRunner.SelectPriorityProject, BlueprintKingdomEvent.FindLocation, UnitRoamingController.RollNextPoint, UnitFearController.GetPointForMove, SummonedUnitsController.TickUnitFollowMaster, CombatEncounterInitializer.OnAreaDidLoad, CueSelection.Select / CharacterSelection.SelectUnit (dialog), PartyBantersController / BarkBanters, Projectile.* (miss target, deflection) | No | Yes | Observed |
| Cosmetic users of the same stream (examples; they draw per frame or per event, often only while visible) | n/a | UnitAnimationManager.TickIdleVariants, UnitAnimationActionMicroIdle/VariantIdle.OnStart, UnitAnimationActionLocoMotion(Human), UnitAsksComponent+Bark.Schedule / CheckBarkChance, SoundState.*, WeatherSystemBehaviour.Update, WeatherController.Tick, FlickeringLight.Update, ParticlesMaterialController.Update, Fluid2D / FoliageInteractionRenderer / WaterInteractionRenderer.Emit, CameraShakeFx, ShakeSettings.Tick, Familiar / Rabbit / Birds critters, TrailEmitter, MirrorImageFX, RigidbodyCreatureController, LoadingScreenHints. Firstpass: `UnityEngine.PostProcessing.GrainComponent.Prepare` (every rendered frame with grain on), `_2dxFX_*.Update` (UI sprite effects every frame), RootMotion.FinalIK (IKSolverVR locomotion, Recoil), ChaosCult.Foliage, HBAO_Core. DOTween: 3 callers. | No | **This is the shared stream** | Observed (callers). That they draw per frame or only while visible is guessed from the names (`Update`, `LateUpdate`, `Emit`, grain). |
| `System.Random` | `new Random()` (time-based) in each user | Only SadistMageZones / Fake_Trap.SpawnTrap and FakeTraderAcidFlask.OnNewRound (scripted area oddities), CheatsCommon (cheats), GameStatistic.AppStatus, FirstAprilJoke | No | No (own instances) | Observed. Negligible for co-op. |
| `Kingmaker.Dungeon.Utils.DungeonRandom` (own LCG-style generator) | `DungeonRandom.Seed(PlayerDungeonState.m_Seed or BlueprintDungeonRoot.OverrideSeed)` in DungeonGenerator.Stage | DungeonGenerator.* (rooms, units, loot): Beneath the Stolen Lands DLC only | `PlayerDungeonState.m_Seed` is a field of the player's dungeon state | No (own generator) | Observed. Being in the save is guessed (`m_Seed` sits on the saved state object). DungeonStageInitializer still uses UnityEngine.Random and LinqExtensions.Random/Shuffle. |
| `Kingmaker.Utility.LinqExtensions.Random / WeightedRandom / Shuffle`, `PrimeRotation.SelectNext` | n/a | Wrappers over UnityEngine.Random.Range (they appear in its caller list). Used by kingdom, loot, encounters, AI spell locators, roaming, barks, dungeon. | No | Yes | Observed |
| Time-based values in decisions | n/a | **`Time.time`**: AiBrainController.TickBrain (`NextCommandTime` gate) and SelectAction (`NextCommandTime = Time.time + 0.3 + Random.Range(0, 0.1)`). **`Time.frameCount`**: UnitMemoryController.UpdateVisibility, Projectile.BeforeLaunch/Tick. **`Time.unscaledTime`**: TurnBased CombatController.UpdateNavigationGrid, PointerController. **`Time.deltaTime`**: TimeController.Tick (the game's own step), WeatherController, GlobalMapLocation. `realtimeSinceStartup`: not used by game code. | No | n/a | Observed |
| The game's own time step | `TimeController.Tick`: `DeltaTime = min(PlayerTimeScale × DebugTimeScale / 12, Time.deltaTime)`; in turn-based mode `PlayerTimeScale` is multiplied by TimeScaleInPlayerTurn, TimeScaleInNonPlayerTurn, BetweenTurns or WhenIdle, chosen by whether the acting unit `IsVisibleForPlayer` and is moving | 28 callers of `TimeController.DeltaTime` (UnitCommand.Tick, UnitMoveController, UnitForceMove, UnitProne, UnitsProximity, Projectile.Tick, MapMovementController.MoveAlongEdge, TurnController.ContinueActing/Waiting, cutscene tracks, barks…). 16 of `GameDeltaTime` (UnitCombatCooldownsController.TickOnUnit, UnitCombatLeaveController, CombatController.TickTime, area effects). | Game time is saved, the step is not | n/a | Observed. **A variable step**: frame-rate dependent, and in turn-based mode it also depends on what the player can see. |

How far one shared stream reaches: cosmetic and gameplay draws come from the same Xorshift128 state. Any draw that
one copy makes and the other doesn't (a light flickering on screen here, grain on, a different frame rate, a bark)
shifts every later dice result on that copy. This is the "drift with frame rate" the task asked about, and the code
says it is real. The diagnostic below exists to measure how big it is in the game.

## 2. Self-driven decisions that differ between machines without any RNG

| Area | What the code does | Status |
|---|---|---|
| AI think timing | `AiBrainController.TickBrain` returns early until `Time.time >= CombatAiData.NextCommandTime`. `SelectAction` sets it to `Time.time + 0.3 + Random.Range(0, 0.1)`. `Time.time` is Unity's clock since the process started (scaled by Unity's timeScale), not game time. | Observed |
| AI choice | Scores considerations (RandomConsideration adds noise) over the units the brain sees. Candidates come from unit lists and HashSets (UnitCombatState.m_EngagedUnits / m_EngagedBy, CombatAiData.UnreachableUnits, UnitPartGuard.DetectedUnits). | Observed (fields); scoring order not traced |
| When an attack lands | `UnitCommand.Tick` waits for `Animation.IsActed` (an animation event), or for `m_PretendActTime` when there is no animation. So when the hit is resolved, and when its dice are drawn, follows the animator. | Observed |
| Movement and pathing | A* Pathfinding Project (firstpass: `AstarPath` with `threadCount` (ThreadCount: None…Eight, Automatic*), `maxFrameTime`, worker `threads[]`, graph-update queues; RecastGraph/GridGraph; `Seeker`; `SeekerWithClearance` for turn-based). Paths come back on a later frame decided by thread timing. UnitMovementAgent does local avoidance (`UpdateAvoidance`, `UpdateUnitAvoidance`) and stuck timers every frame with the variable step. `UnitCommand.TickApproaching` adds a random 0.2–0.6 s. | Observed (members). That path *results* for the same start, end and graph are the same on both copies (integer `Int3` graph coordinates) is guessed. |
| Tick order | `GameMode.m_Controllers` is a fixed `IController[]` per game mode (GameModesFactory). Units come from `EntityPool<T>.m_Entities`, a `HashSet<T>` with identity hashing. | Observed. A .NET `HashSet` lists entries in insertion order, with freed slots reused after removals, so the order is the same after loading the same save and parts when units are added or removed at different moments. That last point is guessed from the .NET reference source and not checked in this Mono. |
| Identity-hashed sets and dictionaries in gameplay | 49 fields in all (hash-field scan). In gameplay: UnitCombatState.m_EngagedUnits/m_EngagedBy, EngagementSimulator, UnitCombatEngagementController.m_UnitsProvokeAttackOfOpportunity, UnitFearController, UnitStealthController, ProjectileController.m_Projectiles, AutoPauseController, UnitGroupsController, AbilityDeliverChain/Projectile (used targets), AddAreaDamageTrigger.m_AffectedThisFrame. | Observed |
| Visibility and perception | UnitMemoryController.UpdateVisibility spreads its work over `Time.frameCount`. RuleCachedPerceptionCheck draws dice. | Observed |
| Real-time combat rounds | Cooldowns and rounds tick on `GameDeltaTime` each frame (UnitCombatCooldownsController.TickOnUnit), so round edges fall on different frames on each copy. | Observed |
| Turn-based combat | Initiative: RuleInitiativeRoll (Dice.D20), with `UnitCombatState.InitiativeRandom` as tie-break. The next unit is chosen by CombatController.ChooseNextUnit. The turn's time scale depends on visibility (see TimeController above). The mod already copies the host's initiative and turn order (GameBridge.Turns.cs). | Observed |

## 3. Verdict per area

| Area | Seedable from host? | Why | Expected payoff | Correction or refusal that could go away |
|---|---|---|---|---|
| Combat rolls (attack, damage, saves) | **Not** | Shared stream with frame-timed cosmetics. Even a separate dice stream parts, because the copies make different rule calls in a different order (AI only on host, animation-timed hits, the client's own copies of its orders). | Low: the host already decides damage and healing (OutcomePrefix), and HP and death come from snapshots | None. Snapshots are still needed for enemies. At most the brief wrong hit/miss shown in the client's combat log for its own attacks; that one is better fixed by sending the host's result for that rule (the `Override` / `m_PreRolledResult` hooks), not by seeding. |
| AI decisions | **Not** | Wall-clock think times, random jitter and noise, and inputs (positions, engagement sets) that are already different | None | None. AI stays on the host. |
| Movement and pathing | **Not** | Variable step, threaded A*, per-frame avoidance, random approach delays | None | Position snapshots and glides stay |
| Turn-based initiative and order | Partly (a keyed roll per unit and combat) | Which units join a combat on which tick differs. Already solved by copying. | Very low | turns.init (small) |
| Loot of bodies spawned at runtime (AddLoot.OnEntityCreated → LootRandomItem.AddItemsTo) | **Partly: keyed state swap** | Runs in one go from blueprints. Works if both copies create the unit with the same id (the summonids and ids parts) and no other draws happen inside. Chests are already the same (no dice). | Medium | loot.ask / loot.all differences for spawned bodies (the "found 0 in the host's loot" class). Keep the correction; count how often it still corrects. |
| Camp encounter roll (RestController.TryRollRandomEncounter) | Partly (keyed swap) | One roll per rest. Only the host camps today. | Low | None (the host's save already carries it) |
| Random encounters on the world map (RollTravelEncounter from RandomEncountersController.Tick while traveling) | **Not** | Rolled per tick while traveling, so the number of rolls depends on frames | None | Only the host travels; the client loads the host's world-map save. Stays. |
| Kingdom day (KingdomTimelineManager.UpdateTimeline → RollRandomEvents, KingdomAIRunner, kingdom actions) | **Partly: keyed swap per day** | Runs in one go per game day. Needs the whole kingdom state to be the same going in. A difference anywhere gives other events with no sign of it, so a digest compare is required. | Medium: today the client blocks the day (Local.cs) and gets the result through story.kingdom, kingdom repair or a save load | Some kingdom-day reloads. Only worth it if kingdom repair still falls back to save loads often. Measure first. |
| Dialog random cues (CueSelection.Select, CharacterSelection.SelectUnit) | Partly (keyed swap per cue) | Runs in one go. The host already drives conversations with dialog.* messages. | Low | None (already driven) |
| Lockpicking, traps, perception, identification (Local.cs) | Partly (inject the host's roll through `Override`) | Rule-level, runs in one go. The host already rolls and sends the state. | Low to medium: the client would show the result at once instead of waiting for `local.objects` | `local.objects` corrections for objects this player used. Not the diff stream itself. |
| Beneath the Stolen Lands dungeon | Mostly already deterministic (DungeonRandom from `m_Seed`) | Layout comes from the saved seed. The stage initializer's UnityEngine.Random use is not seeded. | Low (DLC only) | n/a |

## 4. Diagnostic built here (report only, switch "rng", off by default)

- `src/Rng.cs` (game-free):
  - `RngModel`: Xorshift128 step, the guessed InitState fill, and `StepsBetween(from, to, max)`.
  - `RngMeter`: samples about once a second and gives 10 s windows. It confirms the model on the first non-zero
    match, or rejects it after 3 misses and then stops stepping.
  - `RngWindow`: values and log line.
  - `RngCompare`: the verdict `parts` / `could-hold` / `unknown`, with a line.
- `src/Game/GameBridge.Rng.cs`:
  - A **prefix** (not a postfix: the method counts its own `rolls` argument down) on the private static
    `RulebookEvent.Dice.D(int rolls, DiceType dice)` counts dice draws and calls.
  - Once a second it reads `UnityEngine.Random.state` (s0..s3, checked in CoreModule; a read, no draw).
  - Every 10 s it logs one line (at most every 30 s) and sends `rng.window` to the other side.
  - When the other side's window comes in, it logs the comparison line (at most every 30 s per player).
  - It writes no game state, makes no draw and changes no order.
- Switch: `FeatureSwitches.Rng` = "rng". This is a new **opt-in** kind: off by default and outside `All`, so "all on",
  OffCount and the check before playing are unchanged. Safe mode turns it off; "All on" leaves it as it is. It is
  written to switches.txt only while on, and it has its own "Diagnostics" lines in the Features section.
- Bot: `rng` (status) and `rng-check` (fails unless the switch is on, a window is done, and in a session one came from
  the other side).
- Hook count: one more quiet hook ("rng diagnostics: dice (report only)"), so the hook count rises by one on both copies.

In-game check (autotest run.txt):

```
H feature rng on
C feature rng on
wait 25
H rng-check
C rng-check
C rng
H rng
H feature rng off
C feature rng off
```

What to read in the logs: "Co-op: RNG diagnostics here: … steps/s, of which dice …/s and other …/s" on each copy,
and the "Co-op: RNG diagnostics (report only): here … | host …" line with its verdict.

- "model confirmed" settles the Xorshift128 guess.
- "steps unknown (model rejected …)" means it was wrong. Only dice are counted then, and the step function in
  `RngModel` needs fixing. Nothing else is affected.
- Expect "other" in the hundreds per second while units idle on screen, and a different rate on a copy in the
  background with a low frame rate. That would confirm the verdict "parts".
- Also try: paused, menus, combat on screen versus off screen.

## 5. Recommended plan (ordered by payoff and risk)

1. **Run the diagnostic (zero risk, now).** The bot steps above, on the two test copies, idle and in a fight.
   - It confirms or rejects the stream model.
   - It puts numbers on cosmetic draws per second against dice per second, and on how much they differ between a
     focused copy and a background copy.
   - If "other" is ever 0 on both copies, the "not" verdicts above need a second look.
2. **Keyed state swap helper (low risk, report-only first).** Add a game-free helper
   `RngKey(sessionSeed, kind, key) -> RngState` (for example a hash fed into `RngModel.FromSeed`), and a GameBridge
   helper that saves `Random.state`, sets the keyed state, runs an action, and restores the old state. The session seed
   is chosen by the host at welcome.
   - The first use is report-only: wrap nothing yet. Only log what a swap would cover (calls per area to AddLoot,
     TryRollRandomEncounter, UpdateTimeline) using the counters of this thread.
   - **Built (issue #6, report only, under the `rng` switch; not run in the game):** `src/Game/GameBridge.Rnggen.cs`
     with a prefix and a postfix on `AddLoot.OnEntityCreated(UnitEntityData entity)` (key: host id | blueprint),
     `KingdomTimelineManager.UpdateTimelineOneDay()` (key: day CurrentDay) and `RestController.TryRollRandomEncounter()`
     (key: rest game-minutes). Per call: the rules' dice drawn inside it (exact) and the stream steps it moved
     (`RngModel.StepsBetween`, -1 once the model is rejected). Game-free `RngGenLog` / `RngGenCompare` (src/Rng.cs) send
     the last 40 calls per kind as `rng.gens` every window and match calls by key: verdict per kind `would-hold` (every
     call with the same key drew the same: a swap keyed on it could hold; necessary, not sufficient), `differs`,
     `one-side` (expected for the kingdom day: a client blocks it) or `none`. Bot: `rng-gens`,
     `rng-gens-expect <kind> <verdict...>`. The `RngKey` state helper itself is left for step 3, when something is
     swapped for real.
3. **Spawned-body loot via keyed swap (medium payoff, medium risk; switch "both", default off).**
   - Key: the host's unit id plus the unit blueprint. Both copies wrap `AddLoot.OnEntityCreated`.
   - Keep loot.ask / loot.all. Count and log the bodies the host still had to correct.
   - Success means that count falls to about zero for spawned bodies.
   - Risk: the host's loot is then decided by the key. With a random session seed the odds stay the same, but it is
     a change on the host, so the switch must be off by default.
4. **Kingdom day via keyed swap (medium payoff, higher risk).** Only if step 1 of the kingdom thread shows days that
   still fall back to save loads.
   - Key: session seed plus the day index.
   - The client would run the day itself only when its kingdom digest equals the host's just before. It compares the
     digest after, and on any difference does what it does today (repair or the host's save).
5. **Host roll injection for the client's own interactions (optional, low to medium payoff).** Lockpicking, disarming
   and perception for objects this player used: the host sends the d20 it rolled for that rule, and the client
   applies it with `RuleRollDice.Override` / `RuleRollD20.m_PreRolledResult`. The client then shows the result at
   once. `local.objects` stays as the source of truth.
6. **Do not pursue:** seeding the shared Unity stream; lockstep combat; AI or movement on the client; world-map
   travel on the client. The code shows these cannot hold without rewriting the cosmetic and animation layers.

## Tools and evidence

- Callers of `UnityEngine.Random` members came from the callers tool. A copy of it, changed to take any assembly, was
  used for firstpass, Kingmaker.Import, UniRx and DOTween.
- IL was read with the dis tool:
  - `RulebookEvent+Dice.D/get_D20/get_D6`, `RuleRollD20.Roll/PreRollDice`, `RuleRollDice.Roll`;
  - `TimeController.Tick`;
  - `AiBrainController.SelectAction/TickBrain`;
  - `UnitCommand.Tick/TickApproaching`, `CombatAiData.UseAction`, `RandomConsideration.Score`;
  - `RuleSkillCheck.OnTrigger`, `ModifiableValueArmorClass.SelectMissReason`, `AttackHandInfo..ctor`;
  - `RandomEncountersController.RollTravelEncounter` (called from `.Tick`), `DungeonGenerator.Stage`,
    `FlickeringLight.Update`, `UnitAnimationManager.TickIdleVariants`.
- Fields were read with reflection:
  - `UnityEngine.Random+State` (s0..s3 Int32);
  - `AstarPath` (threadCount, maxFrameTime, threads, graph-update queues) and the `ThreadCount` enum;
  - `EntityPool<T>` (HashSet m_Entities);
  - `GameMode.m_Controllers`;
  - `PlayerDungeonState.m_Seed`;
  - a scan of all HashSet/Dictionary fields with identity-hashed keys.
- Real parameter names: `Dice.D(Int32 rolls, DiceType dice)` (par2).
- Guesses still open:
  - Unity's step and seeding function (the diagnostic settles it);
  - when the engine seeds the stream (startup, from the time);
  - which cosmetic users draw only while visible;
  - whether A* paths come out the same on both copies;
  - HashSet order in this Mono;
  - whether `PlayerDungeonState.m_Seed` is saved.
