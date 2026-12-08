## 2026-12-08 — `chapter-set` takes chapter codes (the game's chapters are 11, 21 .. 71)

`SwitchChapter` carries 11 (Oleg's Trading Post) and 71 (First World capital square) in the area blueprints, so `Player.Chapter` is chapter x 10 + part, not 1 to 7. `chapter-set 3` on a
game at 11 was "skip: already" (3 < 11) and `chapter-strand` would have skipped. `Strand.ChapterCode`: 1..9 = start of that chapter (n*10+1), 11..99 raw. Only 11 and 71 were read;
21..61 are the pattern. Repair, the story key and Scenepick compare raw numbers and are unaffected. Open PRs that need the same fix are listed in the PR text.
