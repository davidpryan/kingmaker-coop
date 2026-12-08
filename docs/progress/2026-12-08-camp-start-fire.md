## 2026-12-08 — camp-start waits for the fire; camp-camouflage compares camp jobs after the camp

Follow-up of PR 685 (merged) after its first PC run. Supersedes the camp-start and camp-camouflage parts of PR 712.

The PC run (16 passed, 3 failed) showed two things; neither is a mod sync bug.

- `expect-same camo 4` before the camp: host "builders Valerie:stealth-15", client "builders none". Camp jobs live in the
  host's `CampingState`, are set only in the host's camp screen, and reach the others with the save that ends every
  camp (`AfterRestStop` -> `RequestHandoff`). The bot's `camp-role` sets them on the host before a camp, so the client's
  old lists were expected; the scenario compared at the wrong time. Now it compares the new "party" word (every member's
  Stealth) before the camp and "camo 4" (builders and specials) only after the camp and `expect-instep`.
- `camp-start` threw `NullReferenceException` in `UnitInteractWithObject.get_TargetObject`: the fire just spawned had
  no `MapObjectView.Data` yet (IL). `camp-start` now checks that first, keeps the walk pending and answers ok;
  `camp-go`, which scenarios already retry, starts the walk once the fire is ready; `camp-end` drops a pending walk.
  This also fixes the same failure in camp-jobs, camp-meal, camp-watch, deadline-rest, encumbrance and rng-gens, which
  use the same words. PR 712's extra guards (no party, no area, SpawnCampPlace throwing, no command queue) are kept here. The scenario unpauses the host before camp-start.

Ran: `tools/build-mcs.sh` against the game libraries ends `coretypes: ok`; whole suite on main + this change 6862 ok, 1 failed (a syncpanel check, game-free and untouched here; `tools/test-quiet.sh Syncpanel` then passed 29 ok, 0 failed, so it looks timing-dependent).
Nothing of this has run in the game yet.
