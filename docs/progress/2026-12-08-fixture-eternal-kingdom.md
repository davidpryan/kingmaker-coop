# 2026-12-08 fixture-eternal-kingdom

PC run with PR 748 in (main 3725316): build-irovetti still ends in GameOver. Order of its log: `fixture-set day 1100` ok; the kingdom
"changed with the new day"; the client's state check shows host unrest=-1; the host is on the game-over screen; then
`kingdom-sync-day` (our second unrest hold) comes too late. So the daily update runs the elapsed days after the jump, frame by frame,
and the bare kingdom falls inside it; a hold before or after cannot help.
`UpdateTimelineOneDay` [IL] skips the GameOver when the Eternal Kingdom setting is on (it resets unrest instead). `fixture-set day`
now switches that setting on in the test copy (the previous value is remembered) and the fixture save's completion puts it back.
Not run in the game. Whole suite ran before the commit.
