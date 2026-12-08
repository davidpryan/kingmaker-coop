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
chapter x 10 + part [data: two switches read, the pattern is a guess]. `fixture-set chapter 3` therefore sets **31** (the start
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
| `scenarios: build-irovetti` | `irovetti-synth` | `# fixture: irovetti-synth chapter 6` | Irovetti fight and revival rows (palace enter point) |

| `scenarios: build-ch2-curse` | `ch2-curse` | `# fixture: ch2-curse chapter 2` | `choice-curse-branch` (day 120, flag `KTC21-1_TrollTroubleStart`) |
| `scenarios: build-ch3-tomb-exit` | `ch3-tomb-exit` | `# fixture: ch3-tomb-exit chapter 3` | `choice-exit-event` (flag `KTC31_EnvoyVarnholdIntro`, objectives `03_FindMissingInhabitantsOfVarnahold`, `04_ExploreVordakaiLair`, at `VordakaiTombLevel1_Enter`) |
| `scenarios: build-ch3-renown` | `ch3-renown` | `# fixture: ch3-renown chapter 3` | `choice-faction` (kingdom day 476, 14 days before day 490) |
| `scenarios: build-ch4-rage-end` | `ch4-rage-end` | `# fixture: ch4-rage-end chapter 4` | `choice-alliance` (flag `KTC41_Coronation`; the party must still be walked to the person who asks, `H people`) |

The last seven use names read from the game's blueprint list (`blueprint-names.tsv`, 2026-12-08: 413 areas, 2,108 flags,
1,219 enter points; the list is not in the repository). The enter points and flags exist; which flags the real story sets
at that point, the chapter number and the day are **[guess]**. The Nyrissa recipe uses chapter 7: the area script of `CapitalSquareFW` switches to chapter code 71 on entry and spawns her. Irovetti stays at 6 [guess]. The party stands at the enter point but the area's own scripts do not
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
| `build-ch1-olegs` | `ch1-olegs` | `camp-cutscene-interrupt` | nothing: saves the early save (Oleg's) as loaded |
| `build-ch1-companions` | `ch1-companions` | `jaethal-quest-needs-party` | recruits Valerie, Amiri, Linzi, Harrim, Ekun |
| `build-ch1-road` | `ch1-road` | `ch1-thylacine-fork` | party on the world map with a road open |
| `build-ch1-stag-fort` | `ch1-stag-fort` | `ch1-fort-checks` | party at `StagLordFort_Enter` |
| `build-ch1-stag-lord` | `ch1-stag-lord` | `ch1-stag-lord-joiners` | party at `StagLordFort_DirectStagConfrontation` |
| `build-ch1-tuskgutter` | `ch1-tuskgutter` | `gate-area-needs-companion` | recruits Amiri, party at `TuskguttersLair_Enter` |
| `build-ch2-kingdom` | `ch2-kingdom` | the nine ch2-kingdom scenarios | kingdom founded, chapter 2 (code 21), day 100 [guess] |
| `build-ch3-soul-jars` | `ch3-soul-jars` | `soul-jar-choice` (PR 680) | chapter 3, tomb objectives done, party at `VordakaiTombLevel2_Enter` |

**Built as positions, not as running events** (2026-12-08, with the bpdump-out2 dumps): `build-ch1-oleg-defence`, `build-ch1-end`,
`build-ch1-stag-lord-end`, `build-prologue-hall` and `build-prologue-end` put the party at the real enter point
(`OlegsTradingPost_Enter`, `StagLordFort_DirectStagConfrontation`, `JamandisMansion_Enter`, `JamandisMansionThroneroom_Enter`)
with the needed objectives set. The event itself (the defence wave, the choice dialog `StagLordAfterFight`, the prologue's end
conversation) is NOT started, because `fixture-save` refuses during a conversation, fight or cutscene; the scenario starts it.
The prologue areas are loaded from a later save, so their story flags are the later save's.

**Still not built:** `ch1-thornford`. The Akiros conversation (`Dialogue_Akiros`, cutscene `AkirosScene`) is referenced by no area
or dump file, so the area it runs in is unknown (the encounter lives in a scene). Needs the scene data or one real save.
