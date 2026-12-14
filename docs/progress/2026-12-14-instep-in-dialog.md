## 2026-12-14 — Rerun round 3: ch1-thornford-akiros compared state in the middle of a conversation; scenariolint instep-in-dialog

Failure (PC rerun round 3, main aa6b95ba, qa31ee7f21002; failing since 12-10): `expect-instep 30 -> differs (no state check arrived)
[a conversation or cutscene is open on the host ...]` (step label 24 = scenario line 49), between two answers of
B1_AkirosAndKressle_Dialog. PR 1017's host note named the cause.

Cause (scenario fault): the host sends no state check while a conversation or cutscene is open on its own copy (Session digest tick:
`InGame && !StoryBusy`), so an `expect-instep` inside an open conversation can only fail. The scenario has a second expect-instep
after `H end-dialog`, which stays.

Changes: the mid-conversation expect-instep is removed from ch1-thornford-akiros, and from dialog-check, dialog-pay and field-dialog
(each has another one after its end-dialog; dialog-check and dialog-pay never reached that step on the PC, hollow passes). dialog-cue
and fuzz-talk end the conversation (`H end-dialog`, `wait 4`) before their last expect-instep (dialog-cue passed only because its
conversation had already ended).
Check (every mistake becomes a check): scenariolint `instep-in-dialog`: an `expect-instep` right after an `expect-same cue` with no
answer, end-dialog/fixture-dialog-close, opener, book step or load between (3 selftest cases). Before the scenario changes it found
these 6 scenarios and nothing else in 560 (book scenarios, whose book-through ends the book, are not flagged).

Checked: scenariolint selftest 85 cases 0 wrong, all scenarios 0 findings; preflight --static --changed and full preflight (gamelibs)
on the 6 scenarios; datacheck 0; whole suite (see the PR). Not run in the game.
Rerun on the PC: ch1-thornford-akiros (and dialog-cue, dialog-pay, field-dialog, dialog-check when their set-up lets them reach it).
