## 2026-12-15 — build-prologue-hall and build-prologue-end start from the prologue fixture; lint build-chapter-base

PC fixture job 2026-12-15-build-fixtures2 (main 96349634): build-prologue-hall FAILED at `retry 30 H fixture-save prologue-hall`
("wrong fixture prologue-hall: it should be chapter 0, area JamandisMansion ... but chapter 11").

Cause (set-up fault, not a sync bug): the recipe had no `# fixture:` line, so the runner built it from its default base
ch1-olegs (`tools/fullsuite/fullsuite.py build_base`), the early save, which is at chapter code 11 on the PC now
(fullsuite.log: "build-prologue-hall (from ch1-olegs, saves prologue-hall)"). It only moves the party (goto-area), so the
chapter stayed 11 while src/FixtureManifest.cs wants 0. build-prologue-end has the same shape and would fail the same way.

Changes: both recipes start from `# fixture: prologue chapter 0` (Jamandi's throne room, chapter 0; built by hand on a NEW
GAME, on the PC since 2026-12-08 per the fixtures listing); their headers' "ask for it with" lines say chapter 0.
Check: scenariolint rule `build-chapter-base` — a build recipe whose base fixture's manifest chapter differs from the
chapter of the fixture it saves, with no step that changes the chapter (fixture-set chapter, fixture-preset, a load), is a
finding; recipes run on a save loaded by hand (fullsuite BY_HAND) are exempt. It found exactly these two recipes.
Not run in the game. Rerun on the PC: job kind fixtures for `prologue-hall` (build-prologue-hall, then prologue-hallway-trap)
and `prologue-end` (build-prologue-end, then prologue-split-travel); the prologue fixture must be in fixtures/built.
