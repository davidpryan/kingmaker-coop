## 2026-12-10 — A scenario's game option must not outlive it (turn-based combat left on)

q886 rerun 906b: an earlier tb-* scenario never reached its `tb-set restore`; the game keeps the option in the copy's settings
file, and the next `tb-set on` took "on" as the original value, so every later fight on that copy ran turn-based (attack-wait
0 attacks, berserk-round, sr-wait). Checks added:
- `tb-set restore` goes to the game's default, off, whatever was remembered (`GameBridge.Tbset.cs`; game part, not run in the game).
- Runner: `OPTION_RESET` (`tools/fullsuite/fullsuite.py`) puts `H tb-set off` and `C* tb-set off` first in every chunk; add a line
  there for each option a scenario can set. If a copy is not yet in a game the line FAILs once in "main", not in a scenario.
- scenariolint `option-not-restored`: a `tb-set on|toggle` needs an `always <role> tb-set restore` (0 findings on main).
- triage: a failure about attacks/rounds/summons with "turn-based combat setting ... (on)" in the logs, outside tb-* scenarios,
  is labelled `tb-setting-on`.
Ran: fullsuite, scenariolint, triage selftests. Game-free suite: no C# outside src/Game changed (the game part is
not built in the suite); CI builds the suites.
