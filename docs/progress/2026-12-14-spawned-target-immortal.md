## 2026-12-14 — spawned enemy dead before the step: immortal right after the spawn (roundsave, savebuff)

Nightly 2026-12-13 (main 11944100), chunk q70d844631014: `roundsave` failed at `H area-immortal spawned` ("Kobold
Sentinel ... can be killed now; it is dead") and `savebuff` at `ability-buffs spawned Sleep expect on` ("[dead, hp -3"). Both
spawn a kobold 8-12 m from the party, then wait and unpause about 4 s before anything protects it: the party fought it
and killed it. A set-up fault, not a sync bug. `gaze-random-pick`, which passed in the same run (q70d844631029), puts
`H area-immortal spawned` on the line right after the spawn; the five scenarios with the same gap now do too:
roundsave, savedie (immortal moved up), savebuff, buffparams, timed-buff-clock (immortal added; each has `always H cleanup`).

Checks added (every mistake becomes a check): scenariolint rule `immortal-late` (a wait/unpause between `H spawn enemy` and
`area-immortal spawned`, or `ability-buffs spawned ... expect on` with no immortal at all; 5 selftest cases; it found the
five above, 0 findings after), and triage label `spawned-target-dead` (testdata `q70d844631014-spawned.out`).
Guessed, not checked: that the invulnerability cheat buff (`BlueprintRoot.Cheats.Iddqd`) lets Sleep and Hold Person land;
if it refuses them, `ability-buffs ... expect on` fails with the kobold alive, which tells.
Ran: scenariolint 560 files 0 findings, its selftest, triage selftest, preflight --static and the full preflight on the
5 changed scenarios (0 findings). PC: rerun roundsave, savebuff, savedie, buffparams, timed-buff-clock.
