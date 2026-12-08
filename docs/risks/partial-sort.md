# Partial rows of COVERAGE.md sorted by what is missing

Made 2026-12-08 from `docs/risks/COVERAGE.md` on main (101 Partial rows) and the PC game-run results in
`local/autotest*/result-*.txt` (45 scenarios have run in the game on the PC so far, almost all for other work).
The sort is mechanical (keywords in the Note column), a first pass: a row in B may only need a run, and a row in A
may hide a gap in its note. **No Partial row can be promoted yet: no scenario named by a Partial row has closed its gap**
in a PC run (cutscene-steps, motion, respec, save-load-cross and zone-edge passed but their rows still list gaps;
romance-counter-sync skipped for lack of a started counter; pool-wave failed 2). A row is promoted to Covered when every
scenario its note needs has passed in the game (not skipped) and its gap text is closed.

| Class | Rows |
|---|---:|
| A. Only a game run is missing | 20 |
| B. A scenario detail or bot action is missing | 72 |
| C. Needs a fixture save, a human choice, or is unknown | 7 |
| D. Needs a hook or switch | 2 |

## A. Only a game run is missing (20)

| COVERAGE.md line | Item | Scenarios named (PC run status) |
|---:|---|---|
| 106 | S: 4 ch2-event-expiry (item 4) | kingdom-auto |
| 126 | A: item 4 addendum, advisor visibility, mercenary advisors, stuck even | kingdom-auto, kingdom-projects, kingdom-roll |
| 131 | A: item 14 addendum, kingdom destroyed at area change, Troll Raids | kingdom-gameover |
| 138 | 1 Kingdom countdown cascade after curse quest [ch3] | ch2-kingdom-day, ch2-kingdom-events, kingdom, kingdom-chain, kingdom-gameover, kingdom-roll, kingdom-weeks, quest-deadline |
| 153 | 16 Trigger zones, provoked spawns, ambush rooms | facing, healthtrig, pool-wave(FAIL), spawn-onesided, zone-edge(ok) |
| 256 | 2 Advisors quit, die or are recruited | kingdom-advisor-quit, repair-roster |
| 274 | G Game-over calendar (fixed days, one-way) | chapter-strand, deadline-ladder, quest-deadline, switches |
| 295 | Scan 4 script units and summon pools | pool-wave(FAIL), script-lists, spawn-onesided |
| 326 | PR 613 wiki H quests, skill checks, chapter order | chapter-strand |
| 327 | PR 613 wiki I companion-gated rows | advisor-row |
| 329 | PR 613 wiki K weekly and monthly kingdom randomness | ch2-kingdom-day, kingdom-day, kingdom-weeks |
| 333 | Addendum early item 4 (kingdom events, advisor rolls visible) | ch2-kingdom-events, kingdom, kingdom-auto |
| 340 | Addendum middle item 1 (countdown to throne room) | deadline-ladder |
| 345 | Addendum middle item 9 (Coronation event) | kingdom-coronation |
| 352 | Addendum late item 7 (kingdom clock: curse timer 15 days) | deadline-ladder |
| 357 | Addendum late item 11 (skill-check chains, Rushlight) | dialog-check-chain |
| 360 | Addendum wiki item 4 (per-quest deadline warnings) | deadline-ladder, quest-deadline |
| 361 | Addendum wiki C (artisan delivers at kingdom day timer) | (none on main) |
| 362 | Addendum wiki 8/F (romance counter names) | (none on main) |
| 364 | Addendum wiki F (companion leaving) | story-guest-leaves |

## B. A scenario detail or bot action is missing (72)

