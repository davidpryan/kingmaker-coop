## 2026-12-14 — dungeon-hub-rest compares the game clock, not the kingdom calendar

PC rerun 2026-12-14 (round 4): dungeon-hub-rest passed hollow, 8 passed / 25 skipped: its first `H calendar-print`
answered "skip: no kingdom founded on this copy (the calendar is the kingdom's day)" — the fixture dlc3-endless holds
no kingdom (manifest: kingdom no), so the skip ended the scenario before the rest table was used. Scenario fault, not
a sync result.

- The three `calendar-print` / `expect-same calendar` trios are now `retry 30 C* clock-offset within 60` (each joined
  copy's game clock against the host's; a rest that ran on one copy only leaves 8 hours between them).
- scenariolint: `calendar-print` and `calendar-jump` count as kingdom verbs, so `fixture-no-kingdom` flags them on a
  fixture without a kingdom (the old file is flagged; selftest case added).
- triage: SKIP_RULES `no-kingdom-on-fixture` labels that skip as set-up.

Ran: scenariolint 0 findings, selftest 0 wrong; triage selftest 0 wrong; full suite line in the PR.
Not run in the game. PC rerun: dungeon-hub-rest.
