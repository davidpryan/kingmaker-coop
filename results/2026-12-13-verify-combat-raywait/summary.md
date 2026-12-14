# Full suite
367697eb PC queue: batch ready jobs into one run, reuse builds; tables wait for their pair version (#987)
24 of 24 scenarios run so far; 1 left out; pairs 1,2, at most 4 copies
FAIL 5, PASS 19

## HUNG-OR-CRASHED

## FAIL
- attack-wait [qda2e6b4d1006] 29/1/0 FAIL step 32 [attack-wait:23]: C attack-wait expect 0 -> fail: 1 host results came after this copy rolled its own since attack-log reset (allowed 0), 13 swing(s) held; in the session: wait swings asked 48 held 13 released 11 timedOut 1 frames 1041 longest 1.61 s waiting 1 delay mean 198 ms per swing, 730 ms per held swing, total 9.49 s; used 46 own 1 lateDiffers 1 lateSame 0 lateUnseen 0; host del
- ch1-end-chapter-switch [qda2e6b4d1004] 31/4/0 FAIL step 213 [ch1-end-chapter-switch:20]: retry 30 H answer Answer_0023 walk -> fail: not yet: no answer 'Answer_0023' offered here (4 offered in 'OlegDialog_OTPnormal' at cue Cue_0004: Answer_0006, Answer_0020, Answer_0026, Answer_0019) (try 15)
- ch5-bard-defection-4 [qda2e6b4d1001] 101/13/0 FAIL step 41 [ch5-bard-defection-4:31]: expect-same n -> host '7', C1 '6'
- jaethal-news-day [qda2e6b4d1004] 39/1/0 FAIL step 345 [jaethal-news-day:47]: C kingdom-loads at-most 1 -> fail: more than 1 save load(s) since the mark; 2 since the mark; saves loaded 19, kingdom holds 0, the host in the kingdom screens no
- reports [qda2e6b4d1003] 28/1/0 FAIL step 310 [reports:18]: retry 90 C statehash-expect-same -> fail: party: round 2 party: 6 same; 1 differ: 92722856-837b-4acb-8806-2b40916e06a7 [rechecked: 0 agree now, 1 still differ] first: Amiri: #shared.#ref:bp:b3f29faef0a82b941af04f08ceb47fa2.Buffs.m_Facts[Blueprint=e6f2fc5d73d88064583cb828801212f4].m_Context.ParentContext.m_SharedValues[2]: host=10 here=12; area: round 3 area: 98 same; 3 

## NOT-RUN

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)
- castwait [qda2e6b4d1003] 33/0/1 SKIP step 44 [castwait:35]: H buff-drop 1 EntangleBuff -> skip: Valerie has no buff named like 'EntangleBuff'
- dialog-check-decide [qda2e6b4d1003] 31/0/6 SKIP step 83 [dialog-check-decide:26]: C answer 0 if-open -> skip: no conversation is open here (an earlier answer ended it or opened the trade window)
- fizzle [qda2e6b4d1003] 28/0/1 SKIP step 211 [fizzle:29]: H buff-drop 2 EntangleBuff -> skip: Amiri has no buff named like 'EntangleBuff'
- hour-of-rage-late-4 [qda2e6b4d1001] 1/0/37 SKIP step 154 [hour-of-rage-late-4:0]: H backup-save rage -> not run: no save named 'Coop fixture ch4-rage' in this copy's save folder (make one with `H fixture-save ch4-rage` at that point of a test copy's game); 46 save file(s) in the folder; fixture tags there: ch1-companions, ch1-end, ch1-oleg-defence, ch1-olegs, ch1-road, ch1-stag-fort, ch1-stag-lord, ch1-stag-lord-end, ch1-thornford, ch1-tus
- zone-edge [qda2e6b4d1004] 5/0/13 SKIP step 70 [zone-edge:5]: H zone-pick -> skip: no quiet script zone within 60 m
- zone-fight [qda2e6b4d1004] 9/0/24 SKIP step 100 [zone-fight:7]: H zone-pick -> skip: no quiet script zone within 60 m

## Skip reasons (first per scenario)
- 2 x no quiet script zone within 60 m
- 1 x Valerie has no buff named like 'EntangleBuff'
- 1 x no conversation is open here (an earlier answer ended it or opened the trade window)
- 1 x Amiri has no buff named like 'EntangleBuff'

## Left out
- jaethal-news-day-4: pair first: jaethal-news-day runs in this run; the table follows once it passes (KC_PAIR_FIRST=0 or --full runs both)
