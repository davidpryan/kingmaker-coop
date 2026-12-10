## 2026-12-10 — Four-player ports of 18 scenarios, one or more per game area without a 3-4 player run

- Why: the 2026-12-09 scorecard had 17 table scenarios covering 6 of 23 areas, which holds "Playable, 4 players" at
  47%. These ports cover the 17 areas that had none (owner's OK in the project chat, 2026-12-10).
- New files (`tests/scenarios/<original>-4.txt`, each `# players: 4`, ported from a 2-player scenario that passed or
  passed with skips on the PC): fight-4, castwait-4 (Combat), camp-ask-4 (Camp), map-travel-4 (World map),
  load-older-save-4 (Saves), levelup-owner-4 (Party), spawn-trade-4 (Loot), prologue-split-travel-4 (Prologue),
  ch1-end-chapter-switch-4, ch2-region-claim-skip-4, soul-jar-choice-4, jaethal-news-day-4 (Chapters 1-4),
  irovetti-forms-4 (Chapter 6), ch7-curse-deadline-4 (Chapter 7), save-delta-4 (Epilogue), dlc3-hub-state-4
  (Beneath the Stolen Lands, from dungeon-state-same, whose dlc3-endless fixture was never built on the PC),
  dlc-missing-guest-4 (DLC: general; only C1 lacks the DLC), seen-cues-4 (Other).
- In each, C1, C2 and C3 own their own member and act where the 2-player client acted (orders, asks, refused tries,
  answers, clicks), with `C*` reports and `expect-same`; members go back with `{x.owner}`. No line assumes one joined copy.
- `tests/PartybotTest.cs`: the recruit lint asked for `retry <s> C party-has ...` only and the backup lint saw only
  `C level-up`; both now accept C, C1-C3 and C* (a single-joiner assumption in the suite, found by dlc-missing-guest-4).
- Checks: preflight with the game dlls on the 18 files, 0 findings; `--static` on all 531 scenarios, 0 findings; the
  fixture manifest lint of PR 919 passes with the 18 files on that branch (prologue-split-travel-4 says chapter 0, as
  PR 919 makes the original say); scorecard area and size and fullsuite table size 4 checked for each.
- Whole suite: `test-quiet: 9412 ok, 0 failed, exit 0, 692 s`.
- Never run in the game. Next: one table of 4 on the PC runs the 18 (max 4 copies).
