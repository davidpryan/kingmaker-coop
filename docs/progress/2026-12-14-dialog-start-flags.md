## 2026-12-14 — Rerun 2026-12-14: conversations whose start needs a flag the copy lacks (dlc2-centaur-check, ch6-house-mirrors)

Failures (PC rerun 2026-12-14, pairs, chunk q763451541001): dlc2-centaur-check `expect-same cue -> host 'Cue_0001', client 'none'`
(four times, still after PR 994) and ch6-house-mirrors `retry 10 H dialog-state open -> fail: no conversation is open here` on the
HOST for FirstMirror_HATEOT_dialog.

Causes (scenario faults; blueprint dump and 2.1.7b IL, no log of the steps came back):
- dlc2-centaur-check: both first cues of CentaursvsSettlers_DLC2_end_dialog have Conditions on the flag CentaurIntroAttacked (Cue_0001 =
  2, Cue_0002 = 1). The scenario sets it with `H set-flag`, which edits the host only; flags reach a joined copy only through the state
  check, and dialog-open followed at once. The joined copy played the host's start with its own flags: no first cue (CueSelection.Select
  null, "could not select first cue" in StartScheduledDialogImmediately), so its conversation ended at once. The nospk mark of PR 994
  did its part (speakers), but IgnoreRequiredSpeakers does not touch cue Conditions.
- ch6-house-mirrors: FirstMirror_HATEOT_dialog's own Conditions are FlagUnlocked MirrorOrder [0] and QuestStatus WhatTheMirrorsMemorize
  Started. FlagUnlocked is false while the flag is locked (IL: `ConditionFlag.IsUnlocked` first), and only the mirrors' own dialogs set
  MirrorOrder in the dump (no area data there, so a scene trigger may also set it: guessed). StartScheduledDialogImmediately checks
  `BlueprintDialog.Conditions` and starts nothing when they fail. The ch7-house fixture save is not in the project files, so this is the
  likely cause, not a proven one: bring back the result of step `H choice-print MirrorOrder|Mirror|WrigglingManState` (or the new
  `fixture-check` line) from the next run.

Changes: dlc2-centaur-check sets the flag on every copy (`C* set-flag CentaurIntroAttacked 2`); ch6-house-mirrors does
`H fixture-set flag MirrorOrder 0` before its state-check wait and then `H fixture-check quest WhatTheMirrorsMemorize started flag
MirrorOrder 0`. Checks (every mistake becomes a check): datacheck rules `dialog-flag-host-only` and `dialog-start-unread` (10 selftest
cases; on main they find exactly these two scenarios).

Checked: datacheck selftest 75 cases 0 failed, all scenarios 0 findings; scenariolint 0 findings; preflight --static and full preflight on
the changed scenarios; whole suite (see the PR). Not run in the game. Rerun on the PC: dlc2-centaur-check, ch6-house-mirrors.
