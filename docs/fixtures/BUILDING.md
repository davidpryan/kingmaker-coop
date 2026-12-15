# Building later-chapter fixtures without playing (2026-12-07)

Why: the risk coverage list (`docs/risks/COVERAGE.md`) marks rows "not coverable" because no save exists from chapters
3 and 4, from past game day 1000, or from the late story places. Nobody has played that far, and community saves are
off the table (`docs/research/chapter-coverage.md`, section 1). This page is the other route: the test bot builds the
state from the early save, and writes it as a fixture (`Coop fixture <tag>`, the format the `# fixture:` header already
loads). Tags as in `docs/game/README.md`: **[IL]** read in the game's code, **[guess]**. **Nothing here has run in the
game**; the code compiles against the real 2.1.7b dlls (`tools/build-mcs.sh`, `coretypes: ok`) and its rules are tested
without the game (`tests/FixtureeditTest.cs`).

## Chapter numbers are codes (found 2026-12-08 in the area blueprints)

`SwitchChapter` carries **11** in Oleg's Trading Post and **71** on the First World capital square (before its `c7_before` dialog),
and the kingdom flags are named `KTC21`, `KTC22`, `KTC31`, `KTC41`, `KTC51` (chapter, part). So `Player.Chapter` is not 1..7: it is
chapter x 10 + part. All nine `SwitchChapter` actions of the game were read on 2026-12-08 (dialog dump): **12** `Cue_0038` (to
Restov after the prologue), **21** `VSKE_TrollTrouble`, **22** `Dialogue_BrevoyEnvoy_Safari`, **31** `Dialogue_EnvoyVarnholdIntro`,
**41** `ktc41_Dialogue_EnvoyStart`, **51** `Dialogue_Linzi_Rushlight` (War of the River Kings; Irovetti's palace is chapter 5),
**61** `ktc61-BloomInvasion-LinziAndAll` (the Cursed King), **71** `CapitalSquareFW` [data]. `fixture-set chapter 3` therefore sets **31** (the start
of chapter 3); a number from 11 to 99 is taken as the raw code (`chapter 22` for part two of chapter 2). A `# fixture: <tag>
chapter 3` header accepts any part of chapter 3. Because the game only raises the chapter (`Max`), a plain `3` would have done
nothing at all: the first version of these recipes had that bug.

## What a built fixture is, and is not

It is **state only**. The bot sets the numbers the game itself keeps (chapter, game clock, kingdom day, story flags,
quest objectives); no area script, cutscene, dialog or spawn runs. The game's own `SwitchChapter` action does no more
than `Chapter = Max(Chapter, n)` [IL, `SwitchChapter.RunAction`], so the chapter number is exact. Everything else a
real chapter change brings (the party's level and gear, the companions who joined, the areas unlocked, hexes revealed,
the map position, a kingdom that grew) is **absent** unless a recipe sets it. So:

- Good for: rows about **the clock and deadlines** (day 1000+, day-keyed warnings and game-over days), **the chapter
  number** in the story key, **kingdom day and queue behaviour** once a kingdom exists, **flag and objective sync**
  between copies (the host sets, the guest follows), and every row that only needs "a later save" to load and compare.
- Not good for: anything that needs the real place or the real fight (Ravaged Capital arrivals, Nyrissa, Irovetti).
  Those need the party standing in that area; use `goto-area` after finding the area's name with `fixture-find area`
  (below), and expect that the area's scripts may not start as in a real run. Mark such a scenario's result as
  "synthetic" in `PROGRESS.md`.
- Never proof that a co-op bug is real: **compare with a real save of the same point before calling a difference a bug**
  (the rule the kingdom scenarios already carry). `fixture-state` prints one line to compare.

## The actions (host copy; all in `src/Game/GameBridge.BotFixtureEdit.cs`, rules in `src/Fixtureedit.cs`)

Changing state needs `H backup-save <name>` first in the same run (the same guard as `kingdom-found`), so a run can go
back with `H backup-load <name>`.

| Line | What it does | Game members [IL] |
|---|---|---|
| `H fixture-set chapter <n>` | Chapter = Max(Chapter, n), as `SwitchChapter` | `Player.Chapter` (public int field) |
| `H fixture-set day <n>` | clock forward to the start of game day n (never back); handlers run as for time passing, so deadlines react. Wait a few seconds before saving | `Game.AdvanceGameTime(TimeSpan)`, `Player.GameTime` |
| `H fixture-set kingdom-day <n>` | kingdom day = n | `KingdomState.CurrentDay` (plain set) |
| `H fixture-set kingdom-age <n>` | kingdom day = n and start day = game day - n, so the game's relation holds and days go on running as the clock moves (the build recipes use it after `kingdom-found` on a jumped clock; `kingdom-day` alone froze the kingdom's days there) | `KingdomState.StartDay`, `CurrentDay` |
| `H fixture-set kingdom-sync-day` | kingdom day = game day - start day (the game's own relation, as the mod's repair uses it) | `KingdomState.StartDay` |
| `H fixture-set flag <name> [v]` / `unflag <name>` | a story flag, default value 1 | `UnlockableFlagsManager.Unlock/SetFlagValue/Lock` |
| `H fixture-set objective <name> give\|complete\|fail\|reset` | a quest objective | `QuestBook.GiveObjective/CompleteObjective/FailObjective/ResetObjective` |
| `H fixture-find flag\|objective\|quest\|area <part>` | which blueprint names hold the part (up to 25 shown) | `ResourcesLibrary.GetBlueprints<T>()` |
| `H fixture-state` | chapter, game day, kingdom day, flags set, quests by state: the line to compare with a real save | `QuestBook.Quests`, `Quest.State` |

