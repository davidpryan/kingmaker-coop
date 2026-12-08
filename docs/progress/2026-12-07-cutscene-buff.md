## 2026-12-07 — partly covered risks, first half: scenario cutscene-buff (COVERAGE.md rows 25, Addendum 25)

COVERAGE.md (PR 627) lists 104 "partial" rows. This thread took the first 52 in file order. Most of their gaps need a game-side bot action
(held switch, boss phase, size change, one-way portal, ...), an owner-made save, or a scenario that sits on an open PR (609, 611, 616, 617, 621, 623),
so only the rows that existing bot words can express were written in this pass: `cutscene-buff` (a timed buff while a cutscene plays: rows
"25 Timed buffs" and "Addendum 25"; builds on `buffends` which is now on main) (tb-scripted and size-change were dropped: PR 634 has both). It is a scenario file only, built
from words that exist on main; it has not run in the game, and the 90 s and 60 s numbers in `cutscene-buff` are copied from `buffends`.
Tests: whole suite 6094 ok before tb-scripted and size-change were dropped; after that only the BotTest suite was re-run (145 ok), as the change only removes files.
Not done (need new bot actions, a fixture or another PR first): the other rows of the first half; they are listed in the PR description.
