## 2026-12-10 — roundsave: Hold Person cast from inside its range; lint rule `cast-walk`

Verify round 1 (q930002, Windows, turn-based and auto-pause off) failed `roundsave` at `retry 20 H ability-buffs spawned
HoldPerson expect on`: the kobold had 0 buffs from Hold Person **on the host**, and `roundsave-state expect left` on the
joined copy failed after it only because no hold ever existed. Not a sync bug: a scenario fault.

What the host log shows: Amiri was ordered to cast at a kobold 24.1 m away (23:53:50.2). Hold Person's range is Medium
(blueprint dump; about 12 m), so she walked; the fight began on the way (23:53:55.8, the kobold noticed the party) and 0.4 s
later the party AI gave her a `UnitAttack` (`Order for Amiri - UnitAttack [ai]`): her cast order was gone, no cast ran.
The 24 m came from run G (2026-12-08), meant to stop the party killing the target before a round passed; `area-immortal`
(2026-12-09) does that now, so the distance only cost the cast. Why the order ended (interrupted at the fight's start, or
dropped otherwise) is not read in the game code; the walk is what made it possible.

Changes (no game run yet):
- `tests/scenarios/roundsave.txt`: spawn the target 8 m from the caster, inside the range.
- `tools/scenariolint/lint.py`: rule `cast-walk`: `ability-use <m> <ability> at spawned|enemy` after `spawn ... near <m>
  dist <d>` with d beyond the ability's range (table `CAST_RANGE`; unknown abilities taken at Long, 15.2 m) is a finding.
  Five selftest cases; the two that must find it failed before the rule. Only roundsave hit it.
- Side note, not changed: the joined copy logs "Amiri: could not find ability ..." for the relayed cast order, since
  `ability-add` ran on the host only. Harmless (the host's result is copied), but noisy.

Checks: scenariolint selftest 43/0 and all 534 scenarios 0 findings; preflight on roundsave 0 findings; whole suite
(tools/test-quiet.sh) 9571 ok, 0 failed. Rerun on the PC: `roundsave` only.
