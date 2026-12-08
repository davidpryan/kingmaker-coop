## 2026-12-08 — a joined player's pause pressed as a Pause message arrives is no longer lost

Found from the flaky "a player's pause made during the loading pause is left in place afterwards" (LanesTest,
`tests/P2PTest.cs`, reported flaky in PRs 234, 286, 511, 523, 536, 587, 613; `2026-12-08-flaky-tests.md`). It was a
real race in the session, not only a test timing problem.

**The race.** A joined copy's frame handles the network messages first and reads the game's pause (`SyncPause`) last.
A pause or unpause the player presses between two frames is therefore not sent yet when the next frame starts. If a
Pause message is taken in that frame, `ApplyPause` writes the message's state into the game and into `_lastPaused`,
so `SyncPause` sees no change and the press is never sent: every copy ends in the message's state and the player's
last press is lost (the game unpauses right after they paused, on their copy and everywhere). Two ways to hit it, at
any lag, whenever the message lands in the frame of the press:

1. Bob unpauses, then pauses again; the host's echo of his unpause comes back in the frame of his pause. The echo
   counter (`_pauseEchoes`, #342) is down to 0 at that echo, so the echo is applied and overwrites the pause.
2. With three or four players: another player's pause change (Carol's quick pause and unpause) reaches Bob in the frame
   he presses pause. Bob has no echo outstanding, the message is applied, his pause is never sent.

The host's own press racing a player's message is not affected in the same way: the host's order of events is the
order it handles things, so the press simply counts as earlier, and every copy agrees.

**Fix** (`src/Session.cs`, client `MsgType.Pause`): before a Pause message is applied, a press not yet sent
(`OwnPauseUnsent`: joined, in the game, not the frame of arrival from loading, not an unpause of the mod's own pause
with the host's window, game pause differs from the last state seen) is sent first (`SendOwnPause`, split out of
`SyncPause`). The message then counts as one that crossed it (`_pauseEchoes`), and the host's order decides as for any
crossing (#342). Mutation twin `pause_unsent_overwritten` (the press is overwritten again): caught by WhopausedTest.

**Tests.** `WhopausedTest.PressBeforeMessage`: four copies (host, Bob, Carol, Dan) on the in-memory `ManyHost` hub,
updated one by one by hand, so the frame in which each copy takes each message is fixed. Both cases above; checks that
every copy ends paused and that the host logged Bob's second "Paused by Bob". On main it fails 3 of 3 checks every run;
with the fix it passes. The LanesTest check keeps its original order (main never took the flaky branch's reorder): a
temporary variant that forces the losing order (host relays Bob's unpause before his pause is read) failed 3 of 3 on
main and passed 3 of 3 with the fix; the original passed 5 of 5 pinned to one CPU next to three busy loops.
`tools/mutants/run.sh --suites WhopausedTest pause_unsent_overwritten`: caught. Whole suite (`tools/test-quiet.sh`,
offset 8000): 7500 ok, 0 failed, 190 suites. Never run in the game.
