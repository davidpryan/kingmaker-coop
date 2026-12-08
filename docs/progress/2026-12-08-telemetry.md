## 2026-12-08 — Telemetry before the full PC run (log only)

Goal: a failure in the full run (suite, 1 h soak, fuzz) explains itself from the logs, with no rerun. New thread
"telemetry" (`src/Telemetry.cs`, `tests/TelemetryTest.cs`, `src/Game/GameBridge.Telemetry.cs`); nothing changes what the
game or the session does. Every new line starts `Co-op: telemetry:`.

- **Game exceptions** (ch3-varnhold's NullReference in the navmesh lookup during its area load was only in the game's
  log): the first of each kind (message + first stack line; at most 40 kinds) goes to the mod's log, flushed, with 10
  stack lines, whether a load was running, the area, the last bot step and the stall watch's marks. Repeats only counted.
- **Loading**: a line when the loading process starts (area left, process tag, bot step), when it ends (area, seconds),
  and "still loading after" 60/180/600 s (ch3-varnhold was out of the game 300 s with nothing said).
- **Stuck saves**: a save flag held 30/120/600 s writes which flag, for how long, the game's commit and loading state,
  game mode, combat, and the game's own IsSaveAllowed; one line when it clears. Every bot refusal "a save is being
  written" / "still loading or saving" now carries the same reason in brackets.
- **Combat drift / max HP**: each copy writes a roster when a fight starts and ends (every unit in combat, by the
  host's id: hp left/max, damage), and the first hit point correction per unit per fight with this copy's max HP.
- **Zone-change freeze**: the stall watch keeps the last 8 marks (zone actions begin/end with the zone blueprint and
  unit, zone events sent by the host, load begin/end, co-op save begin/callback, combat begin/end) and lists them in
  its stall line, so a "begin" with no "end" names where the main thread stopped.
- **Fixture name mismatch**: `fixture-load` that finds no save logs and answers the folder's file count, the fixture
  tags it holds, and near misses (same name ignoring case, '-', '_'); a failed `LoadSave` says why (no save read from
  the file, DLC campaign missing, or the exception).

Ran: `tools/build-mcs.sh` against the 2.1.7b libraries (project files): compiled, coretypes ok; the whole suite
(`tools/test-quiet.sh`, count in the PR). Not run in the game.
