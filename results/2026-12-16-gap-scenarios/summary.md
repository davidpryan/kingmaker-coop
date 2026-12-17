# Full suite
48600ac0 Scenarios for the coverage gaps: untriggered switches, thin 4-player areas, real game windows (#1114, #1116, #1117) (#1124)
19 of 19 scenarios run so far; 0 left out; pairs 1,2, at most 4 copies
FAIL 4, NOT-RUN 1, PASS 14

## HUNG-OR-CRASHED

## FAIL
- ui-inv-drag [qc4a71f181001] 16/2/7 FAIL step 121 [ui-inv-drag:11]: C ui-drag drop -> fail: dropped StuddedStandard but it is still worn (wanted: in the stash)
- ui-inv-drag-gear [qc4a71f181001] 15/1/0 FAIL step 163 [ui-inv-drag-gear:15]: always C ui-drag cancel -> fail: no drag is held (ui-drag begin first)
- ui-levelup-save [qc4a71f181001] 18/1/0 FAIL step 191 [ui-levelup-save:14]: C ui-level done -> fail: no level-up window is open (ui-level open first)
- ui-vendor-open [qc4a71f181001] 2/1/19 FAIL step 262 [ui-vendor-open:24]: always C ui-vendor close -> fail: the vendor window is not open (ui-vendor open, then retry)

## NOT-RUN
- verbgate-refuse [qc4a71f181001] 0/0/19 SKIP step 274 [verbgate-refuse:0]: H feature-expect verbgate on -> not run: the client's copy was not in the mode this scenario starts in

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)

## Skip reasons (first per scenario)

## Left out
