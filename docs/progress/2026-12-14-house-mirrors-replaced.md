## 2026-12-14 — Rerun round 2: ch6-house-mirrors waited for a conversation the game replaces

Failure (PC rerun round 2, main 002dd67a, chunk q861b7dea1002): `retry 10 H dialog-state open -> fail: no conversation is open here`
at the second mirror ("Mirror 3 too early"; the step label says line 32, the retry is line 31 of the scenario's steps). The first mirror
opened and compared fine after PR 1011, so the fixture-set of MirrorOrder did its part.

Cause (scenario fault; blueprint dump and 2.1.7b IL): ThirdMirror_HATEOT_dialog's own Conditions are `FlagUnlocked MirrorOrder [2]` and
the quest started. After the first mirror MirrorOrder is 1, so `DialogController.StartScheduledDialogImmediately` finds
"start conditions failed", runs `BlueprintDialog.ReplaceActions` (a bark, MirrorOrder back to 0), `Clear()`s and raises the finish
handlers: no conversation ever opens [IL]. The scenario's "too early" step is exactly that case, but it waited for an open conversation.
Also from the IL: `DialogController.StopDialog` (the bot's end-dialog) runs `FinishActions`.

Seen in the code (not run): the mod's "conversation begins" postfix (`AfterDialogBegan`) returns when `Dialogs.Dialog` is null, so a
replaced start is not sent; the joined copies keep MirrorOrder 1 until the state check's story key brings the host's 0. The scenario now
waits for that (`wait 10` + `expect-instep 90`) before comparing. Whether a replaced start should be forwarded live (lesson 6) is a
follow-up question, not changed here.

Changes: the "too early" step uses `H dialog-state open-or-note`, prints the host's flag, waits for the state check, then compares.
Check (every mistake becomes a check): datacheck rule `dialog-replaced` (rule 8): it follows the flag values a scenario makes known
(fixture-set/set-flag/fixture-check, plain UnlockFlag/LockFlag of Start/Finish/ReplaceActions of the conversations it opened; anything a
cue, answer or nested action may change becomes unknown) and reports a `dialog-state open` wait after a `dialog-open` whose own
Conditions certainly fail. On the old scenario it finds exactly this line; 5 selftest cases. No triage label: the datacheck runs in CI
before the PC.

Checked: datacheck selftest 80 cases 0 failed, all 560 scenarios 0 findings; scenariolint 0 findings; preflight --static --changed and full
preflight (gamelibs) on the scenario, 0 findings; whole suite (see the PR). Not run in the game. Rerun on the PC: ch6-house-mirrors.
