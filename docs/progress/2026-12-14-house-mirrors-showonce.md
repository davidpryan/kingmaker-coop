## 2026-12-14 — Rerun round 3: ch6-house-mirrors, the first mirror used a second time (ShowOnce first cue)

Failure (PC rerun round 3, main aa6b95ba, chunk qa31ee7f21001): `retry 10 H dialog-state open -> fail: no conversation is open here`
at step label 44, the retry after the chain's second `H dialog-open FirstMirror_HATEOT_dialog` (scenario line 79). PR 1015's fix of the
"too early" third mirror held: the steps before passed.

Cause (scenario fault; blueprint dump and 2.1.7b IL): FirstMirror_HATEOT_dialog has one first cue, Cue_0001, with `ShowOnce` true
(not ShowOnceCurrentDialog). It was shown by the first mirror, so `BlueprintCueBase.CanShow` is false ("(show once) was shown before
(global)", `Player.Dialog.ShownCues`), `StartScheduledDialogImmediately` logs "could not select first cue" and takes the same path as
failed start conditions: ReplaceActions, Clear, finish handlers, no conversation [IL]. FirstMirror's ReplaceActions with MirrorOrder 0
and the quest started bark and set MirrorOrder 1 (dump): the game's own handling of a mirror used again. Not the dialog's Conditions,
which is why datacheck `dialog-replaced` (rule 8, Conditions only) missed it. Second and third mirrors' first cues are ShowOnce too,
but this scenario opens each of them through to a conversation only once (the third's early opening was replaced, so its cue was not shown).

Changes: the chain's first mirror uses `dialog-state open-or-note`, ends, waits 10 s and `expect-instep 90` (a replaced start is not sent
live; MirrorOrder 1 reaches the joined copies through the state check), then compares flags.
Check (every mistake becomes a check): datacheck `dialog-replaced` now also fires when a dialog's only first cue is ShowOnce and an
earlier `H dialog-open` of the scenario played it (a load clears that memory). It finds exactly the failing line on the old scenario,
nothing else in 560 scenarios; 4 new selftest cases.

Checked: datacheck selftest 84 cases 0 failed, all scenarios 0 findings; scenariolint 0; preflight --static --changed and full preflight
(gamelibs) on the scenario, 0 findings; whole suite (see the PR). Not run in the game. Rerun on the PC: ch6-house-mirrors.
Still open (not changed): whether a replaced start should be forwarded live (lesson 6), noted already in house-mirrors-replaced.
