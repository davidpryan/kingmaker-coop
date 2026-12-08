# 2026-12-08 — recent notices list (design N-PLAYER F6)

- With three or four players one-line notices overwrote each other ("Ann left", then "Bo left" a second later).
  New game-free `src/Noticelog.cs`: the last 5 lines of every kind (leave, pause, travel, switches), newest first,
  shown for 5 minutes, a repeated line counted "(x2)". `Session.LeaveNotice`, `PauseByNotice`, `TravelNotice` and
  `SwitchNotice` keep their meaning; each new line also goes into `Session.Notices`. The mod window (`Main.cs`,
  under the leave line) shows "Recent:" with the lines when there are two or more.
- Not in this step: the save notice as a per-player summary (design section 6) and seat colours.
- Tests: `tests/NoticelogTest.cs` (rule; a host with three joined players, two leave, both lines kept). Whole suite `tools/test-quiet.sh`: 6826 ok, 0 failed.
  `Main.cs` is not compiled here (no game DLLs in the cloud container): the change is six lines of `GUILayout.Label`.
- Not run in the game.
