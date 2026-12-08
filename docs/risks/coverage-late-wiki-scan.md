# Late, wiki and game-data-scan rows: what was done (2026-12-07)

Follows `docs/risks/COVERAGE.md` (PR 627). Nothing here ran in the game: the bot actions compile against the 2.1.7b dlls
(`tools/build-mcs.sh`, coretypes ok) and the scenarios are checked by `BotTest`, which only proves they are well formed.

| Row | Now | Where |
|---|---|---|
| Late #27 `event-roll-finish` | scenario written | `tests/scenarios/kingdom-finish.txt`, action `kingdom-finish` (game roll, no given margin); reload-before-finish is `backup-load` of a save made just before |
| Wiki addendum 9/F, pet revives on every rest | scenario written | `rest-resources.txt`, actions `pet-state`, `pet-kill`; needs a member with a pet |
| Early addendum 5, charged healing touch on rest | scenario written | `rest-resources.txt`, actions `resources`, `resource-spend` (any charged ability, name part `heal`) |
| Scan 18, achievements per copy | scenario written, report only | `achievements-copy.txt`, action `achievements-state [mark]` |
| Wiki addendum 4, companions-agree warnings and AND/OR "Fails" faults | no new scenario | These are kingdom and quest conditions the host's game evaluates; a joined copy refuses every kingdom change (`kingdomhold`) and loads the host's save, so it never evaluates one. `kingdom-finish` shows both copies agree on the outcome. Which companion a warning waits for is not in the wiki text read, so a per-quest scenario cannot be named. Reasoned from the code, not run. |
| Late addendum 7, curse tiers on d20 rolls | not built | Needs the curse buff's blueprint name, which no file here holds; the dice are the host's (`attack-agree`, `savedie`). Build it when a run lists the buff (`find-unit-bp`-style lookup for buffs). |
| Late addendum 3 (House mist trips), addendum 6 (Pludok death) | not coverable | Need a chapter 6-7 save and a human answer, as COVERAGE.md says. |
| Scan gap: field values unreadable (no type-tree reader) | not done | `unityscan.py` reads object tables only; a type-tree-less 2018.4 serialized file gives field values only through the game's own class layouts. Needs a decision on whether to port them (large) or log fields in the game. |
| Scan gap: area-level placement | not done | Needs the game's data files (`globalgamemanagers`, `level*`), which are not in the project folder (only `Managed/`). |
