## 2026-12-08 — old game bugs triaged; field-value gap decided

Two uncovered COVERAGE rows. "Addendum early item 16 (old bugs list)": every bug that walkthrough-early item 16, its addenda,
items 18 to 20 and wiki-systems row 13 / section E list is triaged in `docs/risks/old-bugs-triage.md` (50 rows: 10 need a
scenario, 2 of them owned by other rows; 34 covered or partly covered on main; 6 irrelevant to co-op). Three new scenarios for the coverable ones, words on main only:
`reload-buffs` (Magic Fang, Unbreakable Heart and an Obscuring Mist area through the host's own reload and two loads on the
joined copy), `reload-toggle` (Combat Expertise stays off through save and load), `pet-rejoin` (Ekundayo's pet after he
leaves and returns). Left: a Marksman's Hat save case, cognatogen damage at the Capital, and the rows of other packages.
"Gap: field values not readable": `docs/research/field-values.md` decides blueprint fields are closed by the in-game
`bp-dump` (PR 647, already run once on the PC), no Cecil layout reader (untestable here, no asset files), scene-object
fields need a later scene walk; it gives the exact `bp-dump-next` scenario lines for the PC thread. Never run in the game.
