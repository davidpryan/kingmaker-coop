## 2026-12-16 — dlc-event-guest, kingdom-artisan: the kingdom fell during long runs of days (keep lines, scenariolint kingdom-days-unkept)

PC job 2026-12-16-hollow-rerun (main 02433f0c). Label: **TEST-FAULT** for both.

- kingdom-artisan (qccc940c51008) step 22: `kingdom-artisan-gift collect -> not now (... mode GameOver)` after 2 x 60 kingdom
  days on the shortcut kingdom (`kingdom-found` + `kingdom-setup`, no event resolved), and every later step "the game is over".
- dlc-event-guest (qccc940c51004): the first 100 days passed and compared equal; after the second 100 the host was in GameOver
  (`kingdom-days 5 -> not now ... mode GameOver`) with `unrest=Crumbling`, turn 28, bp 1116, story.hours 7200; the joined copy
  stood at turn 14, story.hours 4800 (one 100-day step behind). The state check named the difference while the host's game was
  over. Read: the host's kingdom fell during the second run (unrest Crumbling; the chapter 2 timeline sends a Troll attack
  every 15 days from day 190, bpdump kingdom.jsonl), the same end kingdom-long met on 2026-12-08 (its header). The joined copy
  not following a host whose game is over is what hostgameover does; whether it should still take the host's last kingdom
  state is not tested here. [inferred from the result lines; the host's game-over reason is not in the chunk output]

Fix: before each run of days the host sets every kingdom stat to 80 and unrest to Stable (the "keep" lines kingdom-long,
kingdom-weeks and kingdom-table use; kingdom-weeks passed 70 days after one keep on 2026-12-15). dlc-event-guest passes its 200
days in steps of 50 with a keep before each (the event's 200-day auto-fail still comes; the compares stay after each 100).
Check added: scenariolint `kingdom-days-unkept` (more than 60 kingdom days with no `kingdom-unrest` before them, or more than 120
since the last one, unless the scenario waits for a game over); it flags both scenarios on main, none after this change.

PC rerun: dlc-event-guest, kingdom-artisan. Bring back if dlc-event-guest still differs: the host's game-over line (reason) and
both copies' `kingdom-stats` answers after each run.
