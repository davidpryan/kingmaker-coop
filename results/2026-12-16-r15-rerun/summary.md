# Full suite
c53d859e Merge pull request #1108 from davidpryan/claude/integrate-r15-1797420000
22 of 22 scenarios run so far; 0 left out; pairs 1,2, at most 4 copies
FAIL 7, PASS 15

## HUNG-OR-CRASHED

## FAIL
- area-follow [qf14a14191002] 30/1/13 FAIL step 30 [area-follow:21]: retry 20 C area-list expect-host -> fail: 1 host area(s) missing here; 0 area(s): none (try 10)
- dlc-event-guest [qf14a14191001] 69/2/20 FAIL step 390 [dlc-event-guest:71]: expect-instep 90 -> differs State check: 2 of 89 values differ in story 2 - story.hours: host=7200.05 here=4800.05; story.kingdom: differs in turn, bp, unrest, finished, events, kdecks, ktimeline, kday, kecon, kstats, kunrestlog, deep; host=founded=True;turn=28;bp=1166;unrest=Crumbling;name#4511f4e1;resources=0;finished=45;events=24:ab42d31c;regions=13:311a1367;
- healthtrig [qf14a14191001] 18/3/0 FAIL step 445 [healthtrig:16]: retry 15 H healthtrig-state sent 1 -> fail: wanted sent at least 1, it is 0; sent 0, received 0, ran 0, not found 0, failed 0; last: none (try 8)
- key-chest [qf14a14191002] 25/5/0 FAIL step 202 [key-chest:12]: expect-instep 90 -> differs (no state check arrived) [a conversation or cutscene is open on the host, which sends no state check until it ends: end it before expect-instep (retry 60 H fixture-dialog-close after-cutscene)]
- loot-trigger-p2 [qf14a14191001] 47/3/0 FAIL step 78 [loot-trigger-p2:43]: C loottrig-close -> fail: no loot window is open here
- zone-edge [qf14a14191003] 16/2/0 FAIL step 148 [zone-edge:14]: retry 30 H zone-inside 2 no -> fail: Linzi is in fd2ff601-1704-4730-a5b5-c6f4dba96a8d here (stands inside it) (try 15)
- zone-fight [qf14a14191003] 30/3/0 FAIL step 186 [zone-fight:20]: C zone-walk {mine} -> fail: Linzi already stands inside fd2ff601-1704-4730-a5b5-c6f4dba96a8d before the walk, so the walk proves nothing (zone-pick passes over zones the party stands in; pick again)

## NOT-RUN

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)

## Skip reasons (first per scenario)

## Left out
