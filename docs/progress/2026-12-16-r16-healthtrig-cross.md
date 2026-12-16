# 2026-12-16 r16: healthtrig-hit cross hits until the threshold is crossed (TEST-FAULT)

PC job 2026-12-16-r15-rerun (main c53d859e), healthtrig on ch3-soul-jars: the host's step said
"healthtrig-hit cross -> ok: 52 damage to Cephal Lorentus, crossing 80 % ...; hit points left 222 of 257". 257 - 222 = 35: the
unit took 35 of the 52 asked and stayed over the 80 % threshold (205.6), so the game's own test [IL 2.1.7b
UnitHealthTrigger.HandleDamageDealt: HPLeft + Damage >= t and HPLeft < t] never passed, nothing ran on the host, and
"healthtrig-state sent 1" failed 15 s later ("sent 0 ... last: none"). Not a sync bug: the trigger had nothing to send.

Fix (bot): "cross" hits again while the unit stays at or over the threshold, at most 6 hits, each asking for what is still needed
scaled by how much of the last ask landed (src/Healthcross.cs NextAsk), and FAILs naming what was asked and taken when it never
crosses, instead of saying ok. Test: HealthcrossTest.Rehit (a fake unit that takes 35 of 52 crosses 80 % within 3 hits and not
55 %). Why only 35 of 52 landed is not known (guessed: a reduction of the unit's own). Not run in the game. PC rerun: healthtrig.
Bring back: `healthtrig-hit|healthtrig-state` lines of both copies.
