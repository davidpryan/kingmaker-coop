## 2026-12-08 — C6: the loading pause with three or four players (floor with 2+ in game; no pause for a menu newcomer)

Finding C6 of `docs/risks/n-player-edge-cases.md`, owner's decision. Fake game only; nothing here has run in the game.

- New game-free rule `src/Loadpause.cs` (`tests/LoadpauseTest.cs`): a joined player counts as loading for the host's
  pause only when their keep-alive says "not in a game" **and** either a save was sent to them (`_awaitingReady`, which
  `SendSaveFileAs` fills for every recipient and the Ready message empties) or their keep-alive said "in a game" earlier
  on this connection (new host set `_connWasInGame`, cleared on drop and session reset): an area change still pauses;
  a newcomer sitting at the main menu whose save the host cannot make yet (a fight) does not.
- `LoadPauseTick`: the pause is let go at the fixed `MaxLoadPauseSeconds` (240 s), not `Loads.Scale(...)`, when two or
  more joined players' keep-alives say they are in a game. One joiner (or only one other in the game): unchanged.
- Checks that failed before (shown with the twins `loadpause_menu_counts` / `loadpause_always_scaled`, both caught):
  NedgeTest "C6: with Ann and Bo in the game the pause ends at 240 s, not 1200 s" and "C6: no loading pause for a
  newcomer at the menu with no save sent".
- Not covered: a player who quits to the main menu after playing still counts as loading (the keep-alive cannot tell
  the main menu from an area's loading screen); `LoadingPlayers()` (the lanes line in the mod window) follows the
  same rule now.
- Scenario for a game run (`autotest/run.txt`, table of 4): `n-join` (no scenario checks the pause yet); watch the
  host's log for "still loading after 240 s" when one copy's load is long and the other two are in the game.
- Whole suite (offset 11000): `test-quiet: 7808 ok, 0 failed, exit 0, 639 s`.
