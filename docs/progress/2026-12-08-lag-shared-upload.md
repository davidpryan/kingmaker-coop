## 2026-12-08 — Risks C7 and C9: a shared host upload and one slow link in the test network; N-PLAYER 1.3 and N2 corrected

Rows C7 and C9 of `docs/risks/n-player-edge-cases.md`. Game-free and docs only; nothing here has run in the game.

- C7: `LagTransport` (`src/Net/Transport.cs`) gets `SharedUploadBytesPerSecond` (one upload for all connections of
  the transport; links take turns by slice or message, starting after the link that sent last) and a per-connection
  speed (`SetLinkBytesPerSecond`, or `SlowLinkOrdinal`/`SlowLinkBytesPerSecond`: the n-th connection the transport
  sends to). With neither set the link is exactly as before (`l.FreeAt += cost`). New profile `four-home` in
  `NetProfile.Party` (not in `NetProfile.All`, so Netprofile's two-player flows and Attackwait keep their runs):
  60 +/- 20 ms, 1 % per 1200-byte packet, 1.2 MB/s shared upload, the second connection at 250 KB/s (on the host the
  second joiner; a joiner's copy has one connection, so only the shared limit applies). `LagTransport.FromSettings`
  makes the link from a lag.txt text; `Main.LagFromFile` uses it so a profile name carries all of its fields (the five
  numbers could not carry the shared upload). Listed in `CONTEXT.md` and `tests/scenarios/lag-moderate.txt`.
- Checks: LanesTest `SharedUploadChecks` (three 1 MB saves: per-link 256 KB/s still ~4.06 s each; shared 1.2 MB/s
  all near 2.6 s; one link at 250 KB/s ~4.2 s, the others by 2.6 s; a priority message to a third connection is not
  stuck behind two others' bulk; four-home's slow link is the second connection; bad-link unchanged). With the shared
  budget switched off in the code the shared check fails (0.05 s each). NetprofileTest: lag.txt "four_home" gives the
  whole profile; a party flow, three joiners on a PartyHub under four-home, one 3 MB save to all: times 11.8, 13.3,
  11.8 s with the slow joiner at 13.3 s, i.e. the fast joiners already wait for the slow one (C2, Session.PumpSave), now
  visible in the harness ("info [net] four-home party: save fan-out times ...").
- C9: `docs/design/N-PLAYER.md` 1.3 now quotes run C's 14 MB (~16 KB/s with saves, ~2-9 KB/s without; run B's 67 MB
  was quoted before) and the steady-state row is 2-9 KB/s per joiner; N2 and section 7 item 6 now point at
  `Session.PumpSave`/`BulkQueued` (C1/C2): P2P's `BulkBytesPerPoll` budget is per peer (`int sent = 0` in
  `SendQueued(p)`).
- Whole suite (`COOP_TEST_PORT_OFFSET=9000 tools/test-quiet.sh`): `test-quiet: 7805 ok, 0 failed, exit 0, 650 s`. Build: `coretypes: ok`.
- In-game line (not run): a table of 4 copies with `autotest/lag.txt` holding `four-home` on every copy, run.txt
  `n-join` (then compare a save hand-over's times per joiner in the log).
