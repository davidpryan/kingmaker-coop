## 2026-12-08 — real blueprint names in place of guesses and stand-ins in 45 scenarios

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
  `RestItem` (guid; no item name contains "ration", so `give ration` could never have resolved). `rest-state` counts
  `BlueprintRoot.RestItem` (from main, #666), and `Botrest.IsMealBuff` matches the real dish buffs
  (`MastodonSteakBuff`, `HuntersRoastBuff`, `HeartyPurpleSoupBuff`; tests added in `BotrestTest`).
- Buffs: `poison-stack` was settled by #666 after a PC run (GiantSpiderPoisonBuff and FilthFever by guid; main's copy kept); `berserk-round` pins `CorruptionEnrageBuff` by guid.
- Kingdom: `ch2-kingdom-events` -> `C22-DiseaseCases`; `coronation-stats` -> `KTC41-Coronation`; `ch2-taxes-alignment`
  -> `Overtaxed` (the part `tax` matched the `C51-Pitax*` events first); `kingdom-projects` -> `AllianceWithDarven`
  and `AllianceWithLinxia` (exclusive pair by name only).
- DLC: `dlc-missing-guest` -> `Varnhold` (real `DlcType` values: Tieflings, Varnhold, Endless, Arcane; no Wildcards).
- Dialogs: `ch1-stag-lord-wine` -> `find-dialog fight StagLord any` / `fight Owlbear any` (the first word is a kind;
  `Wine` and `Owlbear` were read as kinds and never searched by name).
- Headers only (name confirmed, behaviour still a guess): `savebuff` (Sleep), `savedie` (PhantasmalKiller),
  `roundsave` (HoldPerson), `confusion-cast` (ConfusionSpell), `prologue-join`, `rest-fatigue`, `item-enchant`,
  `camp-jobs`.

Second pass, from the full dump `bpdump-out2` (dialog, cutscenes, encounters, quests, kingdom):
- Deadlines: `quest-deadline`, `deadline-rest` -> `objective-start Obj4_Heal` (Quest_ThreeWishes, AutoFailDays 7, its
  fail only fails the quest); `chapter-strand` -> `Obj3_FindJewelcrafter` (AutoFailDays 14). `objective-start` takes a
  name part, so these exact names pin one objective each.
- Conversations by name (`start-dialog`): `dialog-check` -> `Dialogue_Start-NEW_Oleg-Tuskgutter` (Diplomacy DC 12),
  `dialog-crossed` -> `OlegDialog_OTPnormal`, `dialog-pay` -> `Dialogue_Linzi_Q1_Book_Peddler` with its paying answer
  `Answer_0014`, `ch1-stag-lord-wine` -> `Dialogue_OwlbearCage`. New bot form `answer <AnswerName>` (GameBridge.cs)
  picks an answer by its blueprint name and skips when it is not offered. Headers only: `dialog-reward`,
  `dialog-gated-answer` (OlegSvetlana_AfterBattleDialog), `prologue-join`, `field-dialog`.
- Cutscenes by name instead of `pick`: `cutscene`, `camp-cutscene-interrupt` -> `WereratLeader` (has a lock track, only
  about 2 s), `cutscene-buff` -> `TartukCutscene`, `cutscene-steps` -> `LinziQ2_BardsFear` (random delays). The real rest
  cutscenes `CampRest`/`Rest` heal the party (FakePartyRest), so they are not used.
- Bosses: health triggers are components of the AREA, not the unit. `boss-phase` spawns `VordakaiBossUnit` (triggers
  listen only in VordakaiTombLevel2), `boss-leaves` spawns Zorek; `healthtrig` header lists areas, units and thresholds.
- `camp-ambush` first goes to `OldSycamoreOutdoor_Enter` (an area whose tags match the 32 camping encounters).
- Not settled by the dump: the chapter-to-day table for the `build-*` fixtures (only a kingdom-day timeline exists),
  the wine choice (no such conversation; probably an object), and what ambush pools spawn (no ScriptZone, SummonPool
  or Unit records in the dump). Conversations with a Random CueSelection (25, none in the prologue; earliest
  ScaredTrader) are listed for PR 687's `dialog-cue` in the project files, as are ambush pools for PR 686.

Tests: whole suite (`tools/test-quiet.sh`) before this commit, result in the PR.
