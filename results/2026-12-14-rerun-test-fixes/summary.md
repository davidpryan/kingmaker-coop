# Full suite
69701360 Guards against set-up faults: scenariolint scene-object-unguarded and wider option-not-restored, triage SETUP-ERROR split, cloud-check step 7, scenario-authoring rules (#1005)
17 of 17 scenarios run so far; 0 left out; pairs 1,2, at most 4 copies
FAIL 3, PASS 11, SKIPPED 3

## HUNG-OR-CRASHED

## FAIL
- ch1-end-chapter-switch [q124bc8221001] 32/4/0 FAIL step 31 [ch1-end-chapter-switch:21]: retry 30 H answer Answer_0023 walk -> fail: not yet: no answer 'Answer_0023' offered here (4 offered in 'OlegDialog_OTPnormal' at cue Cue_0004: Answer_0006, Answer_0020, Answer_0026, Answer_0019) (try 15)
- ch6-house-mirrors [q124bc8221002] 17/1/64 FAIL step 375 [ch6-house-mirrors:10]: retry 10 H dialog-state open -> fail: no conversation is open here (it ended at once or never began); cue none (mode Default, mirrored 0, out of step 0, checks sent 2 forced 0, in combat False, trading False, starts replayed 0, given up 0) (try 5)
- dungeon-hub-rest [q124bc8221001] 4/1/25 FAIL step 225 [dungeon-hub-rest:3]: H hurt 0 5 -> fail: Valerie does not belong to this player

## NOT-RUN

## NO-STEPS

## SKIPPED
- dungeon-deeper [q124bc8221001] 0/0/17 SKIP step 191 [dungeon-deeper:0]: H dungeon-fingerprint -> not run: no save named 'Coop fixture dungeon-stage' in this copy's save folder (make one with `H fixture-save dungeon-stage` at that point of a test copy's game); 49 save file(s) in the folder; fixture tags there: ch1-companions, ch1-end, ch1-oleg-defence, ch1-olegs, ch1-road, ch1-stag-fort, ch1-stag-lord, ch1-stag-lord-end, ch1-thornford,
- dungeon-pack-loot [q124bc8221001] 0/0/26 SKIP step 269 [dungeon-pack-loot:0]: H dungeon-fingerprint -> not run: no save named 'Coop fixture dungeon-stage' in this copy's save folder (make one with `H fixture-save dungeon-stage` at that point of a test copy's game); 49 save file(s) in the folder; fixture tags there: ch1-companions, ch1-end, ch1-oleg-defence, ch1-olegs, ch1-road, ch1-stag-fort, ch1-stag-lord, ch1-stag-lord-end, ch1-thornfo
- dungeon-shrine [q124bc8221001] 0/0/18 SKIP step 310 [dungeon-shrine:0]: H pick mine 0 -> not run: no save named 'Coop fixture dungeon-stage' in this copy's save folder (make one with `H fixture-save dungeon-stage` at that point of a test copy's game); 49 save file(s) in the folder; fixture tags there: ch1-companions, ch1-end, ch1-oleg-defence, ch1-olegs, ch1-road, ch1-stag-fort, ch1-stag-lord, ch1-stag-lord-end, ch1-thornford, ch1-tus

## HOLLOW (passed with skipped steps: not proof, fix the set-up)
- ch5-bard-defection-4 [q124bc8221003] 10/0/63 SKIP step 15 [ch5-bard-defection-4:5]: H pick c 3|any owned H not-main -> skip: no party member like '3|any' controlled by the host (party: Vyleen=C2, Valerie=C, Amiri=C3, Linzi=C, Harrim=C3, Ekundayo=C, Dog=C)
- ch5-war-clock [q124bc8221001] 44/0/44 SKIP step 114 [ch5-war-clock:50]: H kingdom-roll PitaxInfluence -> skip: PitaxInfluenceI has not started (an advisor starts with the next kingdom day: `H kingdom-day 1`)
- ch6-house-bosses [q124bc8221002] 104/0/7 SKIP step 135 [ch6-house-bosses:122]: retry 20 C confusion-state {mine} follows if-host -> skip: the host has sent no confusion round and this copy is not confused: nobody was confused here (nothing to follow); Valerie: confused no, state none, orders free (PreventDirectControl 0), order none, host round none yet
- ch6-house-companions [q124bc8221002] 62/0/29 SKIP step 227 [ch6-house-companions:70]: H answer 0 if-open -> skip: no conversation is open here (an earlier answer ended it or opened the trade window)

## Skip reasons (first per scenario)
- 1 x PitaxInfluenceI has not started (an advisor starts with the next kingdom day: `H kingdom-d
- 1 x the host has sent no confusion round and this copy is not confused: nobody was confused he
- 1 x no conversation is open here (an earlier answer ended it or opened the trade window)
- 1 x no party member like '3|any' controlled by the host (party: Vyleen=C2, Valerie=C, Amiri=C3

## Left out
