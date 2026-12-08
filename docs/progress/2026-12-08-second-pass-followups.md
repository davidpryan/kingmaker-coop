## 2026-12-08 — second review pass: the open findings fixed (H3, M4–M11 and most Lows)

On top of #654–#682 (merged into this branch): d20chance decides only attack and single-target spell-resistance d20s,
keyed by kind (M4); attackwait re-aligns after three differing late results and waits `LagAllowance(1.5, 2, 4)` (M5);
area rounds counted per local area id (M6); scenesets treats the host's list as stale after a local mechanics reload
(H3, two new hooks); triggerhold waits for every held name or the host in the area, capped (M8, new src/Triggerhold.cs),
and runs a held trigger locally when the host leaves; walk-up clicks fall back to `local.interact` when the host's
arrival never comes (M9, new message `clickhost.arrived`); the host pauses a fight for a player silent a few seconds (M7)
and two pause edge cases; restore line cached (M10); sync panel rows by player identity (M11). VerbsTest runs with
rejoinhold off (it failed alone since #668). Left: dispelhost forcing the host's success, 669 GUIContent per row, the
backup ledger's growth, 668 shared names. Whole suite 6982 ok, 0 failed; `tools/build-mcs.sh` coretypes ok. Not run in the game.
