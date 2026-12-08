# 2026-12-08 fix-fixture-builds

From the first PC fixture builds (reported by the coordinator, no logs yet):

- **Kingdom advisors skip**: a founded kingdom has every stat at rank 0, and `LeaderState.IsStatAvailable` is `Rank > 0`, so
  `ImproveLeaderSetup` finds no free seat. `kingdom-advisors` now lifts each unranked stat to rank 1 (setting `Value` upward)
  and runs the AI again when the first pass appointed nobody. [IL-derived, not yet run in the game]
- **"game cannot be saved now"**: the message now says why (game mode, combat, cutscene, dialog, encounter, game over).
  Cause still unknown; needs a run on the PC.
- **ch1-road, no open road**: `map-road` tries again ignoring locked roads and reveal conditions before it skips.
- **ch3-soul-jars, irovetti, nyrissa, ravaged-capital, no result in 8 min**: not diagnosed. All use `goto-area` into a far
  area; need the PC's bot logs.
- **ch1-thornford**: still waits for the scene-tour dump.

Tests: `tools/test-quiet.sh` whole suite, 195 suites, no failure; `tools/build-mcs.sh` ends `coretypes: ok`.

## Late update: the GameOver after goto-area

PC logs of ch3-soul-jars, irovetti, nyrissa and ravaged-capital: after `goto-area` the host is in game mode GameOver, the
joined copy never follows, and `fixture-save` then refuses. The 8-minute limit was the PC wrapper's, not the bot's.
From the IL: `KingdomTimelineManager.UpdateTimelineOneDay` calls `Player.GameOver(KingdomIsDestroyed)` when
`KingdomState.Unrest < 0` (unless the kingdom difficulty is easy or the Eternal Kingdom setting is on). A bare kingdom after
a jump of hundreds of days gets there. `fixture-set day`, `kingdom-day` and `kingdom-sync-day` now hold unrest at Stable.
[IL-derived; not yet run in the game]
