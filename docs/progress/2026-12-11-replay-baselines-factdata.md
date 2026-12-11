## 2026-12-11 — replay corpus: baselines refreshed after factdata; collection counts normalized

`tools/replay/corpus.sh --check` showed 8 of 8 recordings CHANGED on main 30f321c. Every difference was traced:
- all 8: "switches set as recorded" now lists `factdata off`, the switch added by #975 (the recordings predate it);
- two (host 163740, client 175038): the "memory before/peak/after" log line's count of garbage collections during a
  load flipped between 0 and 1. That count depends on the replaying machine's collector, not on the session rules, so
  `norm` now writes it as "N collection(s)", like the frame count and memory beside it.
No other line differed: no message, state check or decision changed. Old outputs kept in the project files
(`replay-corpus/expected-before-2026-12-11`); `--update`, then two `--check` runs: 8 of 8 same both times. Whole suite:
see the pull request.
