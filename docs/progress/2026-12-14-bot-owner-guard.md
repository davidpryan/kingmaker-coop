## 2026-12-14 — the bot's owner guard: host hurt is a cheat; no order for a cut member (dungeon-hub-rest, ch5-dream-party)

PC rerun 2026-12-14 (job 2026-12-14-rerun-round3, main aa6b95ba). Both failures came from the test bot's own guard,
"fail: <name> does not belong to this player", before the mod saw anything. Set-up faults, not sync bugs.

- dungeon-hub-rest (qa31ee7f21016; also q124bc8221001 on 12-13): `H hurt {mine} 5` after `H assign {mine} C`. `hurt` sets
  the damage directly (no order, no roll), so on the host it is now a cheat like `kill-enemy`: any member. A joined copy's
  hurt still needs its own member (its own edit is corrected away, scenario rule 7).
- ch5-dream-party (qa31ee7f21028): `C2 move {cut} 2 0` while {cut} was out of the party. A joined copy keeps owners for
  party members only (Session, `MsgType.Lobby`: the host's party list replaces them), so the cut member counts as the
  host's on C2's copy and the bot refuses the order. C2 cannot order it, which is what the step wanted to show, but as a
  FAIL. The step is gone; C2's order after the restore stays as the check. The host keeps the cut member's row; both
  copies agree again when the member is back (the lobby list is sent again then). That is read from the code, not from a run.

The guard's rule moved to game-free `src/Botowner.cs` (tests `tests/BotownerTest.cs`); `GameBridge.cs` calls it.
Checks added: scenariolint rule `not-owner` (a member action by a role that does not control the member, from `assign` /
`owner-is`, or by a joined role for a member toggled out of the party; 7 selftest cases; it found ch5-dream-party:56 and
nothing else after `owner-is` was taken as a stand-in hand-over, n-standin); triage label `bot-owner-guard` split from
`fixture-missing-member` (testdata `qa31ee7f21016-owner.out`). BotownerTest checks that lint's lists match Botowner's.

Ran: whole suite (see the PR), real build + coretypes ok, scenariolint 560 files 0 findings + selftest, triage selftest,
preflight --static. PC: rerun dungeon-hub-rest (needs fixture dlc3-endless) and ch5-dream-party (table of 3).