A name may be a part when exactly one name holds it; an ambiguous part fails and lists the candidates, so a recipe never
sets the wrong flag silently. The blueprint names are not in the repository (they live in the game's assets), which is
why `fixture-find` exists: run it on a test copy, write the exact names into the recipe.

## The recipes (`tests/scenarios/build-*.txt`)

Each is a scenario that builds and saves; it tests nothing. Run one at a time, alone, on the host test copy:

| run.txt line | Fixture tag | Header to use | What it covers |
|---|---|---|---|
| `scenarios: build-ch3` | `ch3-synth` | `# fixture: ch3-synth chapter 3` | `ch3-kingdom-queue` (kingdom exists, chapter 3, day 330 [guess]) |
| `scenarios: build-ch4` | `ch4-synth` | `# fixture: ch4-synth chapter 4` | `throne-queue` as far as the chapter and kingdom go (day 560 [guess]) |
| `scenarios: build-late` | `late-synth` | `# fixture: late-synth chapter 6` | `late-deadline-warning` and other day 1000+ rows (day 1100) |

| `scenarios: build-ravaged-capital` | `ravaged-synth` | `# fixture: ravaged-synth chapter 6` | `random-ally-arrival`, #28 (capital square, attack flags) |
| `scenarios: build-nyrissa` | `nyrissa-synth` | `# fixture: nyrissa-synth chapter 7` | Nyrissa fight rows (the First World capital square, `CapitalSquareFW_Enter`: its own script spawns her) |
| `scenarios: build-irovetti` | `irovetti-synth` | `# fixture: irovetti-synth chapter 5` | Irovetti fight and revival rows (palace enter point) |

| `scenarios: build-ch2-curse` | `ch2-curse` | `# fixture: ch2-curse chapter 2` | `choice-curse-branch` (day 120, flag `KTC21-1_TrollTroubleStart`) |
| `scenarios: build-ch3-tomb-exit` | `ch3-tomb-exit` | `# fixture: ch3-tomb-exit chapter 3` | `choice-exit-event` (flag `KTC31_EnvoyVarnholdIntro`, objectives `03_FindMissingInhabitantsOfVarnahold`, `04_ExploreVordakaiLair`, at `VordakaiTombLevel1_Enter`) |
| `scenarios: build-ch3-renown` | `ch3-renown` | `# fixture: ch3-renown chapter 3` | `choice-faction` (kingdom day 476, 14 days before day 490) |
| `scenarios: build-ch4-rage-end` | `ch4-rage-end` | `# fixture: ch4-rage-end chapter 4` | `choice-alliance` (flag `KTC41_Coronation`; the party must still be walked to the person who asks, `H people`) |

The last seven use names read from the game's blueprint list (`blueprint-names.tsv`, 2026-12-08: 413 areas, 2,108 flags,
1,219 enter points; the list is not in the repository). The enter points and flags exist; which flags the real story sets
at that point, the chapter number and the day are **[guess]**. The Nyrissa recipe uses chapter 7: the area script of `CapitalSquareFW` switches to chapter code 71 on entry and spawns her. Irovetti is chapter 5 (changed 2026-12-08: the war with Pitax is the chapter that `Dialogue_Linzi_Rushlight` opens with code 51). The party stands at the enter point but the area's own scripts do not
run, so a fight that the area's script starts will not have started.

