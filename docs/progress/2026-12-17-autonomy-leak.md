## 2026-12-17 — Joined-copy memory per load (#1115): the autonomy log held each load's action lists; fixed

The load-probe soak (`2026-12-17-soak-loadprobe-read.md`) put the growth on the join path: the host's own loads +0.05
MB each, the joined copies' +0.86-1.00 MB per load of the host's save. Read from its bring-back (pc-queue
`results/2026-12-17-soak-6h-loadprobe/`): inside the load windows the joined copies gained 40-49 MB over 43-46 loads, the
host 11 MB over 115; between loads all four gained alike (80-103 MB).

Cause (from the code; not yet seen in the game): the client-only "autonomy" log (switch `autonomy`, on by default,
`GameBridge.Autonomy.cs`) counted top-level action lists in `AutoArea.Lists`, a table keyed by the `ActionList`
object. A scene's action lists are made again by every load, so each load added new keys, and each key held a list of
the area as it was before the load, with everything its actions reach, until the cap of 600 per area (about 45 loads of
the soak's one area at ~13 lists a load). The host never runs that log, which is why only joined copies grew. The table
is a nested-class field, so the soak's `mod.table.bridge.*` (GameBridge's own fields) did not see it.

Fix: `ListTally` (`src/Autolists.cs`, game-free): the stats are kept by the list's signature (starter and action names,
text only); the list objects are only a cache, emptied when a load starts. At the same moment the log lets go of the
other game objects it held (the unit cache, the last rule, the game modes). No count is lost; lists with the same
starter and actions now share one row.

Tests: AutolistsTest (30 loads of 12 lists of 1 MB: 0 of 360 old lists kept, counts kept by signature; control: the
old object-keyed table keeps all 360), whole suite before the PR. Real build with the game dlls: `coretypes: ok`.
Not run in the game. Verify: one 2-copy soak with `loadprobe` and plenty of handoffs; the joined copy's per-load figure
should drop from ~0.9 MB to about the host's (~0.05 MB).
