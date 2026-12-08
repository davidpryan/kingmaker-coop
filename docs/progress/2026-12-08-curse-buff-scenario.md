## 2026-12-08 — curse-tier row: nearest named curse as a scenario; area placement still open

Using the game's blueprint name list (74,038 names, `blueprint-names.tsv` in the project folder): no buff, feature or flag is
named for the chapter-7 curse (40/30/20/10% d20 auto-miss), so that row stays unbuilt. The nearest named stacked, roll-affecting
curse is the Lantern King's (`LanternKingCurseBuffStack1..4`). New bot part `src/Game/GameBridge.Botcurse.cs` (`buff-apply`, `buff-drop`,
`buff-list`) and scenario `curse-buff`: a stack, a tier change and removal must list the same on both copies. Area placement: the
list names 413 areas, 89 area parts and 1,219 enter points, but not which level scene or unit sits where (that is in the data
files, not the list), so no scenario or tool was added for it. Ran: `tools/build-mcs.sh` with the project's gamelibs (compiles,
`coretypes: ok`); full suite 6329 ok, 0 failed. Never run in the game.
