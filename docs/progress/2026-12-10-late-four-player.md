## 2026-12-10 — Late chapters and DLC with 4 players: what fails, what is missing, six more table ports

- Why: owner asked for parallel threads to find the areas failing with 4 players; this round covers chapter 4 to the
  epilogue and the DLC areas.
- Found (scorecard re-run on the PC's `local/test-history.tsv` of 2026-12-10 14:47, newest triage): **no scenario in
  chapter 4-7, epilogue or any DLC area fails with 3-4 players**. Every one of these areas has one table scenario and it
  passed (q923x001-004, q946t001). The scorecard's "4 players" value for 2026-12-10 is 96% (the 52% was 2026-12-09's).
- Gaps, in order of size:
  1. Two fixtures were never built on the PC, so 12 scenarios have never run with any number of players:
     `ch7-house` (ch6-house-bosses, -companions, -keys, -mirrors, -phase, ch6-nyrissa-final) and `dlc3-endless`
     (the six dungeon-* scenarios of Beneath the Stolen Lands). PC logs (`a-q720-*`, `e-fxm-*`, `a-q775*`, 2026-12-08):
     ch7-house failed at fixture-save in game mode Dialog; dlc3-endless at fixture-save in EscMode, and once because
     the joined copy heard nothing from the host for 30 s after the preset's new game (it reconnected in 1 s, but the
     bot had stopped). The `fixture-dialog-close` and `esc-close` lines now in both recipes came after those runs; neither
     recipe has run since. Next: rebuild both on the PC (`build-ch7-house`, `build-dlc3-endless`, then their `check-`).
  2. `jaethal-news-day` and `-4` skipped 16 steps: "KTC41-JaethalQ2 cannot start in any claimed region". The event's
     TriggerCondition (blueprint dump) needs Jaethal in the party (any state) and objective
     005_ConfrontEnneoAtCapital completed; ch4-synth has neither. Both scenarios now recruit Jaethal (`room`) and
     complete that objective first, with recruit-undo in the always lines. [guess until the PC runs it]
  3. One table scenario per late area. Six new 4-player ports (C1-C3 each own a member; no single-joiner line):
     nyrissa-forms-4, ch7-lantern-clones-4, epilogue-end-4 (host alone answers the book, as the original found crossed
     clicks close it), ch5-bard-defection-4, hour-of-rage-late-4 (assign only: host-driven pool kills), twins-switch-4.
- Whole suite: `test-quiet: 9696 ok, 0 failed, exit 0, 695 s`.
- Checks: preflight with the game dlls on the changed scenarios, 0 findings; `--static`, 0 findings; scenariolint 540
  files, 0 findings; fullsuite budget --strict ok; scorecard selftest ok.
- Never run in the game. PC next (after the queued batch): the two fixture builds, then jaethal-news-day,
  jaethal-news-day-4, the six new -4 ports, and the 12 fixture-blocked scenarios.
