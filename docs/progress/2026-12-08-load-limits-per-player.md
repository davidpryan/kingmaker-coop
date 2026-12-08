## 2026-12-08 — N-player C5: per-player load limits (one slow loader no longer stretches the others' waits)

Finding C5 of `docs/risks/n-player-edge-cases.md`: `Loadlimit.Scale` uses the longest load of *any* connected copy, so
with four players one slow machine (600 s loads) made every player's own "still loading" waits 2 x 600 s = 1200 s.

- `Loadlimit.ScaleFor(floor, who)` = `Of(floor, max(OwnLongest, that player's longest))` (game-free; a player with no
  number yet gets the floor unless this copy's own loads raise it; switch "loadscale" off gives the floor).
- Host uses it per player in `ExpireAwaitingReady` (each id still loading the last save) and in the lost-while-loading
  check in `LeaveTick` (per `kv.Value.Id`).
- Kept on the table-wide `Scale`: the host's load pause (`LoadPauseTick`, being changed under C6), the Steam
  transport's `SilentPeerSeconds` (one value per transport, not per peer), the host-turn save waits (they wait on
  everyone), the test bot's holds, and the client's limits for the host (its only peer).
- Checks: `LoadlimitTest.PerPlayer` (fails with `ScaleFor` = `Scale`: 3 FAIL) and `NedgeTest` "C5 own load limit"
  (Ann with 30 s loads silent in a loading screen is dropped after ~300 s while Bo's loads are 600 s; fails before the
  `Session.cs` change: still 4 players after 400 s). `LoadlimitTest.Hang` now gives the 927 s to the player's id.
- Mutation `loadlimit_for_all` (COOP_MUT) puts the old behaviour back.

Nothing here has run in the game. A run that would show it: four copies, one with a slow disk; the others' "not
waiting any longer for X to finish loading" and lost-while-loading lines should come at their own limits.

Whole suite (offset 8000): `test-quiet: 7803 ok, 0 failed, exit 0, 644 s`.
