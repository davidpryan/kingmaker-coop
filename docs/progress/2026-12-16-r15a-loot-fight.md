## 2026-12-16 — loot-trigger-p2: the second trip refused because the first chest's fight was still on

PC job 2026-12-16-hollow-rerun (main 02433f0c), qccc940c51007, loot-trigger-p2 step 32: `H goto-area BigNarlmarches_EnterPoint ->
fail: the party is in combat`. Label: **TEST-FAULT** (triage: goto-in-combat, setup). The second leg (to BigNarlmarches, added
2026-12-16 for the close list) ran for the first time; the first chest in OldSycamoreDungeon_SecondLevel starts a fight with
its take list (the scenario's own header, 2026-12-10: SummonPoolUnits, SwitchToEnemy), and nothing ended it before the trip.

Fix: `H cleanup fight` + `wait 3` before the second goto-area (after the first leg's compares).
Check: scenariolint `goto-after-fight`: an 'H goto-area <place>' after a step that can start a fight (loottrig-go/open/close,
take-all, attack, a non-neutral enemy spawn) with no 'H cleanup' / 'clear-enemies' / 'kill-enemy' between. It flags
loot-trigger-p2 on main and no other scenario.

PC rerun: loot-trigger-p2.
