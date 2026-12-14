## 2026-12-14 — ch5-bard-defection-4: mid-state looks taken paused; scenariolint mid-state-running

PC run qda2e6b4d1001 (2026-12-13, main 367697eb), table of 4: `FAIL step 41 [ch5-bard-defection-4:31]: expect-same n ->
host '7', C1 '6'` (101 passed, 13 failed; only the first FAIL line came back, the chunk's .out is its last 24 KB).

What line 31 compares: `mid-state all` "n" = every living, in-game unit that is not in the party (GameBridge.Botmid.cs
BotmidState), counted on each copy at its own moment. It came right after `H mid-side neutral` + `wait 4`, in a fight left
running since `H unpause` (step 17) and right after three joined players' attack orders (`C1/C2/C3 attack`), which the 2-copy
scenario (passed 2026-12-09) does not have. The side change cannot change "n" (it counts every side); `ids-expect-same 4` and
`expect-same living` before it passed (first FAIL is step 41), so the units were the same a few seconds before. The bot asks the
host first and each joined copy after a round trip: a unit dying between the looks gives exactly one fewer on the later look.
Cause, decided: a timing fault of the scenario (comparing a count in a running fight), not a 3+-copy sync bug [guess: the run
kept no log line that shows the death; nothing in it points to a sync fault]. The same lesson is in boss-phase / crowd-allies /
npc-brawl ("pause, then compare fpi", full suite 2026-12-09).

Fix:
- `ch5-bard-defection-4` and `ch5-bard-defection`: `H pause` + `wait 3` before each `H mid-state all`, `H unpause` after its
  compare, so the fight goes on as before. A difference that stays while paused is a real sync fault.
- Every mistake becomes a check: scenariolint rule `mid-state-running` (`expect-same n|fpi|fp` over mid-state looks with an
  `unpause` or an attack order since the last `H pause`, in a scenario that spawns fighters). 3 selftest cases. boss-leaves,
  ch5-irovetti-revive and duel-lock have the same shape and are in `tools/scenariolint/known.txt` (not seen failing; a pause
  changes what their later steps meet, so each needs its own change and run).

Checks: scenariolint 560 files, 0 findings (8 known), selftest 47 cases, 0 wrong; preflight --static and full preflight
(gamelibs) on the changed scenarios. Whole suite: see the pull request.

Rerun on the PC: ch5-bard-defection-4 (table of 4) and ch5-bard-defection (pair). If "n" still differs while paused, bring back
the `mid-state all` answers of every copy (they list each unit) to name the unit.
