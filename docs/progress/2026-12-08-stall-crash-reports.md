## 2026-12-08 — Playtest reports: stall, privacy, hard-crash hook, versions side by side (weak-spot items 10-13)

- **10 Stall report** (`ReportWhy.Stall`, gap 600 s): `Session.StallNow` names a wait that outlived its own limit by 60 s (rejoin
  hold, load wait for this copy's own save, the host's loading pause); `Playreport.StallTick` starts one report per stall.
  A game frozen for good runs no code, so its last crash-marker heartbeat is still what the next start reports.
- **11 Privacy**: `LogScrub.SetMachine(Environment.MachineName)` (Main, at load) and crash-report identity lines
  (Host Name, Anonymous UUID, Sleep/Wake UUID, Incident Identifier, CrashReporter Key, serial/hardware UUIDs and the
  JSON forms) are removed; the exception, thread and hardware model stay. Tested on a sample DiagnosticReports text in
  `BlackboxTest` (`Log_names_scrubbed`). The sample is made up in the documented shape, not a real file from a Mac.
- **12 Hard-crash hook**: `AppDomain.UnhandledException` (Main) writes the cleaned exception into the crash marker
  (`fatal=`) and the log; the main thread starts a Crash report from `PlayreportTick` if the game survives, else the
  next start's Crash report names it. Not run in the game.
- **13 Versions**: README gets a "Versions:" section: per copy mod version, build, OS, game version, and how a player's
  must-match switches stand against the host's (`Session.CopyFactsLine`, from the Hello the host already holds).
- Ran: `tools/test-quiet.sh` whole suite (see the pull request). Nothing here has run in the game.
