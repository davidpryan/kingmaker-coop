# 2026-12-14: the PC queue refuses a scenario list on a non-scenarios job

The round-3 rerun was submitted as `--kind suite --scenarios <7 names>`. A suite job runs its own list, so the PC ran the
whole suite (200+ tests, about 3 hours) instead of the 7 named tests. `job_problems` now refuses `scenarios` on any kind
but `scenarios`, so `submit` fails at once. Selftest has two new checks.

Ran: `python3 tools/pcqueue/pcqueue.py --selftest` (ok) and `tools/test-quiet.sh --par 4` (see the commit).
