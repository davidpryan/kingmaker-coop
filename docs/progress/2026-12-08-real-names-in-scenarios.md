## 2026-12-08 — real blueprint names in place of guesses and stand-ins in 27 scenarios

Swept `tests/scenarios/` for stand-ins and guessed names and replaced the ones the blueprint list
(`blueprint-names.tsv`, 74k names, plus `dlc-settings.json` and the game's `DlcType` enum read from Assembly-CSharp)
can settle. Nothing here has run in the game; each changed header says "Names from the blueprint list ..., not yet
run in the game".

Changed (old -> new):
- Areas: `field-camp-go`, `field-traps-go` -> `ThornRiverCamp_Enter`; `field-cave-go` -> `OldSycamoreOutdoor_Enter`;
  `field-traps-go2` -> `OldSycamoreDungeon_FirstLevel_Enter`; `field-traps-go3` -> `TempleOfTheElk_Enter` then
  `StagLordFort_Enter` (no Fangberry area exists); `gate-area-needs-companion` -> `TuskguttersLair_Enter`. Old name
  parts stay as fallbacks after the exact enter point.
- Vendors: `spawn-trade`, `spawn-dialog` -> real units `Merchant|GoblinTrader|KoboldTrader|Bokken|Capital_Oleg`
  (Hassuf, Zarcie, Verdel are not unit names).
- Items: `encumbrance` gives 6 x `FullplateStandard` (guid) instead of 60 rations; `camp-meal`, `camp-rations` give
  `RestItem` (guid; no item name contains "ration", so `give ration` could never have resolved). `rest-state` now
  counts `RestItem` as rations (`src/Game/GameBridge.Botrest.cs`), and `Botrest.IsMealBuff` matches the real dish buffs
  (`MastodonSteakBuff`, `HuntersRoastBuff`, `HeartyPurpleSoupBuff`; tests added in `BotrestTest`).
- Buffs: `poison-stack` -> `GiantSpiderPoisonBuff` and `DiseaseShakesBuff` by guid (bare `Poison` is a part of many
  buffs and exactly an ability; `Disease` is no blueprint); `berserk-round` pins `CorruptionEnrageBuff` by guid.
- Kingdom: `ch2-kingdom-events` -> `C22-DiseaseCases`; `coronation-stats` -> `KTC41-Coronation`; `ch2-taxes-alignment`
  -> `Overtaxed` (the part `tax` matched the `C51-Pitax*` events first); `kingdom-projects` -> `AllianceWithDarven`
  and `AllianceWithLinxia` (exclusive pair by name only).
- DLC: `dlc-missing-guest` -> `Varnhold` (real `DlcType` values: Tieflings, Varnhold, Endless, Arcane; no Wildcards).
- Dialogs: `ch1-stag-lord-wine` -> `find-dialog fight StagLord any` / `fight Owlbear any` (the first word is a kind;
  `Wine` and `Owlbear` were read as kinds and never searched by name).
- Headers only (name confirmed, behaviour still a guess): `savebuff` (Sleep), `savedie` (PhantasmalKiller),
  `roundsave` (HoldPerson), `confusion-cast` (ConfusionSpell), `prologue-join`, `rest-fatigue`, `item-enchant`,
  `camp-jobs`.

Left for the second dump (dialog, cutscenes, kingdom, encounters, random, quests): named deadline objectives for
`quest-deadline`, `deadline-rest`, `chapter-strand`; a conversation with a Random CueSelection for the dialog-check
family and `dialog-cue`; a real boss with a UnitHealthTrigger for `healthtrig`, `boss-phase`, `boss-leaves`;
named cutscenes for `cutscene*`; a camp-encounter area for `camp-ambush`; the prologue recruit talk; the chapter-to-day
table for the `build-*` fixtures. Scenarios that exist only in open pull requests (ambush-wave, throne-witnessed,
book-chain, dialog-cue, lantern-phase-flags, poison-stack in #666, ...) are not changed here.

Tests: whole suite (`tools/test-quiet.sh`) before this commit, result in the PR.
