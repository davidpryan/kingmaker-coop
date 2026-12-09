# 2026-12-09 — runner: unpause between scenarios, soak names in KC_ONLY

From the PC's first q883/q884 runs on the runner: `tools/fullsuite/fullsuite.py` now puts `H unpause` between the
scenarios of a chunk (sr-wait ends paused and stalled the next one; the old table script did the same), and a soak-*
or fuzz-* name given in `KC_ONLY` runs instead of being left out. Selftest updated.

Ran: `fullsuite.py --selftest` (0 failed) and `tools/test-quiet.sh` (9285 ok, 0 failed). Not a game run.
