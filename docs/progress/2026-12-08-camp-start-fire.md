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


### PC run of PR 716 (head 676bbf9): the walk still threw

`camp-start` answered "the walk to the fire threw NullReferenceException", and so did every `camp-go` retry, with the
fire's map object data present. Real cause (IL): `UnitInteractWithObject`'s constructor leaves `Interaction` null for any
interaction that is not Approach, and `RestInteraction` is Direct. The game's click calls `InteractionComponent.Interact`,
whose `RestInteraction.OnInteract` orders the party's `UnitApproachCamp`. `camp-start` and the host's `ApplyCampAsk` (a
joined player's camp request: it never walked the leader either) now call `best.Interact(leader)`. With no camp, no save
followed, so that run's "after the camp" builders difference says nothing yet.

Ran after this fix: `tools/build-mcs.sh` ends `coretypes: ok`; whole suite 6863 ok, 0 failed. Not run in the game yet.

### PC run of e9c82d0: the walk works, the camp never ends

The leader walked, the camp screen opened, `camp-go` started the camp, and the host rolled the building check
(SkillStealth dc15, roll 19, passed). The camp then sat in phase Camp for 300 s. IL: after `CampCoroutine` rolls
hunting, cooking and building, it raises `HandleCampPhaseFinished`, and the game waits for the results window's "rest" button
(`RestCampController.ContinueRest` -> `RestController.ContinueRest(time)`). `camp-end` (`RestController.Stop()`) in that
phase left the game in Rest mode with the camp window open, so no save went to the joined copy, its builders stayed
old, and the next scenarios could not start. New bot word `camp-continue [hours]` presses that button. `camp-jobs over`
presses it once by itself, 8 s after `camp-go`, so the other camp scenarios (camp-jobs, camp-meal, camp-rations,
deadline-rest, encumbrance, rest-fatigue) finish their camps too. Also seen: the camp screen made the leader (Vyleen) the builder in place of the
bot's `camp-role` pick (Valerie).

Ran after camp-continue: `tools/build-mcs.sh` ends `coretypes: ok`; whole suite 6863 ok, 0 failed. The end of a camp has not run in the game yet.
