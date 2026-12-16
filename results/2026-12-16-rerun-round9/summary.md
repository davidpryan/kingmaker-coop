# Full suite
3f22df2b build-prologue-hall: end the mansion's arrival fight before the save; scenariolint arrival-fight, triage save-in-combat (#1071)
14 of 13 scenarios run so far; 0 left out; pairs 1,2, at most 4 copies
FAIL 5, PASS 9

## HUNG-OR-CRASHED

## FAIL
- dlc2-hire-4 [q34eb11561014] 57/3/0 FAIL step 49 [dlc2-hire-4:35]: expect-instep 120 -> C1: ok State check: in step with the host (80 values) RESYNCED: 1 automatic resend(s) from the host since the last check (last: units, xp, eq for units.oneSided, party.CustomCompanion~ea7c494b.dead, party.CustomCompanion~ea7c494b.level, party.CustomCompanion~ea7c494b.xp, party.CustomCompanion~ea7c494b.pos, party.CustomCompanion~ea7c494b.damage) -
- hour-of-rage-late [q34eb11561004] 41/3/0 FAIL step 34 [hour-of-rage-late:21]: expect-min = 0 H -> host '(no '=')' (wanted at least 0)
- hour-of-rage-late-4 [q34eb11561011] 93/5/0 FAIL step 43 [hour-of-rage-late-4:29]: expect-min = 0 H -> host '(no '=')' (wanted at least 0)
- sr-wait [q34eb11561008] 30/1/0 FAIL step 37 [sr-wait:28]: C rolls-stats expect-sr-own 0 -> fail: 2 spell resistance check(s) rolled their own (at most 0): joined: sr sent 0 forced 0 own 2 agreed 0; sr seen 2 (no roll 0); dispel seen 0 (no subject 0) sent 0 own 0 blocked 0; dcue sent 0 used 0 own 0; srwait at once 0, held 2 (result came 0, timed out 2, dropped 0, full 0), waiting 0, longest 0 ms; area scripts seen 0, held 0, tim
- twins-taldor-leave [q34eb11561012] 67/2/0 FAIL step 53 [twins-taldor-leave:39]: expect-instep 120 -> C1: differs State check: 12 of 71 values differ in party 9, story 3 - story.levels: host=9 here=14; story.party: host=94bb5124 here=584fe177; story.roster: host=63df7d74 here=80340dba; party.Kalikke_Companion.dead: host=(none) here=False; party.Kalikke_Companion.level: host=(none) here=5; party.Kalikke_Companion.xp: host=(none) here=15000;

## NOT-RUN

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)
- load-combat-save [q34eb11561010] 16/0/32 SKIP step 24 [load-combat-save:15]: retry 60 H own-save combatplain in-combat -> skip: the game refuses to save in combat (SaveManager.IsSaveAllowed is false); no combat save was made and nothing is left waiting
- prologue-hallway-trap [q34eb11561002] 4/0/16 SKIP step 13 [prologue-hallway-trap:3]: H need trap 1 -> skip: no trap within 40 m of Valerie in JamandisMansion

## Skip reasons (first per scenario)
- 1 x no trap within 40 m of Valerie in JamandisMansion
- 1 x the game refuses to save in combat (SaveManager.IsSaveAllowed is false); no combat save wa

## Left out
