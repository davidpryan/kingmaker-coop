# Testing across the later chapters: plan (2026-12-07)

Question: how do we get automated, bot-driven coverage of the whole campaign (prologue to the last chapter, and the
DLCs) on two test copies over direct IP, when every scenario so far starts from the one early save? Written from four
research passes. Tags as in `docs/game/README.md`: **[run]** seen in the game, **[IL]** read in the game's code,
**[guess]**, **[web]** a source that could not be fully checked. Nothing below has run in the game.

## 1. What is known

- **No chapter or etude setter exists** in the bot or in any public mod we could reach (Bag of Tricks: teleport, money,
  kingdom stats, no chapter jump; ToyBox's Kingmaker page was not reachable) [web]. `Player.Chapter` is only read
  (`GameBridge.cs`, `story.chapter`). Setting it by hand would also upset the story fingerprint both copies compare.
- **What exists and is the right size to build on:** `backup-save`/`backup-load` (load path seen in the game, 2026-11-27),
  `goto-area` (`Game.LoadArea`, seen), `to-map`/`map-*`, `set-flag`/`get-flag` (unlockable flags, copy-local),
  `give-xp`, `level-up`, `recruit`, `give`, the `kingdom-*` shortcuts, `book-start` (runs a real chapter-switch book
  event, never run) and `spawn*`.
- **Flags alone will not move the story** [guess]: chapter progress comes from the game's own scripts, which an etude
  flag set by hand may or may not trigger. Each shortcut state must be checked against a real later save before a
  difference is called a co-op bug (the rule the kingdom scenarios already carry).
- **Community saves:** do not use them as fixtures. Nexus file rules require the author's permission to redistribute;
  some pages forbid re-upload outright; saves can be cheated, need DLC, or fail after a patch [web, summaries only].
  `local/` and `*.zks` are git-ignored, so a save the owner already has stays private, but nothing of it enters the
  repository. Steam Cloud would upload every test save unless the test copies have it off (#351): ask the owner.

## 2. Recommended way to reach each chapter

One mechanism, three sources of fixtures, best first:

1. **Fixture saves made by the owner's own playthrough on a test copy** (`H fixture-save <tag>` at the chapter's start
   or at any interesting point). A fixture is a save named `Coop fixture <tag>` in the test copy's save folder. This is
   the only route whose story state is the game's own. It costs the owner one play session per chapter, ideally
   interleaved with a normal playthrough: save a fixture when each chapter starts.
2. **Fixtures built by the mod from a fixture one chapter earlier** with the shortcuts above (give-xp, level-up, recruit,
   book-start for the chapter switch, kingdom-found/setup). Each carries a provenance line in its scenario header and is
   suspect until compared with a real one.
3. **The owner's existing saves**, copied into a test copy and renamed to the fixture name. Same file, different origin.

A scenario asks for a fixture with `# fixture: <tag> [chapter N]`. The bot loads it, waits, checks the chapter, and
the whole scenario is SKIPPED with a reason when the copy has no such save. So a coverage run on a machine with three
fixtures simply skips the rest, and the result line says which chapters were reached.

## 3. Coverage matrix (chapter by system)

Chapter names are not settled: the sources disagreed on the act/chapter split [web, unverified]. Read the rows as
"early", "middle", "late" until the owner's saves name them. `.` = nothing built, `S` = scenario exists on the early
save (never run in the game), `F` = needs a fixture, first one built this round (`ch2-kingdom-day`).

| System | Prologue / ch 1 (early save) | Ch 2 (kingdom founded) | Middle chapters | Last chapter | DLCs |
|---|---|---|---|---|---|
| Fights, spells, loot, dialog | S | F | F | F | F |
| Kingdom: events, advisors, days | S (bare, via shortcut) | **F first** | F (wars, crisis) | F | . |
| World map, travel, random encounters | S (`map-*`) | F | F | . | . |
| Camping and rest | S (`camp-*`) | F | F | . | . |
| Timed quests (`quest-deadline`) | S | F | F | . | . |
| Companion quests, romance flags | . | F | F | F | F (new companions) |
| Cutscenes and chapter switches | S (`interchapter`, `cutscene`) | F | F | F | . |
| Mythic path, mythic level-up | . | . | . | F | . |
| Dungeon DLC (generated floors) | . | . | . | . | F (random floors: likely needs host-authoritative generation check) |

Most sync-risky, from the research (all inferred from the design, none seen): random rolls in fights and encounters;
kingdom event rolls and day ticks; camp and rest timing; cutscenes that fire on one copy only; flags that differ
between copies after a one-sided script; mythic level-up choices; generated dungeon floors; DLC mismatch between copies.

## 4. Bot actions needed

Built this round: `fixture-save`, `fixture-load`, `fixture-chapter`, the `# fixture:` header (`src/Fixture.cs`,
`src/Game/GameBridge.BotFixture.cs`).
Next, in this order, each with a scenario and a fake-game test:

1. `fixture-list`: the fixtures a copy has and each one's chapter, written to the result file (the coverage line).
2. A run-summary coverage line: chapters and areas reached per run, zero-hit chapters named (coop-anything: coverage
   counters).
3. `etude-list` / `etude-state <name>` read-only, to learn how the game marks chapter progress before any setter.
4. Only then a setter (`set-etude`), checked against a real fixture pair (before and after the same story step).
5. Resumable scenarios (start at step N) so a long chapter scenario is retried from its failing step.

## 5. First scenarios to build

1. `ch2-kingdom-day` (built, on `ch2-kingdom`): a real founded kingdom, a day passes, the joined copy watches.
2. `ch2-map-travel` on the same fixture: world-map travel and a random encounter (needs `map-*` from game run B).
3. `ch2-camp-rest` on the same fixture: camping with a companion quest pending.
4. `mid-cutscene-chapter-switch` on the first fixture just before a chapter ends (`book-start` is only a shortcut;
   this is the real transition, both copies must agree on chapter and clock).
5. `late-mythic-levelup` on a late fixture: the mythic window, the part of the sync design nothing covers yet.

## 6. Techniques from coop-anything worth adopting (ranked)

From a read of six playbook pages (summaries, not verbatim; the repository could not be read through the API):
1. Coverage counters per chapter and area in the run summary: a zero is a visible gap.
2. Twins for in-game scenarios: run each once against a deliberately wrong world; a pass means the scenario checks
   nothing. Here: a fixture-less run must SKIP, never PASS (tested in `FixtureTest`).
3. A folder of pinned regression fixtures with expected outcomes and an open-bug marker.
4. Seeded random sequences of the existing shortcuts with a shrinker, after 1 to 3.
5. A hollow-pass guard for link-impaired runs.

## 7. Questions for the owner

- May each fixture be saved from a normal playthrough on a test copy (no real-install saves touched)? Is Steam Cloud off
  for the test copies?
- Which chapters do you have saves for, if any? One save per chapter start is enough to begin.
- Dungeon DLC and the other DLCs: do the test copies have them? A copy without the DLC loads a stand-in (see NOTES).
