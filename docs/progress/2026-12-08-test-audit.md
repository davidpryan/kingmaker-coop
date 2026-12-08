## 2026-12-08 — test audit: tests that could not fail, skips that read as passes

The owner asked for an audit of whether every test can fail. Findings, ranked follow-ups and coverage gaps:
`docs/research/test-audit-2026-12-08.md`. Changed here:

- Suite runner: every check line is counted per suite (`CheckCount` in `tests/LoopbackTest.cs`); a suite that ran no
  checks fails by name, and the total is printed. Twelve silent skips ("not found from here", early returns, printed
  "(skipped)") are now FAILs; `FramecostTest`'s `>= 0` on a count is `> 0`.
- Bot (`src/TestBot.cs`): an "ok ... ordered to" answer for an order the session cancelled on that copy is a FAIL
  (`Session.LocalCancels`/`LastCancel`; a step may end `may-cancel`); new `expect-min <word> <n> [H|C|both] [or-skip]`;
  `decisions <domain> [noskip] [noown] [min <n>]`; a scenario that passed and failed nothing is marked NOT TESTED in the
  result file (one with no steps used to leave no line); a mode-check timeout is a FAIL. `tools/gamerun.sh` shows
  NOT TESTED, `tools/compare-results.py` calls "passed before, tests nothing now" a regression.
- Scenarios: ambush-wave (`new` counts neutral spawns too, `expect-min new 2`), script-roll (counters asserted),
  arena-teleport and held-switch (`C move` instead of a script move the joined copy always cancels), summon-owner and
  script-move-p2 (`may-cancel`).

Tests: whole suite 7398 ok, 0 failed (`tools/test-quiet.sh`, 186 suites). Game build compiled against the 2.1.7b
libraries in the cloud (`tools/build-mcs.sh`: `coretypes: ok`). Never run in the game.
