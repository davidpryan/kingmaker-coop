## 2026-12-08 — bot tables: a letter follows its copy after a swapped rejoin (sweep B10)

- With `seats` off, C1 and C3 cut and back in the other order (C3 first) got new player ids before either answered a
  step. `TestBot.PlayerOfLetter` then guessed by id order: C1 resolved to C3's new id and C3 to the host, so
  `H assign x C1` / `owner-is x C3` acted on the wrong player (docs/risks/n-player-edge-cases.md B10).
- Fix (src/TestBot.cs, game-free): a joined copy says `ready|0@<copy id>` again after each later Welcome
  (`Session.WelcomeCount` changed), and the host notes `ready` between steps too (it used to drop its inbox there),
  so the letter maps to the copy's new id by its copy id. `PlayerOfLetter` guesses a stale letter only when exactly
  one letter and one unclaimed joined player are left; otherwise it answers the host ("no such joined copy").
- Test: BotTest `TableLettersAfterSwappedRejoin` (table of four over TCP, seats off, C1/C3 cut and back swapped
  during a `wait`); it failed before the fix (member 1 went to C3's id, `owner-is 2 C3` failed).
- Not run in the game. A table run that would show it: `autotest/table.txt` `size 4`, switch `seats` off, and
  cutting two joined copies' links during a `wait` step before an `H assign ... C1` line.
- Whole suite `COOP_TEST_PORT_OFFSET=6000 tools/test-quiet.sh`: `test-quiet: 7796 ok, 0 failed, exit 0, 642 s`.
