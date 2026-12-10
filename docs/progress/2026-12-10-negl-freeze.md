## 2026-12-10 — Host freeze after "negl-apply": an endless loop in the game's MakeUnitConscious (IL); the bot drains by the game's rule

Read only: the 2.1.7b IL (`/tmp/fullsuite/acs.il`, ikdasm of Assembly-CSharp; line numbers below are in that file), the
PC logs of q886/q906b (`rerun886/logs/b-host-coop-20261209-171523-9932.log`, `rerun886/failed906b/q906b007.out`). Nothing
was run in the game. **The cause is found in the code, not yet confirmed by a run** (PC runs at the end).

### Ranked causes

1. **(High) `UnitReturnToConsciousController.MakeUnitConscious` never ends for a unit with permanent negative levels
   >= its character level.** Shown from code:
   - `UnitLifeController.TickOnUnit` (acs.il 1498555) IL_000d..IL_003c: `V_2 = negl.Count > 0 && !(Count < CharacterLevel)`;
     IL_004e..IL_008e: Damage = Max(Damage, HP + Con), life state Dead. One level kills a level-1 member.
   - `UnitReturnToConsciousController.Tick` (acs.il 1501458): returns at IL_000f while `Player.IsInCombat`; otherwise, for
     every unit not in combat, with no live enemy in its group's memory, `!IsConscious` and `!IsFinallyDead` (a dead party
     member on normal difficulty is not finally dead: `OnUnitDeath` IL_00d8..IL_0107 sets IsFinallyDead only with
     TrueDeath), it calls `MakeUnitConscious` (IL_0075).
   - `MakeUnitConscious` (acs.il 1501541) IL_0107..IL_015d:
     ```
     part = unit.Get<UnitPartNegativeLevels>();
     while (part && part.Count >= unit.Progression.CharacterLevel) {      // IL_013f..IL_015d (bge.s IL_0110)
         int c = part.Count;                                              // IL_0110
         if (part.RemoveTemporary(false) != c) continue;                  // IL_0118..IL_0121
         if (part.RemovePermanent(false) != c) continue;                  // IL_0123..IL_012c
         UberDebug.LogError("Can't remove negative levels, something wrong"); break;
     }
     ```
     `RemoveTemporary(false)` / `RemovePermanent(false)` return how many levels they removed (0 or 1: the closure's
     `count`, acs.il ~351640/~351700, IL_00d3). With only Permanent levels: RemoveTemporary removes nothing and returns
     0 != c (c >= 1), so the loop goes round again with the same count, for ever. RemovePermanent is never reached.
     Temporary levels are taken one per turn, so a temporary-only drain ends.
   - Both controllers are registered for the same game modes, UnitLifeController just before it
     (`GameModesFactory.Initialize` IL_05a4 / IL_05da), so the death and the hang come in the same tick: the log's
     "zones: Vyleen left Tutorial_1_1" 4 ms after "negl-apply ... ok" is `ScriptZone.HandleUnitDeath` from that death,
     and then no frame finished. The stall watch says "outside the mod's frame part": this loop is the game's code.
   - Fits every run: 5/5, energy-drain and reload-state, prologue throne room (pregen level 1) and the bot-built early
     Oleg's save (combat ended 320 s before the freeze, so `IsInCombat` was false; no zone mark there, so the tutorial-zone
     lead of 2026-12-09 is ruled out). Guessed: Vyleen was level 1 in the Oleg's save too (the fixture is never levelled up).
     Before "protect" was taken off, the buff was refused (NRE in UpdateBuff), no level was added, nobody died.
   - A player can hit it too: a character killed by permanent energy drain, once the fight ends (or at once out of
     combat). Not checked: whether a game patch after 2.1.7b changed this.
2. **(Low) the death's own event chain** (ShowTutorial in Tutorial_1_1, autopause, UI): read on 2026-12-09
   (`freeze-lead-2026-12-09.md`), no loop found; Oleg's has no such zone. Only left if run 1 below does not freeze where
   predicted.
