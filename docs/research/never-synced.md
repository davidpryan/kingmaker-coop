# Game state that never syncs: an audit (2026-12-11)

Question: what state does the game keep that the mod never sends, of the same shape as the negative-levels bug (PR 950:
the buff was copied, the `UnitPartNegativeLevels` entry behind it never was)?

Method (game-free, rerun with `tools/neversynced/run.sh /mnt/project-files/gamelibs`): Mono.Cecil over the 2.1.7b
`Assembly-CSharp.dll` lists (1) every `UnitPart`/`EntityPart` type with its `[JsonProperty]` members and the code that
creates it, and (2) every `BlueprintComponent` with `[JsonProperty]` members: data a fact keeps per instance (it is
written into `Fact.m_ComponentsData` at save time), which the corrections cannot carry because `MatchBuffs` copies a buff
by blueprint only (a fresh `AddBuff` starts that data afresh). Use counts come from `docs/risks/game-data-types.md`.
Each candidate was then checked against `src/` (grep), the snapshot (`UnitSnapshot`), the state-check keys and
`docs/generated/features.md`, and its writers were read in the IL (ikdasm). Tags: **[IL]** read in the game's code,
**[code]** read in the mod, **[guess]**.

Key fact behind most rows **[IL][code]**: a joined copy skips `RuleDealDamage.OnTrigger` (`OutcomePrefix`, Main.cs) and
takes the host's `Damage` from the snapshot. Everything that rule changes *besides* `Damage` never changes on a joined
copy unless something else sends it.

## Ranked gaps

Risk = how often it comes up in play x how visible or harmful the difference is.

