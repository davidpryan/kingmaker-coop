## 2026-12-10 — Run 906b group G3: map travel, kingdom-long, dlc-scene-capital

Three failures of the 80-scenario rerun (build r906 = main ~fa5554b). None of the chunks (x011, x014, x015) fought
turn-based, so the turn-based option left on (#924) explains none of them.

- **ch2-map-travel** (x011): the host's "far" journey (3 roads) ended at its first waypoint a second after it began, so the
  joined copy's click came after it and was sent, not refused ("clicks refused here 0"). Cause, read in the game's IL: a
  journey stops at a location with more than one road not yet explored from its end (`OpenOutgoingEdges`,
  `StopWhenRevealingNewEdges`); `map-ready road` explored its roads from one end only. New `BotMap.StopsAt` (the game's
  rule) and `BotMap.RoadExplore` (both ends of the used roads, the game's first stretch of every other road at the start
  and each waypoint); `BotmapTest` walks the 906b road through the rule: the old marking stops at the first waypoint, the
  new runs to the end. The scenario's client `map-go` now follows "travelling yes" at once. Game note in
  `docs/game/README.md` [IL].
- **dlc-scene-capital** (x014): CapitalSquare opened the conversation `c1_after` on arrival; the joined copy was StoryBusy
  and no state check came, so both `expect-instep 60` failed. The host now ends it (`fixture-dialog-close`, as the build
  recipes do). New scenariolint rule `arrival-dialog` (goto-area into CapitalSquare/VarnholdDLC2 then expect-instep with no
  close between) flags the old file; 4 selftest cases.
- **kingdom-long** (x015): after every load of the host's save `kecon` differed (BPPerTurnTotal is not saved) and the copy
  asked for save after save ("still differs after 2 corrections in place"): the loop #915 fixed, not in this build. No
  change; rerun.

Tests: `COOP_TEST_PORT_OFFSET=3000 tools/test-quiet.sh` (whole suite), scenariolint selftest and all files, `tools/build-mcs.sh`
with the 2.1.7b libraries (coretypes ok). Not run in the game.
