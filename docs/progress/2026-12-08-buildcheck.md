## 2026-12-08 — party builds, conditions and load in the state check (weak spots 6, 7, 14)

The ranked weak-spots list of 2026-12-08 named three kinds of per-character state nothing compared: what a level-up
chose (6: feats, class levels and archetypes, base ability scores, skill ranks; only the level sum and XP were in the
state check), hit-point buffers and conditions (7: temporary HP, nonlethal damage, stunned/paralyzed/fatigued/blind and
the like) and what each character carries (14). They are now in the state check as report-only keys, the `npccheck`
way (listed with both values when they differ two checks in a row, never counted, never a reload), switch
`buildcheck` (`src/Buildcheck.cs`, `GameBridge.Buildcheck.cs`):

- `info.party.<who>.build.cls|stats|skills|feats`: race, classes with level and archetypes, the six base ability
  scores, skill ranks above 0, features with rank (count, hash, first few). "levelup" while this copy has a level-up of
  that member waiting for the host's answer.
- `info.party.<who>.temphp|nonlethal|cond`: temporary HP, nonlethal damage, the conditions in `Buildcheck.Watched`
  ("dead" for the dead).
- `info.party.<who>.carry|weary`: equipment weight and encumbrance, weariness stacks and whole hours of fatigue.
- `info.camp`: rations from the stash or not, the cooking recipe, the party's encumbrance. Rations themselves are
  inventory items, already counted by `items.print` and the stash keys. Kingmaker's backpack is the party's, so "per
  character" means equipment (`party.<who>.equip` names it; `carry` weighs it).
- Bot word `build-print <member>`; scenario `build-check` (both copies' prints of the same members must match).

No correction yet, on purpose: the build would need the host's save (a story key would reload on every difference),
temporary HP comes from buffs (already corrected), and nonlethal damage has no public setter; a game run should first
show how often each really differs. Also declared `loot.closed` (a request; #803 and #806 met on main without it, which
failed TopicdriftTest).

Game members read by reflection from the 2.1.7b libraries and compiled against them in the cloud
(`tools/build-mcs.sh`: `coretypes: ok`). Guessed: a skill's BaseValue is its ranks. Tests: `BuildcheckTest` (four
copies, one level-up replayed differently on the third); whole suite 8441 ok, 0 failed (`tools/test-quiet.sh`). Never run in the game.
