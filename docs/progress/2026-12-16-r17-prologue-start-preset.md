# 2026-12-16 r17: build-prologue-start, the developers' prologue preset threw in its area load (SETUP-ERROR)

PC fixtures job 2026-12-16-fixtures-r16 (main 22f9f782), q46ac8b621001, step 12: "the host has been out of the game for 300 s".
PR 1112's lines say what was false: from 30 s to 300 s "no area loaded (game yes, player yes, area no, loading no, mode None)".
Just before, right after `fixture-preset JamandisMansionThroneroom_Enter_Preset` (Game.LoadNewGame returned, "new game from
preset" logged), the host's Player.log has "NullReferenceException ... Rethrow as LoadGameException" and two "game exception
(first of its kind; while loading ...)" telemetry lines. LoadingProcess rethrows any exception of a queued process as
LoadGameException after Runner.ReportException and clears its queue [IL 2.1.7b, the one `newobj LoadGameException`], so the
new game's area load died and nothing loaded an area again. Where the NRE was is not known: the bring-back cuts lines at 300
characters and the telemetry line put its context (the stall watch's marks) before the exception.

Changes:
- build-prologue-start now uses JamandisMansionThroneroom_StartGame_Preset, the preset a real new game loads (PregenFighterLevel1,
  Location_Restov). Its CharGen true is read only by MainMenu before the chargen screen [IL: the one ldfld of
  BlueprintAreaPreset::CharGen]; Game.LoadNewGame(preset, null) takes preset.PlayerCharacter when Game.NewGameUnit is null [IL].
  The same shape (CharGen true, PregenFighterLevel1) loaded and passed in build-dungeon-stage [run: PC qa1b081641001,
  2026-12-15]. The recipe header claimed StartGame opens character creation; that was wrong for this call.
- Telemetry: the exception and its stack come first, the context last ("Co-op: telemetry: game exception: <message> | at <stack>
  | (first of its kind; <context>)"), so a 300-character bring-back keeps the cause. TelemetryTest checks the first 300
  characters with r16's context (failed before the change).
- FixtureManifest and prologue-join's header name the new preset.

Guessed: that the NRE came from the Enter preset (PlayerSorcererPregen1, no global map location) and not from the area itself;
if StartGame throws too, the rerun's telemetry line now names the frame. Not run in the game.
Tests: whole suite (see the PR). preflight --changed with the game's dlls: 2 scenarios, 0 findings; scenariolint, datacheck clean.
PC rerun: build-prologue-start, then build-ch1-envoy, prologue-join, ch1-envoy-choice (fixtures job).
Bring back (host and joined copy): `out of the game for|fixture-preset|new game from preset|In game:|Not in a game|telemetry: game exception|LoadGameException|fixture-check|fixture-save|Exception`.
