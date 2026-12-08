## 2026-12-08 — n-edge C2: each save recipient has its own place in the save

- Finding C2 of `docs/risks/n-player-edge-cases.md`: the host read one piece of the save and handed it to every
  recipient at once, so the next piece waited until the slowest recipient's bulk lane was under 512 KB and every
  player got the save at the slowest link's speed (their snapshot hold "save", load and Ready waited with it).
- Now `src/Savecursors.cs` (game-free, `tests/SavecursorsTest.cs`) keeps each recipient's place: SaveBegin due,
  bytes sent, SaveEnd sent. `PumpSave` paces each recipient by its own lane only (this also covers C1) and reads
  each piece at that recipient's offset from the same source (the file, or the savedelta parts payload in memory;
  `Seek`), so fast players run ahead and get SaveEnd, load and send Ready while a slow one is still receiving.
  The per-player parts (`NoteSaveSent` timing, `NoteSaveGot`, the snapshot hold "save", the host's SendingSave
  phase) ask `SaveGoingTo(id)` instead of "is any save in the queue". A player who leaves or whose seat reconnects
  is dropped from the transfer (`Forget`), so a new connection never gets pieces without SaveBegin.
- Check that failed before: `NedgeTest` "C2 slow recipient" (savedelta off and on): three players, Dee's lane held
  at 300 KB; before: Ann and Bo 0 loads after 20 s; after: both load the whole save while Dee waits, Dee loads it
  after her lane drains, and the host ends the transfer.
- Left: the transfer as a whole (`_saveQueue`) still ends when the slowest recipient has SaveEnd, so a *following*
  hand-over (a new save for everyone) still waits for that link; a newcomer cannot join a transfer already running
  (N-PLAYER section 7). The source file stays open until the slowest recipient is done, as before.
- Fake game only; nothing here ran in the game. Scenario that would show it: three copies, one with
  `autotest/lag.txt` `bad-link`, a hand-over save; the fast copies' "Host's save received" lines should come well
  before the slow one's.
- Whole suite: `test-quiet: 7814 ok, 0 failed, exit 0, 643 s` (COOP_TEST_PORT_OFFSET=7000)
