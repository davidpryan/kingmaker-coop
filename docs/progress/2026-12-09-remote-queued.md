## 2026-12-09 — an order from another copy that the game queued is no longer cancelled when it starts

PC run of sr-wait on a table of 4: the joined player cast Magic Missile three times; the host made 2 spell resistance
checks, the joined copies 3, and castwait #2 had no host answer (neither "went" nor "lost"). The host's log had one
"Order for Valerie - UnitUseAbility [unknown]: cancelled here: belongs to <player>".
- Cause [IL]: the order hook sits on the inner `UnitCommands.Run(cmd, fromQueue, doNotClearQueue)`, which also starts
  queued orders (`RemoveFinishedAndUpdateQueue`). A Run that meets a non-interruptible current order, or a running
  one at the same target, queues the new order instead (`TryAddToQueueInsteadOfRunImmediately`). A remote order queued
  that way started later, outside the apply call (`ApplyingRemote` false), so `OnLocalRun` took it for a local order of
  a character this copy does not own and cancelled it. [guess] The third cast was queued behind the second on the host.
- Fix (`src/Game/GameBridge.Remotequeue.cs`): every order passing the hook while `ApplyingRemote` is marked (weakly,
  per object); a marked order that comes back through the hook runs. Applies on the host (joined players' orders) and
  on joined copies (the host's orders), for every kind of remote order.
- Tests: wiring check in `OrderoriginTest`. Built against 2.1.7b (`coretypes: ok`). Whole suite: 9167 ok, 0 failed. Not
  run in the game.
- Open [IL]: a new Run of the same spell while the previous cast still runs merges into it (`UnitUseAbility.TryMergeInto`
  swaps the target) and that cast never happens on that copy; not seen in a log yet.
