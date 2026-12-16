## 2026-12-16 — ch4-sweep, ch4-sweep-4: a conversation open on the host after the first walk (closed before the compare)

PC job 2026-12-16-hollow-rerun (main 02433f0c), ch4-sweep (qccc940c51005) step 19 and ch4-sweep-4 (qccc940c51012) step 25:
`expect-instep 60 -> differs (no state check arrived) [a conversation or cutscene is open on the host ...]`, then
`backup-save ch4sweepmid -> the game cannot be saved now (... game mode Dialog ... dialog mode True)` and the next expect-instep
the same. Both scenarios ran these steps for the first time (hollow before: "needs C2"). Label: **TEST-FAULT** (triage already
labels it `instep-host-story-busy`, setup). The first expect-instep of each passed, so the conversation opened after the walk
(`H move {walker} 8 0` in the ch4-armag-tomb fixture); which conversation it is is not in the chunk output [guess: a trigger on
the walk]. The host sends no state check while a conversation is open (by design), so no compare could run.

Fix: `retry 60 H fixture-dialog-close after-cutscene` + `wait 3` after the walk, before the first compare, in both files (the
step answers ok when nothing is open). No new check: triage's instep-host-story-busy already names this, with that hint.

PC rerun: ch4-sweep, ch4-sweep-4. Bring back if it fails again: the host log's "Dialog" lines around the walk (which dialog opened).
