## 2026-12-08 — joined clock set back to the host's (switch "clockback", blueprint scan S3)

Scan item S3: a `TimeSkip` (conversation, book page, preset) that runs on a joined copy only leaves its clock ahead of
the host's. The easing only slows an ahead clock within a minute; the state check counts up to an hour as the same time
and `RepairHours` refuses to step back, so a copy a minute to an hour ahead stayed ahead until the host caught up (buffs
from before the skip ended early there, meanwhile). More than an hour ahead was already the host's save.

`ClockJump` (src/Clockjump.cs) now has a back mode (`new ClockJump(true)`): a minute to an hour ahead, held 10 s
(`BackHoldSeconds`, longer than the forward 5 s), out of fights and in ordinary play, sets the clock back by the whole
gap, at most once per 30 s (guard rule `clock.back`). New switch `clockback` (opt-in list, on by default, client).
`clock-ahead` works on a joined copy now (it moves that copy's own clock; the follow rule is not told).

Durations after a step back, read from 2.1.7b member lists and the existing rules (not run): `Buff.EndTime` is absolute,
so buffs from before the skip get back exactly the host's time left; a buff added while ahead would last longer here,
which the host's buff list and `buffends` already correct; a lingering area made while ahead outlives the host's by the
step, and `areafollow` ends it as a stray once the host's ends. What stays this copy's own for up to the step:
`Buff.NextTickTime` (per-buff ticks) and `UnitPartWeariness.LastStackTime`; their outcomes (damage, healing, fatigue
buffs) are the host's on a joined copy anyway, so this was not raised as a gameplay decision.

Tests: `ClockjumpTest` gains `Back` and `SimulatedBack` (a 3000 s skip on the joined copy: one step back, no forward
jump after it, in step within 0.5 s). Scenario `tests/scenarios/clock-behind.txt` (not in "all"): `C clock-ahead 300`,
then `clock-offset within 5 ahead 5`, with `buffends` off on the joined copy so only the clock can give a buff its time
back. Built in the cloud with `tools/build-mcs.sh` against the 2.1.7b libraries: `coretypes: ok`. Whole suite (`tools/test-quiet.sh`): 6501 ok, 0 failed. Never run in the game.
