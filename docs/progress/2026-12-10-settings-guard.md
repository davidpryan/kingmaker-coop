## 2026-12-10 — Settings guard: no run depends on what an earlier run left in the options

Owner: "Try and avoid basic issues like that - double check settings?" (after turn-based combat was left on, q886 906b).
- `src/SettingsGuard.cs` (game-free rules, `tests/SettingsGuardTest.cs`) and `GameBridge.Settingsguard.cs` (game part): bot action
  `settings-guard check|reset|learn|print` over turn-based, auto end of turn, weight slows the party and all autopause options.
  Wanted value: the copy's `autotest/settings-baseline.txt`, else the game's own `DefaultValue`. Reset sets, reads again, FAILs
  with the option's name when it does not take; a drift is also logged ("bot settings guard:"). Joined copies leave turn-based
  out (the host's setting wins). Builds with the real game dlls, coretypes ok; not run in the game.
- `fullsuite.py`: `OPTION_RESET` first in every chunk and at every scenario boundary (replaces the earlier `tb-set off` lines).
- `tools/fullsuite/envcheck.py` (selftest in CI) before any copy starts: copies/mod present, pair ids and ports, stray lag/slow/table
  files, savefolder inside its copy. Builds compared only with `--builds` (the runner installs per chunk; the join's own check
  compares them each session). Fixtures vs manifest: the existing fixture gate.
- triage: label `settings-drift`; log facts count "bot settings guard" lines. scenariolint `option-not-restored` now covers
  tb-set, tb-toggle, autopause-set, fullscreen, camp-chance (the table is `OPTION_CLOSERS`; BotTest keeps its own).
- Not covered yet: difficulty, language, DLC flags and mod feature switches are compared between copies by "Check before playing"
  but not held to a baseline by the guard (they are not bot-settable here); `print` shows the bool options for a log.
- **Passed means ran** (coordinator, same day): the 80-rerun summary counted timed-buff-clock, turns, twins-switch and ch1-fort-checks
  as PASS with 2-5 passed and 19-44 skipped steps ("the client's copy was not in the mode this scenario starts in").
  `fullsuite.scenario_state` now gives NOT-RUN to a scenario with no FAIL whose first skip says it never started; NOT-RUN has its
  own summary section, is not a pass in the history (never "stable") and is in `--rerun-failed`. Triage label `not-run`. Selftests
  in both tools.
- Whole suite: 9513 ok, 0 failed (694 s); real build with the game dlls: coretypes ok.
