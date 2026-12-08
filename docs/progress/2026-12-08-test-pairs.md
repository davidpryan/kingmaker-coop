# 2026-12-08 test pairs (two pairs of copies on one PC)

**Done.** `pair.txt` gives a copy its pair id and an own save folder (`KcSaves-<id>`, never seeded from the shared saves);
`autotest/port.txt` sets the bot's host/join port. New game-free `src/Pairtag.cs` and `tests/PairtagTest.cs`; wiring in
`Main.cs` and `GameBridge.UseSaveFolder` (`seedFromUsual`); `pair.txt` counts as a test copy for the Steam Cloud skip.
Checked: logs, `run.txt`, `result-*`, `done-*` already live per copy (`Mods/KingmakerCoop/autotest`); the host's
`LoadLatestCoopSave` (and PR 648's "no co-op save" check) read `SaveFolder`, which is the copy's own folder, so a fresh
pair bootstraps its own new game.
**Not run in the game.** Setup steps: `docs/test-pairs.md`. The double run of two pairs is the real test.
**Ran:** `tools/test-quiet.sh` whole suite, `tools/build-mcs.sh` with coretypes ok.
