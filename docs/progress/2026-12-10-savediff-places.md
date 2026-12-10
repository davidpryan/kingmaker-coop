## 2026-12-10 — savediff writes the differences in the run-log place format

`tools/savediff/run.sh <host.zks> <other.zks> --places <file>` also writes one example of each distinct difference (list
indexes and guids folded) in the format of `tools/runlog/places.py`, so two saves from a failing scenario (`own-save` on each copy)
can be added to `tests/fixtures/runlogs/` and replayed against the state-hash rules by RunlogTest. Selftest covers it
(`tools/savediff/run.sh --selftest`, passed). Not run in the game. Not built: a scenario tail that saves on every copy at the end of a failure.
