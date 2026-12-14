# Full suite
002dd67a Host answers that were only suggestions (dlgspeaker): hand the conversation to the host; answer fresh; lint answer-suggestion (#1008)
27 of 27 scenarios run so far; 1 left out; pairs 1,2, at most 4 copies
FAIL 8, PASS 19

## HUNG-OR-CRASHED

## FAIL
- attack-wait [q861b7dea1005] 29/1/0 FAIL step 32 [attack-wait:23]: C attack-wait expect 0 -> fail: 2 host results came after this copy rolled its own since attack-log reset (allowed 0), 15 swing(s) held; in the session: wait swings asked 46 held 15 released 12 timedOut 2 frames 2083 longest 5.05 s waiting 1 delay mean 449 ms per swing, 1378 ms per held swing, total 20.67 s; used 43 own 2 lateDiffers 2 lateSame 0 lateUnseen 0; host d
- ch1-end-chapter-switch [q861b7dea1001] 37/1/0 FAIL step 193 [ch1-end-chapter-switch:37]: expect-instep 90 -> differs (no state check arrived)
- ch1-end-chapter-switch-4 [q861b7dea1010] 86/3/0 FAIL step 60 [ch1-end-chapter-switch-4:49]: expect-instep 90 -> C1: differs (no state check arrived)
- ch6-house-mirrors [q861b7dea1002] 31/1/52 FAIL step 174 [ch6-house-mirrors:32]: retry 10 H dialog-state open -> fail: no conversation is open here (it ended at once or never began); cue none (mode Default, mirrored 0, out of step 0, checks sent 2 forced 0, in combat False, trading False, starts replayed 0, given up 0) (try 5)
- ch7-prize-choice [q861b7dea1001] 40/4/0 FAIL step 339 [ch7-prize-choice:34]: expect-instep 90 -> differs (no state check arrived)
- dlc2-centaur-check [q861b7dea1002] 35/1/0 FAIL step 303 [dlc2-centaur-check:38]: expect-instep 60 -> ok State check: in step with the host (107 values) RESYNCED: 1 automatic resend(s) from the host since the last check (last: xp, inv for xp, party.Valerie_Companion.xp, party.Amiri_Companion.xp, party.Linzi_Companion.xp, party.Harrim_Companion.xp, party.Ekun_Companion.xp) -- in step only after an automatic resend: the live sync missed a ch
- n-drop-map [q861b7dea1007] 22/2/0 FAIL step 24 [n-drop-map:14]: C2 rejoinhold-expect noload -> fail: noload (switch on, holding no, holds 1 (since mark 1), back within the hold 1 (1), held orders 0, saves loaded since mark 1, host drop pauses 0 (0), mode Client joined)
- walkup-chest [q861b7dea1001] 20/1/0 FAIL step 135 [walkup-chest:18]: C clickhost-arrival held 1 -> fail: wanted 1; walk-up held 0

## NOT-RUN

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)
- ch1-envoy-choice [q861b7dea1003] 3/0/55 SKIP step 13 [ch1-envoy-choice:0]: H backup-save envoychoice -> not run: no save named 'Coop fixture ch1-envoy' in this copy's save folder (make one with `H fixture-save ch1-envoy` at that point of a test copy's game); 46 save file(s) in the folder; fixture tags there: ch1-companions, ch1-end, ch1-oleg-defence, ch1-olegs, ch1-road, ch1-stag-fort, ch1-stag-lord, ch1-stag-lord-end, ch1-thornford, ch
- epilogue-end [q861b7dea1004] 19/0/17 SKIP step 29 [epilogue-end:16]: H dlgspeaker hand host -> skip: no conversation is open to hand on; speaker none; speaker none, runs 0, suggestions 0 (0 at this line, repeats 0), hand-overs 0, take-overs 0, given back 0, re-told 0
- raven-refuse-name [q861b7dea1001] 17/0/14 SKIP step 266 [raven-refuse-name:15]: retry 40 H dlgactor-seek -> skip: no conversation is open here

## Skip reasons (first per scenario)
- 1 x no conversation is open here
- 1 x no conversation is open to hand on; speaker none; speaker none, runs 0, suggestions 0 (0 a

## Left out
- field-sell: needs a field trip set up first
