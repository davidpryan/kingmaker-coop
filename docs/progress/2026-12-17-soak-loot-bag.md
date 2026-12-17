## 2026-12-17 — The soak's loot steps make a loot bag when no container stands near

The 6-hour PC soak (2026-12-16) skipped every loot step (loot.client 1044, loot.host 738; red flag SETUP-ERROR): the
fixture's area (JamandisMansionThroneroom) has no container at all, so the 12-14 "fill a container first" fix had nothing to fill.

- `fill-container` (`src/Game/GameBridge.Botfill.cs`): with no container within 40 m, on the host it makes a loot bag at the member
  the way `ItemsCollection.DropItem` does (`EntityCreator.SpawnEntityView(Prefabs.DroppedLootBag, pos, rot, MainState)`,
  `Loot = new ItemsCollection()`, `IsDroppedByPlayer = true`; IL read 2026-12-17, recorded in `docs/game/README.md`), without taking
  an item from the inventory, and fills it. The lootwin part already announces new host bags with their contents ("lootwin.bag") and
  the joined copies make them under the host's id. A joined copy never makes a bag and adds nothing to a host bag (that would be a test
  edit looking like a legal action, scenario rule 7); with no bag yet it answers `skip: ...` naming the reason.
- `SoakGenerator`: a `wait 3` between the host's and the joined copies' `fill-container` so the bag arrives first.
- The SETUP-ERROR red flag stays: if a bag cannot be made the first-skip note says why.

Ran (fake game, no game): `tools/build-mcs.sh` (coretypes: ok; hooks date lines reverted), `tools/scenariolint`, `tools/preflight/run.sh --static`
and `--changed`, `tools/test-quiet.sh --changed`, `tools/test-quiet.sh Soak Bot` (all offset 3000, 0 failed). Whole suite not run here.
Not run in the game: the bag spawn, its announcement, and the client's loot of it. Next soak: `act.loot.*.ok` above 0.
