## 2026-12-14 — Soak: the largest tables are named, and a soak option measures the heap per load

The 4-hour PC soak (main 814994cd) flagged the joined copies' live heap, 299 -> 356 MB (+13 MB/hour on C1-C3; the host
+4.7 MB/hour), and their "tables entries" 473 -> 2000 (max 2003, flat at the end; host 998 -> 1637). The samples had only
the sum of the tables and no heap probe per load, so neither could be put on a table or on the loads.

What the code says (not confirmed by a run): the only session table bounded near 2000 is `_keyChangedAt` (when each
state-summary key last changed), trimmed by design to the keys changed in the last 120 s once it passes 2000, so the
flat 2000 looks bounded, not a leak. ~2000 entries are well under 1 MB, so they cannot make 13 MB/hour. The joined copies
each loaded the host's save 30 times and the host none, which points the heap growth at loads (run D, 2026-12-07, saw the
same shape); the `loadprobe` switch measures exactly that but was off.

- `ModTables.Top`: an owner's largest tables; each soak sample carries the four largest of the session and the bridge
  (`mod.table.session.<field>`, `mod.table.bridge.<field>`), and the report a `tables largest` line (first/last/max).
- Soak option `loadprobe`: the preamble switches the feature on on every copy (`H feature loadprobe on`, `C`/`C*`).

Tests: FramecostTest (Top), SoakTest (TablesAndProbe); whole suite in the pull request. Not run in the game.
Next soak: add `loadprobe` to the options; bring back the report's `tables largest` and `load probe` lines (and the
progress file). +1.5-2 MB per load on the joined copies would put the growth on loads; about 0 would not.
