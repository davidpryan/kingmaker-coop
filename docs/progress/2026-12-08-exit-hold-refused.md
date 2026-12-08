# 2026-12-08: n-exit-hold counts the host's refusals (first PC run)

- PC, main ce3c63d3, table of 3: n-notices passed 9/0. n-exit-hold 15 passed, 3 failed: "C1/C2 refusals-new 1" read 0
  and the last "expect-instep 120" had no answer from C2. `refusals-new` counts only refusals made on the joined copy
  (LocalRefusals), not the host's refusals that reach it, so the exit hold's refusals were never counted.
- New bot words `refused-mark` / `refused-new [n|none]` count `Session.RefusalsReceived` and show the newest line;
  the scenario uses them, and its last wait for the copies after leaving the area is 240 s.
- Tests: `BotswitchesTest`, `BotTest`. Not rerun in the game yet.
