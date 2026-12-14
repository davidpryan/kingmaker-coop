## 2026-12-14 — Nightly 2026-12-14 ch6-house-mirrors: a host-only fixture-set compared before the state check

Failure (q70d844631020): `expect-same quests -> host '5:be4e18e7', client '0:-'` at line 7 (step 104), 6 s after
`H fixture-set objective 01_FindThreeMirrors give`. Cause: scenario fault, not the dialog cause of the same night
(PR "speakers not required", ch7-storyteller and others). `fixture-set` edits the host's QuestBook only (a fixture-building
word); quests and flags reach joined copies only through the state check (story key: repair or the host's save), and no
`expect-instep` came between. The other fixture-set scenarios (siding-choice, jaethal-news-day, ch5-war-clock) do
`wait 10` + `expect-instep 90` first. Its second failure, `dialog-state open` failing for FirstMirror_HATEOT_dialog on the
host, is not explained here (the conversation did not begin on the host; FirstMirror's Cue_0001 has no unit speaker).

Changes: the scenario waits 10 s and runs `expect-instep 90` after the edit. New scenariolint rule `fixture-set-unsynced`
(an `expect-same` after `H fixture-set` with no `expect-instep` between) with two selftest cases; it also finds
ch5-irovetti-revive:47 (flag compared 5 s after a fixture-set inside a fight), listed in `known.txt`: an expect-instep
there would meet the running fight, so it gets its own change with a run.

Checked: scenariolint selftest (53 cases, 0 wrong) and all scenarios (0 findings), preflight --static --changed, whole suite.
Not run in the game. Rerun on the PC: ch6-house-mirrors.