The tags end in `-synth` so a real fixture of the same point (`Coop fixture ch3`, made by playing or from the owner's
own save) never gets mixed up with a built one; `Fixture.Newest` matches the whole tag only.

## Making a recipe for a row that needs a flag, an objective or a place

1. Load the early save on a test copy with the bot on. `H backup-save probe`.
2. `H fixture-find flag <word>` (and `objective`, `quest`, `area`) with words from the walkthrough
   (`docs/risks/walkthrough-late.md`), until the exact names are clear.
3. Copy `tests/scenarios/build-late.txt` to `build-<name>.txt`; add `H fixture-set flag <exact name>` and
   `H fixture-set objective <exact name> give|complete` lines after the chapter and day lines; change the tag and the
   header comment (say what each line stands for, and mark guesses `[guess]`).
4. For a place: end the building lines with `H goto-area <part of the area name>` and `wait 45`, then save, so the fixture
   stands where the scenario needs the party.
5. Run it; read `fixture-state` and each answer. A line that answers `fail:` names why (no such name, several names, not a
   quiet moment); the save is only worth keeping when every line said `ok:`.

## Building on the PC queue, unattended (2026-12-15)

A `--kind scenarios` job never runs a `build-*` recipe (fullsuite keeps them out of normal runs; job 2026-12-15-build-fixtures
ran 0 scenarios that way, and such a job is now refused). Use a fixtures job:

```
python3 tools/pcqueue/pcqueue.py submit --id <id> --kind fixtures --scenarios build-ch4-rage,dungeon-stage,hour-of-rage-late
```

Names may be recipes (`build-<x>`), fixture tags (the recipe that saves the tag), or any other scenario, which runs after the
builds. fullsuite (`KC_BUILD`, `build_plan()`): each recipe runs alone on the first pair after its base fixture (its `# fixture:`
header, else ch1-olegs); a recipe whose base another recipe of the job saves runs after it, and a base that is missing is built
first. After a recipe passes, the save "Coop fixture <tag>" it wrote in a pair copy's save folder is audited on its own
(`tools/fixtures/audit.py`) and, when good, moved into `<KC_LOCAL>/fixtures/built` (an older save of that tag goes to
`fixtures/replaced/<run>/`; a bad one stays in `fixtures/incoming/<run>/` and nothing changes), where every copy's loader finds it
at its next chunk. Then `check-<tag>` of each built fixture runs, then the other names. ch1-olegs and prologue are not built
unattended (they need a hand-loaded save). Only test copies and `<KC_LOCAL>/fixtures` are touched.

## The fixture manifest (2026-12-10)

q886: every load of `ch1-olegs` (21 host loads) landed in the prologue throne room, because its recipe saved the PC's
early save as it was and that save is in `JamandisMansionThroneroom` at chapter 0; `varnhold-lot` held the main campaign.
Each wrong save failed every scenario on it in a different confusing way. Now `src/FixtureManifest.cs` states, for every
fixture tag, its chapter, area (whole blueprint name, or `*` when the recipe leaves the party where the source save
stands), campaign (`dlc`) and a few key facts (kingdom, flags, quests, party), its recipe and what it is for. It is checked:

