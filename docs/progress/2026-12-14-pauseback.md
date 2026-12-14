## 2026-12-14 — The pause relay reads the game back (pauseback); second bug-lessons review merged

From the second review of the week's bugs (project file `reviews/2026-12-14-bug-lessons.md`, its top-ranked change).
`Session.ApplyPause`, the arrival branch of `SyncPause` and `PauseWhileOutTick` wrote the others' pause and recorded it as
this copy's state without reading it back. The game refuses a pause outside its default mode (a conversation, a cutscene,
the world map, the kingdom screens; [IL] Game.DoStartMode, the fact PR 1013 found for the rejoin hold), so the next frame saw
"not paused" and `SyncPause` sent it as this player's unpause: the host unpaused every copy.

Fix: `src/Pauseback.cs` (game-free, no switch, no topic). A pause the mod writes is wanted until the game shows it. While
it is wanted and the game is not paused, neither `SyncPause` nor `OwnPauseUnsent` reads that as the player's unpause; the
pause is written again once a second (it takes when the mode allows) and one line says so. The want ends when the game shows
the pause or the mod writes an unpause, so a real unpause by that player afterwards still goes to everyone. Same rule as
`Rejoinhold.WhyNotPaused`. Works on the host too (a joined player's pause the host's game refuses).

Test `tests/PausebackTest.cs`: rules; a host and three joined players on the hub with copies that take no pause
(`MapPauseGame`): the host pauses while one joined copy is in a conversation, then a joined player pauses while the host is
on the world map. Without the `SyncPause` check 5 checks fail (the host and every copy end unpaused). Mutation twin
`pauseback_never`.

Also: the review's patterns that were new are classes 16-18 of `docs/sync-lessons.md`, classes 10 and 12 are widened, three
checklist lines added, and its open items (ability attacks not held for the host's dice, romance counters, replaced
conversation starts, dialog history, the 2000-entry caps) are listed there.

What ran: whole suite `tools/test-quiet.sh --par 4`: 10336 ok, 0 failed; real build with the 2.1.7b dlls: `coretypes: ok`; replay corpus 8 recordings, 0 changed; preflight --static 0 findings. Not run in the game.
Rerun on the PC when testing resumes: rejoin-hold-map (n-drop-map), any scenario that pauses during a conversation.
