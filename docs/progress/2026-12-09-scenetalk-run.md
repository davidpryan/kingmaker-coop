# 2026-12-09 scenetalk: first game run (PC, table of 3)

`scenetalk-late` on main cecaaa03, three copies on the owner's Windows PC: 39 passed, 0 failed, 0 skipped. Round 1: C2 with the
switch off stayed in AfterFightDialogue (`cutscene-state playing`, the old fault shown), C1 went on; C1's counters "asked 1,
started in a cutscene 0, released 1, forgotten 0, waiting 0", C2 off "asked 0". Round 2: both joined copies went on, C2 the
same counters as C1; the host's 'Valerie_afterJudgement_dialogue' opened at the first or second try.
`build-ch5-rushlight` with the original `wait 8` before the close: 22 passed, 0 failed, `expect-instep 90` passes (the run
of PR 870's note failed it). The release path ("the host had already ended it") is seen in the game; the start inside a
locking cutscene ("started in a cutscene") is not yet (no locking scene in this run). Log lines kept on the PC (local/).
