## 2026-12-08 — Random encounter, camp and rules rolls: two fixes, four research notes

Source: PR 654 (`docs/risks/blueprint-scan-random.md`) risks 3, 4 and the lower-risk rows. Four helpers read the game's IL
(Mono.Cecil) and the mod; findings are in `docs/research/re-script-rolls.md`, `camp-rolls.md`, `spell-rule-rolls.md`,
`dungeon-dialog-loot-rolls.md`. **Nothing here ran in the game.**

Done (code, built with `tools/build-mcs.sh`, coretypes ok):
- **Held area scripts** (`GameBridge.Triggerhold.cs`, switch `scriptrolls`): a joined copy holds an area's `ActivateTrigger`
  whose actions hold a `RandomAction` (RE_* forest and trader arenas) until the host's pick is there or 3 s passed, then
  runs it once. Before, a joined copy that loaded first rolled its own branch (spawn spots, SE_TraderDelay length).
- **Scripted camp** (`OnRestScripted`, hook `RestController.StartScripted(bool)`): a non-immediate scripted rest
  (story `FakePartyRest`) no longer runs the camp's hunting, cooking and building rolls on a joined copy.
- Bot: `map-encounter <name> custom` enters a custom encounter; scenario `re-trader-pick`.

Still open (research says gap, with the fix named in each note): single-target spell resistance
(`RuleSpellResistanceCheck`, new `srhost`), `RuleDispelMagic` (`dispelhost`), disease/poison repeat saves
(`BuffPoisonStatDamage.OnNewRound` into `roundsavehost`), random dialogue cues (`dialog.cue`), loot shown from the joined
copy's own `AddLoot` roll. Stabilization and dungeon stage generation read as covered.

Tests: see the commit message.
