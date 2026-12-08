# 2026-12-08: single-joiner sweep, part 1 (exit warning, notice list, join-ask line)

A sweep of the whole mod for code that assumes one joined player (sync lesson 8; three read-only passes over
`Session.cs`, the other rule files and `src/Game/` + `Main.cs`). Most of the code already keys state by player. Fixed here:

- `Exitbusy` held one warned player for the whole host. With three or four players, P4's refused exit replaced P2's
  warning, so P2's "click again to leave anyway" was refused again; two players alternating could stay blocked for as
  long as the level-up or trade lasted. The warning is now kept per asker (expired ones dropped).
- `Noticelog` merged any two lines of a kind that differed only in digits, meant for ticking lines ("No word from the
  host for 12 s"). With default names ("Player", "Player 2", ...) it also merged "Player 2 left" into "Player 3 left"
  and "Paused by Player 2" into "Paused by Player 4", so F6's list lost exactly the lines it was for. Only lines added
  with `Noticelog.Counter` merge now (the three ticking leave lines: host silence, reconnect attempts, rejoin hold).
- `AdoptOldCopy` kept another player's "X is back" line by testing `LeaveNotice.Contains(" is back: ")`; it now tests
  that the line is this player's own.
- `JoinAskNotice` named only the newest stranger asking to join, and letting one in or refusing one blanked it while
  others still waited. It now names every waiting asker, oldest first, and is rebuilt when one is answered or leaves.

Tests: `ExitbusyTest` (alternating askers, own repeat, expiry), `NoticelogTest` (players differing by digit,
counting lines), `P2PTest` 3b (two askers at once). Fake-game only; not run in the game.

Checked and left: `Firstclaim` (one claim per kind is the rule), `Mercask` (F9: last chooser is only used without
`dlgspeaker`), `_pendingExit` (bot only), the client-only single fields (one copy, one host). Next: F7 per-player
travel text.
