# Full suite
40acee6f triage test data: kingdom-finish is save-in-kingdom (PRs 1023 and 1028 met) (#1032)
19 of 19 scenarios run so far; 1 left out; pairs 1,2, at most 4 copies
FAIL 5, PASS 14

## HUNG-OR-CRASHED

## FAIL
- ch5-dream-party [q31f34fd21004] 62/2/0 FAIL step 50 [ch5-dream-party:40]: H owner-is 2 C2 -> fail: Harrim is controlled by Pe01780a4, not C2
- ch6-house-mirrors [q31f34fd21001] 71/1/16 FAIL step 360 [ch6-house-mirrors:52]: expect-same flags -> host '(no 'flags')', client '(no 'flags')'
- fuzz-talk [q31f34fd21001] 4/1/15 FAIL step 209 [fuzz-talk:0]: H need talker $unit -> fail: no party member '$unit'
- n-drop-map [q31f34fd21004] 23/1/0 FAIL step 89 [n-drop-map:16]: retry 180 H map-state arrived -> fail: not on the world map (in SE_TutorialEncounter, mode Default, in combat no, world-map encounter no) (try 85)
- savebuff [q31f34fd21002] 30/1/0 FAIL step 236 [savebuff:30]: retry 20 H ability-buffs spawned Sleep expect on -> fail: Kobold Sentinel has 0 buff(s) from Sleep here [alive, hp 18, game running, mode Default, 5 buff(s) of all kinds] (try 10)

## NOT-RUN

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)
- buffparams [q31f34fd21002] 18/0/8 SKIP step 28 [buffparams:19]: H ability-use 2 HoldPerson at spawned -> skip: Amiri cannot use HoldPerson now
- ch1-end-chapter-switch-4 [q31f34fd21003] 14/0/41 SKIP step 16 [ch1-end-chapter-switch-4:5]: H pick c 3|any owned H not-main -> skip: no party member like '3|any' controlled by the host (party: Vyleen=C, Valerie=C, Amiri=C2, Linzi=C, Harrim=C2, Ekundayo=C2, Dog=C2)
- ch1-oleg-defence-4 [q31f34fd21003] 11/0/31 SKIP step 90 [ch1-oleg-defence-4:5]: H pick c 3|any owned H not-main -> skip: no party member like '3|any' controlled by the host (party: Vyleen=C, Valerie=C, Amiri=C2, Linzi=C, Harrim=C2, Ekundayo=C2, Dog=C2)
- dialog-cue [q31f34fd21002] 15/0/9 SKIP step 101 [dialog-cue:12]: H answer 0 if-open -> skip: no conversation is open here (an earlier answer ended it or opened the trade window)
- dungeon-hub-rest [q31f34fd21001] 5/0/25 SKIP step 171 [dungeon-hub-rest:5]: H calendar-print -> skip: no kingdom founded on this copy (the calendar is the kingdom's day)
- roundsave [q31f34fd21002] 22/0/8 SKIP step 181 [roundsave:18]: H ability-use 2 HoldPerson at spawned -> skip: Amiri cannot use HoldPerson now
- timed-buff-clock [q31f34fd21001] 18/0/12 SKIP step 28 [timed-buff-clock:19]: H ability-use 2 HoldPerson at spawned -> skip: Amiri cannot use HoldPerson now

## Skip reasons (first per scenario)
- 3 x Amiri cannot use HoldPerson now
- 2 x no party member like '3|any' controlled by the host (party: Vyleen=C, Valerie=C, Amiri=C2,
- 1 x no conversation is open here (an earlier answer ended it or opened the trade window)
- 1 x no kingdom founded on this copy (the calendar is the kingdom's day)

## Left out
- field-dialog: needs a field trip set up first
