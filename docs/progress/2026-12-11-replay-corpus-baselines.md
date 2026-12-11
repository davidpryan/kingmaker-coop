## 2026-12-11 — replay corpus: baselines regenerated after the switch changes; players' clock lines normalized

`tools/replay/corpus.sh --check` showed 8 of 8 recordings CHANGED on plain main 970bd21 (before #963). Every difference was traced:
- new switches recorded as off in the old recordings (`neglsync` #950, `flagecho`), so "switches set as recorded" lists them;
- `summonids` must now match on every copy (#948): the old recordings had it off on one copy, so the replay logs the
  mismatch warnings and sends one more `session.switches` (which also moves the "first difference" line);
- "clocks: player N's UTC clock read ... here on arrival" holds the wall time of the replay, so it changed on every run;
  `norm` dropped only the host's clock line. It now drops both.
Old outputs kept in the project files (`replay-corpus/expected-before-2026-12-10`); `--update` then two `--check` runs:
8 of 8 same both times. Whole suite: 9930 ok, 0 failed.
