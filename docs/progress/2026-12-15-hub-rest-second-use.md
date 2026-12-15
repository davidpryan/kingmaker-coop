## 2026-12-15 — dungeon-hub-rest: the second use of the rest table finds nothing, and that is the pass ("pick ... or-none")

PC rerun 2026-12-15 (job rerun-round5, main 37390a8d, q94663c491002): dungeon-hub-rest got past its first rest for the first
time (the clock checks of PR 1036 now run) and failed at the second `C pick {mine} Rest` with "no usable object named like 'Rest'
within 40 m of Valerie". Scenario fault, not a sync bug: the first use runs DungeonStartHub_Rest, which swaps the table for its
empty one (header, docs/research/dungeon-dlc-systems.md section 2), and the scenario's own "Passing" line wants the second use
"refused or does nothing on every copy". Every step before it passed (clock-offset within 60 on every joined copy after the
rest, party, weary, RestFlagRoguelike the same).

- Bot: `pick <member> <object> or-none` (a copy's object pick, `GameBridge.Local.cs`): nothing usable found is "ok: no usable
  object named like ..." instead of a FAIL; anything found is used as before. Rule and wording in game-free `src/Pickobject.cs`
  (`tests/PickobjectTest.cs`, 5 checks; the failure text without the word is unchanged for triage).
- Scenario: the second pick ends with `or-none`; the clock and instep lines after it still check that nothing changed.
- Check added: scenariolint `repeat-pick` (the same member picks the same object again without `or-none`; candle-puzzle's
  candles are listed as reusable). 3 selftest cases; it flags the old dungeon-hub-rest:41 and nothing else in 560 files.

Ran: PickobjectTest; scenariolint 560 files 0 findings, selftest 119 cases 0 wrong; preflight --static ok; full preflight on the
changed scenario (build-mcs with the project's game dlls) 0 findings; whole suite (line in the PR). Not run in the game.
PC rerun: dungeon-hub-rest (fixture dlc3-endless). Bring back its `C pick {mine} Rest or-none` line and the last clock-offset lines.