| # | State | Where it lives [IL] | Covered before? [code] | Risk | Done |
|---|---|---|---|---|---|
| 1 | **Temporary hit points** (False Life, Aid, Vampiric Touch's caster, Heroism-like feats; 24 buff blueprints in the library) | `TemporaryHitPoints*` components: private `m_Modifier` on `Stats.TemporaryHitPoints`; `ModifiableValueTemporaryHitPoints.HandleDamage` takes damage from `ModValue`, only from `RuleDealDamage.OnTrigger` | No: the buff is copied, the remaining amount never. A joined copy showed the full amount for the whole spell (hours for False Life). Aid's `1d8 + CL` is also rolled on each copy separately, so even the starting amount differs | **High** (common spells, on every HP bar) | switch `factdata` |
| 2 | **Damage-resistance pools** (Stoneskin, Protection from Energy, Resist Energy, Abjuration wizard's absorption; 418 component uses) | `AddDamageResistanceBase.m_RemainPool`, spent by `OnSpendPool` in the damage rule; the fact is removed when it reaches 0 (that removal does reach joined copies, through `MatchBuffs`) | No: full on a joined copy until the host's buff ends. Wrong in the tooltip, and wrong for a joined player who carries on alone or becomes host (`solobackup`, rehost) | **Medium** | switch `factdata` |
| 3 | **Kineticist burn** (player kineticists, Kalikke) | `UnitPartKineticist.AcceptedBurn` (private setter); taken by each copy's own run of a cast (`AbilityKineticist`, `AbilityAcceptBurnOnCast`, `ContextActionAcceptBurn`), healed by `ContextActionHealBurn`, cleared on rest (`KineticistController.HandleUnitRest`, raised by `RestController.ApplyRest`, so the copied rest clears it too) | No sync and no state-check key. Burn decides on that copy whether a blast can be used at all (`LeftBurnThisRound`, `MaxBurn`); a refused or fizzled cast on one copy leaves them apart for the rest of the day | **Medium** | switch `factdata` |
| 4 | Poison progress (`BuffPoisonStatDamage`: ticks, saves passed, bonus DC; 66 uses) | per-fact data | The stat damage is the host's (`statdamage`), the poison's end follows the host's buff list | Low | no |
| 5 | Regeneration suppressed by fire/acid (`AddEffectRegeneration.m_RegenerationActive`, `m_DisableTimestamp`; trolls) | per-fact data | Hit points and deaths are the host's (`hpgap`, snapshot); only the joined copy's own regeneration tick is cosmetic | Low | no |
| 6 | Grapple and swallow-whole links (done in the second audit, below) (`UnitPartGrappleInitiator/Target`, `UnitPartSwallowed/SwallowWhole`) | unit parts holding the other unit and the buff | Not named in `src/`. The grappled/swallowed buffs are copied bare, so a joined copy has the condition without the part (break-free attempts are host's anyway) | Low-Medium (few monsters; not seen in a run) | no: needs a grappling enemy in a fixture to test |
| 7 | Sticky touch charge (`UnitPartTouch`: the held touch spell) | unit part | A joined player's held charge is the joined copy's own; the host's discharge is not sent | Low | no |
| 8 | Kingdom-buff daily triggers (`EveryDayTrigger.m_LastTrigger`, 105 uses) | per-fact data on kingdom buffs (`IKingdomDayHandler`) | Kingdom days run on the host only; joined values are repaired (`kingdom`, `kingdomdeep`) | Low | no |
| 9 | Once-only area triggers (`ActivateTrigger.m_AlreadyTriggered`, 682) and `RestTrigger` | per-fact data | Firings go on the host decision channel (`docs/sync-lessons.md`); `docs/risks/blueprint-scan-state.md` S5 | covered elsewhere | no |

Checked and found covered (no gap): negative levels (`neglsync`), weariness (`buildcheck` + rest), confusion, pit,
mirror image, dual companions, vendors, summons and pets, spell resistance rolls, alignment, ability uses and spell slots
(`castcheck`, `castfix`), stealth, the fact-application bookkeeping components (`AddFacts`, `AddClassLevels`,
`AddFeatureIfHasFact`, ...: rebuilt from facts the corrections already carry), and parts rebuilt by their facts on
activation (concealment, damage reduction lists, fortification, size, metamagic, magus, forbidden spellbooks).

Player and area state (`Player` members, kingdom, quests, flags, dialog history, script zones, map objects, camp,
encounter timers) is compared by the existing state-check keys and the switches `kingdomdeep`, `restdrift`,
`dialoghist`, `zonecheck`, `objcheck`, `mapcheck`; `RespecsUsed` is only in the report-only state hash (off by
default): low risk (a respec is a menu action on the host's copy).

## What was built

Switch **`factdata`** (both copies, must match, on by default; `src/Factdata.cs`, game part
`src/Game/GameBridge.Factdata.cs`, test `tests/FactdataTest.cs`): rows 1-3. The host sends per party member and per
unit in combat the remaining temporary hit points and pool of each buff component and the accepted burn; a joined copy
sets its own to the host's when they differ two looks running. Topic `factdata`, resent every 15 s for the party and in
full when a player arrives or loads (up to 4 players). Scenario `tests/scenarios/fact-data.txt` (never run in the game).

Not done here, as follow-ups: row 6 (needs a grapple fixture) and a state-check key for burn and temporary hit points so
drift without the switch is reported (`info.party.<who>.factdata`).

## Second audit (2026-12-11, later): every hooked method a joined copy skips, and the other systems

Method: the 238 game methods in `hooks/hooks-2.1.7b.txt` were split in three; for each one a prefix skips or replaces on
a joined copy, its IL was read for what else it writes (fields, parts, events), and that was checked against the
snapshot, the topics in `src/Topicdrift.cs` and the state-check keys. A fourth sweep went through grapple and
swallow-whole, items, unit descriptor, `Player`, kingdom and area save data.

Result: nothing else of the size of the damage rule. `RuleDealDamage.OnTrigger`'s other listeners (`IDamageHandler`) are
UI, sound and the health triggers (`healthtrig`). Ranked, with what was done:

| # | State | Finding | Risk | Done |
|---|---|---|---|---|
| 10 | Grapple and swallow-whole conditions | `UnitPartGrappleTarget.Init` adds `CantMove` with no buff, `UnitPartGrappleInitiator.Init` `CantAct` and `CantMove`, `UnitPartSwallowed.Init` those two plus `State.IsUntargetable` [IL]. Joined copies got the buffs (MatchBuffs), never the parts, so a grappled or swallowed character could still walk and act there, and a swallowed one stayed targetable. Sources: Shambling Mound, Autumn Golem, Mimic Ooze, Purple Worm, the kineticist's Grappling Infusion | Medium (rare, severe) | `factdata` "hold.*" keys: the joined copy holds the same conditions while the host's part does |
| 11 | Buff flags on copied buffs | `ContextActionApplyBuff.RunAction` sets `IsFromSpell`, `IsNotDispelable`, `SourceAreaEffectId` [IL]; `MatchBuffs` adds the buff without them | Low: dispels are the host's (`dispelhost`), area buffs follow `areafollow` | `factdata` `<guid>.f0` (bit 1 from a spell, bit 2 not dispelable). `SourceAreaEffectId` not copied: an area's id differs per copy and `areafollow` already ties the buff to the area |
| 12 | Stealth spotters | `UnitStealth.SpottedBy` is never filled on a joined copy (`stealthhost` copies `IsInStealth` only) [IL] | Low: spotted markers and barks only | `factdata` `spot.<unit>` presence keys: the joined copy adds or removes the host's spotters (`AddSpottedBy`, `m_SpottedBy`) |
| 13 | Enemy spell slots and ability uses | spent on the host only; `castcheck` covers the party [code] | Low: matters only after a host change | Partly: `factdata` `r.<resource>` copies ability resources of enemies in combat. Enemy spell slots not copied: they live in each spellbook's slot arrays, and only matter if the host changes mid-fight, which the host-change thread owns |
| 14 | Poison and save-or-die counters (`m_TicksPassed`, `m_SavesSucceeded`, `m_StackDC`) | skipped with the round saves (`roundsavehost`) [IL] | Low: the host decides and ends the buff | `factdata` `<guid>.k<n>` counters on the poison, save-or-die, save-each-round, afterbuff and damage-each-round components |
| 15 | `MarkedForDeath` from stat damage to 0 | `RuleDealStatDamage` skipped (`statdamage`) [IL] | Low: the death comes with the snapshot | `factdata` `mfd` presence key |
| 16 | Companion alignment, `RespecsUsed`, formations, map-object effects (`FxActive`), `FreeformData`, perception roll ranks, guard detected sets, `TimedObjectiveTrigger.DidTrigger` | per copy, not compared [code] | Low or cosmetic | Partly: companion alignment (`al.x`/`al.y`, the main character's has its own `alignsync`) and `RespecsUsed` (`#player` line) follow the host. Left: formations (each player's own choice), `FxActive` and `FreeformData` (visual or script-local), perception roll ranks and guard detected sets (re-rolled on each copy; the outcome they lead to is the host's), `DidTrigger` (the objective it fires is synced by the quest rules) |

Checked and wrong on a closer look: timed item enchantments (`ItemEnchantment.IsTemporary` does exist in 2.1.7b, so
`itemenchant` leaves temporary ones to the buffs that make them) and non-lethal damage (no damage rule writes
`Stats.DamageNonLethal` in 2.1.7b; it comes from fact modifiers, which the buff copying carries) [IL].
