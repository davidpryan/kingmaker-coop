# Camp rolls (hunting, building, cooking, watch, ambush): who rolls, when, and what the mod does

Question: where do camp tasks roll, when, and does a joined copy roll its own or take the host's result?
Tags: [IL] read in Assembly-CSharp 2.1.7b with Mono.Cecil, [code] read in this repository, [data] scenario files,
[guess] not checked. Nothing here was run in the game.

## Where and when (all in `Kingmaker.Controllers.Rest.RestController`)

- [IL] `Tick` by phase: Camp phase starts `CampCoroutine`; Sleep phase calls `StartSleepPhase` then `TickSleepPhase`
  every tick; SkipTime phase `SkipTime`. Camp phase on its first tick:
  `CalculateNeededRations` -> `Status.RationsNeeded`, `AdvanceGameTime`, then `PerformCampingChecks()` ONCE per camp.
- [IL] `PerformCampingChecks` = `PerformSpecial` (buffs from special-ability characters, no roll) ->
  `PerformHunting` -> (stop if `Status.HuntingRandomEncounter`) -> `PerformCooking` -> `PerformBuilding` ->
  `AdvanceGameTime(CampingState.GetRolesExtraTime(Status))`.
- [IL] Hunting: skipped in a dungeon or when no rations are needed. `RollCheck(Hunters, stat 35, CampingSettings.HuntingDC)`.
  A critical fail starts `StartRandomEncounter(true)` (unless `DisableRandomEncountersOnce`), which ends the camp
  through `StopRestProcess`. Otherwise it sets `HuntingRations` and `ExtraHuntingHours` and advances the clock.
- [IL] Cooking: `PerformCooking` rolls `RollCheck(Cookers, stat 48, recipe.CookingDC)` only when a recipe is chosen,
  the area is not a dungeon and `CheckIngredients()`; `SpendIngredients()` follows. `ApplyCooking` (buffs) runs at the
  start of the sleep phase.
- [IL] Building: `RollCheck(Builders, stat 42, CampingSettings.BuildingDC)`; the result is read later by
  `TryRollRandomEncounter` (BuildingCriticalFail / success lower or raise the ambush chance).
- [IL] `RollCheck(list, stat, dc)`: the unit with the best stat value rolls a `RuleSkillCheck` through
  `Rulebook.Trigger`, with +2 for each helper beyond the first. Returns null for an empty list.
- [IL] Night ambush and watch: `StartSleepPhase` ... `TickSleepPhase` calls `TryRollRandomEncounter()` once, when
  `RemainingTime` drops below the minimum rest time (not per hour; hourly work is only the ration removal and
  `ApplyRestInterval`). It runs camping-encounter blueprints (`UnityEngine.Random.Range` against `Chance`), then the
  area chance `RandomEncounterManager.CampEncounterChance` (`RoundToInt` vs `Random.Range`), adjusted by the building
  and cooking critical-fail chances and, via `GetGuards`, by the guards' perception (`PerceptionDCModifier`,
  `SpecialAlarmGuardSlots`). A hit does NOT call `StartRandomEncounter`: `TryRollRandomEncounter` itself calls
  `RandomEncounterUnitSelector.SpawnCampRandomEncounter`, `PlaceUnitsOutsideOfCamp`/`PlaceUnitsInCamp`,
  `REManager.OnCampEncounterStarted`, `StartCombat` and returns true (on the world map it calls
  `RandomEncountersController.RollCampingEncounter` instead). Corrected 2026-12-10 from the IL (monodis); this line used to
  say the hit goes through `StartRandomEncounter`, and the mod hooked only that, so no night ambush was ever announced
  (PC runs q886, q906b). `StartRandomEncounter` is reached only from the hunting critical fail. `src/Catchpath.cs` now
  checks that every caller of `SpawnCampRandomEncounter` is hooked.
- [IL] End: phase Finished -> `StopRestProcess` (a loading process) -> `Stop()` (weariness, `LastCampTime`, `Reset`).

## What the mod does

- [code] Host: `Start`, `Stop`, `StartRandomEncounter`, `TryRollRandomEncounter` (since 2026-12-10) are hooked (`GameBridge.cs` `AfterRestStart/Stop/CampEncounter`);
  the host's mode change to Rest also announces `camp.start` (covers `StartScripted(false)`, `GapsTick`). `camp.roles`
  tells each player the job list; `camp.end` triggers `RequestHandoff("the party camped")`: a host save the joined
  copy loads. Attackers are sent as `camp.units` (switch `campunits`).
- [code] Joined copy: `RestController.Start` prefix (`OnRestStart`) returns false when `IsWelcomedClient`, sends
  `camp.ask` and logs "Camp start skipped here". So the Rest mode, the coroutine, `PerformCampingChecks`, the sleep
  phase and `TryRollRandomEncounter` never run there for a normal camp. [code] `RestController.ApplyRest` has a
  postfix only (`NothingPrefix`): it keeps used spells, no block.
- [code] `TryRollRandomEncounter` has a report-only hook (switch `rng`, off by default), never a skip.
- [data] `tests/scenarios/camp-jobs.txt`, `camp-watch.txt`, `camp-meal.txt`, `camp-rations.txt`, `camp-ambush.txt`,
  `camp-ask.txt` check that the joined copy ends on the host's save (`expect-same jobs`, `expect-same slots`).
  They are scenario texts, not recorded runs.

Decision: [code]+[IL] for a camp started with the camp fire or the world-map button, the joined copy rolls NOTHING;
it takes the host's result (clock, rations, buffs, jobs) from the save loaded at `camp.end`. HuntingDC, BuildingDC
and the cooking DC are only read on the host.

## Gaps

1. [IL]+[code] `StartScripted(false)` (story `FakePartyRest` from a conversation, "runs on every copy" per the comment
   in `GapsTick`) enters the Rest mode WITHOUT calling `Start`, so `OnRestStart` does not stop it on the joined copy.
   Its own `Tick` would then run `CampCoroutine` -> `PerformCampingChecks` there with the copy's own dice and
   its own `CampingState` (hunting, cooking, building rolls, ration removal, clock advance, even
   `StartRandomEncounter`). [guess] this is a result that differs, and an ambush with no `camp.units`. Not seen; no
   scenario covers a scripted non-immediate rest on a client.
   Fix, host-authoritative: a client prefix on `RestController.StartScripted(bool immediate)` that, when joined and
   `!immediate`, returns false (as `OnRestStart` does) and lets the host's mode change drive `camp.start`/`camp.end`
   and the save. Needs a hook entry in `Main.cs` and `hooks/` regen; not done here.
2. [guess] Even if gap 1 is closed, the world-map camp button path goes through `Start(null)`; it is already blocked.
   Late cases: `StartCamp` / `StartSkipTime` on a client are only reachable after `Start`, so covered.
3. [code] Ambush attackers appear on the joined copy only when `campunits` is on; the combat itself (round rolls) is
   the host's as everywhere else; positions and hp follow the usual copy. The roll that decides an ambush is
   never shown to the joined player (only `camp.encounter`).
4. [guess] `RuleSkillCheck` for hunting/cooking/building shows a UI result window on the host only; the joined player
   sees the outcome through `camp.roles` text and the save. A "camp.checks" line with the three results and DCs
   could be sent from a postfix on `PerformCampingChecks` (host) if players want it; no game state needed.
