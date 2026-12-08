## 2026-12-08 — chapter numbers are codes (11 .. 71), fixed in `fixture-set chapter`

The area blueprints (`areas.jsonl.gz`) hold two `SwitchChapter` actions: 11 at Oleg's Trading Post and 71 on the First World capital square. With the `KTC21/22/31/41/51` flag names that
makes `Player.Chapter` a code (chapter x 10 + part), so `fixture-set chapter 3` (written as 3) would have been a no-op under the game's `Max`. It now means 31; 11..99 is raw; the
`# fixture: tag chapter N` check accepts any part of chapter N. Only two switches were readable (the rest sit in dialogs and cutscenes, not in the area file): 21..61 are the pattern, not read.
