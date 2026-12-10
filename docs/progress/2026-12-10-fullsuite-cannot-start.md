# 2026-12-10 — fullsuite: a scenario that cannot start is a failure, not a pass

Run 906b (x010): timed-buff-clock, turns, twins-switch and ch1-fort-checks each failed their start check
("FAIL step 50 [timed-buff-clock:-1]: scenario ... cannot start: the client's copy ... EscMode"), and the chunk's
result file said "1 failed" for each, but done.tsv and summary.md recorded them as PASS. `STEP` in
`tools/fullsuite/fullsuite.py` matched the step index with `\d+`, so the `-1` of a start check was never counted.
Now `-?\d+`, with a selftest check. Not a run in the game: fullsuite --selftest and the whole suite
(tools/test-quiet.sh: 9504 ok, 0 failed).
