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
| 6 | Grapple and swallow-whole links (`UnitPartGrappleInitiator/Target`, `UnitPartSwallowed/SwallowWhole`) | unit parts holding the other unit and the buff | Not named in `src/`. The grappled/swallowed buffs are copied bare, so a joined copy has the condition without the part (break-free attempts are host's anyway) | Low-Medium (few monsters; not seen in a run) | no: needs a grappling enemy in a fixture to test |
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
