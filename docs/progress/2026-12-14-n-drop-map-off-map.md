## 2026-12-14 — Rerun round 3: n-drop-map's host left the world map during the far journey; map-state now says where it went

Failure (PC rerun round 3, main aa6b95ba, qa31ee7f21028, table of 3; after PR 1018): `retry 180 H map-state arrived -> fail: not on
the world map (try 87)` (step label 16). PR 1018's part held: C2's blip with "resumed" and "noload" and C1's 25 s away passed before it.

Cause: not known. `GlobalMapRules.Instance` was null for the whole window (87 tries, about 174 s), so the host's party was in an area
or a load, not on the map. The chunk log keeps only the FAIL line. Candidates, none seen: a world-map random encounter on the far road
(three roads now instead of one; the header already says the journey "may roll an encounter"), or the arrival entering a location.
Neither is decided from the code without a run, so no fix is guessed.

Changes: `map-state` off the world map now answers `fail: not on the world map (in <area>, mode <mode>[, loading], in combat yes|no,
world-map encounter yes|no)` (rule text in game-free `src/Mapoff.cs`, `tests/MapoffTest.cs`; the game part reads only members the
bot already reads: CurrentlyLoadedArea, CurrentMode, LoadingProcess.IsLoadingInProcess, Player.IsInCombat,
Player.GlobalMap.CurrentEncounterData). Still a fail, so retries wait as before.
Check: none yet (the cause decides which: a scenario guard or a skip for a rolled encounter).

Checked: MapoffTest; real build with the 2.1.7b dlls (coretypes ok); whole suite (see the PR). Not run in the game.
Rerun on the PC: n-drop-map (table of 3). Bring back: the new FAIL line (area, mode, encounter), and the host's log lines from
`map-go` to the failure that contain "encounter", "Encounter", "area", "load" or "world map".
