## 2026-12-18 — Joined-copy memory per load (#1115): the game skips its asset cleanup on same-area loads; switch "loadunload"

The census soak (`2026-12-18-heap-census-read.md`) showed no mod table growing; the joined copy kept game Unity objects
per load of the host's save (about +45 Materials, +5 Meshes, blueprint parts such as WeaponEnergyDamageDice).

Game code (2.1.7b IL, `Game.LoadArea`): the unused-asset cleanup (`Game.UnloadUnusedAssetsCoroutine`:
`ResourcesLibrary.CleanupLoadedCache`, `GC.Collect`, `Resources.UnloadUnusedAssets`) is started only when the area's
scenes are unloaded; a load into the area already loaded keeps the scenes and skips it (the branch at IL_01f4 after
`SceneLoader.UnloadEntitiesCoroutine`). Every handoff and resync loads the host's save into the joined copy's current
area, so nothing left over by those loads was ever freed. ScriptableObjects and other Unity objects stay alive from the
native side, so their managed parts count in the settled heap. Read from the IL; not seen in the game yet.

Fix: switch `loadunload` (on, joined copies): when the mod's own load of the host's save ends in the same area it began
in, the game layer runs `Resources.UnloadUnusedAssets()` once (it frees only what nothing references; no
CleanupLoadedCache, which would drop resources the kept scenes still use). Rule game-free in `src/Loadunload.cs`.

Tests: LoadunloadTest (new), whole suite before the PR. Real build with the game dlls: `coretypes: ok`. Not run in the
game. Verify: one 2-copy soak with `loadprobe`; the joined copy's per-load figure should fall from ~1.6 MB toward the
host's (~0.2 MB) and the census should stop showing Materials per load.
