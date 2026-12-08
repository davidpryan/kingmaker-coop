## 2026-12-08 — the six skipping scenarios build their own setup (thread "missing test saves")

Several scenarios skipped on the PC for want of a save nobody had made. Each now builds what it needs with bot words, so no save is made by hand. Nothing ran in the game; real build against the 2.1.7b dlls compiled, `coretypes: ok`.

- `auto-check-memory` (30 skips): the spawned talker offered no check answer. Now opens `Dialogue_StrenghtCheck` with `dialog-open` (Common, no speaker, no conditions, no actions; one answer leads to a Strength DC 15 check; read from the blueprint dump) twice.
- `quest-party-gate` (8 skips): no companion in a fresh save. Now `recruit Valerie|Amiri|Harrim|Linzi|any` first.
- `siding-choice`: backs up, `fixture-set flag PlayerChoseJaethalSide`, then the read-only steps; restores at the end. State only, no fight ran.
- `walkup-chest`: goes to `OldSycamoreOutdoor_Enter` itself (every chest there is an Approach object); restores at the end.
- `load-varnhold-save`: builds the Varnhold's Lot save (preset `VarnholdDLC2_Enter_Preset`, as build-varnhold-lot), writes it with `own-save varnholdplain`, goes back to the early backup, then loads it by campaign.
- `load-combat-save`: the game refuses to save in combat (`IsSaveAllowed`), so no player can make one. New `own-save <name> in-combat` calls `Game.SaveGame` past that check while the host is in a fight; the scenario spawns two enemies, saves in the fight, ends it, and loads that manual save. GUESSED: that SaveGame accepts it and the file loads into the same fight; the first game run is the first sight of it.

Branch also holds the open PRs 750 (walkup-chest range) and 752 (`own-save`), which these scenarios build on.

### Follow-up: scenarios that left the game on the world map, and the vendor scenarios
PC run of PR 715's extras: p2-lever, walkup-lever, party-ask, party-change failed with "the host's copy is in mode GlobalMap" because earlier map scenarios left it there. Sixteen map and camp scenarios (map-hop, map-travel, map-encounter, time-weather-leg, ch2-map-travel, rest-encounter, rest-fatigue, the camp-* ones, encumbrance, rng-gens) now `backup-save mapreturn` first and `always backup-load mapreturn` at the end. vendor and vendor-price go to Oleg's Trading Post themselves (`OlegsTradingPost_Enter`, the PC save stands in the mansion). Whether the camp has a vendor with goods, and whether `map-ready road` finds an open road from Oleg's, are untested. Not run in the game.
