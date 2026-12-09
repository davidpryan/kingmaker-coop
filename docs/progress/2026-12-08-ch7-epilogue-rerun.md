## 2026-12-08 — chapter 7: scenario fixes after the PC run of PR 763

PC run, table of 3 copies, build of PR 763: `ch7-lantern-clones` 30 passed, 0 failed; `ch7-curse-aura` 66 passed,
0 failed, 5 skipped. The aura's party effects (stages 2 and 3) matched on all three copies. The skips came from a
cleanup line with nothing left to remove (the effect leaves with the aura), and that line is now gone. `build-ch6-cursed-king`
ended in a game over (the day-jump bug, PR 796), so the four scenarios on that fixture did not run.

`epilogue-end` failed at its first cue check. Opened out of its story place, the `Epilogues` book closes at once,
before any answer (host mode Default, no GameOver; the joined copies mirrored the open once). So the scenario no
longer depends on the book: after it, `C* gameover-try Won` checks that a joined copy's own GameOver(Won) is refused while
the host plays on. Then the new host word `gameover-run [reason]` (src/Game/GameBridge.Questclock.cs, after a
backup-save) runs the book's own finish action, GameOver(Won), on the host, and every joined copy must follow
(`gameover-won`). `gameover-try` takes a reason too now.

Tests: whole suite 8075 ok, 0 failed; tools/build-mcs.sh against the 2.1.7b libraries: coretypes ok. Not yet rerun in the game.
