## 2026-12-07 — scenarios for the uncovered late, wiki and scan rows (kingdom-finish, rest-resources, achievements-copy)

New part `src/Game/GameBridge.Botrisk.cs` (bot only): `kingdom-finish`, `resources`, `resource-spend`, `pet-state`, `pet-kill`, `achievements-state`;
scenarios `kingdom-finish`, `rest-resources`, `achievements-copy`. Rows decided without a scenario, with reasons, in `docs/risks/coverage-late-wiki-scan.md`.
Ran: `tools/build-mcs.sh` with the project's gamelibs (compiles, `coretypes: ok`); the whole game-free suite (see the commit). Never run in the game.
