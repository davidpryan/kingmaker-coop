## 2026-12-10 — State check per unit and with gold; copies' state compared in the cloud

Round type: fix and tool. Owner: "fix those two gaps and finish the save-comparison tool; run the code in the cloud as
much as possible".

- **Deep party hashes per unit** (`src/Game/GameBridge.StateHash.cs` `ShRefs`, `src/StateHash.cs` `ExternalLabel`):
  other entities, their descriptors and the party inventory are written as `ext:` references, not in full. Sycamore
  fixture: one unit's change now flags that unit only (was 6 of 7); party JSON 3.2 MB -> 0.6 MB.
- **Gold and other `Player` fields** in the new player item `core` (quick and deep).
- **State dumps**: bot action `state-dump [tag]` on any copy; TestBot asks every copy for one at the end of each failing
  scenario (`dump|0|<tag>`), into `Mods/KingmakerCoop/logs/state/`. `tools/savemodel/run.sh ... digest <host> <joined>`
  runs the statehash code on both, area section included, and prints the differing fields.
- **In practice**: `tools/savemodel/run.sh ... check` (42 fixtures in `/mnt/project-files/fixtures`, all in step twice,
  2.5 min) and `tools/cloud-check.sh` (suite, preflight, replay corpus, savemodel) as one command; the sync checklist
  in `docs/sync-lessons.md` names both.

Tests: BotTest `StateDumpOnFail` (fake game: a failing scenario dumps on both copies under one tag, a passing one does
not), StateHashTest `ext:` labels; whole suite and `tools/cloud-check.sh --all` (see the PR). Nothing ran in the game:
the next PC run with `statehash` on should show the party section in step and write dumps for any failing scenario.
