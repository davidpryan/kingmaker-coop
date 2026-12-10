# 2026-12-10: q886 rerun, fight cleanup group: the turn-based tutorial held the host in EscMode

**Kind:** fix (test bot) + activity naming. **Base:** main 791b58b. **Not yet run in the game.**

## What the PC run showed (q886, chunks q886x017 on copies c/d and q886x018 on a/b)

Ten scenarios failed the same way: spawn-turns, spawn-vendor, sr-wait, tb-init-compare, tb-join (x017); tb-scripted,
tb-surprise, tb-surprise-round, timed-buff-clock, turns (x018), and time-weather-leg could not start. The first failure
in each chunk came right after a turn-based fight began: both logs show `Story flag set: TBMStarted=0` and, within 0.1 s,
"... is in the Esc menu" (the host's log names the joined player, the joined copy's log names the host). From then on
the host's game was in EscMode until the next `fixture-load`: every cleanup waited 15 s for "1 deaths still not applied
by the host's game", and later scenarios could not start ("the host's copy: the game is in mode EscMode").

## Cause [IL, 2.1.7b]

`TurnBased.Controllers.CombatController.HandleCombatStart` calls `BlueprintRoot.Instance.UITutorials.TBMStarted.Show()`
at each turn-based fight's start. A full-screen tutorial is opened by `DescriptionController.HandleOpenDescription` with
`Game.StartMode(EscMode)`; only `TutorialWindow.CloseWindow` stops it. The fixture saves do not keep the "shown" mark,
so the tutorial comes back after every load, and nobody presses a key on a test copy. Units are not ticked in EscMode,
so `GameHelper.KillUnit`'s `ForceKill` is never applied.

## Change

- `src/Game/GameBridge.Bottutorial.cs` (new): while the test bot runs a run, each 0.5 s an open tutorial window
  (full-screen or small) is closed as its close button does, EscMode is stopped if no Esc menu window is shown, and one
  line is logged: "Co-op: test bot: closed the game's tutorial window full-screen '<page>' ...". Bot word
  `tutorial-close` (any copy). Players' copies are not touched.
- `GameBridge.Activity.cs`: EscMode with a full-screen tutorial open is reported as "tutorial" ("reading a tutorial
  window"), not "in the Esc menu"; the stand-in rule does not count it as away (a window, like the others).
- `GameBridge.Botcleanup.cs`: `bot-cleanup-waiting` names the game mode when it is not Default or Pause ("units are not
  ticked in it"), and says when a tutorial window is open, so this shows in the cleanup's failure text next time.

## Checks

- `tools/build-mcs.sh` against the game's 2.1.7b dlls (project files): builds, `coretypes: ok`.
- `tools/test-quiet.sh` (whole suite, COOP_TEST_PORT_OFFSET=1000): 9299 ok, 0 failed, 239 suites.

## To run on the PC

Rerun chunks x017 and x018's scenarios: spawn-turns, spawn-vendor, sr-wait, tb-init-compare, tb-join, tb-scripted,
tb-surprise, tb-surprise-round, timed-buff-clock, turns, time-weather-leg. Bring back the host's and joined copy's
"closed the game's tutorial window" lines; there should be no "is in the Esc menu" line right after `TBMStarted`.
