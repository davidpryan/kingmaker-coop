## 2026-12-08 — Playtest problem reports collected on the host (switch "playreport"; never run in the game)

Goal (owner, project chat): during real playtests, crash and desync information is collected by itself, and every
copy's part lands in one folder on the host's computer that the cloud can read.

What was built:

- `src/Playreport.cs` (game-free): `PlayreportRules` (ids, file names, gaps per kind, limits, README, crash marker
  rules), `ErrorBurst` and the exchange `Playreport`. Host: `Start` asks every joined copy (`playreport.ask`), makes its
  own bundle and writes the others' parts (`playreport.part`, bulk lane, 256 KB each) into
  `<reports>/report-<time>-<why>/host.zip, player<id>.zip`, then `README.txt` (who arrived, who did not and why). A
  joined copy's `Start` asks the host (`playreport.want`); alone, `Start` makes `local.zip`.
- Triggers: the button "Report a problem" (mod window, beside Save my logs); a difference report on the host (its own or
  one a player sent: `Session.DiffReported`); a player lost without a goodbye (`Session.PlayerDropped`); a burst of 20
  game exceptions in 60 s; a game that did not close in its last run (marker `logs/running-<pid>.txt`, heartbeat each
  minute, removed on quit and unload; a joined copy asks 20 s after it is let in, the host once a player is in, a copy
  alone makes its local bundle at once). Automatic ones: switch `playreport` (plain, on), gaps per kind (desync 10 min,
  errors 15, lost 5), 8 a session.
- Bounds: one copy's bundle is LogBundle with 8 MB in all and 3 MB per file (the end of a long log kept); made on a
  worker thread; a part goes out only while the bulk lane holds less than 512 KB; the host refuses more than 10 MB per
  copy, parts out of order and ids that are not `report-[A-Za-z0-9-]`; 90 s to start answering, 45 s between parts;
  30 report folders kept on the host, 4 sent bundles on a player.
- `src/Game/GameBridge.Playreport.cs`: the bundle (Save my logs' files through the new `LogSources`, plus `state.txt`:
  session, sync light, last state check, this copy's summary, the host's as last received and the differences, recent
  log lines; plus the newest Unity or macOS crash text of the last two days), the marker, the exception count
  (`Application.logMessageReceivedThreaded`, one Interlocked add), the reports folder (`report-folder.txt` or
  `logs/reports`), bot actions `report [why] [words]`, `report-expect <copies> [why]`, `report-state`, `report-reset`.
- Scenarios `playreport` (two copies) and `n-playreport` (three); PLAYING.md and docs/PLAYTEST.md say where reports land.

Tests: `tests/PlayreportTest.cs` (78 checks: rules, marker, burst, then a host and three players over PartyHub: both
buttons, desync from the host and from a player, switch off, error burst, a copy that does not answer, one without a
bundle, one too large, bad and out-of-order parts, a player leaving mid-report, a lost player, a crash in the last run,
a copy alone, wiring). Whole suite 2026-12-08 in the cloud: 7064 ok, 0 failed (179 suites). `tools/build-mcs.sh` against the game's dlls in the project
files: built, `coretypes: ok`.

Not seen in the game: all of it. First run: `scenarios: playreport` (and `n-playreport` on a table of three).
