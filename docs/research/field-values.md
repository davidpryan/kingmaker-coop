# Field values: how the "not readable" gap is closed (2026-12-08)

COVERAGE row "Gap: field values not readable" (source: `docs/risks/game-data-scan.md`, "What the scan cannot see"): the
2.1.7b data files (Unity 2018.4.10f1, serialized format 17) carry no type trees, so `tools/game-data-scan/unityscan.py`
counts objects per class but cannot read a field. Nothing here has run in the game.

## Decision

1. **Blueprint fields: closed by the in-game `bp-dump` (PR 647, branch `claude/project-thread-txrpj0`, open).** It walks
   blueprints from the game's own loader with reflection and writes JSON Lines. It has already been run once on the PC:
   the project files folder holds `types.tsv` (183 blueprint classes), `areas.jsonl.gz` (2,618 area-kind blueprints with
   nested actions, conditions, `ActivateTrigger`, `PlayCutscene`), `flags.jsonl.gz` (2,108), `curse.jsonl.gz` (476) and
   `dlc-named.jsonl.gz` (64). PRs 654 (`blueprint-scan-random.md`) and 657 (`blueprint-scan-state.md`) were written from
   those. What is missing is more of the same tool: the dump lines below.
2. **No Cecil-based class-layout reader now.** It would have to rebuild Unity 2018.4's serialization rules (which fields
   serialize, 4-byte alignment after bools and byte arrays, PPtr across files, the game's own reference types) from
   `Assembly-CSharp.dll`; that is days of work, and it cannot be tested here: the project files hold the game's libraries
   (`gamelibs/`) but no `.assets` or level files. The in-game walker gets the same values from the game's own decoder.
3. **Scene-object fields stay open, by design of the tool.** `bp-dump` reads blueprints only. Scene components
   (`ScriptZone` shapes and their `ScriptZoneTrigger`/`AreaDidLoadTrigger` action holders, `UnitSpawner` conditions,
   map objects' `InteractionType`, scene `RandomAction`s, `TimeOfDay` toggles) live in level files. The next tool step,
   after 647 merges, is a bot word that walks the *loaded* area's scene objects with 647's JSON walker
   (`Object.FindObjectsOfType` over the game's own component types; not written, members not checked) and is run in the
   areas the fixtures reach. Until then:
   - map objects' Direct/Approach type (scan row 3) no longer needs the value: `clickhost` (main) sends player 2's Direct
     uses to the host whatever the object, and the bot word `click <member> direct` finds and uses one in the loaded area;
   - scene `RandomAction` element names (random scan row 2), zone-to-cutscene links (scan row 1) and the two local-only
     triggers (scan row 13: `PlayerOpenItemDescriptionFirstTimeTrigger`, `UIEventTrigger`) still need the scene walk.

No small tool step is clearly worth doing in this pull request: the dump words exist only on open PR 647, so a scenario
using them cannot be built on main (the Bot suite would carry words main does not know).

## Dump lines for the PC thread

Run on a build of the 647 branch, test copy, any save or the main menu. Add these as a scenario file
`tests/scenarios/bp-dump-next.txt` on that branch (run.txt takes only built-in scenario names), rebuild, then
`scenarios: bp-dump-next`. Each answer must say `ok: N blueprint(s)`; a 0 means the word matched nothing. `has` lines
read every blueprint of the type: expect the game to freeze for minutes on the cue lines.

```
# Scenario: bp-dump-next - the blueprint contents the risk rows still ask for (docs/research/field-values.md).
# Needs: a test copy with the test bot on; any save or the main menu. Reads only.
# Passing: every step answers "ok: N blueprint(s) ...". Nothing here has run in the game.
H bp-dump kingdom.jsonl type BlueprintKingdomEvent|BlueprintKingdomProject|BlueprintKingdomBuff|BlueprintKingdomUpgrade max 1500 depth 10
H bp-dump quests.jsonl type BlueprintQuest|BlueprintQuestObjective max 1300 depth 8
H bp-dump buffs.jsonl type BlueprintBuff max 2100 depth 8
H bp-dump features.jsonl type BlueprintFeature max 4500 depth 6
H bp-dump abilities.jsonl type BlueprintAbility max 2200 depth 8
H bp-dump enchants.jsonl type BlueprintWeaponEnchantment|BlueprintArmorEnchantment|BlueprintEquipmentEnchantment max 800 depth 8
H bp-dump encounters.jsonl type BlueprintCampingEncounter|BlueprintRandomEncounter|BlueprintUnitLoot|BlueprintLoot max 3000 depth 8
H bp-dump cutscene-timing.jsonl type Gate has CommandDelay|TimeSkip|DayTime max 3000 depth 10
H bp-dump cues-random.jsonl type BlueprintCue|BlueprintAnswer|BlueprintCueSequence|BlueprintBarkBanter has Random max 3000 depth 6
H bp-dump dialog-gates.jsonl type BlueprintCue|BlueprintAnswer|BlueprintCheck|BlueprintDialog has DayTime|DayOfTheMonth|KingdomDay|IsDLCEnabled|CurrentPartySize|CompanionInParty|CheckUnitSeeUnit|UnitInScriptZone max 5000 depth 8
H bp-dump zones.jsonl type BlueprintScriptZone max 600 depth 6
H bp-dump timers-misc.jsonl type BlueprintTimeOfDaySettings|BlueprintRomanceCounter|BlueprintCompanionStory max 200 depth 8
H bp-dump old-bugs.jsonl name MagicFang|UnbreakableHeart|CombatExpertise|ObscuringMist|MarksmansHat|Ekundayo max 200 depth 8
```

Which row each line serves:

| Line | Rows (documents) |
|---|---|
| kingdom | blueprint-scan-state "what to dump next" (event recurrence, resolve days, project durations); blueprint-scan-random 3 (`SkipRoll`, DCs) |
| quests | blueprint-scan-state (time-limited objectives for `questclock`) |
| buffs, features | blueprint-scan-state (which buffs tick, "ends when"); blueprint-scan-random 5 (`ContextActionRandomize`, `ModifyD20`) |
| abilities, enchants | blueprint-scan-random 5 and 6 (miss chances, percent procs) |
| encounters | blueprint-scan-random 4; blueprint-scan-state (rest and travel timers) |
| cutscene-timing | game-data-scan "which `CommandDelay` uses a random range"; blueprint-scan-state (cutscene timing). `type Gate` also takes `Cutscene`, a subclass |
| cues-random | COVERAGE R7 "random-strategy cues not dumped yet"; blueprint-scan-random 7. `has Random` is wide: filter the output for a `Strategy` of `Random` afterwards |
| dialog-gates | blueprint-scan-state (dialog gates on a copy's own state) |
| zones | game-data-scan row 1 (only the blueprint side; the zone's scene actions need the scene walk) |
| timers-misc | blueprint-scan-state (time of day, romance cut-offs) |
| old-bugs | `docs/risks/old-bugs-triage.md` B1, B2, B5, B6, B7: buff durations, the toggle's buff, the area effect, Ekundayo's pet feature, the hat's enchantment (confirms the guids the new scenarios use) |

Upload trimmed output to the project files (guid, type, name and the fields asked), never into a commit (docs/bpdump.md
on 647, step 6).
