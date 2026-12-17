# scenariolint: a dry run of scenarios, no game, no Claude (CI)

```
python3 -I tools/scenariolint/lint.py                 all of tests/scenarios (<1 s)
python3 -I tools/scenariolint/lint.py --changed       scenarios changed since origin/main
python3 -I tools/scenariolint/lint.py --selftest      one case per rule
```
Walks each scenario's steps in order through a small model and reports steps that can never happen. Rules (each from a
PC-run mistake): `dialog-order` (answer / dlgspeaker / dialog-state open with no talk, dialog-open, start-dialog or
play-cutscene before it), `dialog-left-open` (a conversation opened and never closed by `always H end-dialog`),
`camp-order` (`camp-note expect attacked` with no running camp: it waits its whole window), `var-unpicked` (a `{name}` no
`pick` filled: the runner leaves the line out silently), `expect-same-side` (no H or no C answer to compare), `buy-no-gold` (a `buy` with no `H reward gold` before it: fixtures
may hold no gold, run 906b spawn-vendor), `won-not-gameover` (`mode-check GameOver` after `gameover-run Won`: Won sends every copy to the main
menu, run 906b epilogue-end), `death-undone` (`down ... last-ok` without `final`: out of combat the game stands the member up
again, run 906b party-wipe), `kingdom-visit-loads` (`kingdom-loads at-most N` over more than N kingdom visits that change the
kingdom: each return may load the host's save once when an event started or ended; mark again between visits; run
qda2e6b4d1004 jaethal-news-day; a visit followed by the host's game over sends no save and is not counted; a change outside the kingdom screens, a run of days or an event started, counts once too: kingdomhold holds nothing there, PC job 2026-12-16-r16-rerun dlc-event-guest), `mid-state-running` (`expect-same n|fpi|fp` over mid-state looks taken in a running fight, after an
`unpause` or an attack order with no `H pause` since: a death between the host's look and a joined copy's differs by timing alone;
run qda2e6b4d1001 ch5-bard-defection-4), `fixture-set-unsynced` (`expect-same` after `H fixture-set` with no `expect-instep`
between: the edit is the host's alone until a state check brings it over; nightly 2026-12-14 ch6-house-mirrors), `answer-suggestion`
(`H answer` after `dialog-open` while `H pick <x> 0...` + `H assign {x} C..` gave the main character, the conversation's initiator, to
a joined player, with no `H dlgspeaker hand host` between: that player picks the answers and the host's only suggest; rerun 2026-12-14).
`save-in-kingdom` (PC rerun 2026-12-14 kingdom-finish: `H backup-save|fixture-save|own-save` after `H kingdom-enter` with no `kingdom-leave` or load between: mode Kingdom is no quiet moment for the mod, the save is refused).
`pool-trigger-unemptied` (PC job 2026-12-16-rerun-round9 hour-of-rage-late: a story check, `cutscene-last ... need` or `expect-min =`, after `H kill-pool <pool>` with no `pool-state <pool> expect 0` between: a trigger on the pool reaching 0 needs it empty, and hidden members stay in it; `kill-pool ... with-hidden` kills them too).
`scene-object-unguarded` (2026-12-14: `trap-*`, `talk`, `kill-enemy`, `buy`... with no `H need`, `# needs:`, spawn or goto-area before it). `option-not-restored` now also covers `feature safe|off`, `protect`, `kingdom-enter`, `sell-put`, `ability-add`, `stealth-set`, `crowd-waves`, `mirror-give` (the list of tests/BotTest.cs "#323 sweep", plus feature). Rules in prose: `docs/scenario-rules.md`.
`pick-random-area` (PC fixture job 2026-12-15 dungeon-shrine: an object `C pick {m} <name>` with no distance on a fixture whose manifest area is `*`, a seeded dungeon stage: the object need not be within the default 40 m; `pick <member> <name> [metres] [or-none]` takes up to 400). Triage label `no-object-near` (setup).
`trap-fixture-unreached` (PC job 2026-12-16-rerun-round9 prologue-hallway-trap: `need trap`, `trap-fire` or `trap-show` on a `# fixture:` save with no `H find-traps go [metres]` before it: the fixture's party need not stand within 40 m of a trap; `find-traps go` also counts as the trap guard of `scene-object-unguarded`).
`pick-owned-taken` (PC job 2026-12-16-rerun-round11 load-combat-save: `H pick <x> <alternatives> owned H` with no `any` alternative, where each alternative was handed to a joined player by an earlier `H pick` + `H assign {v} C..` and not given back; a load keeps the owners, so the pick skips and the rest passes hollow).
Main at 2026-12-10: 0 findings in 513 scenarios. `known.txt` lists unfixed findings; a stale entry is an error.
Add a rule + a selftest case whenever a run shows a new kind of scenario mistake (CONTEXT.md, "Every mistake becomes a check").
Other static checks: preflight (words, sides; `--static`: log lines, fixtures), `fullsuite.py --budget` (time), datacheck (game data).
`instep-in-dialog` (PC rerun 2026-12-14 ch1-thornford-akiros: `expect-instep` right after an `expect-same cue` with no answer, close, book step or load between: the scenario takes the conversation as open, and the host sends no state check until it ends).

`kill-pool-unguarded` (PC fixture job 2026-12-15 hour-of-rage-late: `H kill-pool` with none of its pools filled by `pool-summon` or checked by `pool-state` + `expect-min members 1 H` before it: an empty pool answers skip and the rest of the scenario is skipped, a hollow pass).

## Fixture rules (read `src/FixtureManifest.cs`, PR 919; skipped when the file is absent)
`fixture-unknown` (a `# fixture:` tag the manifest does not list) and `fixture-no-kingdom` (kingdom verbs on a fixture whose
manifest says `kingdom no`, with no step that founds one first). The manifest is the same list `tools/fixtures/audit.py`
checks the real saves against, so scenario, manifest and save are three agreeing views. More rules from the manifest's
`more` facts (party size, flags, companions) go here when a run shows one.

`arrival-fight` (PC fixture job 2026-12-15 build-prologue-hall: a save after `goto-area` into a place where the game starts a fight on arrival, `JamandisMansion_Enter`, with no `H clear-enemies` / `H cleanup fight` between: the game refuses every save in combat). Triage label `save-in-combat` (setup) for the same failure.
`preset-opening` (PC fixtures job 2026-12-17-fixtures-r18 build-prologue-start: a `fixture-save` after `fixture-preset <...StartGame...>` with no `answer <pick> until-quiet` between; the new game's opening cutscene, StartGame_cutscene, locks the controls and opens Dialogue_FirstDialog_startPrologue, Dialogue_JamandisDialog_Start and Dialogue_LinziDialog_Start one after another, so `fixture-dialog-close` ends one and the next opens). Triage label `save-in-cutscene` (setup) for the same failure.
`own-save-in-combat` (PC job 2026-12-16-rerun-round9 load-combat-save: `own-save <name> in-combat` can only skip, the game never saves in a fight; save just before it and start the fight after the load).
`save-after-enemy-spawn` (PC job 2026-12-16-rerun-round10b load-combat-save: an `own-save` after an enemy spawn with no `cleanup` between; the spawned enemy starts the fight at once and the save is refused; spawn it `neutral`, save, then `mid-side enemy`).
`seek-after-seek` (PC job 2026-12-16-hollow68 auto-check-memory: a second `answer seek <kind>` with only waits since the first; the first took the answer and its check ran, so the second finds none and skips the rest; walk a Continue line with `retry N H answer seek ...`).
`talker-synthetic-fixture` (PC job 2026-12-16-hollow68 choice-alliance, alliance-projects, ch2-taxes-alignment, jaethal-quest-needs-party: `need talker` / `talk` on a fixture whose manifest area is `*`, a synthetic fixture that leaves the party where its base save stood, with no travel first; nobody with the conversation stands there; open it by name with `dialog-open`).
`book-through-plain` (PC job 2026-12-16 dlc2-bulette-flag: `H book-through` answers "fail: still open" until the book closes; it needs `retry`).
`gameover-try-after-end` (PC job 2026-12-16-hollow-rerun ch5-war-clock: the last `C* gameover-try` came after the host's
`kingdom-event start C51-PitaxWonAndDestroyedYourKingdom` and skipped by design, "the host's game is over, so a game-over action is not
refused here"): a joined `gameover-try` after a host `gameover-run`, `party-wipe` or `kingdom-event start <name with Destroy, GameOver or
Defeat>` with no load between; check `retry 60 C* expect-host-activity gameover` instead.
`kingdom-doom` (PC job 2026-12-16-r15-rerun dlc-event-guest: 205 kingdom days from ch2-kingdom's day 100 passed day 278, where the
kingdom timeline's TrollDestroyedYourKingdom ends the game whatever the stats): `kingdom-days` that pass a timeline day whose event
ends the game in the fixture's chapter (`KINGDOM_DOOM`), counting from the fixture recipe's last `fixture-set kingdom-age|kingdom-day`.
`object-unfixtured` (PC jobs 2026-12-16 hollow68 and hollow-rerun: walkup-lever, key-chest and perception-trigger picked a door, a
key-locked chest and a hidden object in the default save's area, Jamandi's throne room, which has none, and passed hollow on every run):
`walkup pick`, `keychest pick` or `spot-hidden` in a scenario with no `# fixture:` line and no `goto-area <enter point>` before it.
`layout-unfilled` / `rename-outside-screen` (PC job 2026-12-16-hollow68: layout-keep swapped two empty action bar slots, kingdom-view
renamed a settlement outside the kingdom screen; both skipped): a `layout-swap` with no `layout-fill` on that side before it, and a
`C kingdom-try rename` with no `C kingdom-enter view` before it.
`home-without-trip` (PC job 2026-12-16-hollow68 companion-required; edge-split and rejoin-in-dungeon had the same fault: `goto-area list` only lists enter points, so with no real travel before it `goto-area home` skips, or passes only on a trip an earlier scenario of the chunk made, and every compare between compared the area the party never left).
`zone-walk-paused` / `zone-walk-fight` (PC job 2026-12-16-r15-rerun: zone-edge's walk back never moved, the game paused here;
zone-fight's member walked into the picked zone in the fight before the bot's walk): a `zone-walk <m> back` with no `H unpause`
since the walk in, and a walk in after `H spawn enemy` with no `hold <m>` before it.
`walk-paused` (same job, loot-trigger-p2 and key-chest: `H cleanup fight` pauses again a game the fight's auto-pause stopped):
`loottrig-open`, `zone-walk`, `keychest open` or `walkup go` after `H pause` / `H cleanup fight` with no `H unpause` between.