- **after every `# fixture:` load** (bot step `H fixture-verify <tag>`, added by the header): a wrong fixture fails that
  one step with what it should be, what it holds and which recipe to rerun; the rest of the scenario is not run, and a
  later scenario's load of the same fixture in that run fails at once without loading. The full-suite runner adds the
  same step after each chunk's own fixture load, and every scenario of a chunk on a wrong fixture fails once, naming it.
- **before `H fixture-save <tag>`**: the save is refused ("not written") when the game is not the manifest's point.
- **on the save files** with no game: `python3 tools/fixtures/audit.py [<folder>]` (cloud default
  `/mnt/project-files/fixtures`; step 5 of `tools/cloud-check.sh`), and on the PC by `fullsuite.py` before any copy
  starts (`local/fixtures/built`; scenarios on a wrong fixture are left out and recorded as FAIL, so `--rerun-failed`
  runs them once it is rebuilt).
- **in the test suite** (`tests/FixtureManifestTest.cs`): every `# fixture:` header has an entry with the same chapter,
  every recipe that saves a fixture is its entry's recipe, and the recipe's last `fixture-check` agrees with the entry.

A new fixture needs an entry (the suite fails without one). Chapter 1 also takes 0 (the game writes 11 only when the
party walks into Oleg's), so the area is what tells a chapter-1 fixture from the prologue.

## Other routes, and why this one

- **Replay the game's own chapter-switch events**: `H book-start interchapter <pick|name> <backup>` (`docs/game/README.md`,
  Botscene) opens a real book event whose actions include `SwitchChapter` and `TimeSkip`. It is truer than `fixture-set
  chapter` but runs a whole event and has never run in the game; try it per chapter once the first run works, and
  compare `fixture-state` of both routes.
- **Offline save editor on the `.zks`**: not built. The save is a zip of JSON written with type names; without a real save
  in hand there is nothing to test an editor against, and the in-game route needs no knowledge of the save format and
  goes through the game's own saving. If a real save arrives, `fixture-state` against its numbers shows what is missing.
- **Community saves**: still off the table (rights, patch level, cheated states).

## First run: what to check

1. `scenarios: build-late` on the host test copy: every line `ok:`; `fixture-state` before and after shows chapter 1 to 6
   and day N to 1100.
2. Then `scenarios: ch2-kingdom-day` style header test: a scenario with `# fixture: late-synth chapter 6` loads it, both
   copies come in step, the quest clock (`quest-clock`) shows the late deadlines still ahead.
3. If `AdvanceGameTime` of 1000 days misbehaves (hangs, floods the log, fails many objectives at once), switch the recipe
   to smaller steps (`day 400`, `day 800`, `day 1100`, with `wait 10` between) and write down what failed in `NOTES.md`.

## Areas file findings (2026-12-08)

`build-ch4-rage-end` still does not stand at the alliance NPC: the areas file holds no dialogs, and no area script names the alliance flags. Read from area scripts: Vordakai's tomb names `03_FindMissingInhabitantsOfVarnahold` and `04_ExploreVordakaiLair`; the capital square's area names `CoronationInProgress`, `StoneCapital`, `ThroneRoom_LoveEventInProgress`; the Irovetti palace names `Objective_FinalFight`, `IrovettiRevivedOnce`, `OculusShattered`. Days stay guesses: no area script holds a day number.

## Early-chapter fixtures (recipes added 2026-12-08)

