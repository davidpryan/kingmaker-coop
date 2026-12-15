# Full suite
96349634 PC queue: job kind fixtures builds fixture recipes in order, installs the saves, runs check-<tag> (fullsuite KC_BUILD) (#1061)
14 of 10 scenarios run so far; 1 left out; pairs 1,2, at most 4 copies
FAIL 3, PASS 7, SKIPPED 4

## HUNG-OR-CRASHED

## FAIL
- build-dungeon-stage [q38d3f0101001] 10/0/8 the recipe passed but no save "Coop fixture dungeon-stage" was written in D:/kingmaker-coop/local/kc-test-a/KcSaves-1 or D:/kingmaker-coop/local/kc-test-b/KcSaves-1
- build-prologue-hall [q38d3f0101004] 9/1/0 FAIL step 19 [build-prologue-hall:10]: retry 30 H fixture-save prologue-hall -> fail: not written: wrong fixture prologue-hall: it should be chapter 0, area JamandisMansion, dlc none, kingdom no (prologue-hallway-trap: the prologue's mansion hall), but chapter 11, the fixture should be at chapter 0. Rebuild it with tests/scenarios/build-prologue-hall.txt on a test copy, then check it with tools/fi
- twins-taldor-leave [q38d3f0101014] 40/3/14 FAIL step 16 [twins-taldor-leave:2]: H twins-link -> fail: linked, but neither twin is in the party, so a switch changes nobody (to make room Tristian went to the reserve; Kalikke: made as the recruit-companion cheat does, then the game's Recruit action; Kanerah: the game's RecruitInactive; twins active Kalikke party none linked yes | owners Kalikke=Pef486276, Kanerah=Pef486276)

## NOT-RUN

## NO-STEPS

## SKIPPED
- dungeon-deeper [q38d3f0101006] 0/0/17 SKIP step 10 [dungeon-deeper:0]: H dungeon-fingerprint -> not run: no save named 'Coop fixture dungeon-stage' in this copy's save folder (make one with `H fixture-save dungeon-stage` at that point of a test copy's game); 48 save file(s) in the folder; fixture tags there: ch1-companions, ch1-end, ch1-oleg-defence, ch1-olegs, ch1-road, ch1-stag-fort, ch1-stag-lord, ch1-stag-lord-end, ch1-thornford, 
- dungeon-pack-loot [q38d3f0101007] 0/0/26 SKIP step 10 [dungeon-pack-loot:0]: H dungeon-fingerprint -> not run: no save named 'Coop fixture dungeon-stage' in this copy's save folder (make one with `H fixture-save dungeon-stage` at that point of a test copy's game); 48 save file(s) in the folder; fixture tags there: ch1-companions, ch1-end, ch1-oleg-defence, ch1-olegs, ch1-road, ch1-stag-fort, ch1-stag-lord, ch1-stag-lord-end, ch1-thornfor
- dungeon-shrine [q38d3f0101008] 0/0/18 SKIP step 10 [dungeon-shrine:0]: H pick mine 0 -> not run: no save named 'Coop fixture dungeon-stage' in this copy's save folder (make one with `H fixture-save dungeon-stage` at that point of a test copy's game); 48 save file(s) in the folder; fixture tags there: ch1-companions, ch1-end, ch1-oleg-defence, ch1-olegs, ch1-road, ch1-stag-fort, ch1-stag-lord, ch1-stag-lord-end, ch1-thornford, ch1-tusk
- prologue-hallway-trap [q38d3f0101010] 0/0/19 SKIP step 10 [prologue-hallway-trap:0]: H pick mine 1|any owned H -> not run: no save named 'Coop fixture prologue-hall' in this copy's save folder (make one with `H fixture-save prologue-hall` at that point of a test copy's game); 48 save file(s) in the folder; fixture tags there: ch1-companions, ch1-end, ch1-oleg-defence, ch1-olegs, ch1-road, ch1-stag-fort, ch1-stag-lord, ch1-stag-lord-end, ch1-

## HOLLOW (passed with skipped steps: not proof, fix the set-up)
- hour-of-rage-late [q38d3f0101009] 15/0/17 SKIP step 28 [hour-of-rage-late:15]: H cutscene-last -> skip: no foreground cutscene started here or announced by the host yet
- hour-of-rage-late-4 [q38d3f0101013] 39/0/17 SKIP step 37 [hour-of-rage-late-4:23]: H cutscene-last -> skip: no foreground cutscene started here or announced by the host yet

## Skip reasons (first per scenario)
- 2 x no foreground cutscene started here or announced by the host yet

## Left out
- check-dungeon-stage: its fixture dungeon-stage was not built in this run
