# 2026-12-08 ch1-thornford recipe

The scene tour (PC, `local/overnight/scene-tour.jsonl.gz`) shows the Akiros Ismort spawner in the area ThornRiverCamp
(`Spawners/AkirosIsmort`, scene `ThornRiverCamp_Mechanics`); the dialog zone `StartDialogueWithAkiros` is in StagLordFort, the
fight's later place. New recipe `tests/scenarios/build-ch1-thornford.txt`: clear `OldCyclopsTombVisited`, `goto-area
ThornRiverCamp_Enter`, save. Not run in the game. Partybot, Wiring and Fixtureedit suites ran (86 ok); a game-free scenario file only.

PR 720 PC results (read from `local/overnight/pr720`): the build recipes that failed show the same GameOver signature
(`saveask.gameover` on the client, host area never reached by the client, fixture-save refused). The DLL used is probably older than
the unrest hold in PR 748; to be confirmed by a rerun.
