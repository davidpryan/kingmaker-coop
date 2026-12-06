# Game run A on 0.9.4 (two test copies, one Mac), 2026-12-06

- `results/`: the bot's result files (`result-runA*.txt`, one per run.txt id), the 15-minute soak result and its progress file.
  Run ids: runA1 (repair-party, repair-levels, repair-roster, party-ask), runA2 (pit, savebuff, attack-agree),
  runA3 (fizzle, area-follow, crowd-delta, motion, click-feel), runA3b (fizzle, area-follow rerun), runA4 (host-turns),
  runA4b (host-turns-swap), runA5 (mercenary-ask, save-delta, layout-keep), runA6 (dialog-check-decide,
  quest-deadline, story-box, script-teleport), runA7 (party-ask), runA8 (a failed soak start: the line was refused).
- `logs/`: excerpts of each copy's log (lines with FAIL, BOT run, SOAK, errors and frame timings). Home folder paths are
  replaced with `~`. Full logs are not included.
- `gamerun-summary.txt`: `tools/gamerun.sh summary` output on runA1 against the old 0.9.2 run r92a.

Build: 0.9.4 from origin/main, built with Roslyn csc against the game DLLs (same inputs as tools/build-mcs.sh).
`dotnet build` fails on this Mac (see PR 521).
