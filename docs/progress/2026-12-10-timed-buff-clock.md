# 2026-12-10 timed-buff-clock: two test faults from its first run (round 2, q931x001)

- "C ability-buffs spawned HoldPerson expect on" failed although the joined copy had copied HoldPersonBuff at once
  ("Copied buff from host"): a copied buff is added under the target's own context (MatchBuffs / BuffparamsAdd), so it
  has no `Context.SourceAbility`, and ability-buffs counted only buffs whose source ability is the one asked. On a
  joined copy it now also counts a buff with no source ability whose blueprint is one the ability applies
  (ContextActionApplyBuff anywhere in its AbilityEffectRunAction lists, nested lists found by their ActionList fields).
- "C clock-offset within 5" failed at -899.9 s ("not in ordinary play"): `cleanup fight` leaves the game paused and
  the joined copy's clock jump waits for ordinary play by design (ClockJump). The scenario unpauses after clock-ahead.

Ran: tools/test-quiet.sh whole suite (9616 ok, 0 failed); real build with the game libraries, coretypes ok;
scenariolint 0 findings. Not yet run in the game: rerun timed-buff-clock.
