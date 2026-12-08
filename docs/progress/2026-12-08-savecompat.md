## 2026-12-08 — saves and the mod's files carry over to newer mod versions (thread "savecompat")

The owner wants to play, hit a bug, update to a fixed build and go on from the same save. Survey of what the mod keeps
(`src/Savecompat.cs` header): the `.zks` save is the game's own (no zip entry, part, fact or blueprint of the mod's), so
any build loads it; beside it in `Mods/KingmakerCoop` are `switches.txt`, `party-<campaign>.txt`, the save ledgers and
`keep-coop-saves.txt`, which the installers keep. One real break was found: `switches.txt` wrote every switch with its
value, so a default the player never touched was pinned for good and a later build's new default (a fixed part turned
on, a broken one turned off) never reached that copy.

- Schema version 1 (`Savecompat.Schema`, history in the file header; a file without a `# coop-schema` line is 0 =
  0.9.5 or older). `switches.txt` now writes only the player's own choices as `name=value`; switches at their default
  are `#~ name=value` lines that are not read. A schema-0 file is migrated on load (lines at the 0.9.5 default dropped,
  choices kept, `RenamedSwitches` carries a renamed switch's choice), rewritten, the old one kept as `.bak`. An older
  build reads a new file fine (its choices; `#` lines are comments).
- `party-<campaign>.txt` gets the schema line (lines unchanged; old `key|name` lines still read, #390).
- `save-stamps.txt`: which build made each co-op save. After a load on the host (or a copy playing alone; never a
  joined copy) the log says which build made the save and runs `Savecompat.Repairs` due for it, before the host sends
  the save on. No repair exists yet: a fix that must put right state an older build left in a save adds one (idempotent).
- The strict build match for a live session is unchanged.
- Fixtures: `tests/fixtures/savecompat/0.9.5/` (a `switches.txt` made by the 0.9.5 `Format()`, a party file with an old
  line, ledgers). `SavecompatTest`: migration, a new default reaching an old file, renames, newer-schema files, a host of
  this build giving three joiners their characters from the 0.9.5 party file, stamps, repairs due.
- `docs/PLAYTEST.md` section 1: how to update the mod mid-campaign.

Compiled against the 2.1.7b libraries in the cloud (`tools/build-mcs.sh`, `coretypes: ok`). Whole suite 8498 ok, 0 failed (`tools/test-quiet.sh`). Never run in the game: the
first game run should load a 0.9.5 save with this build and check the "Co-op: loaded save" line and `switches.txt`.
