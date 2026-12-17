## 2026-12-17 — Joined-copy heap per load (#1115): the game-free side ruled out, and a soak control to split game from mod

The 6-hour soak (`2026-12-17-soak-6h-read.md`) saw the joined copies' settled heap climb about 1.9 MB per host-save
load (37 loads), the host nearly flat. What the cloud can check:

- **Session (game-free) keeps nothing per load.** New suite `LoadheapTest`: a joined copy receives and loads 30 host
  saves of 2 MB; its settled heap after load 30 is 0.13 MB above load 3 (log lines). Keeping one save's bytes per load
  would be about 54 MB. The suite fails above 8 MB.
- **GameBridge's own tables are flat** (the soak's `mod.table.bridge.*`, every collection field of GameBridge, static
  or not, minute 30 to 360), so a growing List/Dictionary field of the bridge is not it either.
- **A sweep of the rest of `src/Game/` and `src/Main.cs`** (subscriptions, Unity callbacks, objects made per load,
  caches in nested classes, PortraitHashQueue, Snapdelta windows) found nothing made or kept per load: every
  EventBus subscription is a guarded singleton, nothing creates a Texture2D/Sprite/GameObject per load, and the
  nested caches are capped or cleared. Read from the code only.
- `GameBridge.LoadSave` loads through the game's own path (`SaveManager.LoadZipSave`, which keeps nothing per the IL,
  then `Game.LoadGame` / `MainMenu.LoadGame`), the same one a player's own load uses.

So the remaining suspect is the game's own load (a player loading many times in one sitting), which the cloud cannot run.
Not fixed: nothing in the mod was found to fix.

- Soak action `hostload=<weight>` (0 unless given): the host writes and loads a plain manual save of its own
  (`own-save` / `load-save manual name SoakHostLoad`). With `loadprobe`, the host's `heap.load_delta_mb` says whether
  the game keeps the ~1.9 MB (host climbs too) or the join path does (only joined copies climb). `docs/soak.md`.

Tests: LoadheapTest (new), SoakTest (hostload lines, off by default); whole suite before the PR. Not run in the game.
Next soak (not started here; one is queued by the coverage thread): add `loadprobe hostload=1` to its options, or to the
one after it, and read the host's `load probe` line against the joined copies'.
