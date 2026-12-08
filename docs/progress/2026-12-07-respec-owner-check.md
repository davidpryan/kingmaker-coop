## 2026-12-07 — respec is checked for ownership like a level-up (follow-up to the party/unit scenarios)

`Levelcheck.RespecWhy` (owner rule only) and the prefix `BeforeLevelUpWindow` now refuse a joined player's respec (CharBuildMode.Respec) of a character that
belongs to another player, with the same owner line as a level-up; a respec of its own character still opens (fight, level and experience do not apply to it).
Found by `respec-check` in PR 611. `tests/scenarios/respec.txt` now expects `refused` for the host's character and `open` for its own. Two checks in
LevelcheckTest. Built against the 2.1.7b libraries, `coretypes: ok`; whole suite 6085 ok; not run in the game.
