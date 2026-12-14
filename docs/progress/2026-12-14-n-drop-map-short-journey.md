## 2026-12-14 — n-drop-map: the journey was 4 s long; far road, C2's blip first, scenariolint short-journey

PC rerun round 2 (main 002dd67a, q861b7dea1007): with PR 1013 the hold now held ("back within the hold 1", `resumed` passed),
but `C2 rejoinhold-expect noload` failed with "saves loaded since mark 1" and C2's "host travelling yes" with "stopped".
Copy c's log: travelling yes at 00:42:13, "The host's party stopped on the world map" at 00:42:17, then "story.map not
corrected in place: the party stands elsewhere on the world map (host at Location_RestovRoad_Waypoint1, here at
Location_Restov)", and the host's save loaded at 00:42:34, five seconds before C2's soak-drop (00:42:39, back after 0.5 s).
`map-ready road` had opened one road, Restov to its first waypoint: the journey was over before C1 left. The kingdom-rejoin
job's `resumed` failure (6c485b9d, without PR 1013) was the hold ending at once, fixed by PR 1013. Scenario fault, not sync.

- Scenario: `map-ready road far` (up to 3 roads, as ch2-map-travel since q886), and C2's drop with its checks comes right
  after map-go, before C1's 25 s away. "noload" can only hold before the arrival.
- Check added: scenariolint `short-journey`: a joined copy's rejoin/soak-drop/leave during a map-go journey on a road opened
  by `map-ready road` without `far` (3 selftest cases; fires on the old n-drop-map).
- Ran: scenariolint selftest and lint (0 findings), full preflight on n-drop-map (0 findings), datacheck (0), fullsuite
  budget. Whole suite `tools/test-quiet.sh --par 4`: 10202 ok, 0 failed. Not run in the game.
- Rerun on the PC: n-drop-map (table of 3). If "noload" still fails, bring back copy c's lines from map-go to arrival that
  contain "world map", "story.", "save" or "rejoin hold".
