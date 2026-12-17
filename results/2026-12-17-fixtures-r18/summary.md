# Full suite
90ab3ed1 ui-inv-drag drops on an empty stash slot; ui-inv close answers once asked (gap rerun 2026-12-17) (#1127)
6 of 3 scenarios run so far; 1 left out; pairs 1,2, at most 4 copies
FAIL 2, NOT-RUN 2, PASS 2

## HUNG-OR-CRASHED

## FAIL
- build-ch1-envoy [-] 0/0/0 its base fixture prologue-start was not built in this run
- build-prologue-start [q992b99881001] 10/1/0 FAIL step 22 [build-prologue-start:13]: retry 30 H fixture-save prologue-start -> fail: the game cannot be saved now (combat, a conversation, a cutscene or a load; game mode Dialog, the game's own save check says not allowed; in combat False, cutscene mode True, dialog mode True, encounter False, game over False) (try 15)

## NOT-RUN
- ch1-envoy-choice [q992b99881004] 3/0/55 SKIP step 13 [ch1-envoy-choice:0]: H backup-save envoychoice -> not run: no save named 'Coop fixture ch1-envoy' in this copy's save folder (make one with `H fixture-save ch1-envoy` at that point of a test copy's game); 50 save file(s) in the folder; fixture tags there: ch1-companions, ch1-end, ch1-oleg-defence, ch1-olegs, ch1-road, ch1-stag-fort, ch1-stag-lord, ch1-stag-lord-end, ch1-thornford, ch
- prologue-join [q992b99881003] 4/0/19 SKIP step 13 [prologue-join:0]: H backup-save prologuejoin -> not run: no save named 'Coop fixture prologue-start' in this copy's save folder (make one with `H fixture-save prologue-start` at that point of a test copy's game); 50 save file(s) in the folder; fixture tags there: ch1-companions, ch1-end, ch1-oleg-defence, ch1-olegs, ch1-road, ch1-stag-fort, ch1-stag-lord, ch1-stag-lord-end, ch1-thorn

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)

## Skip reasons (first per scenario)

## Left out
- build-ch1-envoy: its base fixture prologue-start was not built in this run
