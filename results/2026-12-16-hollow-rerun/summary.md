# Full suite
02433f0c Merge pull request #1097 from davidpryan/claude/integrate-hollow-1797400000
63 of 63 scenarios run so far; 0 left out; pairs 1,2, at most 4 copies
FAIL 12, HUNG-OR-CRASHED 2, PASS 49

## HUNG-OR-CRASHED
- coronation-stats [qccc940c51002] 0/0/0
- spellcast-variant [qccc940c51001] 0/0/0

## FAIL
- area-follow [qccc940c51006] 30/1/13 FAIL step 30 [area-follow:21]: retry 20 C area-list expect-host -> fail: 1 host area(s) missing here; 0 area(s): none (try 10)
- ch4-sweep [qccc940c51005] 68/3/0 FAIL step 339 [ch4-sweep:19]: expect-instep 60 -> differs (no state check arrived) [a conversation or cutscene is open on the host, which sends no state check until it ends: end it before expect-instep (retry 60 H fixture-dialog-close after-cutscene)]
- ch4-sweep-4 [qccc940c51012] 158/7/0 FAIL step 274 [ch4-sweep-4:25]: expect-instep 60 -> C1: differs (no state check arrived) [a conversation or cutscene is open on the host, which sends no state check until it ends: end it before expect-instep (retry 60 H fixture-dialog-close after-cutscene)]
- combat-check [qccc940c51006] 52/1/0 FAIL step 322 [combat-check:34]: expect-same areas -> host '1', client '0'
- day-triggered-talk [qccc940c51009] 23/1/8 FAIL step 168 [day-triggered-talk:18]: retry 60 H dialog-state open -> fail: no conversation is open here (it ended at once or never began); cue none (mode Default, mirrored 0, out of step 0, checks sent 0 forced 0, in combat False, trading False, starts replayed 0, given up 0) (try 30)
- dlc-event-guest [qccc940c51004] 23/2/9 FAIL step 437 [dlc-event-guest:25]: expect-instep 90 -> differs State check: 2 of 89 values differ in story 2 - story.hours: host=7200.05 here=4800.05; story.kingdom: differs in turn, bp, unrest, finished, events, kdecks, ktimeline, kday, kecon, kstats, kunrestlog, deep; host=founded=True;turn=28;bp=1116;unrest=Crumbling;name#4511f4e1;resources=0;finished=43;events=28:48deece0;regions=13:311a1367;
- healthtrig [qccc940c51005] 18/3/0 FAIL step 26 [healthtrig:16]: retry 15 H healthtrig-state sent 1 -> fail: wanted sent at least 1, it is 0; sent 0, received 0, ran 0, not found 0, failed 0; last: none (try 8)
- host-turns-swap [qccc940c51013] 4/2/0 FAIL step 31 [host-turns-swap:1]: H turn-check -> fail: no kept hand-over save in the saves folder; who controls whom for 3 player(s) (3, 2, 4)
- kingdom-artisan [qccc940c51008] 16/1/14 FAIL step 185 [kingdom-artisan:22]: H kingdom-artisan-gift collect -> fail: not now (combat, a conversation, a cutscene or a window; mode GameOver)
- loot-trigger-p2 [qccc940c51007] 36/1/12 FAIL step 41 [loot-trigger-p2:32]: H goto-area BigNarlmarches_EnterPoint -> fail: the party is in combat
- zone-edge [qccc940c51003] 16/2/0 FAIL step 559 [zone-edge:14]: retry 30 H zone-inside 2 no -> fail: Linzi is in fd2ff601-1704-4730-a5b5-c6f4dba96a8d here (stands inside it) (try 15)
- zone-fight [qccc940c51003] 30/3/0 FAIL step 594 [zone-fight:17]: H attack 2 -> fail: Linzi does not belong to this player

## NOT-RUN

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)
- ch1-stag-lord-choice-4 [qccc940c51012] 45/0/6 SKIP step 42 [ch1-stag-lord-choice-4:31]: C3 answer 0 if-open -> skip: no conversation is open here (an earlier answer ended it or opened the trade window)
- ch5-war-clock [qccc940c51004] 88/0/1 SKIP step 397 [ch5-war-clock:114]: C* gameover-try -> skip: the host's game is over (gameover-kingdom), so a game-over action is not refused here; not run
- dialog-check [qccc940c51009] 14/0/12 SKIP step 211 [dialog-check:11]: retry 20 H answer seek check if-open -> skip: no answer here leads to a check (1 offered in 'Dialogue_Start-NEW_Oleg-Tuskgutter')
- lag-moderate [qccc940c51011] 85/0/12

## Skip reasons (first per scenario)
- 1 x the host's game is over (gameover-kingdom), so a game-over action is not refused here; not
- 1 x no answer here leads to a check (1 offered in 'Dialogue_Start-NEW_Oleg-Tuskgutter')
- 1 x no conversation is open here (an earlier answer ended it or opened the trade window)

## Left out
