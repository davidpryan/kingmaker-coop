## 2026-12-08 — dialogue suggestions: stale lines, crossed suggestions, character picks, cap reason (Sweep D: D8, D9, D13, D14)

Four findings of `docs/risks/n-player-edge-cases.md` about suggestions under switch `dlgspeaker`. No new switch (small
corrections to existing rules).

- D8 (stale suggestions): `DialogSpeaker.Answered(cue)` forgets the line's suggestions when an answer runs there; the
  host calls it (and its own view's) from `DlgspeakerHostMayRun` for every answer that passes. `DialogSpeakerView`
  remembers the line of the newest suggestion (`dialog.suggested` already carried `cue`) and `Answered(cue)` clears it
  when the host's `dialog.answer` for that line arrives on a joined copy (on arrival, not when played 0.4 s later, so a
  suggestion for the next line heard in between stays).
- D9 (wrong warning): `DialogCross.Host(..., fromSuggester, ...)`: a suggester's real answer for a line the host has
  left (it crossed the speaker's pick) is `Quiet`: the host logs "<P>'s suggestion '<answer>' arrived after <speaker>
  already picked; dropped" and sends no refusal. The speaker's own crossed answer is still refused as before.
- D13 (book-event character pick): `Note(player, cue, answer, unit)` keys by answer and character;
  `dialog.suggested` carries `unit` and `un` (the character's name, `UnitEntityData.CharacterName`), and the line reads
  "Co-op: Bo suggests 'Climb' with Linzi".
- D14: `Note` returns `NoteResult` (Shown, Repeat, Full); a full line logs "not shown: 8 players already suggested",
  counted in `Overflows`.

Tests: `DlgspeakerTest` (D8 rule and view, D13, D14), `DlgcrossTest` (D9). Mutation twins
`dlgspeaker_answer_keeps_suggestions`, `dlgspeaker_view_keeps_suggestion`, `dlgspeaker_unit_ignored`,
`dlgcross_crossed_suggestion_refused`: all caught. `tools/build-mcs.sh`: `coretypes: ok`. Never run in the game; the
path is the one `n-dialog` drives (table of 3).
