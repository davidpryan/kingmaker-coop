# Nightly run on the Windows test PC

`tools/overnight/overnight.ps1` makes the night repeatable. Task Scheduler starts it (`register-task.ps1`, default
01:00). It pulls `origin/main` into its own worktree (`local/overnight/main-checkout`, never the owner's checkout),
builds with the real game dlls (`tools/build-mcs.sh`, coretypes included), runs the game-free suite, starts as many
scenarios through `tools/fullsuite/fullsuite.py` (since 2026-12-09, owner's ask: a fast run with the stable tier
every night, a full run on `fullsuiteFullDay`, default Sunday, or with `-Full`; `fullsuiteEnv` passes `KC_*` settings
such as `KC_RESTORE_DLL` and `KC_TESTFX`; results in `<date>/fullsuite/`, times and tested-ref carried over in
`fullsuite-state/`), then starts as many test copies as free memory allows (`reserveGB`, `perCopyGB`; 2 to 4) for a soak
(`soakMinutes`, `soakOptions`) on that table. `"suite": "table"` in the config brings back the old `include all` on the
soak table instead of the runner. It stops the copies it started when done.

Output: `local/overnight/<date>/` (`summary.md`, `run.log`, `build.log`, `suite.log`, the result files, the soak report),
`local/overnight/latest.md` and `latest.json` (the newest summary; first line `GREEN`, `RED` or `SKIPPED`). A night
is skipped, with a note, when a game process is already running, so a soak started by hand is never disturbed.

Setup (once): copy `tools/overnight/config.example.json` to `local/overnight/config.json` and fill in the paths (all on
D:), make the copies as in `docs/test-tables.md` (shared autotest folder, `savefolder.txt`, same `switches.txt`), then
`powershell -File tools\overnight\overnight.ps1 -DryRun` and `-NoGame` once, then `register-task.ps1`.

Not yet run on the PC. The file `local/overnight/latest.md` is what a morning report reads.

First PC use (2026-12-08) found and fixed: quotes dropped on the way to Git Bash under Windows PowerShell 5.1 (the command now goes
through a .sh file), `python3` is the Store stub there (config key `python`), and the compiler command line was too long for
Windows (`tools/build-mcs.sh` now uses a response file). The script waits up to `waitBusyMinutes` for a running game before
giving up with SKIPPED, and with `keepSave` each copy's `saveDir` is reset to that one save plus `fixturesDir` (the rest is moved to
`local\old-saves\`, not deleted). Junctions and standing-DLL restores stay in the PC's own wrapper.
