## 2026-12-08 — Test bot: tables of three or four copies (P1 of docs/design/N-PLAYER.md)

The bot ran exactly two copies (`H`, `C`). Now `autotest/table.txt` ("size 3" / "size 4") makes the host wait for that
many copies and name the joined ones C1-C3 in the order they became ready (`letter|0|<copy id> <n>`; a copy keeps it
through a rejoin). Lines: `C` = C1 (all existing scenarios unchanged), `C1`-`C3`, `C*` (every joined copy, one result
line each); `do` lines are addressed (`@2 `, `@* `), answers name their copy (`done|12@2|...`) and the host waits for
every addressed copy; expect-instep, mode checks and the hand-over go to every joined copy; expect-same compares the
host with each copy that answered the newest client step; `assign`/`owner-is`/`pick owned` and `{x.owner}` take
letters; `{c1}`-`{c3}`; header `# players: N`; result line `TABLE n copies: ...`. Not yet: per-copy METRICS (C1 only),
soak with more than one joined copy. New scenarios `n-join`, `n-drop`, `n-pause`; setup in `docs/test-tables.md`.
Fake game: `BotTest.Tables` runs a host and two joined copies through C, C2, C*, expect-instep, expect-same, letters
in assign/owner-is/pick and a skipped C3. Whole suite 6526 ok, 0 failed. Never run in the game.
First game run (the PC, four copies, 2026-12-08, reported by the PC thread): n-join 16/0, n-drop 20/0, n-pause 18/0
once each joined bot had its own name; before, n-drop failed the owner check and C2's order after the rejoin, because
every joined bot was "Client bot" and the host counted them as one person. Fixed here: in tables of three or four each
joined bot joins as "Client bot <tag>" (a tag from its mod folder), and a copy still joined under the shared name joins
again at the run's start.
