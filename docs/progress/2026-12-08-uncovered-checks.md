## 2026-12-08 — Uncovered risks: automatic lethal check (Shrewish Gulch) and S8 perception conditions

Round type: risk cover (thread "Cover the 22 uncovered risks", package `checks`). No sync change; two scenarios and
five test-bot words. Nothing here has run in the game.

**Shrewish Gulch (walkthrough-middle item 15 and its addendum).** Looked up in the 2.1.7b data: no blueprint name holds
"Shrewish", "Shallow", "Lost Brother" or "Edrist"; the only Gulch is `DragonleafGulch` (area, kingdom event, location).
The area data holds six automatic checks: `RollPartySkillCheck` 5 (BigKamelandsOutdoor Lore (Nature) 20, BloodFurrows
Lore (Nature) 19 x2, VarnholdVanished Perception 20 x2) and `RollSkillCheck` 1 (GoblinTrap Perception 23). None has a
`Kill`, `DealDamage` or `DamageParty` in a branch (the 75 of those in the area data sit elsewhere; the BloodFurrows
branches are cut short by the dump, and from their comments and flags they are a bark and a flag). No DC 35 check.
The wiki line is therefore unverified and most likely a mix-up; a "book event" check of that kind would be a dialog
check, which takes the host's result (`dialog.check`). The automatic checks that exist are the host's with
`scriptrolls` (on by default). Known gap, not fixed: a joined copy that runs such a script before the host's result is
there rolls its own and logs it (`RunAction` is synchronous in its list, see the head of `GameBridge.Scriptroll.cs`); in
2.1.7b none of those branches kills. Scenario `auto-check-death` builds the shape on any save: a `RollPartySkillCheck`
(Mobility 35, then 0) whose failure is the game's `Kill` on the bot's summon; both copies must agree on the result and
the death.

**S8 (PerceptionTrigger, CheckUnitSeeUnit).** IL: `PerceptionTrigger` keeps no state; `OnEntityNoticed` runs `OnSpotted`
for its map object, `HandleUnitSpotted` for its unit (all four uses in the data are map objects). The event is raised
only by `PartyPerceptionController.RollPerception` (skipped on a joined copy, `AllowPerceptionRoll`) and `SpotMapObject`,
and by the mod's `ApplyObject` when the host's found state arrives. So the trigger fires once per copy from the host's
roll: no fix. Its actions are `HideMapObject` (unhide; shown state follows `hostlists`) and a bark. `CheckUnitSeeUnit`
(C31_OldCaveDungeon, three container triggers) reads `UnitGroupMemory.Find(target).Visible` on each copy; its branches
are `SwitchToEnemy` + the AlarmWentOff cutscene, or a dialog (the host's). Left as a per-copy condition (Low; one area);
scenario `perception-trigger` prints it on both copies with `sees`.

New bot words (`src/Game/GameBridge.BotChecks.cs`): `autocheck-kill`, `autocheck-ready`, `spot-hidden`, `spot-count`,
`sees`. Members checked with Cecil; guessed: that a mod's own `UnitEvaluator` made with `ScriptableObject.CreateInstance`
is accepted by the game. Real build (game libraries 2.1.7b) compiles, `coretypes: ok`, hook list unchanged.

Game run line: `scenarios: auto-check-death, perception-trigger` (the second needs a hidden object within 60 m).
