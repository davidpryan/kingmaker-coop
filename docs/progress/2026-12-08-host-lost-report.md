## 2026-12-08 — Players keep a report when the host is gone; held-back reports listed (weak-spot sweep items 2 and 4)

Weak-spot sweep (thread "Find remaining co-op weak spots"), playtest reports (`src/Playreport.cs`):

- **Item 2, the host's game crashes.** Only the host gathers reports, and a lost player's report is the host's job, so
  when the host itself died the two or three players left had nothing unless someone pressed the button. Now a joined
  copy that lost the host without a goodbye and is not back in the session after 45 s (`HostLostReportSeconds`, longer
  than a quick reconnect's 20 s hold) keeps a `lost` report of its own (`local.zip`, as alone). README and the window
  line say to send the folder by hand. A drop that heals in time makes none; one report per loss.
- **Item 4, held-back reports.** A second desync within ten minutes, or anything past the session's eight automatic
  reports, left only a log line. They are now listed (time, why, detail, the reason) in the next report's README, up
  to ten and a count.
- `docs/PLAYTEST.md`: one sentence on the players' own reports.

Tests: `PlayreportTest` (new section "gone": a short drop that heals, the host crashing with two players, the README
and window line; "skipped": the list in the next README). Whole suite (`tools/test-quiet.sh`, on main of 2026-12-08 19:30): 8242 ok, 1 failed, the failure being main's own (topicdrift: `loot.closed` undeclared, fixed by PR 813). Never run in the game.
