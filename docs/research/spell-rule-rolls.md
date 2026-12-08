# Spell-rule rolls on a joined copy: single-target SR, dispel, dying/stable, disease (research)

Question: does a joined copy roll its own result, and change state before the host's correction arrives?
Tags: [IL] read in Assembly-CSharp 2.1.7b with Cecil; [code] read in this repository; [data] counted from the
game's call graph; [guess] not seen in IL or in a run. Nothing here was run in the game.

## Mechanism that exists (for the fixes below)

- [code] Dice sync: `GameBridge.Attackroll.cs` opens a tape on `RuleAttackRoll.OnTrigger` (prefix), notes every
  `RulebookEvent.Dice.D(int,DiceType)` draw in the innermost tape (prefix/postfix), and the host sends tape + outcome
  on the decision channel (`src/Decisions.cs`, domain "attack", subject `from>to` in host ids). A joined copy asks the
  store at rule start and replays the draws; with no answer it rolls its own (never held); a differing outcome is
  forced through the private `Result` setter. Gate: `AtkRole` (host with 2+ players, or client with
  `Main.HostDecidesOutcomes`), switch `attackhost`.
- [code] `areahost` (`Areadecide.cs`, `GameBridge.Areadecide.cs`): prefix on private
  `AreaEffectEntityData.TryOvercomeSpellResistance(UnitEntityData)`, domain "areasr", client waits up to 1.5 s.
- [code] `savebuffhost` / `killhost` / `roundsavehost`: skip `ContextActionApplyBuff/RemoveBuff/KillTarget.RunAction`
  and `BuffStatusCondition/BuffSaveOrDieEachRound.OnNewRound` on a client when the host's corrections cover the unit.
  `OutcomePrefix`/`AbilOutcomePrefix` skip `RuleDealDamage`, `RuleHealDamage`, `RuleDealStatDamage`,
  `RuleHealStatDamage`. These skip the effect; they do not make the roll the host's.
- [data] Callers of `RulebookEvent.Dice.D*` outside kingdom/UI: RuleCastSpell, RuleCheckCastingDefensively,
  RuleCheckConcentration, RuleCalculateDamage, RuleHealDamage, RuleAttackRoll (+ParryData), RuleCachedPerceptionCheck,
  RuleCombatManeuver, RuleConcealmentCheck, RuleDealStatDamage, RuleDispelMagic, RuleEnterStealth, RuleInitiativeRoll,
  RuleRollD20, RuleRollDice, RuleSavingThrow, RuleSkillCheck, RuleSpellResistanceCheck, CombatAiData. No dice in
  UnitLifeController, no disease or stabilization type.

## 1. Single-target spell resistance (RuleSpellResistanceCheck) - GAP

- [IL] `AbilityExecutionController`-side: `AbilityExecutionProcess.DoApplyEffect(AbilityExecutionContext, TargetWrapper,
  AbilityApplyEffect)` builds `new RuleSpellResistanceCheck(context, target.Unit)`, triggers it via `Rulebook.Trigger`
  and, if `IsSpellResisted`, returns before `AbilityApplyEffect.Apply` (so no effect, no buff, no damage). The only
  other creator of the rule is `AreaEffectEntityData.TryOvercomeSpellResistance` (covered).
- [IL] `RuleSpellResistanceCheck.OnTrigger`: sets `TargetIsImmune`, `SpellPenetration` (caster level + additional),
  `SpellResistance` (`UnitPartSpellResistance.GetValue`), `Roll = Dice.D20`. One d20, only when the target has SR.
- [IL] The skipped-or-not effect is run by each copy independently, so a client that rolls low runs no spell effect
  for a target the host's roll let through, and the reverse (a debuff/damage the host's copy resisted shows here
  until a correction). Damage and heals are skipped on a client already (OutcomePrefix); buffs from the spell come
  through `savebuffhost` only inside save branches, and a plain buff action (`AbilityEffectRunAction` without a save)
  is not skipped. [guess] that those plain buffs are the visible mismatch; needs a run with a SR-having enemy.
- Fix (host-authoritative): reuse the attack tape. Prefix/postfix on `RuleSpellResistanceCheck.OnTrigger
  (RulebookEventContext)` with the same `_atkTapes` push and `Dice.D` hooks; domain "sr", subject
  `casterHostId>targetHostId>abilityBlueprintGuid`; value = the d20 draw + `IsSpellResisted`. Client forces the result
  via a reflection setter on the private `Roll`/outcome if its numbers differ. Extend `attackhost` (or add switch
  `srhost`, `.MustMatch()`). No hold needed (rule runs in one go), same as attacks. Do not touch `areahost`.

## 2. RuleDispelMagic - GAP

