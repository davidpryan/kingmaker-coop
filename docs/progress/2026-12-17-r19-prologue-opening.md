# 2026-12-17 r19: build-prologue-start walks the new game's opening (SETUP-ERROR: the opening cutscene held the save)

PC fixtures job 2026-12-17-fixtures-r18 (main 6241b4a6), q992b99881001. PR 1126 helped: the new game from
JamandisMansionThroneroom_StartGame_Preset loaded ("In game: area 'JamandisMansionThroneroom'" 02:46:22 host time) and
fixture-check passed. Step 22 `retry 30 H fixture-save prologue-start` then failed 15 times: "game mode Dialog ... cutscene mode
True, dialog mode True". Triage now labels it save-in-cutscene (setup).

Cause, from the blueprint dump (bpdump-out2) and the IL; not run: the area's StartGame_cutscene has a root CommandLockControls
(Continuous: Game.SetCutsceneLock(true) on run, false only in OnStop [IL 2.1.7b]) and a gate chain that opens
Dialogue_FirstDialog_startPrologue (4 cues, no answers), then Dialogue_JamandisDialog_Start (31 cues, 5 answers) and
Dialogue_LinziDialog_Start (17 cues, 9 answers; GiveObjective, no Recruit) by CommandStartDialog, with moves and delays between.
The two `fixture-dialog-close` lines (StopDialog) end one conversation each; the cutscene goes on and opens the next.
`answer ... until-closed` would be met in the first gap between two of them.

Change:
- src/Untilquiet.cs (game-free) + tests/UntilquietTest.cs: `answer <pick> until-quiet` answers while a conversation is open
  ("fail: not yet"), waits while the game cannot be saved, and is met only after 10 s of quiet in a row (so a try before the
  cutscene starts, or in one quiet frame inside it, is not taken as the end). Game part: the "answer" action in GameBridge.cs
  (QuietMoment, NotQuietWhy; dlgspeaker: must run, as until-closed).
- build-prologue-start: `retry 420 H answer fresh until-quiet` instead of the two closes, cutscene-state before and after, the
  fixture-check again (party 1: none of the three conversations recruits), then the save. The fixture is now the reception after
  the opening, as a player reaches it.
- Checks: scenariolint `preset-opening` (fixture-save after a `fixture-preset *StartGame*` with no `until-quiet` between; it
  flags the r18 recipe); triage `save-in-cutscene` (setup) with r18's line as test data.

Verified (IL / dump): CommandLockControls.OnRun/OnStop/IsFinished, CommandStartDialog in StartGame_cutscene, the three dialogs'
cue and answer counts. Guessed: that the cutscene's lock ends once its last non-looping gate has run (it has looping animation
tracks); that "fresh" answers walk the three conversations inside 420 s. If the step times out on "cutscene mode True" with no
conversation open, bring back the two cutscene-state lines.
Tests: whole suite `test-quiet: 10832 ok, 0 failed`; build-mcs with the game's dlls: coretypes ok; preflight --changed: 0
findings; scenariolint 584 files 0 findings, selftest 232 cases; triage selftest 111, 0 wrong. Not run in the game.
PC rerun: build-prologue-start, then build-ch1-envoy, prologue-join, ch1-envoy-choice (fixtures job).
Bring back (host): `until-quiet|cutscene-state|fixture-check|fixture-save|In game:|telemetry: game exception|cannot be saved`.
