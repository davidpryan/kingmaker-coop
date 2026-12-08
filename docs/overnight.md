# Nightly run on the Windows test PC

`tools/overnight/overnight.ps1` makes the night repeatable. Task Scheduler starts it (`register-task.ps1`, default
01:00). It pulls `origin/main` into its own worktree (`local/overnight/main-checkout`, never the owner's checkout),
builds with the real game dlls (`tools/build-mcs.sh`, coretypes included), runs the game-free suite, starts as many
test copies as free memory allows (`reserveGB`, `perCopyGB`; 2 to 4), runs `include all` on that table, then a soak
(`soakMinutes`, `soakOptions`) on the same table. It stops the copies it started when done.

Output: `local/overnight/<date>/` (`summary.md`, `run.log`, `build.log`, `suite.log`, the result files, the soak report),
`local/overnight/latest.md` and `latest.json` (the newest summary; first line `GREEN`, `RED` or `SKIPPED`). A night
is skipped, with a note, when a game process is already running, so a soak started by hand is never disturbed.

Setup (once): copy `tools/overnight/config.example.json` to `local/overnight/config.json` and fill in the paths (all on
D:), make the copies as in `docs/test-tables.md` (shared autotest folder, `savefolder.txt`, same `switches.txt`), then
`powershell -File tools\overnight\overnight.ps1 -DryRun` and `-NoGame` once, then `register-task.ps1`.

Not yet run on the PC. The file `local/overnight/latest.md` is what a morning report reads.