3. **(Ruled out from code) the null parent context.** `UnitHelper.AddBuff(owner, bp, null, duration)` uses the unit as
   caster (acs.il ~333475, IL_000a..IL_0017); `NegativeLevelComponent.Apply` (acs.il ~441100) only adds modifiers, no loop;
   the context is read again only in `OnBuffExpired` for a SaveOrBecamePermanent level's save DC. The mod's hooks on that
   path (VholdBuffPrefix, VholdLifePrefix: both answer "let through" on the host; ZoneRemovePrefix: one send; Buff.Remove
   prefix; autonomy rule hooks: report only) have no loop.

### What real play's drain does that the bot skipped

`ContextActionDealDamage.DrainEnergy` (acs.il ~372880) makes `RuleDrainEnergy(caster, target, type, duration, dice,
bonus)`, sets CriticalModifier, Empower, Maximize, `ParentContext = Context`, SavingThrowType from the context's save
(Fortitude when none), and triggers it with `Context.TriggerRule`. `RuleDrainEnergy.OnTrigger` (acs.il ~1186830) returns
on an untargetable target, an attack on a green NPC, story-mode immunity (story difficulty, player faction, in combat)
and `TargetIsImmune` (set by `AddImmunityToEnergyDrain`), rolls the dice (`RuleRollDice`, skipped with Maximize), and then
calls the same `UnitPartNegativeLevels.Add(Type, Count, ParentContext, m_Duration, SavingThrowType)`. So the game's route
kills and hangs the same way; it only adds the immunities, the combat-log/overtip handlers and a real parent context.

### Changed

- `negl-apply <member> [n] [safe|direct|temporary]` (`src/Game/GameBridge.Botchange.cs`): by default through the game's
  rule (RuleDrainEnergy, initiator and target the member, no dice + Maximize so nothing is rolled, DrainValue n,
  ParentContext a new MechanicsContext on NegativeLevelsBuff, `TriggerRule`); "skip:" when the rule gave no level
  (immune, story mode, refused buff; names the protect buff). `safe`: "skip:" when the new count reaches the member's
  CharacterLevel. `direct`: the old `Add(..., null, ...)`. `temporary`: one game hour, Temporary, by the rule.
- reload-state and energy-drain use `safe` (on a level-1 member they now skip instead of freezing the host).
- New bisect scenarios `negl-freeze-temporary` and `negl-freeze-incombat`; they and the two of 2026-12-09 say "Run it
  ALONE" and `tools/fullsuite/fullsuite.py` now leaves such scenarios out of the suite (selftest case added).
- NOTES.md: the loop, under "negative levels".
- Not done (next job, player-facing): a guard for players, e.g. a prefix on `MakeUnitConscious` that takes permanent
  levels down to CharacterLevel - 1 first (or treats such a unit as finally dead), so a real drain death cannot hang a game.

### PC runs that would confirm it (each ALONE, on the build of this commit, prologue or early Oleg's save, Vyleen level 1)

1. `negl-freeze-incombat`: predicted no freeze during the fight (`H life {who}` answers Dead, combat-print answers),
   then the stall watch right after `kill-enemy` ends the fight. A freeze at negl-apply = cause 2.
2. `negl-freeze-temporary`: predicted no freeze; `H life {who}` Conscious again, negl 0 (MakeUnitConscious took the
   temporary level). A freeze here = cause 2.
3. `negl-freeze-paused` (existing): predicted freeze right after its `H unpause`, not at negl-apply.
4. `reload-state` and `energy-drain` with Vyleen level 1: predicted `skip:` at `negl-apply ... safe`, no freeze; with a
   level-2+ member they run to the end.
5. If any of 1-3 freezes: keep the host's own `coop-*.log` stall lines and the watcher's minidump; the main thread's
   managed stack should be in `UnitReturnToConsciousController.MakeUnitConscious` / `UnitPartNegativeLevels.RemoveTemporary`.

### Ran

