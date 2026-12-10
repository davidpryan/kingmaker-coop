## 2026-12-10 — Camp night ambush was never announced: hook the roll that spawns it, and check the call path

**Failing (PC run q906b, third run in a row):** camp-watch [x005], rest-encounter and rng-gens [x009]: "C camp-note expect
attacked" saw "Camp is over; loading the host's save". The host log shows the attack did happen (combat started 0.4 s
after "Camp over" with Wolf, Wolf; cleanup killed them), but no "A camp encounter started on the host" line and
"announced 0". Turn-based combat plays no part: the announcement is missing before any turn is taken.

**Cause [IL 2.1.7b, monodis]:** `RestController.TryRollRandomEncounter()` (the night's roll) spawns the attackers itself
(`RandomEncounterUnitSelector.SpawnCampRandomEncounter`, placement, `OnCampEncounterStarted`, `StartCombat`) and never
calls `StartRandomEncounter(bool)`, which is only the hunting critical-fail path. The mod hooked only
`StartRandomEncounter` (docs/research/camp-rolls.md said the night hit goes through it). PRs 804, 887 and 900 changed rest
length on the guess that the camp ended before the roll.

**Fix:** `CampEncounterPrefix`/`CampEncounterPostfix` now also hook `TryRollRandomEncounter` (core; listed in
`HookOwners.MultiHooked` beside the report-only rng hook). The prefix no longer needs `InGame` (the sleep phase runs
between the camp's loading processes). rng-gens' camp step now expects `one-side` (a joined copy never camps).

**The mistake as a check:** `src/Catchpath.cs` catch rules ("every game method that calls X is hooked with prefix P").
`tools/hook-inventory` reads the game's IL and writes `hooks/callers-<version>.txt`; it warns (so regen and
`tools/build-mcs.sh` fail) and `tests/CatchpathTest.cs` fails when a caller is not hooked. The test failed before the
fix with exactly the TryRollRandomEncounter line.

**Ran:** `tools/test-quiet.sh` whole suite (see the PR); `tools/build-mcs.sh` on the gamelibs copy: coretypes ok; hook
inventory: 255 of 255 hooks match 2.1.7b. Not run in the game yet.

**Rerun:** camp-watch, rest-encounter, rng-gens (and camp-ambush, camp-jobs as neighbours of the changed hook).
