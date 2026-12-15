# Full suite
37390a8d Pause relay reads the game back: a pause the game refuses is not sent as the player's unpause (pauseback); second bug-lessons review merged (#1048)
20 of 20 scenarios run so far; 0 left out; pairs 1,2, at most 4 copies
FAIL 4, PASS 16

## HUNG-OR-CRASHED

## FAIL
- ch5-dream-party [q94663c491007] 60/1/2 FAIL step 54 [ch5-dream-party:44]: C2 move {cut.name} 2 0 -> fail: no party member 'Amiri'
- dungeon-hub-rest [q94663c491002] 23/1/0 FAIL step 117 [dungeon-hub-rest:22]: C pick {mine} Rest -> fail: no usable object named like 'Rest' within 40 m of Valerie
- n-summon [q94663c491005] 45/1/0 FAIL step 40 [n-summon:30]: expect-same lists 1 -> host 'ctl8-all8', C1 'ctl7-all7'
- roundsave [q94663c491001] 29/1/0 FAIL step 168 [roundsave:24]: retry 30 C roundsave-state expect left -> fail: none left to the host since the mark (0); round saves left to the host: 0 condition(s), 0 poison(s), 0 save-or-die; units covered 17; switch on; asked 0 time(s), kept here 0 (try 15)

## NOT-RUN

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)
- castwait-4 [q94663c491004] 78/0/3 SKIP step 195 [castwait-4:44]: H buff-drop 1 EntangleBuff -> skip: Valerie has no buff named like 'EntangleBuff'

## Skip reasons (first per scenario)
- 1 x Valerie has no buff named like 'EntangleBuff'

## Left out
