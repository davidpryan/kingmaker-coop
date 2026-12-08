## 2026-12-08 — Fifth research pass: wiki data by blueprint name, 16 new risk rows

Read the Fandom wiki through the built-in browser (the cloud container is refused): random encounters (Perception DC, `Combat_*`
and `RE_*` blueprints), 37 book events (36 GUIDs checked in `blueprint-names.tsv`), 37 special encounters, 193 kingdom events
(days, DC), 56 quest pages (all quest GUIDs matched `BlueprintQuest`), and the three DLC pages. Written to
`docs/risks/walkthrough-fifth-pass.md` and `docs/risks/fifth-pass/*.tsv`; 16 rows added to `docs/risks/COVERAGE.md`.
Nothing ran in the game. Docs and data only, no code changed, so no suite run (nothing for it to test).
Next: the per-dialogue wiki pages (cue and check blueprint names), Lantern King / Irovetti / Nyrissa pages, per-event kingdom outcomes.
