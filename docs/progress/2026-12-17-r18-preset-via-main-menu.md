# 2026-12-17 r18: fixture-preset goes to the main menu first (build-prologue-start, SETUP-ERROR in the bot's own word)

PC fixtures job 2026-12-16-fixtures-r17 (main 81e3a94f+), qf66575171001, host log coop-20261216-191409-17756: `fixture-preset
JamandisMansionThroneroom_StartGame_Preset` ran while OlegsTradingPost was loaded; "loading started (from area OlegsTradingPost)",
then NullReferenceException at AreaDataStash.UnstashAreaState ("Rethrow as LoadGameException"), WeatherSystemBehaviour.Update and
SoundState NREs, then "game yes, player yes, area no, loading no, mode None" until the 300 s hold. So r17's preset change was not
the cause (the Enter preset in r16 failed the same way).

Cause, from the IL (2.1.7b Assembly-CSharp, ikdasm) — the chain is read, not run:
- Game.LoadNewGame(preset, importFrom) keeps the loaded PersistentState: Player.Initialize() on the same Player, no clear of
  PersistentState.SavedAreaStates, then AreaDataStash.ClearAll() (deletes the stash files) and LoadArea.
- AreaDataStash.DeserializeAreaJson catches a missing file, logs "No json state for <guid> <scene>" and returns null;
  UnstashAreaState then calls set_SavedFogOfWarMask on that null: the NRE seen.
- The early test save had been in JamandisMansionThroneroom (the prologue), so its old area state was listed with its file gone.
  build-dungeon-stage (PC qa1b081641001) also started from a loaded game, but that save had never been in
  DungeonStartHub_Roguelike: no stale state, so it loaded. That is the difference (guessed from the IL, fits both runs).
- The game's own new game from a preset over a running game, CheatsTransfer.NewGameCoroutine: if CurrentlyLoadedArea != null,
  Game.ResetToMainMenu(null, null) (LoadMainMenuCoroutine: unload, DisposeState, Game.Reset = a new Game and state); yield while
  loading; then FindObjectOfType<MainMenu>().EnterGame(() => Game.Instance.LoadNewGame(preset, null)).
  LoadGameFromMainMenu likewise makes a new Player and clears SavedAreaStates before LoadGame.

Change:
- src/Presetstart.cs (game-free) holds that order: a loaded game -> ResetToMenu and the preset waits; every frame, at the main menu
  with no load and no area -> EnterGame once; given up after 240 s; never a start over a loaded area. tests/PresetstartTest.cs
  (17 checks) drives a fake host through r17's case and checks no start happens while an area is loaded.
- src/Game/GameBridge.Presetstart.cs runs the acts (ResetToMainMenu; MainMenu.EnterGame via FixtureBlueprints.EnterGameFromMenu),
  PresetstartTick from Tick (one line in GameBridge.cs). It is done in Tick, not by retrying the step, because the bot holds every
  step while the host is out of the game.
- GameApiStubs: MainMenu.EnterGame(Action) (public, IL).
- build-prologue-start's header says why. The recipe itself is unchanged.

Verified in IL: Game.LoadNewGame, Game.ResetToMainMenu, Game.Reset, Game.LoadGameFromMainMenu, AreaDataStash.UnstashAreaState,
AreaDataStash.DeserializeAreaJson, MainMenu.EnterGame (public) and EnterGameCoroutine, CheatsTransfer.NewGameCoroutine.
Guessed: that the stale JamandisMansionThroneroom area state is the null (a "No json state for" line in Player.log would show it);
that the host reaches the main menu and loads the preset inside the bot's 300 s hold; what the joined copy does while the host
is at the main menu (this recipe uses no C step). Not run in the game.
Tests: whole suite (see the PR); tools/build-mcs.sh with the game's dlls: built, coretypes ok; scenariolint clean.
PC rerun: build-prologue-start, then build-ch1-envoy, prologue-join, ch1-envoy-choice (fixtures job).
Bring back (host): `fixture-preset|main menu|No json state for|UnstashAreaState|LoadGameException|Double game start|out of the game for|In game:|Not in a game|telemetry: game exception|fixture-check|fixture-save`.
