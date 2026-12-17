# Full suite
48600ac0 Scenarios for the coverage gaps: untriggered switches, thin 4-player areas, real game windows (#1114, #1116, #1117) (#1124)
4 of 2 scenarios run so far; 1 left out; pairs 1,2, at most 4 copies
FAIL 2, NOT-RUN 2

## HUNG-OR-CRASHED

## FAIL
- build-ch1-envoy [-] 0/0/0 its base fixture prologue-start was not built in this run
- build-prologue-start [qf66575171001] 2/1/0 FAIL step 12 [build-prologue-start:3]: the host has been out of the game for 300 s before step 12

## NOT-RUN
- ch1-envoy-choice [qf66575171003] 3/0/55 SKIP step 13 [ch1-envoy-choice:0]: H backup-save envoychoice -> not run: no save named 'Coop fixture ch1-envoy' in this copy's save folder (make one with `H fixture-save ch1-envoy` at that point of a test copy's game); 50 save file(s) in the folder; fixture tags there: ch1-companions, ch1-end, ch1-oleg-defence, ch1-olegs, ch1-road, ch1-stag-fort, ch1-stag-lord, ch1-stag-lord-end, ch1-thornford, ch
- prologue-join [qf66575171002] 4/0/19 SKIP step 13 [prologue-join:0]: H backup-save prologuejoin -> not run: no save named 'Coop fixture prologue-start' in this copy's save folder (make one with `H fixture-save prologue-start` at that point of a test copy's game); 50 save file(s) in the folder; fixture tags there: ch1-companions, ch1-end, ch1-oleg-defence, ch1-olegs, ch1-road, ch1-stag-fort, ch1-stag-lord, ch1-stag-lord-end, ch1-thorn

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)

## Skip reasons (first per scenario)

## Left out
- build-ch1-envoy: its base fixture prologue-start was not built in this run
