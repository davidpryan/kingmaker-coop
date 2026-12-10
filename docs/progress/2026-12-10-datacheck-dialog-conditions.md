## 2026-12-10 — datacheck dialog-closed: chapter, quest and objective conditions

`dialog-closed` (PR 961) judged only flag conditions. It now also evaluates `CurrentChapter`, `QuestStatus` and `ObjectiveStatus` against the
fixture save's chapter and quest book (semantics read from the game's IL: exact equality; `Not` applied by the base condition). Companion
conditions need unit blueprints the save does not give, so they stay "can't tell". Selftest 61 -> 64 cases. All 553 scenarios: 0 findings
(only the centaur scenario had been closed, already fixed). Ran: datacheck, datacheck selftest. No game code or suites touched (Python tooling only), whole suite not rerun.
