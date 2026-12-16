# Full suite
b891e99f hour-of-rage-late(-4): the gate's pool must reach 0; pool-state expect, kill-pool with-hidden; lint pool-trigger-unemptied (#1076)
6 of 6 scenarios run so far; 1 left out; pairs 1,2, at most 4 copies
FAIL 4, PASS 2

## HUNG-OR-CRASHED

## FAIL
- dlc2-hire-4 [q0d138bdf1003] 57/3/0 FAIL step 49 [dlc2-hire-4:35]: expect-instep 120 -> C1: ok State check: in step with the host (80 values) RESYNCED: 1 automatic resend(s) from the host since the last check (last: units, xp, eq for units.oneSided, party.CustomCompanion~741c2f18.dead, party.CustomCompanion~741c2f18.level, party.CustomCompanion~741c2f18.xp, party.CustomCompanion~741c2f18.pos, party.CustomCompanion~741c2f18.damage) -
- hour-of-rage-late [q0d138bdf1001] 40/5/0 FAIL step 202 [hour-of-rage-late:19]: retry 20 H pool-state BarbarianGateDefenders expect 0 -> fail: wanted 0 member(s), the pool holds 1 (living in game 1, hidden 0, dead 0); pool BarbarianGateDefenders members 1 dd3c2896 (living in game 1, hidden 0, dead 0) | joined here 0, pool not found 0 (try 10)
- load-combat-save [q0d138bdf1001] 24/2/38 FAIL step 22 [load-combat-save:13]: H combat-state out -> fail: wanted out of combat; the party is in combat in OlegsTradingPost, 2 living enemies in combat here
- twins-taldor-leave [q0d138bdf1002] 67/2/0 FAIL step 53 [twins-taldor-leave:39]: expect-instep 120 -> C1: differs State check: 12 of 71 values differ in party 9, story 3 - story.levels: host=9 here=14; story.party: host=94bb5124 here=eeb9f0e7; story.roster: host=fb989d51 here=39400fd3; party.Kalikke_Companion.dead: host=(none) here=False; party.Kalikke_Companion.level: host=(none) here=5; party.Kalikke_Companion.xp: host=(none) here=15000;

## NOT-RUN

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)

## Skip reasons (first per scenario)

## Left out
- hour-of-rage-late-4: pair first: hour-of-rage-late runs in this run; the table follows once it passes (KC_PAIR_FIRST=0 or --full runs both)
