## 2026-12-15 — build-dungeon-stage reached no stage and passed; a skip in a build recipe is now a FAIL

PC fixture job 2026-12-15-build-fixtures2 (main 96349634): build-dungeon-stage PASSED (10/0/8) but wrote no save; its
`retry 300 H dungeon-fingerprint` answered "skip: not in a Beneath the Stolen Lands stage (DungeonStartHub_Roguelike)"
for 300 s (a skip does not end a retry), and the skip then skipped the rest, the fixture-save included.

Cause (set-up / bot fault, not a sync bug), read in the IL of 2.1.7b: `ActionGoDeeperIntoDungeon.RunAction` returns at once
with `UberDebug.LogError("Current area '{0}' is not a dungeon")` when `CurrentlyLoadedArea` is no `BlueprintDungeonArea`.
The hub is none (the bot's own code treats it as `area == null`), so `H dungeon-deeper` in the hub did nothing and still
answered "ok". The hub's exit (`BlueprintAreaTransition EnterTheGungeon`, areas dump) runs `ActionEnterToDungeon
{ FirstStage = 1 }`: Stage raised to 1, then the party window (`IGroupChangerHandler.HandleCall`) whose confirm calls
`Game.LoadArea(GetCurrentStageEnterPoint(), AfterEntry)`. The DLC is present on the PC (fixture-check: dlc Endless).

Changes:
- `H dungeon-deeper` in the hub (host only; a joined copy fails, it must not make a stage) does those two steps itself,
  without the window. In a stage, a go-deeper that left the stage number unchanged is a FAIL, never "ok"
  (`Dungeonkeep.HubEnterStage`, `HubEnterRefusal`, `DeeperAnswer`; game part `GameBridge.Dungeonkeep.cs`).
- Stage-only words (`dungeon-fingerprint`) FAIL in the hub instead of skipping (`Dungeonkeep.NotInStage`), so the retry
  waits for the stage's load and a recipe stuck in the hub fails.
- The check ("every mistake becomes a check"): `src/Buildstrict.cs` — in a `build-*` scenario a step's own "skip:" answer
  is a FAIL and the rest of the recipe is not run (its `always` lines are). `tests/BuildstrictTest.cs` runs the bot end to
  end on the fake game; it fails without the rule.
- Recipe header and `retry 30 H dungeon-deeper`.

Game members: verified in the IL (ikdasm of Assembly-CSharp 2.1.7b): ActionGoDeeperIntoDungeon.RunAction body,
ActionEnterToDungeon.RunAction / FirstStage, PlayerDungeonState.Stage (public get/set), GetCurrentStageEnterPoint (public),
Game.LoadArea(BlueprintAreaEnterPoint, AutoSaveMode) (public), AutoSaveMode.AfterEntry = 2. Guessed: that loading the
stage's enter point without the party window makes the same stage as the exit would (the window only picks the party).
Not run in the game. Rerun on the PC: build-dungeon-stage, then check-dungeon-stage, dungeon-deeper, dungeon-pack-loot,
dungeon-shrine (job kind fixtures, `dungeon-stage`).