| COVERAGE.md line | Item | Scenarios named (PC run status) |
|---:|---|---|
| 83 | 2. Skill checks in conversations and scripts | dialog-check-chain, dialog-check-decide, dialog-check-twice, influence-check, script-lists, script-roll |
| 96 | 15. Vendors, loot, mercenaries | loot-chest, loot-differs, mercenary-ask, sell-table, stash-put, vendor, vendor-price |
| 97 | 16. Known 1.0.x-era bugs (changelog) | reload-state, respec(ok) |
| 100 | 19. Save and load state that differs per copy | buffparams, item-enchant, reload-state, save-load-cross(ok) |
| 120 | S: 17 ch2-aac-day-offset (item 17) | choice-curse-branch, kingdom |
| 125 | A: item 3 addendum, clock day-tick rules | deadline-ladder |
| 127 | A: item 5 addendum, rest bugs | deadline-rest, rest-encounter, rest-fatigue |
| 129 | A: item 10 addendum, DLC items and portraits | dlc-import, dlc-missing-guest, dlcitems |
| 132 | A: changelog facts bearing on 2.1.7b | reload-state, respec(ok), turns |
| 140 | 3 Temporary companion joins, interrupts, leaves | forced-party-two, party-change, party-wipe, story-guest-leaves |
| 147 | 10 Alignment decides answers and is not compared | choice-curse-branch, dialog-story-state |
| 152 | 15 Automatic and chained skill checks | dialog-check, dialog-check-chain, dialog-check-twice, field-trap-hunt, traps |
| 160 | 23 Gated gear and special encounters | switches, wearer |
| 175 | Addendum 1 Countdown ladders (Varnhold days 510 to 690; Hour of Rage 8 | deadline-ladder, kingdom-gameover, quest-deadline |
| 178 | Addendum 7 Raven: point of no return door (The Lost Relic) | random-ally-arrival |
| 179 | Addendum 8 Book events: Trial of Strength, Trial by Pain, Abandoned Ke | book-event |
| 180 | Addendum 9 Coronation prerequisites and crown stats | kingdom-coronation |
| 181 | Addendum 12 Vordakai remains, soul jars, project gates | choice-curse-branch, kingdom-projects |
| 183 | Addendum 18 and 32 Party-gated quests (Lost Brother, Unbreakable Metal | dialog-gated-answer |
| 184 | Addendum 25 Cutscene counts as real time for buffs | buffends, cutscene, cutscene-steps(ok) |
| 198 | zone-trigger (item 16) | zone-edge(ok) |
| 207 | align-shift (item 10) | dialog-story-state |
| 209 | check-chain (item 15) | dialog-check-chain |
| 210 | auto-check-memory (item 15) | dialog-check-twice |
| 217 | alliance-projects (item 34) | choice-alliance, kingdom-projects |
| 248 | Addendum item 11 Rushlight skill-check chains | dialog-check, dialog-check-chain, dialog-check-decide, dialog-check-twice |
| 257 | 3 Camping: rations, hunting, cooking, watch, ambush | camp-ambush, camp-ask, camp-jobs, camp-meal, camp-rations, camp-watch, rest-encounter |
| 258 | 4 Quest deadlines, time-limited objectives | deadline-rest, quest-deadline |
| 260 | 6 Encumbrance, items, crafting | encumbrance, item-enchant, itemstate, sell-table, stash-put |
| 261 | 7 Companion death, resurrection, lost list | deaths-door, party-wipe, repair-party, repair-roster, savedie |
| 262 | 8 Romance, influence, companion quests | dialog-gated-answer, influence-check, romance-counter-sync(skips) |
| 266 | 12 Kingdom economy (build points, buildings, income) | kingdom, kingdom-artisan, kingdom-projects |
| 267 | 13 Random world-map encounters, travel, bugs list | map-encounter, map-hop, map-travel |
| 268 | A Story events scheduled by kingdom day, throne room | kingdom-coronation, kingdom-screen |
| 270 | C Artisans: random item factory on a day timer | kingdom-artisan |
| 273 | F Third pass: romance, animal companions, polymorph, fatigue, respec,  | dlc-missing-guest, kingdom-projects, pet-owner, polymorph, respec(ok), rest-fatigue, romance-counter-sync(skips) |
| 275 | H Quests with skill checks, timers, chapter order | chapter-strand, dialog-check-chain, dialog-check-decide, dialog-check-twice |
| 276 | I Companion-gated rows (party composition picks outcome) | advisor-row, dialog-gated-answer, dlc-missing-guest |
| 278 | K Weekly and monthly randomness on the kingdom tick | kingdom-weeks, rng-gens |
| 279 | L Claimed-region state decides buffs and encounters | kingdom-view, kingdom-weeks |
| 281 | Addendum to 1/A: event result fixed at finish, penalties | kingdom-auto, kingdom-roll |
| 283 | Addendum to C: artisan timers, tiers, rank-up gifts | (none on main) |
| 284 | Addendum to 8/F: romance counter cutoffs, Tuskdale square trigger | romance-counter-sync(skips), zone-edge(ok) |
| 296 | Scan 5 state on non-party units | (none on main) |
| 297 | Scan 6 buff and item triggers skipped on joined copy | healthtrig |
| 298 | Scan 7 the kingdom | ch2-kingdom-day, ch2-kingdom-events, kingdom, kingdom-auto, kingdom-day, kingdom-weeks |
| 299 | Scan 8 random picks in scripts and effects | (none on main) |
| 302 | Scan 11 items and inventory events | (none on main) |
| 303 | Scan 12 rest, time and camp from scripts | camp-meal, ch2-camp-rest, rest-fatigue, time-weather-leg |
| 304 | Scan 13 forced UI on joined copy | (none on main) |
| 305 | Scan 14 dungeon DLC | (none on main) |
| 312 | Gap: code paths outside content types | (none on main) |
| 313 | PR 613 E17 Ancient Curse calendar, branch choices | ch2-kingdom-day, ch2-kingdom-events |
| 315 | PR 613 E19 save state differs per copy | buffparams, diskroom, skipautosave |
| 325 | PR 613 wiki G game-over calendar | deadline-ladder |
| 328 | PR 613 wiki J irreversible choices | (none on main) |
| 330 | PR 613 wiki L claimed region state | map-encounter |
| 338 | Addendum early item 14 (kingdom destroyed during transition crash) | (none on main) |
| 346 | Addendum middle item 12 (irreversible choices, Vordakai remains) | (none on main) |
| 348 | Addendum middle items 18 and 32 (party-gated quests) | advisor-row |
| 349 | Addendum middle item 25 (timed buffs, Vordakai cutscene) | cutscene, cutscene-steps(ok) |
| 359 | Addendum wiki A (events fixed when finished) | kingdom, kingdom-weeks |
| 372 | R2 RandomAction inside area-effect rounds (Wild Gaze) | (none on main) |
| 373 | R3 Random-encounter area scripts roll composition | map-encounter |
| 376 | R6 Random area-effect picks (gazes, storm calls) | (none on main) |
| 378 | R8 Loot rolled on the joined copy | loot-chest, loot-differs |
| 380 | R10 Non-party movement rolls (roaming units) | motion(ok) |
| 381 | R11 Kingdom rolls (SkipRoll, event margins, stat checks) | kingdom-projects, kingdom-roll |
| 392 | S6 Rest and camp scripted per area (OverrideCampingAction) | camp-ambush, camp-jobs, camp-meal |
| 393 | S7 Area effects: per-round and enter/exit actions, permanent buffs | area-follow |
| 396 | S10 Kingdom-day conditions in area triggers | (none on main) |
| 397 | S11 Group size and companion checks (CompanionInParty) | (none on main) |

## C. Needs a fixture save, a human choice, or is unknown (7)

| COVERAGE.md line | Item | Scenarios named (PC run status) |
|---:|---|---|
| 143 | 6 Companions turn hostile or fight each other | confusion, confusion-orderhost, faction-swap |
| 243 | Addendum item 7 curse timer (15 days, timeout unknown) | chapter-strand, deadline-rest, quest-deadline |
| 269 | B Advisors: displeasure counter, exclusive choices, gear bonus | kingdom-advisor-quit, kingdom-coronation |
| 277 | J Irreversible choices spread over pages | choice-alliance, choice-curse-branch, choice-exit-event, choice-faction, choice-unrecruit, kingdom-projects |
| 286 | Addendum to F: companions leave; DLC separate save | companion-away, dlc-import, dlc-missing-guest, story-guest-leaves |
| 358 | Addendum late item 22 (Varnhold's Lot separate save) | dlc-import |
| 374 | R4 Camping tasks roll skills (hunt, build, cook) | camp-meal, camp-watch, rest-resources |

## D. Needs a hook or switch (2)

| COVERAGE.md line | Item | Scenarios named (PC run status) |
|---:|---|---|
| 255 | 1 Kingdom events: rolls, deadlines, ignored penalties | ch2-kingdom-events, kingdom, kingdom-auto, kingdom-chain, kingdom-day, kingdom-roll |
| 375 | R5 Rules with a roll and no hook (SR, dispel, stabilise, weapon procs) | (none on main) |
