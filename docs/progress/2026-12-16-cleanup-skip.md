## 2026-12-16 — An always line with nothing to put back passes (hollow68: five buff-drop hollows)

PC run 2026-12-16 (job hollow68, main d968183c): castwait, castwait-4, fizzle, ch5-dominate-owned and confusion-cast passed
every step they test and were HOLLOW only through their put-back `always H buff-drop ... -> skip: <member> has no buff named
like ...` (the buff had run out, or the scenario's own step had dropped it). Cause: test set-up (the bot counted "nothing to
put back" as a skipped step), not the mod.

- `src/Cleanupskip.cs` (game-free): a `skip:` answer of an `always` line becomes `ok: nothing to put back: <reason> (an always
  line)`, on the host's lines and on each joined copy's answer; loads (`fixture-load`, `backup-load`, `load-save`, `load-latest`)
  stay skips. Wired in `src/TestBot.cs` (two lines).
- Check (every mistake becomes a check): the rule itself, with `tests/CleanupskipTest.cs` (rules + an end-to-end run with two
  fake copies; 3 of its checks fail without the TestBot lines).
- Not run in the game. PC rerun: castwait castwait-4 fizzle ch5-dominate-owned confusion-cast (expect PASS with 0 skips).
