## 2026-12-08 — kingdom scenarios after the first PC runs: "or-ok", stats kept up

PC runs on main + PR 735 (Windows, one pair and a table of 4): throne-witnessed 28 passed, 0 failed (its 12 earlier
skips gone with `kingdom-capital`); kingdom-table 26 passed, 0 failed, 38 skipped; kingdom-long 17 passed, 0 failed,
117 skipped; kingdom-weeks 34 passed, 8 failed. Causes, none a sync bug:
- kingdom-long and kingdom-table: one `kingdom-assign` answered SKIP ("Bandits needs no advisor", "no free appointed
  advisor"; the shortcut kingdom had no advisors, fixed by PR 748), and a SKIP skips the rest of a scenario. Any kingdom
  shortcut may now end in `or-ok` (`Kingdomsteps.Soften`, suite `KingdomstepsTest`): a skip answers "ok: not done here
  (...)" and the days and comparisons still run. Both scenarios use it on every step that may find nothing to act on.
- kingdom-weeks: with days really passing for the first time, the shortcut kingdom's stats fell to 0 by day 49 and
  the game ended in the kingdom-fallen game over (host mode GameOver; the joined copy showed the host's game-over
  screen as designed, then nothing to compare). kingdom-weeks, kingdom-long and kingdom-table now set every stat to
  80 and unrest to Stable before long runs of days; kingdom-long's low-stat block uses Loyalty 20 and unrest Worried.
- The joined copy's NullReferenceException in that run was the game's own (`ObstaclesHelper.TryConnectUnits` while
  unloading the scene for the host's save), the same one the soak saw; the load finished normally.

Tests: whole suite 7798 ok, 0 failed (`tools/test-quiet.sh`). Never run in the game since the change.
