## 2026-12-08 — hook inventory table no longer committed

`tools/hook-inventory/inventory.txt` is gitignored (it conflicted in most PRs, 305 lines of one table). It is still made by `tools/regen.sh` / `tools/build-mcs.sh`
when the game's dlls are present; nothing in the tests reads it. `hooks/hooks-<version>.txt` stays committed (the game build check's input). Docs/tooling only; nothing ran in the game.
