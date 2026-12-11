# Full suite
43838866 PC queue first-run fixes: env gate ignores stale builds, keep_tail, preflight on Windows (#974)
13 of 13 scenarios run so far; 0 left out; pairs 1,2, at most 4 copies
FAIL 3, HUNG-OR-CRASHED 1, NOT-RUN 1, PASS 8

## HUNG-OR-CRASHED
- ch2-audience-stuck [q20261210002] 7/0/0

## FAIL
- attack-wait [q20261210001] 29/1/0 FAIL step 31 [attack-wait:22]: retry 5 C attack-log expect-agree 5 -> fail: only 2 attacks from the host's dice paired (want 5); attacks from the host's dice agreed 2 of 2 (differs 0); own attack results agreed with the host's 0 of 0; host lines 2, here 2, unpaired host 0, unpaired here 0 (try 2)
- ch1-thornford-akiros [q20261210002] 35/1/0 FAIL step 131 [ch1-thornford-akiros:24]: expect-instep 30 -> differs (no state check arrived)
- reports [q20261210001] 28/1/0 FAIL step 294 [reports:18]: retry 90 C statehash-expect-same -> fail: player: no result yet; party: no result yet; area: no result yet; rounds compared 0; no result yet; cost here: player: 10 items, deep, 147 KB of JSON, serialize 95 ms + normalize 459 ms over 7 frames (2.3 s), longest item camping 255 ms (try 35)

## NOT-RUN
- rng-gens [q20261210002] 4/0/32 SKIP step 47 [rng-gens:0]: H backup-save mapreturn -> not run: the host's copy was not in the mode this scenario starts in

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)
- dlc2-centaur-check [q20261210003] 8/0/27 SKIP step 18 [dlc2-centaur-check:5]: retry 10 H dialog-state open-or-skip -> skip: no conversation opened here (this talker's conversation may not start a second time in this save; mode Default)

## Skip reasons (first per scenario)
- 1 x no conversation opened here (this talker's conversation may not start a second time in thi

## Left out
