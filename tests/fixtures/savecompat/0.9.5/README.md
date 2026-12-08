# Mod files as the 0.9.5 build left them (schema 0)

Used by `tests/SavecompatTest.cs`. Nothing here comes from a real game or player: the ids are made up.

- `switches.txt`: written by `FeatureSwitches.Format()` of the 0.9.5 code (commit 058d79e), with two choices of the
  player's own: `portraits=off` (a default-on switch turned off) and `statehash=on` (a default-off one turned on).
  Every other line is at the 0.9.5 default, as that build wrote it.
- `party-camp095.txt`: who controls whom for the campaign id `camp095`, in the 0.9.5 format (no header), with one
  line in the older `key|name` form (#390).
- `coop-saves-made.txt`, `keep-coop-saves.txt`: the ledger of the mod's own saves and the number kept.

The game's save file itself is not here: the mod writes nothing into it (see the header of `src/Savecompat.cs`).
