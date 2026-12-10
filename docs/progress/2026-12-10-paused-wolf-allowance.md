## 2026-12-10 — Wolf left 4.9 m off after the camp ambush: a pause froze it mid-run with the "moving" position allowance

**Failing (PC round h at 9e3c674):** camp-watch (q940x002) and rng-gens (q940x003): `expect-instep` after the night
ambush, "party.AnimalCompanionUnitWolfEkun.pos: host=24.0,33.5 here=20.7,37.1" (20.9,36.9 in the other pair) for the
whole 60/120 s. Every other value agreed.

**Cause (from the joined copy's log and difference report, kc-test-a diff-20261210-034105-p1.txt):** after the camp the
host relayed its AI's attack orders (03:40:53.999) and its auto-pause stopped both games 54 ms later (03:40:54.053).
The joined copy never camps, so its party was not at the host's camp spots and had just started to run. Paused mid-run,
the movement agent still reports `IsReallyMoving`, so `PositionToleranceFor` gave each runner the moving allowance (4 m
plus speed times about 0.25 s) for the whole pause. Amiri (4.0 m), Linzi (3.4 m) and Harrim (2.5 m) were inside the state
check's 4.5 m; the wolf at 4.9 m was not, and its widened allowance kept it from being corrected. The wolf's speed and
the agent's state in the pause are inferred (no log line names them); the timing and positions are from the logs.

**Fix:** `src/Movetol.cs` (game-free) picks the allowance; while this copy's game is paused a unit gets the standing 4 m
(nothing moves here, and the host's paused position is exact). `GameBridge.PositionToleranceFor` and `MovingTolerance`
use it; the own-turn rule of turn-based fights is unchanged. Each joined copy decides for itself (2-4 players). A first
log line "a unit frozen mid-move by the pause gets the standing position allowance" shows it happening in a game run.

**Test first:** `tests/MovetolTest.cs` failed 4 of 15 before the fix (the q940 wolf case among them), 0 after.
**Replay:** the round h recordings (q940x002, q940x003; 6 files) replayed with `tools/replay/corpus.sh`; the rule lives
in the game layer, which the replay does not drive, so the replay shows no change (expected).

**Every mistake becomes a check:** not a set-up fault; the test above is the check.

**Ran:** whole suite `tools/test-quiet.sh`: 9660 ok, 0 failed (687 s); `tools/build-mcs.sh` on the project gamelibs: built, coretypes ok. Not run in the game.
**Rerun:** camp-watch, rng-gens (and rest-encounter, which shares the ambush path).
