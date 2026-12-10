## 2026-12-10 — The game's own code on a save, in the cloud (plan item D): go

Round type: research and tool. `tools/savemodel/` stubs the engine's native calls in copies of the game's dlls
(Mono.Cecil), loads saves with the game's own types and save reader under plain Mono, and runs the mod's statehash code
on them. 5 of 5 fixtures and all 49 of their area files load; player.json round-trips exactly; statehash player and party
sections run unchanged and deterministically, and catch a one-point edit. Two findings for the sync side: deep party
hashes hold the whole party per unit (one change marks 6 of 7), and gold is not in the player section. Details and
cost: `docs/research/savemodel.md`. Saves were copied from the PC's `local/fixtures` into the cloud container only.
Nothing here ran in the game.
