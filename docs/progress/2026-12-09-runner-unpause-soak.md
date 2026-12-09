# 2026-12-09 — runner: unpause between scenarios, soak names in KC_ONLY

From the PC's first q883/q884 runs on the runner: `tools/fullsuite/fullsuite.py` now puts `H unpause` between the
scenarios of a chunk (sr-wait ends paused and stalled the next one; the old table script did the same), and a soak-*
or fuzz-* name given in `KC_ONLY` runs instead of being left out. Selftest updated.

Ran: `fullsuite.py --selftest` (0 failed) and `tools/test-quiet.sh` (9285 ok, 0 failed). Not a game run.

Urgent fix in the same PR (found on the PC, q883): `fullsuite.py` passed `-Local` with forward slashes, and
`onepair.ps1`/`tablerun.ps1` matched their copies by comparing `Process.Path` (backslashes) with `$l\kc-test-X\...`.
Nothing matched, so the watchdog said "a copy closed" right after boot, no result was written, every scenario was
HUNG-OR-CRASHED and the copies were never stopped (six left running, past the 4-copy cap). Now the runner passes a
backslash path, both ps1 files turn `-Local` into backslashes and compare full paths, and after each chunk the runner
stops any game process started from that chunk's own copies. Selftest: path form, which copies a chunk owns, the stop
command, and a check that both ps1 files keep the normalisation. PowerShell itself was not run in the cloud.
