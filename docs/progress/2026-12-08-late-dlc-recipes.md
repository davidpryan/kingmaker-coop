## 2026-12-08 — recipes for chapters 3 to 7, the epilogue, Varnhold's Lot and Beneath the Stolen Lands; fixture-preset and fixture-check

Seventeen `build-<tag>` recipes and seventeen `check-<tag>` scenarios (docs/fixtures/BUILDING.md, section "Late chapters and DLC
campaigns"): `ch3-varnhold`, `ch4-battlefield`, `ch4-armag-tomb`, `ch4-heroes-fate`, `ch5-rushlight`, `ch5-pitax`,
`ch6-cursed-king`, `ch6-dreamscape`, `ch7-first-world`, `ch7-house`, `epilogue`, `varnhold-lot`, `varnhold-lot-road`,
`dlc3-hub`, `dlc3-endless`, and `ch3-capital` and `ch2-goblin-shrines` for the scenarios dlc-scene-capital and dynscene-companion. Two new bot actions: `fixture-preset` starts a new game from one of the game's own start presets
(the DLC campaigns and the House at the Edge of Time come from presets; one preset is a whole playthrough at kingdom day 1517),
and `fixture-check` says whether a loaded fixture is the point it claims (chapter, area, campaign, quests, objectives, flags,
kingdom, party) on any copy. Objectives are now named `Quest/Objective` when a bare name is ambiguous (before, a shared
name silently picked the first quest's). The real chapter codes were read from the dumps: `build-irovetti` moves from chapter
6 to 5. Every name in the recipes was checked against the blueprint list. Built against the real 2.1.7b dlls
(`tools/build-mcs.sh`, `coretypes: ok`); none of it has run in the game. Tests: see the PR.

Review fixes (third pass, same day): fixture-set and fixture-preset refuse while a backup, fixture or co-op save is still
being written, and backup-load refuses while a fixture save is written, so a recipe's "always" line cannot load over its own
fixture-save; every build-*.txt now retries kingdom-found / fixture-preset (60 s) and the closing backup-load (120 s).
build-epilogue waited for the epilogue's area right after the preset loaded (it lands in the House first): each preset
recipe now waits for its preset's own area. fixture-preset runs only on a test copy (savefolder.txt). Whole suite: 7442 ok, 0 failed.
