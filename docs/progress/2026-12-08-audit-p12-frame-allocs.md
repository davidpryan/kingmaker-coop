## 2026-12-08 — Audit P12: two small per-frame allocations gone

- `Session.GameTrackTick` (recording is on by default, both copies) made a `GameState` and built its key string every
  frame. It now reads the five values into locals and makes the state and key only when one of them changed; what is
  recorded is the same.
- `Loadlimit.OwnLongest` / `PeerLongest`, read every frame through `Scale`, used LINQ `Max()` (an enumerator box per
  call, and since PR 695 one more for the peers). Plain loops now; same results (values are never negative).

Report-free change; tests `LoadlimitTest`, `BlackboxTest` and the game-track checks unchanged and passing. The
allocation saved (~250 B a frame) is the audit's estimate, not measured. Nothing here has run in the game.
