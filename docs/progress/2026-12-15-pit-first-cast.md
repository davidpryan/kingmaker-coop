## 2026-12-15 — pit: the first run whose cast ran found nobody in a pit on the host; pit-count now says why (needs a rerun)

Nightly 2026-12-15 (main a7d7d9ee, q3f531f0b1010): `retry 10 H pit-count 1 -> fail: wanted at least 1; 0 in a pit here` (step
120 [pit:17]) and the same on C. The three runs before were hollow ("Amiri cannot use CreatePit now"); this was the first where
`H ability-use {caster} CreatePit at enemy` gave an order. The host itself had nobody in a pit, so this is not a sync fault;
the chunk kept nothing more, so the cause is not decided:

1. the cast never ran (the fight's start: the party AI gives the caster an attack, or an auto-pause holds the game: both seen in
   roundsave runs q930002 and q886);
2. the pit came but the target was not under it (moved, or killed by the party: the kobold was not immortal);
3. the pit ended before the checks (CreatePit: 1 + caster level rounds, ContextRankConfig OnePlusDivStep; ability-add casts at
   caster level 1, so about 12 s; the checks run 6 to 16 s after the order). Read in the blueprint dump; AreaEffectPit.OnUnitEnter
   puts every unit that enters into UnitPartInPit with no save (2.1.7b IL).

- `pit-count` failing now says what is here: paused or running, mode, combat, pit areas (live AreaEffectEntityData whose
  blueprint has AreaEffectPit) and units inside, the spawned unit alive/dead and its distance to the nearest pit, and a verdict
  (game-free `src/Pitwhy.cs`, `tests/PitwhyTest.cs` 5 checks).
- Scenario (set-up hardening as roundsave): the spawned kobold is immortal on the line after the spawn, both copies' auto-pause
  off, all put back by "always" lines; immortality is taken off before the kill.
- No lint or triage rule: the cause is not known yet.

Game members verified (2.1.7b IL, compiled in the real build): Game.State.AreaEffects, AreaEffectEntityData.IsEnded/Blueprint/
UnitsInside/Position, AreaEffectPit (Kingmaker.UnitLogic.Abilities.Components.AreaEffects), AreaEffectPit.OnUnitEnter. Guessed:
which of the three causes it was.
Ran: PitwhyTest; scenariolint 560 files 0 findings; real build (build-mcs, coretypes ok); whole suite (line in the PR). Not run in the game.
PC rerun: pit. Bring back the `H ability-use` line, both `pit-count` lines (the "here:" part) and the host log around the cast.
