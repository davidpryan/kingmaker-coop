## 2026-12-08 — Beneath the Stolen Lands: pack deaths on the host only, five dungeon scenarios

- Research `docs/research/dungeon-dlc-systems.md` (IL read with Cecil from 2.1.7b plus the blueprint dumps; nothing run):
  shrines, the hub rest table and the pack rest icon, boons, vendors, the end of a run, relics and the imported
  companion, the stage actions and depth-unlock flags. For each: which copy runs it, the random source, what is saved,
  and which switch already covers it. The common gap: nothing compared `PlayerDungeonState` between copies.
- Fix, new switch `packdeath` (both copies, on, must match): `UnitPartEndlessDungeon.HandleUnitBecameFinallyDead` ran on
  every copy, so each copy spawned its own pack loot and the elite pack's rest icon (unseeded `Random.value`,
  `Guid.NewGuid()` ids), its own final boss portal, and added its own vendor slot. With the switch on, a joined copy
  skips it for the part's own unit. The host runs it and, when it spawned a map object or added a vendor slot, asks for
  a save for everyone (`RequestHandoff`, sent at the next quiet moment, after the fight). Rule `src/Packdeath.cs` +
  `tests/PackdeathTest.cs`, game part `src/Game/GameBridge.Packdeath.cs`, hook `Main.InstallPackdeathHooks` (the
  class is internal, so it is found by name and `__instance` is its base `UnitPart`). Twins `packdeath_joined_runs`
  and `packdeath_vendor_ignored`: both caught.
- Bot words: `packdeath-stats`, `dungeon-state` (stage, previous stage, stage area, delve, boon, boon given, boons on
  offer, both vendor counts, experience rate; read-only, any copy), `dungeon-kill-pack <member>` (host).
- Scenarios (all need the DLC on every copy and a fixture; never run in the game; C* lines for 2 to 4 copies):
  `dungeon-pack-loot` (fixture `dungeon-stage`), `dungeon-state-same` and `dungeon-hub-rest` and `dungeon-run-end`
  (fixture `dlc3-endless`; run-end ends the game, run it last), `dungeon-shrine` (fixture `dungeon-stage` near an altar).
- Not done: boons applied twice on a copy that loads an area before the host's save (low, section 3); each joined copy
  writing its own special import save at an endless game over (section 5, open); a compare of `PlayerDungeonState`
  in the state check itself (only the bot's `dungeon-state` compares it).
- Build: `tools/build-mcs.sh` against the 2.1.7b libraries in the cloud, `coretypes: ok`; `hooks/hooks-2.1.7b.txt`
  regenerated. Tests: see the commit message.
