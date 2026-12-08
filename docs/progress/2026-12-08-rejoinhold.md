## 2026-12-08 — a short drop costs no reload: hold and rejoin (switch "rejoinhold")

Asked for by the owner as one of the steps towards a stable 4-player session. Automatic reconnecting already existed
(#31, #107: retries, the host keeps and gives back a dropped player's characters, no save for a rejoin from the same
area). The gap: the moment the link dropped, the joined copy played on alone (its own rolls, AI and damage), so a
rejoin even 3 s later often met a story difference and loaded the host's save, and the host's fight ran on without
that player. New `src/Rejoinhold.cs` (rules and lines, game-free) and a section in `src/Session.cs`:

- **Joined copy (each of N players on its own):** a connection lost without a goodbye starts a 20 s hold. The game is
  paused as soon as it is in a game outside a cutscene or conversation (a loading screen that ends in the hold is
  paused when it ends), orders (`OnLocalCommand`) and conversation answers (`GameBridge.OnDialogAnswer`) are held,
  reconnects are tried at 0.5, 1.5, 3, 5, 8 s and then every 4 s (one attempt gets 6 s, not 40). Back within the hold,
  the host's Pause message replaces the hold's pause and the usual same-area rejoin follows (state check, no save).
  The rescue save and the solo-backup clock wait while holding (nothing is played alone). The player unpausing ends
  the hold (their choice to play alone); at 20 s it ends by itself, the game stays paused, reconnecting goes on at the
  old pace, and everything after is the old path.
- **Host:** a player lost in a fight (not a goodbye) makes the host pause through the ordinary pause path for up to
  20 s, with the line "Paused: <names> lost the connection" sent to every copy. It waits for each dropped player by
  identity, unpauses when all are back in the game, gives up at its limit, and yields to anyone's unpause. A player
  back into a loading screen hands the pause to the loading pause ("lanes"). Never in a cutscene or conversation.
- **Host's own stall:** nothing new was needed (the session clock moves at most 1 s a frame, so nobody is dropped for
  the host's frozen frames; players wait 30 s). Past 30 s the players hold and are back as soon as the host runs again.

Tests: new `tests/RejoinholdTest.cs` (55 checks, host + 3 players over PartyHub): a drop mid-fight, two drops at once,
the hold running out, the player's unpause, a drop in a scene, a drop in a loading screen, host stalls of 20 s and
36 s, switch off, bot verbs. Suites written for the old gap (Leave, Rescue, Life, Soak, Entities, Solobackup, and the
Linkloss rig) run with the hold off now (`NoHold.Around`), since that path is still what runs after a hold.
Scenarios (all NEVER RUN IN THE GAME): `drop-hold-fight`, `drop-hold-dialog`, `drop-hold-cutscene`, `drop-hold-load`,
`host-stall`; bot verbs `rejoinhold`, `rejoinhold-mark`, `rejoinhold-expect resumed|noload|holding|noholds|pauses N`,
and `stall N` (the host's main thread sleeps N s). Built in the cloud with `tools/build-mcs.sh` against the 2.1.7b
libraries in the project files: compiled, `coretypes: ok`. Whole suite 6541 ok, 0 failed (cloud, 2026-12-08). Never run in the game.

Open: a cutscene's scripted orders on a holding joined copy are refused as they are while joined; if a scene stalls
after a hold runs out, that is the place to look. Over Steam P2P the drop is noticed later (silence, not a closed
socket); the hold then starts at that point.

**Follow-up, same PR: the Old Sycamore stall (PC run 2026-12-07).** Logs and both recordings showed a one-way link:
after the host's area-change save reached the joined copy (18:10:36), the host received nothing more from it (the
host's recording has no message from connection 1 after "recover.light ReceivingSave", not even the save receipt),
while the joined copy kept receiving everything (host keep-alives, RNG windows) and reported InStep. The host dropped
it at 119 s; the joined copy noticed nothing until then; its bot then ended the run ("the session ended"), although
the session reconnected by itself 2 s later. The cause of the dead send side is not proven: the TCP transport's send
thread ends without closing the connection only on an exception type it does not catch, and no such line is in
either log. Three changes:
- `src/Net/Transport.cs`: the send and receive threads catch any exception, log it as a network error and close the
  connection, so a failure there can no longer leave the link working one way.
- `src/Session.cs` (switch "rejoinhold"): the joined copy watches the host's echo of its keep-alive clock; host
  keep-alives that keep arriving with no echo for 20 s (5 or more of them, in the game) mean the host does not hear
  this copy: it drops the link and reconnects (with the hold, no reload). Its own loading screen restarts the watch;
  a stalled host sends no keep-alives, so neither counts. RejoinholdTest "one-way" (a muted send side is found in
  about 20 s and mended within the hold; a 40 s loading screen and host stalls are not taken for one).
- `src/TestBot.cs`: a joined copy's bot whose session dropped and is reconnecting by itself waits for it (up to the
  scaled 300 s) and goes on, instead of ending the run. No game-free test drives this path yet.
None of this ran in the game.
