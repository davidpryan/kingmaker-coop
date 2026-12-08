# 2026-12-08 — box-speaker: a bot scenario for switch "boxspeaker" (risk U5)

`tests/scenarios/box-speaker.txt` (table of 3): C1 starts a plain conversation and so picks its answers; a made-up
story box runs on every copy; the host holds it for C1, C1 presses Yes and every copy runs Yes once. Round 2: C1 never
answers, the host takes the box back after 45 s and opens it itself (the step never run in the game), the bot presses
Yes there and C2 follows. New bot actions: `script-box none` (run the box without pressing) and `box-press
accept|cancel` (press the next box shown here). "boxspeaker" stays opt-in until this passes on the PC.
Whole suite 8016 ok, 0 failed; build-mcs coretypes ok. Not run in the game yet.
