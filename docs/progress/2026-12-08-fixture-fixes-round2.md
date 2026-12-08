# 2026-12-08 fixture fixes, round 2

From the PC's PR 809 runs (19 recipes ran; most saved):
- **kingdom-advisors still skipped** ("8 possible advisors, 0 of 10 seats filled") even with stats lifted: after the lift and a second AI
  pass, the bot now puts each seat's first free possible leader in it with `LeaderState.SetLeaderSelection` (ch2-kingdom, ch2-curse,
  ch3-renown, ch3-tomb-exit depend on it). Not run in the game.
- **ch1-stag-lord, -end**: the confrontation spot starts the fight on arrival; the recipes go to `StagLordFort_Enter` now.
- **ch4-armag-tomb**: entering the tomb completes `Obj01_FindTomb` itself; recipe and check now expect "completed".
- **ch3-varnhold**: the host was out of the game for 300 s before step 18 (area load); not diagnosed, needs the PC's host log.
