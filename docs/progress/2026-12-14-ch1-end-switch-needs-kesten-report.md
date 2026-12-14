## 2026-12-14 — ch1-end-chapter-switch: the fixture lacked what the chapter-switch cue needs

- PC run 2026-12-13 (main 367697eb): after `answer Answer_0020 walk` the conversation was back at `Cue_0004` with `Answer_0020`
  offered and no `Answer_0023`; `fixture-chapter 12` held 11. Blueprint dump (`OlegDialog_OTPnormal`, names are not unique across
  dialogs, so everything below was followed by guid from the dialog): `Answer_0020` (AnswersList_0005, needs `12_DefeatStagLord`
  Completed, ShowOnce) -> `Cue_0021` (completes 13, gives 14) -> AnswersList_0022 = `Answer_0023`, `Answer_0024`. `Answer_0023`
  (also in AnswersList_0005; shown when AnswerSelected(Answer_0020) and Cue_0038 not seen) has NextCue [`CueSequence_0034`,
  `Cue_0038`], strategy First. `Cue_0038` (SwitchChapter 12) has Conditions: `10_ReturnToOTP` NOT Started and
  `07_ReportToKesten` Completed. `CueSequence_0034` plays when `07_ReportToKesten` is NOT Completed or `10_ReturnToOTP` is Started;
  it runs Cue_0036/Cue_0033 (no actions) and exits via `SequenceExit_0035` -> `Cue_0037` -> AnswersList_0005, i.e. back to the
  answer list. The saved ch1-end fixture (`/mnt/project-files/fixtures`, an older build) has no `07_ReportToKesten` objective at
  all, so Answer_0023 plays the no-switch path and the conversation returns to its list.
- Fixed: `build-ch1-end.txt` gives and completes `07_ReportToKesten` and checks `12_DefeatStagLord completed`,
  `07_ReportToKesten completed`, `10_ReturnToOTP none` (also in the manifest line of `ch1-end` in `src/FixtureManifest.cs`);
  both ch1-end-chapter-switch scenarios start with a `fixture-check` of those objectives, so an old save fails at once with a
  clear line ("rebuild with build-ch1-end"). The saved fixture MUST be rebuilt on the PC.
- Check added (every mistake becomes a check): datacheck rule `answer-plays`, `# assume: answer-plays <Answer> <Cue>` in a
  scenario header: the cue that plays after the answer, given the objective states of the scenario's own `fixture-check` line,
  must be that cue (selftest cases; fires on the old scenario without the 07 objective: "Answer_0023 plays CueSequence_0034").
- Not explained by the blueprints: why `Answer_0020` (ShowOnce) was still offered and `Answer_0023` not at the failing step; after the
  no-switch path Answer_0023 should be offered again. Maybe the answer history was not kept (the mod's dialog history, or the step
  chose differently). The rebuilt fixture run will show; if it still returns to the list, read the `answer` step lines in run.txt.
- Tests: datacheck selftest 67 cases 0 failed; whole suite `tools/test-quiet.sh --par 4` 10084 ok, 0 failed (cloud). Not run in the game.
