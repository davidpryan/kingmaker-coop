## 2026-12-08 — syncpanel ping check waits for delivery; audit doc gets the mutation results

CI shard 1/7 failed "[syncpanel] a joined copy lists itself, the host with a ping, and the other player" on main
(14ca096): the joined copy's row for the host had no ping. The test's wait stepped 30 simulated seconds with
`Thread.Sleep(3)`, under half a second of real time, so on a slow runner the ping's reply had not arrived. The fix from
PR 734 (TW.Nap, own port) was lost when main was merged into that PR. Now `SyncpanelTest.Until` waits for messages in
flight each step (TW.Nap, #300) and ends only after both the simulated seconds and 15 s of real time (scaled by
COOP_TEST_SLOW) have passed, at most ten times the simulated seconds; the check itself is unchanged. The suite uses
port 12998 (12991 is also DecisionsTest's and LoadlimitTest's). `docs/research/test-audit-2026-12-08.md` section 5 has
the mutation results: 196 of 196 twins run were caught.

Tests: whole suite 7788 ok, 0 failed (`tools/test-quiet.sh`); Syncpanel 6x pinned to one CPU with busy loops: 0 failed.
