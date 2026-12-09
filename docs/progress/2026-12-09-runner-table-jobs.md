# 2026-12-09 — table jobs on the PC runner (KC_TABLE, KC_PRELUDE)

The PC's spell-resistance job (table of 4 with "feature ... on" lines first) and summon job (tables of 3 and 4) still
needed its own table script. `tools/fullsuite/fullsuite.py` now takes `KC_TABLE=3|4` (every selected scenario as a
table of that size; two sizes = two runs with two `KC_OUT` folders) and `KC_PRELUDE` (lines, ";" between them, put
before each chunk's script; such a run stays out of the pass history). Selftest covers the prelude order.

Ran: `fullsuite.py --selftest` (0 failed) and `tools/test-quiet.sh` (9282 ok, 0 failed). Not a game run.
