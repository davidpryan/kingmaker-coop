## 2026-12-10 — Run 906b G4: party-wipe and epilogue-end (never passed): one test fault, one co-op bug

- **party-wipe (q906b018) — test fault.** The bot's wipe set `MarkedForDeath`; out of combat (no "true death") the game
  undoes that death at once (each member back with 1 hit point and `RecentlyDeadBuff`, seen in the joined copy's
  corrections), so `GameOverController` never fired. The wipe now kills with `GameHelper.KillUnit` (`ForceKill` ->
  `IsFinallyDead` for a party member, `OnUnitDeath` IL), and a new step `H party-down` fails at once naming who still
  stands (`Partywipe.DownCheck`). The scenario now writes a backup first and loads it in its `always` lines.
- **epilogue-end (q906b019) — real co-op bug.** `Player.GameOver(Won)` calls `Game.ResetToMainMenu` (IL); there is no
  GameOver mode for it. At the menu the host's activity was "", so the joined copy stayed in the last scene, and the bot
  held 300 s "for the host's load". Now a copy that ran GameOver(Won) reports `gameover-won` until a game is loaded
  again (`Showgameover.StoryEnd`), joined copies follow (showgameover already maps Won), the bot does not hold its steps
  at the main menu after the story's end (`Showgameover.BotHoldsForHost`, `IBotGame.StoryEndedAtMenu`), and
  `story-end` checks it on either side. The scenario no longer expects mode GameOver.
- Checks for the mistakes: scenariolint rules `won-not-gameover` and `death-undone` (the old epilogue-end gets 2 findings);
  fake-game tests in BotTest (StepsAfterTheStoryEnds failed first with "out of the game for 30 s", as the run did),
  ShowgameoverTest, PartywipeTest.
- Ran: tools/test.sh (whole suite), tools/build-mcs.sh with the project's gamelibs (coretypes ok), preflight on both
  scenarios (0 findings), scenariolint (0 findings, selftest 30 ok). Not run in the game.
- Rerun: party-wipe, epilogue-end (last in a chunk; each ends the game and loads its backup).
