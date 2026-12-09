## 2026-12-09 — sr-wait / sr-roll: Magic Missile; the "sr" domain re-aligns after a one-sided check

Second PC run (main aca7af15): sr-wait failed step 30 on the pair and on a table of 4 ("nothing was rolled by the
rules": the host sent no spell resistance result for player 2's casts); in sr-roll the joined copy held one effect
whose host result never came ("srwait held 1 (result came 0, timed out 1)", own 1). [guess, no logs seen] Ray of
Enfeeblement's ranged touch attack: player 2's copy rolls it before the host's result is there, so a ray can hit on one
copy and miss on the other, and the spell resistance check then happens on one copy only.
- Both scenarios now cast Magic Missile (4ac47ddb9fa1eaf43a1b6809980cfbd2: spell resistance, `NeedAttackRoll` false).
- The joined copy's store has the waiting drift rule on for the "sr" domain too (`Session.DecideReset`), so a check
  only one copy made stops shifting every later pairing after `AttackWait.DriftRun` late results that differ. Limit:
  the values are "1"/"0"/"-", so a chance agreement breaks the run and delays the re-alignment.
- Test: `SrwaitTest.Extra`. Built against 2.1.7b (`coretypes: ok`); whole suite: see the commit. Not run in the game.
