## 2026-12-10 — Drops and rejoins with 3-4 players in each place (thread "droprejoin")

Owner's list item 3: a joined player drops and rejoins mid-fight, mid-dialog, on the world map, during a rest and in the
kingdom screens, and two players at once. Fake-game tests first, then the fixes, then PC scenarios.

- New suite `tests/DroprejoinTest.cs` (game-free, 3 and 4 players on LifeGame over ManyHost, defaults on): fight (one,
  and two at once, back in the other order), conversation past the hold, rest past the hold (clock moves 8 h), world
  map past the hold (the party travels meanwhile), the host in the kingdom screens (short drop and past the hold), a
  joined player dropping in their own kingdom screen, and a gone player's activity. Each checks whose characters are
  whose while gone and after (the same seat, not swapped), nothing left waiting, the others load nothing, the one back
  ends in step.
- **Bug 1, fixed (`Session.KingdomRejoinHome`):** a player who rejoined while the host was in the kingdom screens came
  from the area the host left from, which is not the host's area (the kingdom screen is an area of its own), so the
  host sent them a save made in the kingdom screen: they loaded into it alone, and the host's return home then counted
  as travel (a player "elsewhere") and loaded a save on every joined copy. Fake game: 2 loads for the rejoiner and 1
  for each other player, quiet returns 0. Now a Hello from the left area compares state (as a rejoin in the same area
  does), the kingdom-only difference is held by the existing KingdomHold, and the return is quiet: 0 loads for all.
  The rejoinunits resend waits until the host is back from the screens. Twin `droprejoin_kingdom_save`, caught.
- **Bug 2, fixed (`DropPlayer`):** a gone player's activity code (level-up, vendor, Esc menu, kingdom) stayed in the
  host's table and was relayed to every joined copy (activity rows) until that seat came back; now it goes with them.
  Twin `droprejoin_activity_kept`, caught.
- **Bug 3, fixed (phase table, `DeriveOwnPhase`):** a player who played on alone past the hold and came back to a save
  from the host went ReceivingSave -> OtherArea -> AtMenuWaitingForSave -> LoadingHostSave while the solo backup (#550)
  was written first: an impossible change by the phase rules (a load only follows a received save), so the bot's and
  the sync panel's phase was wrong for those seconds. A received save waiting for the solo backup now counts as
  ReceivingSave, as one held for the bot's menu-hold does. Found by the suite's phase check on the new kingdom case.
- Checked and found fine in the fake game (no change): fight drops (one or two at once) pause the fight, the host
  plays the characters and each gets their own back on their own seat with no load; a conversation, a rest and a
  world-map journey while someone is gone leave nothing owed and cost the others nothing; camp and map state reach a
  rejoiner by their heartbeats (camp.phase, map.state while moving). Turn-based turns of a gone player's character are
  game-side (GameBridge.Turns: the host controls the character once its owner is gone, `OwnerOf` is control) and need
  the PC.
- PC scenarios (never run in the game): `n-drop-fight-two` (table of 3, both joined copies drop in one step mid-fight),
  `n-drop-kingdom` (table of 3, fixture ch2-kingdom; C1 blips and C2 rejoins past the hold while the host is in the
  kingdom screen; kingdom-loads stays 0), `n-drop-camp` (table of 3, blip and rejoin during the host's camp),
  `n-drop-map` (table of 3, rejoin and blip during a world-map journey).
- Checks: whole suite 9810 ok, 0 failed (after merging main), real build coretypes ok, scenariolint 0, preflight --static 0, preflight on the changed scenarios
  with the project's game dlls 0 findings (that ran the real build), mutants on the two twins: ALL CAUGHT.