`COOP_TEST_PORT_OFFSET=1000 tools/test-quiet.sh Bot Botswitches Fieldtrip Hostfreeze`: 319 ok, 0 failed. The whole suite
(`COOP_TEST_PORT_OFFSET=2000 tools/test-quiet.sh`): 9423 ok, 0 failed, 242 suites. `tools/build-mcs.sh` on the 2.1.7b libraries:
built, `coretypes: ok`; no hook list change. `tools/preflight/run.sh` on the five changed negl scenarios: 0 findings;
scenariolint 515 files, 0 findings; `fullsuite.py --selftest` 0 failed. Not run in the game.

### Later the same day: the guard for players, switch "drainwake"

The "next job" above, as a feature of its own: `src/Drainwake.cs` (rule, `OwnerPart`), `tests/DrainwakeTest.cs`,
`src/Game/GameBridge.Drainwake.cs`, `InstallDrainwakeHooks` + `DrainwakePrefix` in `src/Main.cs` (in `Safely(...)`), plain
switch `drainwake` in `FeatureSwitches` (side "both", on by default, not `.MustMatch()`).

- A Harmony prefix on `UnitReturnToConsciousController.MakeUnitConscious(UnitEntityData)` (public static, 554 IL bytes).
  When the unit has `UnitPartNegativeLevels` and `Count >= Progression.CharacterLevel` (the loop's own condition), it
  takes levels the way the loop means to: `RemoveTemporary(false)` while it returns 1, else `RemovePermanent(false)`,
  until the count is below the level (or 0), at most 64 steps, and stops at once if a step takes nothing or the count
  does not fall. The game's loop then finds its condition false (it reads `Get<>` again after the prefix; the part
  removes itself from its owner at 0). One log line per unit ("Co-op: drainwake: ..."), counts after that.
- Read in the IL for this (acs.il ~351005..351830): `RemoveTemporary(false)`'s Aggregate picks a non-Permanent level
  (Temporary or SaveOrBecamePermanent) when there is one and takes nothing when the pick is Permanent; `RemovePermanent(false)`
  picks a Permanent level first, else any, and always takes one while the list is not empty; both return 0 or 1;
  `Data` and `m_LevelsData` are private, so "are there temporary levels" is answered by RemoveTemporary's return value.
  `UnitPart.op_Implicit` is a null check. EnergyDrainType: Temporary 0, SaveOrBecamePermanent 1, Permanent 2.
  `UnitDescriptor.Progression` is a field. The real build compiled against the 2.1.7b libraries (all members found).
- Same on host and joined copies, nothing sent, no topic (so no Topicdrift declaration): it only replaces a hang with
  the outcome the game's loop intends, and with temporary levels only it does exactly what the game would. Not known:
  whether a joined copy reaches MakeUnitConscious for a unit the host stands up (if it does not, the host's lower count
  reaches it the way any negative-level change does today).
- Scenarios: new `negl-drainwake` (`# features: drainwake, combatcheck`; "Run it ALONE" until it has passed once in the
  game, since a guard that does not act freezes the host). The bisect runs `negl-freeze-paused`, `-noprotect` and
  `-incombat` now turn `drainwake` off on both copies (and back on in `always` lines), so they still show the game's own
  behaviour; `negl-freeze-temporary` is unchanged (the guard does the same as the game there).
- PC run that would confirm it: `negl-drainwake` alone on the prologue or early Oleg's save with a level-1 member 0:
  predicted no freeze, `H life {who}` Conscious, negl 0, and the host's drainwake line saying 1 permanent level taken.

Ran: `COOP_TEST_PORT_OFFSET=1000 tools/test-quiet.sh Drainwake Bot Botswitches Wiring Hookcheck Testfiles Topicdrift Switches`:
464 ok, 0 failed. `tools/build-mcs.sh` on the 2.1.7b libraries: built, `coretypes: ok`; hook list regenerated (one new
line, drainwake). The whole suite (`COOP_TEST_PORT_OFFSET=2000 tools/test-quiet.sh`): 9452 ok, 0 failed, 243 suites.
scenariolint 516 files 0 findings; `tools/preflight/run.sh --static` 0 findings; full preflight
`--changed` 7 scenarios 0 findings; `fullsuite.py --selftest` 0 failed. Not run in the game.
