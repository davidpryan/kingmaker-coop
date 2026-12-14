# Full suite
93506679 ch6-house-mirrors: wait for the state check after a host-only fixture-set; scenariolint rule fixture-set-unsynced (#995)
36 of 36 scenarios run so far; 0 left out; pairs 1,2, at most 4 copies
FAIL 11, HUNG-OR-CRASHED 2, PASS 23

## HUNG-OR-CRASHED
- ch2-audience-stuck [q763451541002] 7/1/0
- n-drop-kingdom [q763451541010] 12/1/0

## FAIL
- attack-wait [q763451541006] 29/1/0 FAIL step 32 [attack-wait:23]: C attack-wait expect 0 -> fail: 2 host results came after this copy rolled its own since attack-log reset (allowed 0), 19 swing(s) held; in the session: wait swings asked 48 held 19 released 17 timedOut 2 frames 2174 longest 4.26 s waiting 0 delay mean 505 ms per swing, 1276 ms per held swing, total 24.24 s; used 46 own 2 lateDiffers 2 lateSame 0 lateUnseen 0; host d
- ch6-house-mirrors [q763451541001] 17/1/64 FAIL step 464 [ch6-house-mirrors:10]: retry 10 H dialog-state open -> fail: no conversation is open here (it ended at once or never began); cue none (mode Default, mirrored 0, out of step 0, checks sent 1 forced 0, in combat False, trading False, starts replayed 0, given up 0) (try 5)
- ch7-prize-choice [q763451541003] 39/3/0 FAIL step 43 [ch7-prize-choice:30]: retry 180 H answer 0 until-closed -> fail: chose 'Answer_0008' (4 offered) in 'LK_FinalDungeon_FinalDialog'; still open at cue Cue_0003 (try 90)
- ch7-storyteller [q763451541003] 27/3/0 FAIL step 98 [ch7-storyteller:24]: retry 120 H answer 0 until-closed -> fail: chose 'Answer_0014' (4 offered) in 'Collector_FinalDungeon_dialog'; still open at cue Cue_0002 (try 60)
- ch7-word-battle [q763451541001] 50/2/0 FAIL step 53 [ch7-word-battle:40]: retry 240 H answer check until-closed -> fail: chose 'Answer_0030' (2 offered) in 'LKBattle_FinalDungeon_dialog'; still open at cue Cue_0061 (try 120)
- dlc2-centaur-check [q763451541001] 31/4/0 FAIL step 640 [dlc2-centaur-check:9]: expect-same cue -> host 'Cue_0001', client 'none'
- key-companion-death [q763451541005] 25/1/0 FAIL step 72 [key-companion-death:23]: H revive 1 -> fail: Valerie is not down
- n-drop-map [q763451541009] 21/3/0 FAIL step 23 [n-drop-map:13]: C2 rejoinhold-expect resumed -> fail: resumed (switch on, holding no, holds 1 (since mark 1), back within the hold 0 (0), held orders 0, saves loaded since mark 1, host drop pauses 0 (0), mode Client joined)
- reports [q763451541005] 28/1/0 FAIL step 290 [reports:18]: retry 90 C statehash-expect-same -> fail: party: round 2 party: 6 same; 1 differ: 7faa6eec-73b9-407c-8e83-122431f9ab31 [rechecked: 0 agree now, 1 still differ] first: Harrim: #shared.#ref:bp:aab03d0ab5262da498b32daa6a99b507.Resources.PersistantResources[Blueprint=9acceeadcc1538544ac5176eb168b4a1].Amount: host=2 here=3; rounds compared 3; round 1 player: in step (10 item
- sell-table-worn [q763451541004] 13/1/0 FAIL step 176 [sell-table-worn:15]: expect-instep 30 -> ok State check: in step with the host (89 values) RESYNCED: 1 automatic resend(s) from the host since the last check (last: inv for items.total, items.print) -- in step only after an automatic resend: the live sync missed a change (see the DESYNC lines and diff-*.txt)
- vendor-buyback [q763451541002] 35/1/0 FAIL step 186 [vendor-buyback:37]: C buyback any -> fail: no sold goods (with a SellTime) in Bokken's stock on this copy

## NOT-RUN

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)
- buffparams [q763451541005] 18/0/8 SKIP step 28 [buffparams:19]: H ability-use 2 HoldPerson at spawned -> skip: Amiri cannot use HoldPerson now
- ch6-house-bosses [q763451541001] 104/0/7 SKIP step 308 [ch6-house-bosses:122]: retry 20 C confusion-state {mine} follows if-host -> skip: the host has sent no confusion round and this copy is not confused: nobody was confused here (nothing to follow); Valerie: confused no, state none, orders free (PreventDirectControl 0), order none, host round none yet
- ch6-house-companions [q763451541001] 62/0/29 SKIP step 400 [ch6-house-companions:70]: H answer 0 if-open -> skip: no conversation is open here (an earlier answer ended it or opened the trade window)
- lostlarn-illusion [q763451541005] 6/0/13 SKIP step 88 [lostlarn-illusion:5]: H spawnpick-run FakeMaegar max 12 -> skip: no spawner named like 'FakeMaegar' in this area
- roundsave [q763451541004] 22/0/8 SKIP step 41 [roundsave:18]: H ability-use 2 HoldPerson at spawned -> skip: Amiri cannot use HoldPerson now
- timed-buff-clock [q763451541004] 18/0/12 SKIP step 283 [timed-buff-clock:19]: H ability-use 2 HoldPerson at spawned -> skip: Amiri cannot use HoldPerson now

## Skip reasons (first per scenario)
- 3 x Amiri cannot use HoldPerson now
- 1 x the host has sent no confusion round and this copy is not confused: nobody was confused he
- 1 x no conversation is open here (an earlier answer ended it or opened the trade window)
- 1 x no spawner named like 'FakeMaegar' in this area

## Left out
