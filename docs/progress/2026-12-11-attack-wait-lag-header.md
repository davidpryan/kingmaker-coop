## 2026-12-11 — attack-wait gets its lag.txt from the runner

The header of tests/scenarios/attack-wait.txt asked for lag.txt "holding bad-link" in words the runner's `lag_of()` does not read, so attack-wait ran in a normal chunk without lag (it tests nothing without it). One line in the header now uses the form the runner reads ("lag.txt on both copies containing: bad-link"); attack-wait runs alone on a pair with that lag.txt. Ran: `fullsuite.py --selftest`; line read with the runner's regex. Not run in the game.
