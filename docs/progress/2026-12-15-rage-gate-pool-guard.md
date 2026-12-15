## 2026-12-15 — hour-of-rage-late(-4): fill and check the gate's pool before the kill; scenariolint kill-pool-unguarded

PC fixture job 2026-12-15-build-fixtures3 (main 3627e180): both scenarios passed hollow again, 27 steps skipped after
"H kill-pool BarbarianGateDefenders -> skip: no living member in the pools named; killed 0 (BarbarianGateDefenders 0)".
The ch4-rage fixture has the pool (it is not "not in this area") but no living defender, so the area's trigger never fired.

Cause: scenario set-up (the PR 1065 step assumed living defenders in the fixture). Not a sync bug.

- Fix: the area's `SummonPoolTrigger` on BarbarianGateDefenders is `Count 0, Descending` with no condition on the members
  (areas dump, BrevoyBorderlandsOutdoor), so the host now puts one neutral unit into that pool (`H pool-summon
  BarbarianGateDefenders neutral 1`, the game's own Summon action, as pool-wave does) and checks it (`H pool-state` +
  `expect-min members 1 H`) before `kill-pool`. An empty pool is now a FAIL at the check, never a skip. Guessed: that the
  pool count falls to 0 when its only member dies (the game's pool bookkeeping was not read).
- Check: scenariolint `kill-pool-unguarded` (a `kill-pool` none of whose pools was filled by `pool-summon` or checked by
  `pool-state` + `expect-min members` before it), 4 selftest cases; 0 findings in 560 scenarios.
- Ran: scenariolint selftest 141 cases 0 wrong; preflight --static and full preflight (gamelibs) on the 2 changed scenarios,
  0 findings; datacheck 0 findings; whole suite (see the commit).
- PC: rerun hour-of-rage-late and hour-of-rage-late-4 (fixture ch4-rage).
