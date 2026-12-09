## 2026-12-09 — a remote order no longer drops an earlier remote order the game queued; thin domains borrow the host's delay

PC run after PRs 878 and 880 (sr-wait, sr-roll, ray-wait on a table of 4: 127 passed, 1 failed): in sr-wait the host
made 1 spell resistance roll for the joined player's 3 Magic Missiles; the caster's copy rolled its own twice. The
host's log has "from another player: Attack", "from another player: Ability", the line of PR 880 ("an order from
another player that the game queued starts now (UnitUseAbility)") once, and no refusals.
- Cause [IL] + [guess]: the caster's Valerie was attacking the dragon (her owner's AI, sent as "Attack"), so the remote
  cast at the same target was queued behind the attack on the host (`TryAddToQueueInsteadOfRunImmediately`). Every
  `UnitCommands.Run` that does not come from the queue clears the queue first (private `Run(cmd, fromQueue,
  doNotClearQueue)`), so the next remote "Attack" for her dropped the queued cast; a lagging host often gets both in one
  frame. On the owner's copy the cast had already started. The log has the orders, not the queue, so the sequence is a
  guess.
- Fix (`src/Game/GameBridge.Remotequeue.cs`): a remote order for a unit whose queue holds an earlier remote order (marked
  by PR 880) is run through the inner `Run(cmd, false, true)` (doNotClearQueue), so the earlier one keeps its place.
- `HostLag.WaitFor`: a domain with fewer than 4 delays of its own uses every domain's delays together. sr-wait casts 3
  times, so "sr" never had enough of its own ("sr p90 - of 1") and every check waited the base 1.5 s.
- Seen in the same run: the copies started with switches that must match the host's (attackhost, castwait, ...) off
  while the host had them on (startup WARNING); with attackhost off a joined copy has no attack delays to borrow.
- Tests: `HostlagTest` (borrowing), `OrderoriginTest` wiring. Built against 2.1.7b (`coretypes: ok`); hook list
  regenerated (the inner Run is now also looked up). Whole suite: 9194 ok, 0 failed. Not run in the game.
