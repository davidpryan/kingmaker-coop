## 2026-12-08 — Scene reader for level contents (scene-dump, scene-tour)

New bot words `scenes-print`, `scene-dump` and `scene-tour` (`src/Scenedump.cs`, `src/Game/GameBridge.Scenedump.cs`,
`docs/scenedump.md`) that write what is placed in level scenes (script zones, spawners, map objects and their parts,
perception checks, flag triggers, hand-written map scripts) as JSON lines, using bp-dump's walker (built on PR #647,
which this branch includes). The tour loads every area in turn and resumes from a progress file. Scenarios
`scene-here` and `scene-tour`. Built against the 2.1.7b libraries, `coretypes: ok`; suite run noted in the commit.
**Not run in the game.** Next: a run on the Windows PC, then a sync-risk scan of the output like
`docs/risks/blueprint-scan-state.md`.

Later the same day, after the first PC run (the tour kept restarting; 4 areas in 30 minutes): developer areas `Area 52`
and `Area512` hang the load (`LoadGameException`), the bot holds its step for 300 s while the host is out of the game
and fails the run, and every restart loaded the same area again. Fix: the tour writes `loading` before each load and
treats a leftover `loading` as failed on the next start; developer test areas are off the tour by default.