- [IL] Created in `ContextActionDispelMagic.TryDispelBuff` and `.TryDispelAreaEffect` (the three constructors: buff,
  area effect, both with `CheckType` and `StatType`). `TriggerRule` runs `OnTrigger`: `CheckRoll = Dice.D20` (case
  by `CheckType`), compares with DC; on `Success` it calls `Buff.Remove()` or `AreaEffectEntityData.ForceEnd()`
  directly inside the rule. On failure `ContextActionDispelMagic` runs `AddDispelMagicFailedTrigger.OnDispelFailed`.
- [IL] So the client changes state at once on its own dice (buff removed, area ended). Effects of the removed buff
  are undone here; the host's correction (buffs list: `MatchBuffs`, `buffends`) later re-adds a buff the host kept.
  [guess] the client sees the buff vanish and return; an area `ForceEnd` is not undone by `areafollow`, [guess] it
  re-spawns only with a save load.
- Fix: same tape mechanism on `RuleDispelMagic.OnTrigger`, domain "dispel", subject
  `casterHostId>targetHostId>buffBlueprintGuid|areaBlueprintGuid@x,z` (areas have no shared id; use
  `Areadecide.AreaKey`). The client must apply the host's `Success` before `OnTrigger` reaches `Buff.Remove`, so
  the replay of the d20 is not enough when DC or caster level differ: add a prefix that, on the client with a host
  answer of "fail", returns false after setting `CheckRoll`/`DC` fields by the setters and without removing; on
  "success" lets it run. Without an answer: skip removal on the client (the host's `buffends`/corrections remove it
  at most 1 s later), do not roll own. Switch: new `dispelhost` (both copies, `.MustMatch()`).

## 3. Stabilization / dying at negative HP - NO ROLL, covered

- [IL] The game has no dying or stabilization roll. `UnitLifeController.TickOnUnit` has no `Dice` call: it compares
  `Damage` with HP and Constitution (`Math.Max(...)`; death when damage reaches HP + Constitution, otherwise
  `SetLifeState`), honours `AllowDyingCondition` and `TryUseFerocity` (deterministic), and turns `MarkedForDeath` /
  `ForceKill` into death. No type named Stable, Stabilize, Bleed or Dying besides `AllowDyingCondition`.
- [code] The state follows damage, which the client does not apply (`OutcomePrefix`) and takes from snapshots; the
  only own-dice death paths (`MarkedForDeath`) are covered by `killhost` and `visiblehold`. `deathdoor` covers the mark.
  Death's door (`ContextActionRemoveDeathDoor`) has no dice here. Verdict: covered, no new hook. [guess] a client can
  still go unconscious a moment early/late if its own HP differs; that is snapshot lag, not a roll.

## 4. Disease / affliction saves - PARTLY, gap for poison-style buffs

- [IL] There is no disease type. The game's repeating save-and-damage buff is
  `Kingmaker.Designers.Mechanics.Buffs.BuffPoisonStatDamage` (fields `Stat`, `Value`, `Ticks`, `SuccesfullSaves`,
  `SaveType`, `m_BonusDC`). `OnNewRound()` builds `RuleSavingThrow(unit, SaveType, bonus)`, triggers it with
  `Game.Rulebook.TriggerEvent`, deals `RuleDealStatDamage` on failure, counts `m_SavesSucceeded`, and calls
  `Buff.Remove()` when saves or ticks run out. [guess] diseases and poisons in the blueprints use this component
  (no blueprints available here to check).
- [code] `RuleDealStatDamage` is skipped on a client (`AbilOutcomePrefix`), but `BuffPoisonStatDamage.OnNewRound` is
  not hooked (roundsave hooks only `BuffStatusCondition` and `BuffSaveOrDieEachRound`), so a client rolls its own
  save, counts its own `m_SavesSucceeded` and ends its own copy of the buff early or late. Initial application goes
  through `ContextActionApplyBuff` inside a save branch (covered by `savebuffhost` while the buff list is carried).
  The buff's `m_BonusDC` is also lost on a copied buff (`buffparams` carries caster level/DC only) [guess].
- Fix: add `BuffPoisonStatDamage.OnNewRound` to `InstallRoundsaveHooks` with the same prefix as
  `RoundsaveStatusPrefix` (skip on a client when `RoundsaveRule.BuffsCovered(unit)`); the host's buff removal arrives
  by correction/`buffends`. Extend switch `roundsavehost`; add a stat-damage/ticks counter comparison only if wanted.

## Summary

| Rule | Joined copy rolls own? | State changed before correction? | Status | Fix point |
|---|---|---|---|---|
| single-target SR | yes | yes (effect skipped or run) | gap | tape on `RuleSpellResistanceCheck.OnTrigger`, `attackhost` family |
| RuleDispelMagic | yes | yes (Buff.Remove, area ForceEnd) | gap | prefix+tape on `RuleDispelMagic.OnTrigger`, new `dispelhost` |
| dying/stable | no roll exists | by snapshot only | covered | none |
| disease/poison saves | yes (`BuffPoisonStatDamage.OnNewRound`) | yes (buff ends, counters) | gap | `roundsavehost` hook on `OnNewRound` |