| run.txt line | Fixture tag | Used by | What it sets |
|---|---|---|---|
| `build-prologue` | `prologue` | `prologue-join` | nothing: saves the loaded game. Load the NEW GAME save first |
| `build-ch1-olegs` | `ch1-olegs` | `camp-cutscene-interrupt` | chapter 1, `goto-area OlegsTradingPost_Enter` (until 2026-12-10 it saved the early save as loaded, which on the PC is the prologue throne room) |
| `build-ch1-companions` | `ch1-companions` | `jaethal-quest-needs-party` | recruits Valerie, Amiri, Linzi, Harrim, Ekun |
| `build-ch1-road` | `ch1-road` | `ch1-thylacine-fork` | party on the world map with a road open |
| `build-ch1-stag-fort` | `ch1-stag-fort` | `ch1-fort-checks` | party at `StagLordFort_Enter` |
| `build-ch1-stag-lord` | `ch1-stag-lord` | `ch1-stag-lord-joiners` | party at `StagLordFort_DirectStagConfrontation` |
| `build-ch1-tuskgutter` | `ch1-tuskgutter` | `gate-area-needs-companion` | recruits Amiri, party stays OUTSIDE the lair (the early save's area; until 2026-12-10 it stood inside, so the scenario's `goto-area home` had no trip) |
| `build-ch2-kingdom` | `ch2-kingdom` | the nine ch2-kingdom scenarios | kingdom founded, chapter 2 (code 21), day 100 [guess] |
| `build-ch3-soul-jars` | `ch3-soul-jars` | `soul-jar-choice` (PR 680) | chapter 3, tomb objectives done, party at `VordakaiTombLevel2_Enter` |

**Built as positions, not as running events** (2026-12-08, with the bpdump-out2 dumps): `build-ch1-oleg-defence`, `build-ch1-end`,
`build-ch1-stag-lord-end`, `build-prologue-hall` and `build-prologue-end` put the party at the real enter point
(`OlegsTradingPost_Enter`, `StagLordFort_DirectStagConfrontation`, `JamandisMansion_Enter`, `JamandisMansionThroneroom_Enter`)
with the needed objectives set. The event itself (the defence wave, the choice dialog `StagLordAfterFight`, the prologue's end
conversation) is NOT started, because `fixture-save` refuses during a conversation, fight or cutscene; the scenario starts it.
The prologue areas are loaded from a later save, so their story flags are the later save's.

**`ch1-thornford`** (recipe `build-ch1-thornford`): the scene tour (2026-12-08) puts Akiros Ismort in the area ThornRiverCamp (spawner `Spawners/AkirosIsmort`, scene `ThornRiverCamp_Mechanics`), so the recipe goes there with `goto-area ThornRiverCamp_Enter` after clearing the flag `OldCyclopsTombVisited`. Not yet run in the game.

## Late chapters and DLC campaigns (recipes added 2026-12-08)

Two more bot actions (both in `src/Game/GameBridge.BotFixtureEdit.cs`; rules and tests in `src/Fixturecheck.cs`, `src/Fixtureedit.cs`):

| Line | What it does | Game members [IL] |
|---|---|---|
| `H fixture-preset <preset>` | a NEW GAME from one of the game's own start presets (535 `BlueprintAreaPreset`s, the developers' "start here" states; list them with `H fixture-find preset <part>`). Refused when the preset is a DLC campaign this copy does not have | `Game.NewGameUnit = null`, `Game.NewGamePreset`, `Game.LoadNewGame(preset, null)`; its `SetupState` sets the party, XP, flags, objectives, seen cues and answers, the kingdom (stats, regions, history, active events, day) and the map position; **not** the chapter or the clock |
| `H\|C fixture-check <what> <value> ...` | "ok:" when the loaded game is the point a fixture claims: `chapter N` (1..9 any part, 11..99 exact), `area PART`, `dlc none\|Varnhold\|Endless`, `kingdom yes\|no`, `kingdom-day N[+]`, `party N[+]`, `companion PART`, `quest NAME none\|started\|completed\|failed`, `objective NAME STATE`, `flag NAME N\|set\|unset`; "fail:" names each mismatch and what the copy has | `Player.Chapter`, `Game.CurrentlyLoadedArea`, `Player.StartPreset.DlcCampaign`, `KingdomState`, `Player.Party`, `QuestBook.Quests` / `GetObjectiveState`, `UnlockableFlagsManager` |

Objective names repeat across quests (`Objective_0001` is in many), so objectives are now named `Quest/Objective` when a bare
name is ambiguous; `fixture-find objective` lists them that way. Before this, an exact bare name that two quests share
silently picked the first one.

