# Full suite
3627e180 hour-of-rage-late(-4): set up the Lebeda cutscene on purpose; cutscene-last need; lint print-skip-hollows (#1065)
14 of 11 scenarios run so far; 0 left out; pairs 1,2, at most 4 copies
FAIL 3, PASS 10, SKIPPED 1

## HUNG-OR-CRASHED

## FAIL
- build-prologue-hall [qa1b081641002] 9/1/0 FAIL step 23 [build-prologue-hall:10]: retry 30 H fixture-save prologue-hall -> fail: the game cannot be saved now (combat, a conversation, a cutscene or a load; game mode Pause, the game's own save check says not allowed; in combat True, cutscene mode False, dialog mode False, encounter False, game over False) (try 15)
- dungeon-shrine [qa1b081641007] 18/1/0 FAIL step 16 [dungeon-shrine:6]: C pick {mine} altar -> fail: no usable object named like 'altar' within 40 m of Valerie
- twins-taldor-leave [qa1b081641012] 65/4/0 FAIL step 53 [twins-taldor-leave:39]: expect-instep 120 -> C1: differs State check: 12 of 71 values differ in party 9, story 3 - story.levels: host=9 here=14; story.party: host=94bb5124 here=81c934d3; story.roster: host=c6451682 here=669b160a; party.Kalikke_Companion.dead: host=(none) here=False; party.Kalikke_Companion.level: host=(none) here=5; party.Kalikke_Companion.xp: host=(none) here=15000;

## NOT-RUN

## NO-STEPS

## SKIPPED
- prologue-hallway-trap [qa1b081641008] 0/0/19 SKIP step 10 [prologue-hallway-trap:0]: H pick mine 1|any owned H -> not run: no save named 'Coop fixture prologue-hall' in this copy's save folder (make one with `H fixture-save prologue-hall` at that point of a test copy's game); 49 save file(s) in the folder; fixture tags there: ch1-companions, ch1-end, ch1-oleg-defence, ch1-olegs, ch1-road, ch1-stag-fort, ch1-stag-lord, ch1-stag-lord-end, ch1-

## HOLLOW (passed with skipped steps: not proof, fix the set-up)
- hour-of-rage-late [qa1b081641011] 14/0/27 SKIP step 26 [hour-of-rage-late:13]: H kill-pool BarbarianGateDefenders -> skip: no living member in the pools named; killed 0 (BarbarianGateDefenders 0)
- hour-of-rage-late-4 [qa1b081641014] 36/0/27 SKIP step 35 [hour-of-rage-late-4:21]: H kill-pool BarbarianGateDefenders -> skip: no living member in the pools named; killed 0 (BarbarianGateDefenders 0)

## Skip reasons (first per scenario)
- 2 x no living member in the pools named; killed 0 (BarbarianGateDefenders 0)

## Left out
