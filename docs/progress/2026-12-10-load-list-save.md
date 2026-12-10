## 2026-12-10 — Two sync bugs from the 80-scenario rerun (906b): a save loaded from the load list, vendor identification

- **load-varnhold-save** (real bug). After `H load-save manual campaign Varnhold` the host saw the area change, treated it
  as travel and sent "the save made in the loading screen on arrival": a save from an earlier area change (the game layer
  never forgot it on a load; it resolved to the newest "Coop sync" file, which held the game before the load, in
  OlegsTradingPost). The joined player loaded it and stayed behind. Fix, two layers:
  - Session (game-free): `HostLoadStarted()` (prefix on `Game.LoadGame`) and `HostLoadedSave(reason)` (when the loaded
    save is in play) mark an area change that comes with the host's load; `TrySendArrivalSave` refuses it, so every
    joined player gets a fresh save made after the load. Works in either order of "load done" and "area changed seen";
    a later real area change still sends its loading-screen save. N players: the save is for all (`_handoffForAll`).
  - Game layer: `TravelsaveOnLoadArea` with a `saveInfo` (a load) forgets `_travelMade`/`_travelSaveArea`.
  - Test first: `tests/LoadlistTest.cs` (2, 3 and 4 players on LifeGame; `LifeGame.KeepArrivalOverLoads` models the old
    game layer). Before the fix it failed exactly as the run did ("host Varn; P1 Oleg OtherArea", 1 arrival save sent,
    0 saves made); after, 0 failed.
- **spawn-vendor**. (1) Scenario fault: the rebuilt fixtures hold 0 gold, so `C buy` found nothing affordable. spawn-vendor,
  vendor, vendor-price and field-vendor now give `H reward gold 500` first; new scenariolint rule `buy-no-gold` (a buy
  with no `reward gold` before it; selftest cases) is the check that would have caught it. (2) Real gap:
  `VendorLogic.BeginTrading` identifies the whole party inventory when the vendor's `AutoIdentifyPlayersInventory` is set
  (IL), so the client's trade window identified AmiriSword on that copy only. The host now does the same identification
  when a player's `vendor.ask` arrives (`GameBridge.VendorIdentifyAsPlayer`); item states then reach everyone. No
  fake-game test for this part (the rule is the game's own); the in-game check is spawn-vendor's `expect-instep` after the
  first deal.
- Ran: `tools/test-quiet.sh Loadlist Life Nedge` (0 failed), scenariolint selftest and all 513 scenarios (0 findings),
  `tools/build-mcs.sh` with the project's game dlls (coretypes: ok), replay corpus `--check` (8 recordings; only wall
  clock and GC-count lines differ, no behaviour change). Run 906b kept no recordings, so there was none of it to replay.
- Whole suite: 9455 ok, 0 failed (692 s).
- Not game-run. Rerun on the PC: load-varnhold-save, spawn-vendor, vendor, vendor-price, field-vendor.