**Presets.** Most presets are small developer test starts (a party of pregenerated companions, a few flags), but two hold a
whole playthrough: `CapitalThroneRoom_SeasonOfBloom_Start_New_Preset` (kingdom day 315, end of chapter 2, 107 flags, 400 cues)
and `HouseAtTheEdgeOfTime_Enter_BackupPreset` (kingdom day 1517, 1.39 million party XP, hundreds of flags and objectives, 12
regions, 40 kingdom events). The DLC campaigns start only from presets (`DlcCampaign` Varnhold or Endless): their real starts
open character creation, which the bot does not drive, so the recipes take presets without it and the game uses its default
player character [IL]. The data is in the project's `areas.jsonl.gz` (dump of 2.1.7b); the dump cuts lists at 400 entries.

Every recipe ends with `H fixture-check ...` before `fixture-save`, and each has a `check-<tag>` scenario that loads the fixture
with its header on every copy and runs the same check on the host and on each joined copy, then compares chapter, day and quest
counts (`expect-same`). Run `build-<tag>` once on the host test copy, then `check-<tag>` with all copies joined.

| Scenarios | Header | Built from | Where | The point |
|---|---|---|---|---|
| `build-ch3-varnhold` / `check-ch3-varnhold` | `# fixture: ch3-varnhold chapter 3` | early save, chapter 3, day 500 | `VarnholdVarnhold_Enter` | chapter 3 (The Varnhold Vanishing) begun: the party in the emptied Varnhold |
| `build-ch4-battlefield` / `check-ch4-battlefield` | `# fixture: ch4-battlefield chapter 4` | early save, chapter 4, day 700 | `BrevoyBorderlandsOutdoor_Enter` | chapter 4 (Blood for Blood) begun: Hour of Rage, the party at the Brevoy borderlands battlefield |
| `build-ch4-armag-tomb` / `check-ch4-armag-tomb` | `# fixture: ch4-armag-tomb chapter 4` | early save, chapter 4, day 860 | `ArmagsTomb_Enter` | The Twice-Born Warlord: the party at the entrance of Armag's tomb |
| `build-ch4-heroes-fate` / `check-ch4-heroes-fate` | `# fixture: ch4-heroes-fate chapter 4` | early save, chapter 4, day 720 | `LostlarnKeep_Return_Enter` | Varnhold's Lot tie-in in the main game (Heroes' Fate): Maegar Varn asked for help, the party at Lostlarn Keep |
| `build-ch5-rushlight` / `check-ch5-rushlight` | `# fixture: ch5-rushlight chapter 5` | early save, chapter 5, day 1000 | `RushlightFestivalCamp_Enter` | chapter 5 (War of the River Kings) begun: the Rushlight Tournament camp |
| `build-ch5-pitax` / `check-ch5-pitax` | `# fixture: ch5-pitax chapter 5` | early save, chapter 5, day 1120 | `PitaxTown_Enter` | War of the River Kings: Irovetti opposed, the party in Pitax town before the palace |
| `build-ch6-cursed-king` / `check-ch6-cursed-king` | `# fixture: ch6-cursed-king chapter 6` | early save, chapter 6, day 1260 | `CapitalSquare_EntranceFromGlobalMap` | chapter 6 (The Cursed King) begun: the curse is on and the party must leave the capital |
| `build-ch6-dreamscape` / `check-ch6-dreamscape` | `# fixture: ch6-dreamscape chapter 6` | early save, chapter 6, day 1320 | `Dreamscape_Enter` | The Path of the Dreams: the collector helped, the party in the Dreamscape |
| `build-ch7-first-world` / `check-ch7-first-world` | `# fixture: ch7-first-world chapter 7` | early save, chapter 7, day 1500 | `CapitalSquareFW_Enter` | chapter 7 (Against All Odds): the portal crossed, the party on the First World capital square |
| `build-ch7-house` / `check-ch7-house` | `# fixture: ch7-house chapter 7` | preset `HouseAtTheEdgeOfTime_Enter_BackupPreset` | the preset's area | The Sound of a Thousand Screams: the House at the Edge of Time, from the game's own snapshot of a full playthrough |
| `build-epilogue` / `check-epilogue` | `# fixture: epilogue chapter 7` | preset `HouseAtTheEdgeOfTime_Enter_BackupPreset` | `CapitalSquare_LastScene` | the end: Nyrissa dealt with, the return to Golarion, the party on the capital square where the last scene plays |
| `build-varnhold-lot` / `check-varnhold-lot` | `# fixture: varnhold-lot` | preset `VarnholdDLC2_Enter_Preset` | the preset's area | the Varnhold's Lot campaign (DLC) at its start: Varnhold, Maegar Varn and Cephal in the party |
| `build-varnhold-lot-road` / `check-varnhold-lot-road` | `# fixture: varnhold-lot-road` | preset `Gunderson_RoadDunsward_Enter_Preset` | the preset's area | Varnhold's Lot: on the road to Dunsward (Gunderson), the campaign's first outdoor area |
| `build-varnhold-lostlarn` / `check-varnhold-lostlarn` | `# fixture: varnhold-lostlarn` | preset `LostlarnKeep_Level1_Enter_Preset` | the preset's area | Varnhold's Lot: the first level of Lostlarn Keep (traps that teleport, portals, panels; for dlc2-lostlarn-traps) |
| `build-wildcards-taldor` / `check-wildcards-taldor` | `# fixture: wildcards-taldor` | preset `TaldorTower_Enter_Preset` | the preset's area | Wildcards: the twins' quest area TaldorTower ("Sorrowflow"), level 5 pregen party, twins not in it (for twins-taldor-leave) |
| `build-dlc3-hub` / `check-dlc3-hub` | `# fixture: dlc3-hub chapter 2` | early save, chapter 2, day 100 | `DungeonStartHub_Enter` | Beneath the Stolen Lands in the main campaign: the dungeon's hub reached, floors 1-4 open |
| `build-dlc3-endless` / `check-dlc3-endless` | `# fixture: dlc3-endless` | preset `DungeonStartHub_Roguelike_Enter_Preset` | the preset's area | Beneath the Stolen Lands, the endless (rogue-like) mode at its start |
| `build-dungeon-stage` / `check-dungeon-stage` | `# fixture: dungeon-stage` | preset `DungeonStartHub_Roguelike_Enter_Preset`, then the game's go-deeper action | stage 1 (area picked by the seed) | Beneath the Stolen Lands, the endless mode: the party in its first dungeon stage (for dungeon-deeper, dungeon-pack-loot, dungeon-shrine) |
| `build-ch3-capital` / `check-ch3-capital` | `# fixture: ch3-capital chapter 3` | early save, chapter 3, day 500 | `CapitalSquare_EntranceFromGlobalMap` | the stone capital: the party on the capital square of a grown barony (for dlc-scene-capital) |
| `build-ch2-goblin-shrines` / `check-ch2-goblin-shrines` | `# fixture: ch2-goblin-shrines chapter 2` | early save, chapter 2, day 150 | `GoblinShrines_Enter` | the goblin quest line: the party at the Goblin Shrines (Lamashtu's shrines), Nok-Nok not yet in the party (for dynscene-companion) |

Names in all seventeen were checked against the blueprint list (every flag, objective, quest, enter point and preset exists; each
enter point's area is the one the check names). Which flags and objectives the real story has at each point, and the days, are
**[guess]** from the chapter-start dialogs, the presets and the wiki (`docs/risks/fifth-pass/quests.tsv` in PR 707); each recipe
header gives its source. None of it has run in the game. The DLC fixtures need the DLC on every copy (the Steam edition the
owner plays includes them).


### Day jumps come before the kingdom (2026-12-08)

Every `build-*` recipe that moves the clock now does `fixture-set day N` BEFORE `kingdom-found` and sets the kingdom's day outright with `fixture-set kingdom-day N`. With a kingdom, the game runs each elapsed day through its daily update (and on the joined copy as well), and a bare kingdom falls (`KingdomIsDestroyed`) before the build can save; a hold on unrest or the Eternal Kingdom setting on the host did not cover the joined copy. [PC runs; not yet rerun with this order]
