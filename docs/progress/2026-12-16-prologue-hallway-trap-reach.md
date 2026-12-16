## 2026-12-16 — prologue-hallway-trap: walk the party to the trap first; scenariolint trap-fixture-unreached

PC job 2026-12-16-rerun-round9 (main 3f22df2b): prologue-hallway-trap passed hollow (4/0/16), `H need trap 1 -> skip: no
trap within 40 m of Valerie in JamandisMansion`.

Cause (scenario set-up, not a sync bug): the fixture prologue-hall is saved by build-prologue-hall at
`JamandisMansion_Enter` right after the arrival fight, not in the trap corridor, and every trap step looks only 40 m around
the member. The scenario's header assumed a save made "in the hallway with the trap corridor ahead".

- Fix: `H find-traps go 6` (existing bot word, `GameBridge.Botgive.cs`: every party member put 6 m short of the area's
  nearest ARMED trap; "skip:" when the area has none) then `expect-instep 40`, before `H need trap {mine}`. No code change.
- Check: scenariolint `trap-fixture-unreached` (a `need trap` / `trap-fire` / `trap-show` on a `# fixture:` save with no
  `H find-traps go` before it; flags the old scenario; 3 selftest cases). `find-traps go` now also counts as the trap guard of
  `scene-object-unguarded`.
- Verified: the old scenario's skip text matches the 40 m in `BotNearestTrap`; the fixture recipe stops at the entrance.
- Guessed: that JamandisMansion's nearest armed trap from the entrance is the hallway corridor's (no scene dump of trap
  positions; the `find-traps go` answer names the trap and its distance); `find-traps go` has never run in the game.
- Ran: scenariolint selftest 150 cases 0 wrong, lint 560 files 0 findings; preflight (gamelibs, real build) on the scenario
  0 findings; whole suite (see the PR).
- PC: rerun prologue-hallway-trap (fixture prologue-hall). Bring back: `find-traps|need trap|trap-fire|trap-show|traps sent`.
