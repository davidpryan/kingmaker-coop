## 2026-12-14 — full suite: the fixture is loaded again after a scenario that travelled (motion)

Nightly 2026-12-13 (main 11944100), chunk q70d844631013: `motion` failed at its first check, `crowd-count at-most 0`, with
"living 46 ... hostile unit(s) in this area" on both copies. The scenario before it in the chunk, `lostlarn-illusion`, takes
the party to LostlarnKeep (`H goto-area LostlarnKeep_Level2|...`) and never brings it back. Both use fixture ch1-olegs,
and `fullsuite.script` reloads the same tag only on every 4th scenario, so motion started in Lostlarn among its 46
enemies. A set-up (runner) fault, not a sync bug; p2-lever, which ran next in the same place, skipped.
Fixed for the class: `fullsuite.py` marks scenarios whose own steps include `H goto-area <place>` (not `list`/`home`:
59 of today's scenarios) as TRAVEL, and the next scenario in the chunk gets its fixture loaded again (selftests).
Cost: up to one fixture load (~20-60 s) after each travelling scenario. Check added: triage label `area-left-by-previous`
(testdata `q70d844631013-travel.out`).
Ran: fullsuite selftest (0 failed), `--budget HEAD --strict`, triage selftest, suite (see the PR).
PC: rerun motion (and lostlarn-illusion, motion, p2-lever as one chunk to see the reload).
