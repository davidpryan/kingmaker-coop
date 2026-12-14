## 2026-12-14 — Soak stalls: the breakdown the next soak needs, and the progress file comes back

The 4-hour, 4-copy PC soak (main 814994cd) flagged in-play mod frames of 24.5 s (host, `session.messages`, minute 105),
6.3 s (C1, `session.digest`, 101), 5.9 s (C2, `session.messages`, 101) and 7.6 s (C3, `bridge.autonomy`, 103), all under
the 300 ms/10 % profile, no collection in them. The cause is not clear from the code: the message budget (`msgbudget`,
50 ms) is checked between messages, so one message (or the phase refresh after it) took the time, and three different
parts on four copies within five minutes look more like the machine (disk, four games on one PC) than one mod step.
No log and no progress file came back, so nothing narrows it.

- `Framecost`: the minute's worst in-play frame also names the part inside its largest part (the parent always
  outweighed its parts, so `session.messages` hid `session.messages.game`), its wall-clock time, and the count of
  in-play frames over 1 s. New part `session.digest.read` (reading the state summary from the game).
- `Session.TakeMessageMinute`: the minute's slowest message (type and topic), the largest batch of one frame, the
  frames the budget cut short, into the soak sample.
- `SoakReport`: `SOAK stall` lines and a note when copies stalled within 30 s of each other.
- `tools/pcqueue`: a soak job copies `soak-progress-<id>.txt` and writes `soak-bring-back.txt` from the copies' logs.

Tests: FramecostTest (StallKeys), SoakTest (StallReport), SpawnpaceTest (the minute's slowest message), pcqueue
selftest; whole suite in the pull request. Not run in the game. Next soak: bring back `soak-progress-<id>.txt`,
`soak-bring-back.txt` (set `logGlobs`), and read the `SOAK stall` lines and their note.

**The game's NullReferenceException in `ObstaclesHelper.TryConnectUnits` (C1, C2, C3: 4 each; host 0; from the mod 0).**
IL of 2.1.7b read: `TryConnectUnits(a, b)` reads `a.Unit.EntityData.Descriptor.Faction` with only `Unit` null-checked,
so it throws when a movement agent still in an obstacle group belongs to a view whose `EntityData` is gone (a unit torn
down while in contact with others). Its callers are `ObstaclesHelper.RemoveFromGroup` (from `UnitMovementAgent.Stop`,
`UnitMovementAgentContinious.Stop`, `UnitEntityView.LeaveProneState`, `UnitMoveController.Activate`) and
`ConnectToGroups`. The mod never calls those, never detaches a view, and its glide (`GlideTick`) moves units with
`MoveChecked` / `TraceAlongNavmesh` only. In this soak nothing was spawned; what only the joined copies did was load the
host's save (30 times each, the host none) while the party walked. Guess, not shown: the game's own teardown on those
loads leaves an agent in a group for a frame. No fix. The soak bring-back now keeps `TryConnectUnits` and the save-load
lines of the copies' logs, so the next soak can lay each exception against a load; the exception's full stack is in
each copy's Unity log (Player.log), which `logGlobs` should include.
