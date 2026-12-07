# Irreversible story choices: scenarios and the bot's report (2026-12-07)

Covers risk items `walkthrough-early.md` 17 (Ancient Curse branches) and `walkthrough-middle.md` 34 to 37 (Hour of Rage
alliance, the event keyed to leaving a dungeon and the DLC flags, alignment-keyed faction quests, companions removed by a
refused event). One rule underneath all five: after a one-way choice the **story flags, quests, etudes, kingdom events and
roster** must match on both copies. None of those but flags and quests is named by a digest key, and the alignment that gates
several answers is in none (item 10).

## The report: `choice-print [part|part]`

Bot action, this copy only, report only (`src/Game/GameBridge.Botchoice.cs`, rule in `src/Storychoice.cs`, tests in
`tests/StorychoiceTest.cs`). It answers one line:

`ok: choice flags 3:1a2b3c4d quests 12:... etudes n/a events 0:- roster 5:...`

Each section is `count:hash` of its sorted `name=value` entries, filtered by name parts (case ignored; no part: all). A script
compares one section with `expect-same flags` (or `quests`, `etudes`, `events`, `roster`, `align`). The entries themselves go to the log
as `Co-op: test bot: choice-print flags 3: a=1;b=2;c=1`, so a mismatch is a diff of the host's and the client's log. A section the
copy could not read is `n/a` and the log says why.

| Section | Read from | Sure? |
|---|---|---|
| flags | `Player.UnlockableFlags.UnlockedFlags` | same call as `Flagsig`, `Influencecheck` |
| quests | `Player.QuestBook.Quests` and objectives, `q:`/`o:` prefix | same call as `Flagsig` |
| events | `KingdomState.ActiveEvents`, `FinishedEvents` | calls `Kingdom`, `BotKingdom` make |
| roster | `PartyCharacters`, `RemoteCompanions`, `ExCompanions` | calls `BotParty` makes |
| align | reflection: `Descriptor.Alignment` of the main character (always in the report) | **guess**; `n/a` plus a log note when wrong |
| etudes | reflection: a member of `Player`/`Game` whose type name holds "Etude" | **guess**; `n/a` plus a log note when wrong |

Not built against the game's dlls (no Mac in the cloud). The first Mac build may need a fix of a name; the etudes read is the one
most likely to need a real member name once the first run's log note shows where the game keeps them.

Alignment is the section `align` (by reflection, `n/a` when the property is not called Alignment). The dialogue thread's `align-print` (PR 616) reads the same thing; both can stay.

## Scenarios (all need a fixture save made by hand; none is part of `all`)

| Scenario | Item | Fixture tag | What it does |
|---|---|---|---|
| `choice-curse-branch` | 17 | `ch2-curse` | 14 days of the Ancient Curse calendar and the open events; sections and alignment compared at the start and end |
| `choice-alliance` | 34 | `ch4-rage-end` | host answers the alliance question, player 2 clicks another answer (a wrong click); flags, quests, events, alignment agree |
| `choice-exit-event` | 35 | `ch3-tomb-exit` | leave the tomb with the host's own exit; DLC flags and the dated events agree. The guest-without-DLC half is a second run on a copy without the DLC |
| `choice-faction` | 36 | `ch3-renown` | two weeks across Day 490; alignment, quest begun and kingdom events agree. Another alignment needs another fixture |
| `choice-unrecruit` | 37 | none (any save with a companion and a kingdom) | player 2's companion is unrecruited by the game's own action, 8 kingdom days pass, re-recruited; roster agrees at each step |

`tests/StorychoiceTest.cs` also checks the shape of every `choice-*.txt` file: a header that says what it needs and what passing
means, a backup and a load back, a client report for every host report.

## What this does not cover

- The choices themselves are one click each in the game's own windows; the scenarios drive what the bot can (`talk`, `answer`,
  `kingdom-day`, `dismiss`, `recruit`, `map-go`) and otherwise rely on the fixture standing just before the choice. The names of the
  people and the exit are placeholders until a first game run.
- A guest who lacks a DLC (item 35) cannot be made by the bot; the scenario file says what to compare by eye.
- Whether a flag or quest the two copies disagree on is the game's own randomness or a co-op bug is for the issue to say; the report only
  finds the difference.
