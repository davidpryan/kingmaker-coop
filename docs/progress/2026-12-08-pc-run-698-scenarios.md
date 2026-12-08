## 2026-12-08 — scenario fixes after the PC run of PR 698 (drop-hold-fight, walkup-chest)

PC run of #698's head (mansion party save): drop-hold-fight failed because the late-game party killed the plain test
kobold before the drop, so there was no fight to pause; the enemy now has 2000 hp. walkup-chest skipped (no usable
walk-up chest within 30 m of the throne room); it now looks within 100 m and gives the walk 40 s. re-trader-pick's
failure was the old scenario line: main already names the encounter with "custom" (d0f3859). Not run in the game.
