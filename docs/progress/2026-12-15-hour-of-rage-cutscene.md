## 2026-12-15 — hour-of-rage-late(-4): the cutscene branch set up on purpose; `cutscene-last need`; lint print-skip-hollows

PC fixture job 2026-12-15-build-fixtures2 (main 96349634): hour-of-rage-late (15/0/17) and hour-of-rage-late-4 (39/0/17)
PASSED hollow: `H cutscene-last -> skip: no foreground cutscene started here or announced by the host yet`, and that skip
skipped the second half (both kill steps' comparisons after it, the quest clock).

Cause (scenario fault, not a sync bug): the first step killed the three Brevoy groups AND BarbarianGateDefenders in one
frame. The area's trigger (BrevoyBorderlandsOutdoor, areas dump: SummonPoolTrigger BarbarianGateDefenders, "If Lander comes
or Brevoy forces alive") plays EvilLebedaComes and unlocks LebedaSceneShown only while a Brevoy group lives; with them dead
it takes the other branch (Objective_0001 of BlindedByRage complete), so no cutscene was the game's right answer, and the
print step's skip hid the rest.

Changes: step 1 now kills only BarbarianGateDefenders after `expect-min members 1 H` on FirstBrevoyGroup, so the cutscene
branch is certain; then `expect-min = 0 H` on `get-flag LebedaSceneShown` (fails when not set), `retry 30 H|C cutscene-last
need EvilLebedaComes`, waits for `cutscene-state none` on every copy, then the flag and quest comparisons. Step 2 kills the
allies and every other group. Bot word: `cutscene-last need [name]` fails instead of skipping (`SceneMemory.LastAnswer`,
tested in ScenepickTest). Check: scenariolint `print-skip-hollows` (a `cutscene-last` without `need` before comparisons);
the four older scenarios it finds are in known.txt until a run names their cutscenes.
Verified: the trigger's conditions and actions (areas dump). Guessed: that EvilLebedaComes reaches the joined copies as a
host announcement within 30 s. Not run in the game. Rerun on the PC: hour-of-rage-late, hour-of-rage-late-4 (fixture ch4-rage).
