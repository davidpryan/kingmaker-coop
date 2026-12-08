## 2026-12-08 — U4: every joined copy learns the other joined players' activity

Finding U4 of `docs/risks/n-player-edge-cases.md` (sweep F): only the host's own activity code (`act`: a full-screen
window, the Esc menu, alt-tabbed) reached joined copies, so P3 never knew that P2 was in the inventory, and
`Orderorigin.OwnerAwayFor` answered false for a third player on a joined copy.

- The host now puts each joined player's code in the record stream (type `act`, key the player id, payload the code;
  `Activity.Rows`). The stream sends only what changed (a new frame on a change, a keyframe every 30 s), so nothing more
  goes out while nobody opens or closes anything. Needs `recstream` and `entitytable` (both on by default) and
  `hostwindows`.
- `Session.PlayerActivity(id)` now answers on a joined copy too (`Activity.Known`): its own code, the host's (from the
  keep-alive) and a third player's (from the host's records). On the host it answers exactly as before.
- `Orderorigin.OwnerAwayFor` uses that code on a joined copy as well (the order of an away third player's character is
  the host's to decide there; it was cancelled there before as another player's anyway).
- The player panel (`Syncpanel.Line`) adds what that player has open: "Bo: connected | in the inventory". No Main.cs
  change: the panel already draws `Syncpanel.Line`.
- Tests: `ActivityTest.ThirdPlayers` (host and three joined copies on a `PartyHub`; 5 checks failed before the change),
  `OrderoriginTest` (the third-player line now expects true).

Not run in the game. A run that would show it: four copies, P2 opens the inventory, P3's panel shows
"P2: connected | ... | in the inventory".
