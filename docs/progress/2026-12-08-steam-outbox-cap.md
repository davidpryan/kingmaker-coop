## 2026-12-08 — C10: the Steam outbox cap counts Steam's own queue for the peer

Finding C10 of `docs/risks/n-player-edge-cases.md`. `P2PTransport`'s 4 MB trim and 32 MB close (#258) acted only on
the mod's own outbox (packets Steam refused). Steam's reliable send takes and queues, so for a slow but alive peer
the cap could never fire and relayed orders and decisions to it grew without bound in Steam's queue (with 3 joiners
every order is relayed to every peer).

- `P2PTransport.Send` now trims when `OutboxBytes + InSteam(p)` passes `OutboxTrimBytes`, and `TrimOutbox` closes the
  link when that sum passes `OutboxCloseBytes`. `InSteam` is the figure `PriorityBytesWaiting` already used (Steam's
  `BytesQueuedForSend` less the recent bulk allowance), now one helper for both. Only snapshots in the mod's own
  outbox can be thrown away; bytes Steam holds cannot be taken back, so past the close mark the link is closed.
- The "far behind" line is now written per peer (at most every 10 s each, it was one shared timer) whenever the
  trim mark is passed, with the total, the part Steam refused and the part in Steam's queue.
- Whole suite (offset 10000): `test-quiet: 7797 ok, 0 failed, exit 0, 649 s`.
- Check: `LanesTest.SteamQueueCap` (fake Steam that takes everything and reports a queue per peer, two joiners):
  the line names the slow peer and Steam's figure past the trim mark; past the close mark only the slow peer is
  closed. Both checks failed before the change (no line, no close).
- Guessed, not observed: that Steam's reliable `SendP2PPacket` keeps taking while a peer is slow and that
  `GetP2PSessionState.m_nBytesQueuedForSend` grows with it. Nothing here has run in the game.
