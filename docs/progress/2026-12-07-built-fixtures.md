## 2026-12-07 — built fixtures: later-chapter saves without playing (`fixture-set`, `fixture-find`, `fixture-state`, `build-*` scenarios)

Nine coverage rows were "not coverable" for want of a chapter 3-4 or Day 1000+ save. New bot actions set the state the game itself keeps and
`fixture-save` writes it: `fixture-set chapter|day|kingdom-day|kingdom-sync-day|flag|unflag|objective`, `fixture-find flag|objective|quest|area <part>`
(blueprint names are in the game's assets, not the repo), `fixture-state` (one line to compare with a real save). Rules game-free in `src/Fixtureedit.cs`
(suite `FixtureeditTest`); game part `src/Game/GameBridge.BotFixtureEdit.cs`. Read in the IL: the only writer of `Player.Chapter` is `SwitchChapter`
(`Max(Chapter, n)`), so `chapter n` is exact; `day` goes through `Game.AdvanceGameTime`; kingdom day is a plain set. Recipes `build-ch3`, `build-ch4`,
`build-late` (tags `ch3-synth`, `ch4-synth`, `late-synth`; days 330/560 are guesses, 1100 is past the late deadlines' start). Doc: `docs/fixtures/BUILDING.md`
(what a state-only fixture can and cannot show; how to make a flag/place recipe; why no offline `.zks` editor).
**Not run in the game.** Compiles against the real 2.1.7b dlls: `tools/build-mcs.sh` ended `coretypes: ok` (first build put 12 blueprint delegate caches
into GameBridge; the lookups now sit in a nested class). Not covered: Ravaged Capital, Nyrissa, Irovetti (need the place; recipe steps in the doc).
Tests: whole suite 6121 ok, 0 failed (cloud, Mono).
