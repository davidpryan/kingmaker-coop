# Full suite
3ed859bc dlc2-hire-4: a party member missing from play here is story.party's, not a units resend (src/Partyheld.cs) (#1081)
5 of 5 scenarios run so far; 2 left out; pairs 1,2, at most 4 copies
FAIL 2, PASS 3

## HUNG-OR-CRASHED

## FAIL
- hour-of-rage-late [qf76ad1d51001] 35/1/9 FAIL step 175 [hour-of-rage-late:27]: expect-instep 90 -> ok State check: in step with the host (89 values) RESYNCED: 1 automatic resend(s) from the host since the last check (last: units for units.oneSided) -- in step only after an automatic resend: the live sync missed a change (see the DESYNC lines and diff-*.txt)
- twins-taldor-leave [qf76ad1d51002] 67/2/0 FAIL step 53 [twins-taldor-leave:39]: expect-instep 120 -> C1: ok State check: in step with the host (71 values) RESYNCED: 1 automatic resend(s) from the host since the last check (last: units, xp, eq for party.Kalikke_Companion.dead, party.Kalikke_Companion.level, party.Kalikke_Companion.xp, party.Kalikke_Companion.pos, party.Kalikke_Companion.damage, party.Kalikke_Companion.door) -- in step only

## NOT-RUN

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)
- load-combat-save [qf76ad1d51001] 35/0/28 SKIP step 46 [load-combat-save:37]: H pick mine 0 owned H -> skip: no party member like '0' controlled by the host (party: Vyleen=C, Valerie=H, Amiri=H, Linzi=H, Harrim=H, Ekundayo=H, Dog=H)

## Skip reasons (first per scenario)
- 1 x no party member like '0' controlled by the host (party: Vyleen=C, Valerie=H, Amiri=H, Linz

## Left out
- hour-of-rage-late-4: pair first: hour-of-rage-late runs in this run; the table follows once it passes (KC_PAIR_FIRST=0 or --full runs both)
- twins-switch-4: pair first: twins-switch runs in this run; the table follows once it passes (KC_PAIR_FIRST=0 or --full runs both)
