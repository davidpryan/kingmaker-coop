## 2026-12-14 — n-drop-map: a world-map encounter took the host off the road; journeys now run with encounters off

PC rerun round 4 (job 2026-12-14-rerun-round4, main 40acee6f, q31f34fd21004, table of 3): `retry 180 H map-state arrived -> fail:
not on the world map (in SE_TutorialEncounter, mode Default, in combat no, world-map encounter no) (try 85)`. The host's log
(bring-back) has "entering the world-map encounter SE_TutorialEncounter cr 0, 0 unit(s)" at 10:45:36, 22 s after map-go; the
party stayed in that area for the rest of the window. PR 1018's far road made the journey long enough to roll one. Set-up fault
(the road's dice), not a sync bug.

Fix: bot word `map-encounters off|restore` (any copy; rule in game-free `src/Mapencounters.cs`, `tests/MapencountersTest.cs`):
`RandomEncountersRoot.EncountersEnabled` false, and back to the value it found. [IL 2.1.7b] `RandomEncountersController.Tick`
returns before `RollTravelEncounter()` when `Game.Instance.BlueprintRoot.RE.EncountersEnabled` is false (the field is read
nowhere else), and both custom edge encounters (`RandomEncounterSelector.TrySelectCustom`) and random ones are rolled inside
`RollTravelEncounter`; `SE_TutorialEncounter` is a `BlueprintRandomEncounter` (blueprint list). The field is loaded game data,
not saved, so every user restores it with an `always` line. Guessed: nothing else starts a travel encounter (no other caller of
`RollTravelEncounter` in the IL; `map-encounter` and story encounters do not go through it and are not affected).
`map-state` off the map now also says when the area is an encounter's (`RE_`/`SE_` name) and names the cure.

Scenarios: n-drop-map and, proactively, the other five that wait for `map-state arrived` after `map-go` (map-travel,
map-travel-4, ch2-map-travel, map-hop, time-weather-leg) switch encounters off for the journey. ch1-thylacine-fork wants an
encounter and is left alone.
Checks added: scenariolint `journey-encounters` (map-go then map-state arrived with encounters on; 4 selftest cases; it flags
exactly the 6 old scenarios) and `map-encounters` in the option-not-restored list (and BotTest's #323 closer list); triage label
`journey-encounter-rolled` (setup) for "not on the world map (in RE_/SE_...".

Ran: MapencountersTest, MapoffTest, BotTest; real build with the 2.1.7b dlls (coretypes ok); full preflight on the 6 scenarios
(0 findings); datacheck 0; scenariolint 0 + selftest; triage selftest; whole suite (see the PR). Not run in the game.
Rerun on the PC: n-drop-map (table of 3), map-travel, map-travel-4 (table of 4), ch2-map-travel, map-hop, time-weather-leg.
The host's result line for `H map-encounters off` should read "world-map random encounters off (they were on ...)".
