## 2026-12-08: nightly PC run (scripts only, not yet run)

- Added `tools/overnight/` (overnight.ps1, register-task.ps1, config.example.json) and `docs/overnight.md`: pull main, build,
  game-free suite, table of 2 to 4 copies sized by free memory, `include all`, then a soak, then a summary in
  `local/overnight/latest.md`. Skips a night when a game process is running.
- Not run anywhere: no PowerShell in the cloud container. First use on the PC: `-DryRun`, then `-NoGame`, then register.
- Unknown until run: whether the copies reach the main menu in `startupSeconds`, the `include all` run time on four copies, and
  whether Git Bash finds Mono through `monoBin`.
