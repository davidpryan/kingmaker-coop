## 2026-12-08 — clock-behind, buffends, cutscene-buff: a buff that does not free itself (Bless instead of Entangle)

PC run of `clock-behind` (main after PR 802, pair): 13 passed, 3 failed: `C buff-left {victim} Entangle 450` and both
`always ... buff-end ... Entangle 1` answered "Valerie has no buff named like 'Entangle'". Not a mod bug: the bot adds
`EntangleBuff` with no caster, and its own round tick (`ContextActionBreakFree`, DC from `AbilityParams.Empty` = 0)
removes it on the first round on the host; the joined copy follows the host. Details in NOTES.md (2026-12-08, clock-behind).

The three scenarios that add a buff only for its duration now add `BlessBuff` by guid (87b8c6270ea85c743afc734dfe99afee)
and look it up by "BlessBuff": `clock-behind`, `buffends`, `cutscene-buff`. `fizzle` (and castwait, PR 824) keep Entangle
for its condition; there only the first round's casts are concentration checks (noted, not changed).

Tests: scenario files only; whole suite `tools/test-quiet.sh`: 8464 ok, 0 failed. Not yet rerun in the game.
