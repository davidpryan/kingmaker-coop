## 2026-12-16 — healthtrig-hit finds the trigger's unit; healthtrig and boss-phase get a fixture (hollow68)

PC run 2026-12-16 (job hollow68, main d968183c): healthtrig and boss-phase were HOLLOW on `H healthtrig-hit half -> skip: this
area has no health trigger with a living owner listening`. Two causes, both test-side:
1. Bot bug: the picker asked `GameLogicComponent.GetSubscribingUnit()`, which is the component fact's `Fact.GetSubscribingUnit()`;
   Fact returns null and only `OwnedFact<UnitDescriptor|ItemEntity>` names a unit [IL 2.1.7b]. Health triggers are BlueprintArea
   components (areas dump), so the step could never find one, in any area.
2. Set-up: neither scenario named a fixture, so both ran in the chunk's default save (no trigger).

Fix: the picker collects the UnitHealthTrigger/EvaluatedUnitHealthTrigger subscribers and finds a living unit of
`UnitHealthTrigger.Unit` (BlueprintUnit; the game fires for any damaged unit of that blueprint [IL]) or `Evaluated...Unit.GetValue()`.
New `healthtrig-hit cross` (`src/Healthcross.cs`, game-free): the least damage that crosses the next threshold by the game's own
double arithmetic. healthtrig: fixture ch3-soul-jars (VordakaiTombLevel2), spawns CephalLorentus (bcef8ede..., triggers 80/55 %)
neutral and crosses 80 %. boss-phase: same fixture, Vordakai spawned at full hit points (`hp 40` sat under the 50 % threshold
already, so no crossing could happen). Both load the fixture back in an always line.

Check: scenariolint `healthtrig-unfixtured` (healthtrig-hit with no `# fixture:`; selftest case). `tests/HealthcrossTest.cs` sweeps
every hp/max/percentage against the game's test. Real build + coretypes ok; preflight on both: 0 findings; datacheck 0.
Not run in the game. PC rerun: healthtrig boss-phase.
