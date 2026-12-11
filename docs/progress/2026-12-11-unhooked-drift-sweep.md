## 2026-12-11 — Sweep of game code the mod does not hook, for drift between copies

- New game-free tool `tools/driftscan/` (`run.sh <Managed>`): every game method that draws randomness or reads a clock,
  whether it is hooked, and the hooked methods above it; `callers` and `il` modes for reading. 362 methods, 216 outside
  UI and visuals.
- Read in four groups (rule rolls, dice and new ids in effects, loot/kingdom/world, timing and ordering) against `src/`.
  **No High or Medium gap**: every site is host-only, or its result is carried by an existing correction. Ten Low rows
  ranked in `docs/research/unhooked-drift.md`; the top two are a joined copy starting a fight on its own a moment early
  (`UnitCombatJoinController` not hooked) and host-owned casters' spell-failure rolls replayed on a joined copy.
- No fix built, so no fake-game test added. Tests: whole suite 10030 ok, 0 failed (cloud, 2026-12-11). Nothing run in the game.
