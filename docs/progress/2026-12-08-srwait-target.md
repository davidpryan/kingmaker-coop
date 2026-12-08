## 2026-12-08 — sr-wait / sr-roll: a target that survives the first cast

PC run of PR 761 (pair and table of 4): no failures, but every step after the first cast skipped with "no living enemy
within 60 m" (the party killed the spell-resistant enemy), so `rolls-stats` never ran. Bot `spawn ... hp <n>` now also
raises a unit's base hit points when the blueprint has fewer (it only lowered them before); both scenarios spawn the
enemy with `hp 2000`. Built against 2.1.7b (`coretypes: ok`); whole suite 8075 ok, 0 failed. Not run in the game.
