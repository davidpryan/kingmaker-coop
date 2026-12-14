## 2026-12-14 — fullsuite: pair chunks before the tables under the cap of 4

- The first batch on the queue's new runner (2026-12-13, led by verify-combat-raywait) ran its table-of-4 part first, so the pair
  results that check the merged fixes waited behind it. `KC_TABLES_LAST` (default 1): when no pair can run beside the table
  (cap 4), the pair chunks run first and the tables after; same total time, pair results back first. With pair 3 beside the
  table (cap 6) the order is unchanged. 0 restores tables first.
- Tests: `fullsuite.py --selftest` 0 failed; whole suite `tools/test-quiet.sh --par 4` 10084 ok, 0 failed (cloud). Not run on the PC.
