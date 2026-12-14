## 2026-12-14 — n-drop-map: the rejoin hold no longer ends at once on the world map

PC rerun 2026-12-14 (main 93506679), table chunk q763451541009: `n-drop-map` failed "C2 rejoinhold-expect resumed -> fail:
... holding no, holds 1 (since mark 1), back within the hold 0 (0) ... saves loaded since mark 1", then `noload`, then
"C2 map-note expect host travelling yes -> host travelling no ... line 'The host's party stopped on the world map'".
C2 (copy c, log c-q763451541009) at 22:15:39.574 "rejoin hold: the connection was lost; paused, orders held" and 14 ms
later "rejoin hold ended after 0.0 s without the host: Reconnecting is taking longer (you unpaused)". In n-drop-kingdom
(q763451541010, same build, not on the map) the same blip was "back with the host after 0.5 s".

Cause 1 (fixed, sync bug): the world map takes no pause. [IL 2.1.7b] `Game.IsPaused` is `IsModeActive(Pause)`; its setter
calls `StartMode(Pause)`, and `Game.DoStartMode` refuses Pause unless the current mode is Default ("Preventing starting
{0} over {1}"). The hold set the pause, read "not paused" on its next tick and took that for the player's unpause.
Now (`Rejoinhold.WhyNotPaused`, `Session.HoldTick`/`HoldPauseIfCan`): only a pause the game showed and then lost is the
player's unpause; one it never showed within 1 s is refused, said once ("the game would not pause here"), and the hold
goes on unpaused with orders held, asking again every 2 s. Test: RejoinholdTest `WorldMap` (3 joined copies, a game that
refuses the pause): Bo holds, his orders are held, he is back within the hold and loads nothing; 5 FAIL without the
change. `Unpause` (a shown pause the player lifts) still ends the hold. Real build against the 2.1.7b dlls: coretypes ok.

Cause 2 (not decided, needs logs): C2 also asked for the host's save at 22:15:26.5 ("Story state differs from the host's;
asking for its save"), after the mark and during C1's 25 s away, and the host's party had stopped (journeys heard 1) by
the time C2 came back. Either the journey ended early (then the scenario's strict "host travelling yes" for C2 is the
fault) or the stop made C2's map position differ (mapcheck compares it once the party stands). Bring back from the PC,
chunk q763451541009: copy c's `logs/diff-*.txt` written at 22:15:26 (its first line names the differing story keys) and
copy a's lines from 22:15:00 to 22:15:45 that contain "world map", "journey", "travel" or "arrived".
Rerun on the PC: n-drop-map, map-travel-4. Not run in the game.
