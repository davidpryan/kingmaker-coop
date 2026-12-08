# Risk coverage table (audit 2026-12-07, refreshed 2026-12-08)

Read-and-document only. Every risk item in `docs/risks/` (walkthrough-early, -middle, -late, wiki-systems, game-data-scan
with the PR 613 items, and the two blueprint scans of PRs 654 and 657) checked against main and the open PRs.
"Covered" means a switch, fix or scenario exists on main, not that it passed in the game. Refresh made on main as of
2026-12-08 with PRs 606-626, 628, 629, 637 and 640 merged; open PRs 630-636, 638, 639, 641-658 read from their diffs.

## Totals (283 rows)

| Status | Rows |
|---|---:|
| Covered (on main) | 34 |
| In progress (an open PR addresses it) | 121 |
| Partial (part covered, nothing open addresses the rest) | 101 |
| Uncovered (coverable from code, nothing addresses it) | 22 |
| Not coverable (needs saves, human choices or game data we lack) | 5 |

Audit of 12-07 had 261 rows: 31 covered, 56 in progress, 104 partial, 61 uncovered, 9 not coverable. This refresh adds
22 rows from the two blueprint scans. Rows are items, their "suggested scenario" lines and addenda; the same risk can appear in
two documents, so the counts are rows, not unique risks.

## How statuses were reassigned

- **Covered:** the scenario or switch is on main. Covered rows that need an owner-made fixture say so in the note.
- **In progress:** an open PR (630-658) adds the scenario or switch the row lacked. When that PR merges the row becomes
  Covered or Partial; the "Covered by" column names the PR.
- **Partial / Uncovered:** applied with a mechanical rule where no open PR names the row: the audit's In progress rows whose
  owning thread has merged (617, 614, 615, 618, 619, 621-623, 626) are now Partial, because their notes still list gaps.
  Check a Partial row's note before treating it as done.
- **Run in game?** Only what `runs/runD`, `runE`, `runF` and PROGRESS.md record (runs D, E, F, 2026-12-07, builds 0.9.4 and
  0.9.5). **None of the scenarios from PRs 606-658 has run in the game**: those runs started before they merged. Windows and
  Mac runs for them are starting; no result is in docs/progress/ or HANDOFF.md yet (HANDOFF.md was last rewritten 2026-12-06).

## Caveats

- Run results are from the three runs that exist: D (0.9.4), E (0.9.5, partial), F (0.9.5 retest). Latest result wins; "FAILED runs D, E, F"
  means failed in each run it was in. solo-backup, reports, roundsave, confusion-cast, cutscene, dialog-check-decide and summon-owner
  are still failing as of run F.
- Name overlaps between open and merged PRs to settle: raise-after-death (#626 merged, #631 open), tb-surprise / tb-surprise-round (#626, #635, #645),
  respec (#611, #628).
- PR 634 edits PROGRESS.md and a generated map, against the repository rule; not fixed here (docs only).
- Several open scenarios need owner-made or built fixtures (`Coop fixture <tag>` saves; builders in #632, recipes in #642 with guessed flag names).
- The late-chapter, Ravaged Capital, Nyrissa and Irovetti rows depend on those fixtures; 'Day 330 and 560' in #632 are guesses.

## Uncovered, by name (22)

- A: item 11 addendum, Ch1 envoy choice, Dovan, cartloads
- Addendum 5 Hour of Rage late page: 13 groups, outcome by elapsed time or route
- Addendum 6 Chase my Shadow timing (Jaethal Has News, Day 725)
- Addendum 15 Shrewish Gulch companion-death check
- Addendum to 4: per-quest warnings and "Fails" events
- Addendum to 9/F: pets revive on rest, carry weight, upgrades
- Gap: field values not readable
- Addendum early item 5 (camp, rest; healing touch hang)
- Addendum early item 11 (three-way envoy choice, end of ch1)
- Addendum early item 16 (old bugs list)
- Addendum middle item 5 (Hour of Rage 13 sequential fight)
- Addendum middle item 7 (raven: refuse the name)
- Addendum middle item 15 (Shrewish Gulch escape check)
- Addendum late item 3 (House, mist trips toggle world state)
- Addendum late item 6 (companion fates, Pludok death)
- Addendum wiki 9/F (pet revives on every rest)
- R9 Dungeon DLC random source (stages, traps, chests)
- S3 TimeSkip run by each copy
- S4 Time-of-day triggers fire on each copy's own clock
- S5 Area-load triggers read state before the copy has caught up
- S8 Conditions on what this copy sees (PerceptionTrigger)
- S9 Local UI actions in game actions (ShowPartySelection)

## Not coverable (5)

- ch3-kingdom-queue (item 1)
- throne-queue (item 9)
- Addendum item 3 House at the Edge of Time (world-state toggle, chambers)
- Addendum item 6 companion fates (Pludok at the House)
- Addendum early item 3 (clock, day-90 outcome)

## walkthrough-early.md

| Item (doc ref + short name) | Status | Covered by (switch / scenario / PR#) | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| 1. Party composition by alignment dialogue | In progress | party-ask, party-ask-out, repair-party, repair-roster, party-notes (partyask, repairparty, repairroster, partynote); dialog-gated-answer (#616); prologue-join, build-party (#635, #644) | merged #616; open #635, #644 | party-ask: passed run E; party-ask-out: passed run E | Recruits tested by shortcut, not the story's own joins. Alignment-gated answers untested. Story joins: #635 prologue-join (needs fixture). |
| 2. Skill checks in conversations and scripts | Partial | dialog-check-decide, script-roll, script-lists, influence-check (main); dialog-check-chain, dialog-check-twice (#616) | main; merged #616 | dialog-check-decide: FAILED runs E, F; influence-check: passed run E; script-lists: passed run E (smoke) | script-lists is smoke only. Hallway traps and Akiros branch untested. |
| 3. Global day clock, deadlines, time-skips | In progress | clock, clockjump, questclock, hostgameover (main); clock-jump, quest-deadline, interchapter (main); deadline-ladder, chapter-strand (#621); deadline-rest (#609); ch2-region-claim-skip (#635) | main; merged #609, #621; open #635 | quest-deadline: passed run E (4 steps skipped, no deadline objective); interchapter: passed run F | Day-90 outcome unsourced. Region-claim skip not tested. |
| 4. Kingdom events, dice, advisors, audiences | In progress | kingdom, kingdomhold, hostwindows (main); kingdom-auto, kingdom-roll, kingdom-advisor-quit, kingdom-chain (#617); ch2-audience-stuck (#635) | main; merged #617; open #635 | partly: kingdom-day, kingdom-screen, kingdom-view ran 0.8.7; ch2 never (runs A-C; not rerun in D-F) | Stuck audience card after reload has no scenario. |
| 5. Camp, rest, camp ambush | In progress | camp-ambush, camp-jobs, camp-ask, rest-encounter, ch2-camp-rest (main); camp-meal, camp-rations, camp-watch, rest-fatigue, encumbrance, deadline-rest (#609); camp-cutscene-interrupt (#635); rest-resources (#633) | main; merged #609; open #633, #635 | yes, camp-ask passed 0.8.8; rest. others no (runs A-C; not rerun in D-F) | Hunt and cook rolls now in #609. Cutscene during rest and companion camp abilities uncovered. |
| 6. Scripted fights, reinforcement waves, boss phases | In progress | healthtrig (switch on main; scenario #606); pool-wave (#619); fight, pit, spawn-fight (main); ch1-oleg-defence, ch1-stag-lord-joiners (#635) | main; merged #606, #619; open #635 | yes, spawn-fight passed 0.8.7; pit failed r92a (runs A-C; not rerun in D-F) | Stag Lord joiners, Oleg's defence, Tartuccio waves have no scenario. |
| 7. Cutscenes, forced travel, chapter switches | In progress | cutscene, script-teleport, interchapter (main); cutscene-steps (#618, scenesteps); prologue-split-travel, ch1-end-chapter-switch (#635) | main; merged #618; open #635 | interchapter: passed run F; cutscene: FAILED runs D, F | Real chapter switch and prologue split travel untested. |
| 8. World-map travel, hex exploration, random encounters | In progress | maptravel, encounterfollow (main); map-travel, map-encounter, ch2-map-travel (main); time-weather-leg (#609); ch1-thylacine-fork (#635) | main; merged #609; open #635 | yes, map-encounter passed 0.8.7 (real random encounter) (runs A-C; not rerun in D-F) | Scripted "random" fight not told apart from rolled. Thylacine fork not written. |
| 9. Companion quests gated on party membership | In progress | dialog-gated-answer (#616); advisor-row, companion-away (#611); jaethal-quest-needs-party (#635) | merged #611, #616; open #635 | no (fake suite only) | Quest starts gated on party membership have no scenario. |
| 10. DLC-gated content differs between copies | In progress | dlc-import, dlcimporthost (main); dlcitems (switch on main, scenario #606); dlc-missing-guest (#611); dlc-flag-guest (#643); dlc-scene-capital (#657) | main; merged #606, #611; open #643, #657 | no (fake suite only) | Kaessi and Tenebrous Dreams quest gating untested. |
| 11. Moral choices that rewrite later options | In progress | storybox, dialog-crossed (main); choice-alliance, choice-faction, choice-unrecruit, choice-exit-event, choice-curse-branch (#623); ch1-stag-lord-choice (#635) | main; merged #623; open #635 | yes, story-box passed 0.8.7 (runs A-C; not rerun in D-F) | Stag Lord four-way choice and Dovan outcome not covered. |
| 12. Order-dependent quests, area-visit order | In progress | area-follow, areahost (main); zone-edge (zonehost, #614); quest-order (#634) | main; merged #614; open #634 | yes, area-follow run A (rerun pending) (runs A-C; not rerun in D-F) | Quest side effects of arrival-triggered scripts still untested. |
| 13. Traps, hidden objects, puzzles, secret doors | In progress | traps, field-trap-hunt, field-traps* (main); p2-lever (clickhost, #615); candle-puzzle (#634); held-switch (#636) | main; merged #615; open #634, #636 | yes, traps skipped 0.8.8 (no trap in reach) (runs A-C; not rerun in D-F) | Statue puzzle and secret doors not covered. Player 2 clicks owned by #615. |
| 14. Game-over conditions | In progress | hostgameover, showgameover, party-wipe, deaths-door, quest-deadline (main); deadline-ladder (#621); kingdom-gameover (#617); key-companion-death (#635) | main; merged #617, #621; open #635 | quest-deadline: passed run E (4 steps skipped, no deadline objective) | No scenario for a key companion dying. |
| 15. Vendors, loot, mercenaries | Partial | vendor, vendor-price, sell-table, mercenary-ask, stash-put, loot-chest, loot-differs (main) | main | yes, loot-chest, loot-differs, stash-put passed 0.8.8 (runs A-C; not rerun in D-F) | Gold-to-BP conversion (80 GP each) not covered by any scenario. |
| 16. Known 1.0.x-era bugs (changelog) | Partial | respec, reload-state (#611); respec ownership fix (thread, in progress) | merged #611 | no (fake suite only) | Most listed fixes (Jaethal skeletons, Kergan dialogue, Linzi teleport) have no scenario. |
| 17. Ancient Curse calendar, exclusive Ch2 choices | In progress | clock, questclock, kingdomhold (main); choice-curse-branch (#623); kingdom-weeks (#617); deadline-ladder (#621); ch2-taxes-alignment (#635) | main; merged #617, #621, #623; open #635 | no (fake suite only) | Problem with Taxes branch and alignment-dependent options uncovered. |
| 18. Companion-presence gates, controlled list | In progress | repairparty, repairroster, partyask, influencecheck (main); advisor-row, companion-away, story-guest-leaves (#611); gate-area-needs-companion (#635) | main; merged #611; open #635 | no (fake suite only) | Entering companion-gated areas with split ownership not tested. |
| 19. Save and load state that differs per copy | Partial | savedelta, save-load-cross, buffparams, item-enchant (main); reload-state (#611) | main; merged #611 | item-enchant: FAILED run F (passed run E); buffparams: passed run F | Save DCs, portrait and capital-roster save fixes have no scenario. |
| 20. Turn-based initiative and surprise round | In progress | turns, tb-join, host-turns (main); initiative and Raise Dead in combat dice (#626, still to cover); tb-surprise-round (#635, #645) | main; merged #626; open #635, #645 | no (fake suite only) | Surprise round not named by any scenario. tb-surprise merged (#626); #635 and #645 add tb-surprise-round and tb-init (name overlap to settle). |
| S: 1 prologue-join-by-dialog (item 1) | In progress | prologue-join (#635) | open #635 | no (fake suite only) | Needs a prologue save; nothing written. |
| S: 2 prologue hallway-trap scenario (item 2) | In progress | prologue-hallway-trap (#635) | open #635 | no (fake suite only) | Needs skill-check object and trap near both copies. |
| S: 2 fixture Akiros branch at Thorn Ford (item 2) | In progress | ch1-thornford-akiros (#635) | open #635 | no (fake suite only) | Needs Thorn Ford fixture; not written. |
| S: 3 ch2-region-claim-skip (item 3) | In progress | ch2-region-claim-skip (#635) | open #635 | no (fake suite only) | Clock, BP and pending events after the skip not asserted. |
| S: 4 ch2-event-expiry (item 4) | Partial | kingdom-auto (#617) covers advisor resolution; expiry comparison not confirmed | merged #617 | no (fake suite only) | Owned by kingdom thread; check once #617 merges. |
| S: 4 ch2-audience-stuck (item 4) | In progress | ch2-audience-stuck (#635) | open #635 | no (fake suite only) | Reload with open audience card not written. |
| S: 5 camp-cook-hunt (item 5) | Covered | camp-meal (#609) | merged #609 | no (fake suite only) | Hunter and cook roles; food and buff comparison unconfirmed. |
| S: 5 camp-cutscene-interrupt (item 5) | In progress | camp-cutscene-interrupt (#635) | open #635 | no (fake suite only) | Cutscene during first rest not written. |
| S: 6 healthtrig scenario (item 6) | Covered | healthtrig.txt (#606; switch on main) | main; merged #606 | no (fake suite only) | Scenario exists on #606 (merged); PR needs a Mac build. |
| S: 6 Oleg's defence and Stag Lord mid-fight joiners (item 6) | In progress | ch1-oleg-defence, ch1-stag-lord-joiners (#635) | open #635 | no (fake suite only) | Needs Ch1 fixtures; not written. |
| S: 7 prologue-split-travel (item 7) | In progress | prologue-split-travel (#635) | open #635 | no (fake suite only) | Forced travel after prologue not written. |
| S: 7 ch1-end-chapter-switch (item 7) | In progress | ch1-end-chapter-switch (#635) | open #635 | no (fake suite only) | Real chapter switch; mid-cutscene-chapter-switch not on any branch. |
| S: 8 ch1-thylacine-fork (item 8) | In progress | ch1-thylacine-fork (#635) | open #635 | no (fake suite only) | Not written. |
| S: 9 jaethal-quest-needs-party (item 9) | In progress | jaethal-quest-needs-party (#635) | open #635 | no (fake suite only) | Not written. |
| S: 10 DLC join check, one copy lacks DLC (item 10) | Covered | dlc-missing-guest (#611) | merged #611 | no (fake suite only) | Guest lacking DLC is covered; Kaessi quest gating is not. |
| S: 11 ch1-stag-lord-choice (item 11) | In progress | ch1-stag-lord-choice (#635) | open #635 | no (fake suite only) | Two players click different options; not written. |
| S: 14 key-companion-death (item 14) | In progress | key-companion-death (#635) | open #635 | no (fake suite only) | Not written; summon-death is a different case. |
| S: 17 ch2-taxes-alignment (item 17) | In progress | ch2-taxes-alignment (#635) | open #635 | no (fake suite only) | Not written. |
| S: 17 ch2-aac-day-offset (item 17) | Partial | choice-curse-branch (#623) lets kingdom days pass; pending event list not asserted | merged #623 | no (fake suite only) | One-day offset check on pending events not written. |
| S: 18 gate-area-needs-companion (item 18) | In progress | gate-area-needs-companion (#635) | open #635 | no (fake suite only) | Needs Tuskgutter's Lair fixture. |
| S: 19 reload-modifier-count (item 19) | Covered | reload-state (#611) | merged #611 | no (fake suite only) | Covers modifiers applied on load; per-copy buff count to confirm. |
| S: 20 tb-surprise-round (item 20) | In progress | tb-surprise-round (#635, #645) | open #635, #645 | no (fake suite only) | Initiative part is #626's job; surprise round not written. |
| A: item 2 addendum, Stag Lord's Fort DCs and patch DC drift | In progress | ch1-fort-checks (#635) | open #635 | no (fake suite only) | Needs fixture; the version guard was not checked here. |
| A: item 3 addendum, clock day-tick rules | Partial | clock, questclock (main); deadline-ladder (#621) | main; merged #621 | no (fake suite only) | Negative BP and story timer rules not tested. |
| A: item 4 addendum, advisor visibility, mercenary advisors, stuck events | Partial | kingdom-auto, kingdom-projects, kingdom-roll (#617) | merged #617 | no (fake suite only) | Owned by kingdom thread; mercenary-advisor case not named. |
| A: item 5 addendum, rest bugs | Partial | deadline-rest, rest-fatigue (#609); rest-encounter (main) | main; merged #609 | no (fake suite only) | Healing-touch hang and curse at camp not covered. |
| A: item 6 addendum, bandit alarm, Stag Lord poisoned wine, owlbear swap | In progress | ch1-stag-lord-wine (#635) | open #635 | no (fake suite only) | Poison choice must match on both copies; not written. |
| A: item 10 addendum, DLC items and portraits | Partial | dlc-import (main); dlcitems (#606); dlc-missing-guest (#611) | main; merged #606, #611 | portraits: passed run E | The 2.1.7b premium-item fix has no scenario. |
| A: item 11 addendum, Ch1 envoy choice, Dovan, cartloads | Uncovered | none | none | no (fake suite only) | Not written; choice-alliance is a different choice. |
| A: item 14 addendum, kingdom destroyed at area change, Troll Raids | Partial | kingdom-gameover (#617) | merged #617 | no (fake suite only) | Owned by kingdom thread. |
| A: changelog facts bearing on 2.1.7b | Partial | respec, reload-state (#611); turns (main); combat dice (#626) | main; merged #611, #626 | no (fake suite only) | Deal with the Devil soft-lock and controlled-list entries have no scenario. |

## walkthrough-middle.md

| Item (doc ref + short name) | Status | Covered by (switch / scenario / PR#) | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| 1 Kingdom countdown cascade after curse quest [ch3] | Partial | ch2-kingdom-day, ch2-kingdom-events, quest-deadline, kingdom (main); kingdom-chain, kingdom-roll, kingdom-gameover, kingdom-weeks (#617) | main; merged #617 | quest-deadline: passed run E (4 steps skipped, no deadline objective) | Owned by kingdom thread (#617). No ch3 queue scenario; all fixtures chapter 2. |
| 2 Held and timed switches, doors splitting party | In progress | traps, hostlists (main); p2-lever (#615, instant Direct click only); held-switch (#636) | main; merged #615; open #636 | no (fake suite only) | Held and timed switches not modelled; held-switch not built. |
| 3 Temporary companion joins, interrupts, leaves | Partial | party-change, repairparty, repairroster, party-wipe (main); story-guest-leaves, forced-party-two (#611) | main; merged #611 | party-change: passed run E | #611 uses dismiss (RemoveCompanion), not the story's RemoveFromParty action. |
| 4 Scripted scenes and phases inside boss fights | In progress | cutscene (main); cutscene-steps (#618); healthtrig (#606 draft); pool-wave (#619); boss-phase, boss-leaves (#636) | main; merged #606, #618, #619; open #636 | cutscene: FAILED runs D, F | Cutscene timing is the in-progress part. boss-phase and boss-leaves not built. |
| 5 Hour of Rage: allied mass battle, teleports, companion leaves | In progress | crowd-40, crowd-100, crowd-aoe, scripttravel, travelsave, orderhost, confusion (main); companion-away (#611); crowd-allies (#636) | main; merged #611; open #636 | confusion: passed run F | Friendly NPCs in a scripted battle not covered; companion-away covers only control loss. |
| 6 Companions turn hostile or fight each other | Partial | confusion, confusion-orderhost, orderhost (main); faction-swap (#611); npccheck (#619, report only) | main; merged #611, #619 | confusion: passed run F | Siding choice in Chase my Shadow is unread; faction-swap tests the script switch only. |
| 7 Raven and Horagnamon name demands; locked duels | In progress | scriptrolls, dlgdecide, refusals, killhost (main); random-ally-arrival (#622); random-pick-name, duel-lock (#636) | main; merged #622; open #636 | no (fake suite only) | random-pick-name and duel-lock not built. |
| 8 Illustrated book events: check chains, splits, resets | In progress | book-event, interchapter, dlgdecide, scriptrolls (main); book-chain (#636) | main; open #636 | book-event: passed run F; interchapter: passed run F | book-chain not built; no one-go reset test. |
| 9 Coronation and throne-room chain | In progress | storybox, dlgdecide, dlgcross, rewardhost, dialog-reward, dialog-crossed (main); kingdom-coronation (#617); coronation-stats (#634) | main; merged #617; open #634 | dialog-reward: passed run E | Kingdom side only in #617. throne-queue not built (needs ch4 save). |
| 10 Alignment decides answers and is not compared | Partial | dialog-story-state (#616, reads alignment by reflection, may SKIP); choice-curse-branch (#623) | merged #616, #623 | no (fake suite only) | State check still has no alignment line; no digest key names it. |
| 11 One-way and "cannot leave" regions, scripted teleports | In progress | join-handoff-rejoin, travelsave, travelfollow, scripttravel, rescue, solobackup, script-teleport (main); rejoin-in-dungeon, portal-oneway (#634) | main; open #634 | join-handoff-rejoin: passed run E | rejoin-in-dungeon and portal-oneway not built. |
| 12 Order-dependent quests and irreversible choices | In progress | repair, journalrefresh, influencecheck, interchapter (main); choice-curse-branch (#623); quest-order (#634) | main; merged #623; open #634 | interchapter: passed run F | quest-order not built; choice-curse-branch needs owner-made ch2-curse fixture. |
| 13 Energy drain and negative levels | Covered | energy-drain, reload-state (#611) | merged #611 | no (fake suite only) | Level applied by reflection, skips if method absent. Death Ward case not scripted. |
| 14 Permanent and per-round conditions | In progress | roundsavehost, savebuffhost, confusionhost, statdamage, buffends, buffstacks, killhost, orderhost (main); roundsave (#625); poison-stack (#626, combat dice); berserk-round (#634) | main; merged #625, #626; open #634 | roundsave: FAILED run F | Combat dice thread owns the open part. berserk-round not built. |
| 15 Automatic and chained skill checks | Partial | hostlists, scriptrolls, dlgdecide, inspecthost, traps, stealthhost, field-trap-hunt, dialog-check (main); dialog-check-chain, dialog-check-twice (#616) | main; merged #616 | no (fake suite only) | Shrewish Gulch companion-death check not covered. Chain forms only if a second check exists. |
| 16 Trigger zones, provoked spawns, ambush rooms | Partial | scriptunits, spawn-onesided, onesided, healthtrig, spawnpace, facing (main); zone-edge (#614); pool-wave (#619) | main; merged #614, #619 | facing: passed run E | Zone part owned by #614. Provoked spawns and ambush waves not covered. |
| 17 NPC-versus-NPC battles and neutral actors | In progress | motion, facing, onesided, scriptunits (main); npccheck (#619, report only); npc-brawl (#636) | main; merged #619; open #636 | facing: passed run E | Neutral-against-neutral fights not covered; npc-brawl not built. |
| 18 Options gated by who is in the party | Covered | dialog-gated-answer (#616); repairparty, partyask, influencecheck (main) | main; merged #616 | no (fake suite only) | Compares answer counts with and without a companion. |
| 19 Proximity-based effects | In progress | combatcheck, buffends (main); buffends scenario (#606 draft); proximity-buff (#636) | main; merged #606; open #636 | no (fake suite only) | proximity-buff not built. pairclosest (#619) pairs units, not buffs. |
| 20 Payments inside conversations | Covered | dialog-pay (main, from #603) | main | no (never run) | Watches gold on both copies with a real nearby talker; never run. |
| 21 Area edges and split parties | In progress | travelsave, travelfollow, scripttravel, floors, map-hop, party-ask-out (main); edge-split (#634) | main; open #634 | party-ask-out: passed run E | edge-split not built. |
| 22 Global puzzle state | In progress | object state host-owned (client-requests row B); p2-lever (#615); candle-puzzle (#634) | merged #615; open #634 | no (fake suite only) | candle-puzzle not built. |
| 23 Gated gear and special encounters | Partial | wearer, gearowner, itemanswers, encounterfollow (main switches); wearer scenario (#606 draft) | main; merged #606 | no (fake suite only) | Perception, alignment and Strength gates not checked. |
| 24 Throne-room interruptions during kingdom work | In progress | kingdomhold, hostwindows, ch2-kingdom-* (main); kingdom scenarios (#617); kingdom-interrupt (#634) | main; merged #617; open #634 | no (fake suite only) | Kingdom thread part two. kingdom-interrupt not built. |
| 25 Timed buffs | In progress | buffstacks, clockjump (main); buffends (#606 draft); buff-add (#626, no scenario); cutscene-buff, timed-buff-clock (#630, #631) | main; merged #606, #626; open #630, #631 | no (fake suite only) | Joined-copy expiry in #606. Cutscene clock interaction not covered. |
| 26 Rations, rests and no-hunting dungeons | In progress | camp-jobs, ch2-camp-rest, rest-encounter (main); camp-rations, deadline-rest (#609); rest-resources (#633) | main; merged #609; open #633 | no (fake suite only) | Running out of rations while a P2 order waits: rations-out not built. |
| 27 Turn-based mode in scripted fights | In progress | tb-join, turns, hostturns, tbhost, spawn-turns (main); tb-scripted (#634) | main; open #634 | no (fake suite only) | tb-scripted not built. host-turns needs two Steam accounts. |
| 28 Unique and large enemies | In progress | buffparams, buffstacks, roundsavehost, crowd-aoe, facing, motion, summon-owner (main); polymorph (#611); size-change (#634) | main; merged #611; open #634 | buffparams: passed run F; summon-owner: FAILED run F; facing: passed run E | polymorph covers a party member's size, not an enemy size buff. size-change not built. |
| 29 Large XP and one-time loot | Covered | partyxp, lootwin, loot-differs, loot-chest (main) | main | no (fake suite only) | Chained-conversation XP check not separately built. |
| 30 Vendor and item oddities | In progress | loot-differs, vendor, vendor-price, itemenchant (main); dlcitems (#606); coronation-stats (#634) | main; merged #606; open #634 | no (fake suite only) | Post-Coronation attribute check not built. |
| 31 Rushlight Tournament: chained contests, finale | In progress | book-event (main); scriptrolls, dlgdecide, scripttravel; arena-teleport (#636) | main; open #636 | book-event: passed run F | Stage-dependent DCs and arena-teleport not built. |
| 32 Companion quests started by a day count | In progress | quest-deadline, partyask, scripttravel, repairparty (main); day-triggered-talk, companion-required (#634) | main; open #634 | quest-deadline: passed run E (4 steps skipped, no deadline objective) | day-triggered-talk and companion-required not built. |
| 33 Prior-outcome combinations feeding a later scene | In progress | repair, hostlists, scriptrolls (main); quest-order (#634) | main; open #634 | no (fake suite only) | Folded into quest-order, which is not built. |
| 34 Hour of Rage ending: exclusive alliance choice | Covered | choice-alliance (#623); kingdom-projects (#617) | merged #617, #623 | no (fake suite only) | Needs owner-made ch4-rage-end fixture, not in repo. Alignment compare may SKIP. |
| 35 Event keyed to leaving a dungeon, DLC flags | Covered | choice-exit-event (#623); dlc-missing-guest (#611); dlc-import, dlcitems | merged #611, #623 | no (fake suite only) | Needs owner-made ch3-tomb-exit fixture. Guest-without-DLC case in the header. |
| 36 Alignment-keyed faction quests | Covered | choice-faction (#623) | merged #623 | no (fake suite only) | Needs owner-made ch3-renown fixture. Alignment is outside the state check (item 10). |
| 37 Companions removed or returned by a refused event | Covered | choice-unrecruit (#623); repairroster, party-change (main) | main; merged #623 | party-change: passed run E | Normal save with a companion; 8-day return checked in #623. |
| Addendum 1 Countdown ladders (Varnhold days 510 to 690; Hour of Rage 880 to 940) | Covered | deadline-ladder-ch3 (ch3-varnhold), deadline-ladder-ch4 (ch4-rage), ch3-kingdom-queue; src/Calendar.cs now has every rung of both ladders from the game's timeline | branch claude/project-thread-4b72pb | no (fake suite only) | Varnhold 630/660/669/676/683/690, Warlord 880/910/919/926/933/940 [data]. |
| Addendum 5 Hour of Rage late page: 13 groups, outcome by elapsed time or route | Uncovered | none | none | no (fake suite only) | Outcome depends on time or route per copy; no scenario. |
| Addendum 6 Chase my Shadow timing (Jaethal Has News, Day 725) | Uncovered | none | none | no (fake suite only) | Needs day-triggered-talk; quest body unread. |
| Addendum 7 Raven: point of no return door (The Lost Relic) | Partial | dlgdecide, scriptrolls (main); random-ally-arrival (#622) | main; merged #622 | no (fake suite only) | Door as one-way point not tested. |
| Addendum 8 Book events: Trial of Strength, Trial by Pain, Abandoned Keep checks | Partial | book-event (main) | main | book-event: passed run F | book-chain not built; DCs unverified. |
| Addendum 9 Coronation prerequisites and crown stats | Partial | kingdom-coronation (#617); storybox, dlgdecide (main) | main; merged #617 | no (fake suite only) | Crown +6 stat check not built. |
| Addendum 12 Vordakai remains, soul jars, project gates | Partial | kingdom-projects (#617); choice-curse-branch (#623) | merged #617, #623 | no (fake suite only) | Soul-jar choice not covered. |
| Addendum 15 Shrewish Gulch companion-death check | Covered (scenario); gap open | shrewish-gulch (this round) | branch claude/project-thread-4b72pb | no (fake suite only) | Real: Location_GMBE_ExplorersGrave, book event ExplorersGraveDeathwormNest; failed DC 30/34/38 checks Kill the acting unit (Jaethal: damage). The dialog Kill runs on every copy (killhost hooks only ContextActionKillTarget): safe only while dlgdecide and dlgactor agree. Also GMBE_BarbariansSearch. |
| Addendum 18 and 32 Party-gated quests (Lost Brother, Unbreakable Metal, Nok-Nok) | Partial | dialog-gated-answer (#616); partyask, repairparty (main) | main; merged #616 | no (fake suite only) | One conversation gate tested; quest-level party gates not built. |
| Addendum 25 Cutscene counts as real time for buffs | Partial | cutscene (main); cutscene-steps (#618); buffends (#606 draft) | main; merged #606, #618 | cutscene: FAILED runs D, F | Buff clock during a cutscene not tested together. |
| Suggested scenario (doc name) | Status | Covered by | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| ch3-kingdom-queue (item 1) | Covered | ch3-kingdom-queue (this round, fixture ch3-varnhold) | branch claude/project-thread-4b72pb | no (fake suite only) | Uses the game's timeline days (600, 645, 660 same-day events; recurring C31-CyclopsAttacks; quest fails 675, 687; game over 690). C* lines: 2 to 4 copies. |
| held-switch (item 2) | In progress | held-switch (#636) | open #636 | no (fake suite only) | No model for held switches; needs a spawnable switch. |
| story-guest-leaves (item 3) | Covered | story-guest-leaves (#611) | merged #611 | no (fake suite only) | Uses dismiss, not the story's removal action. |
| boss-phase (item 4) | In progress | boss-phase (#636) | open #636 | no (fake suite only) | Spawn boss, cross threshold on host. |
| boss-leaves (item 4) | In progress | boss-leaves (#636) | open #636 | no (fake suite only) | Scripted despawn while P2 targets the unit. |
| crowd-allies (item 5) | In progress | crowd-allies (#636) | open #636 | no (fake suite only) | 40 friendly plus 40 hostile under AI with a wave timer. |
| companion-away (item 5) | Covered | companion-away (#611) | merged #611 | no (fake suite only) | Control hold by script; P2 order refused. |
| faction-swap (item 6) | Covered | faction-swap (#611) | merged #611 | no (fake suite only) | Script SwitchFactions on a P2 unit. |
| random-pick-name (item 7) | In progress | random-pick-name (#636) | open #636 | no (fake suite only) | Conversation node picking a random party member. |
| duel-lock (item 7) | In progress | duel-lock (#636) | open #636 | no (fake suite only) | Locked 1v1 duel rule not modelled. |
| book-chain (items 8, 31) | In progress | book-chain (#636) | open #636 | no (fake suite only) | Chain with 3+ checks and a fight branch. |
| zone-trigger (item 16) | Partial | zone-edge (#614, P2 walks in alone) | merged #614 | no (fake suite only) | Host and P2 crossing together not covered. |
| npc-brawl (item 17) | In progress | npc-brawl (#636) | open #636 | no (fake suite only) | Two hostile neutral factions near the party, no player order. |
| gated-answer (items 18, 23) | Covered | dialog-gated-answer (#616) | merged #616 | no (fake suite only) | Compares answer counts with and without a companion. |
| proximity-buff (item 19) | In progress | proximity-buff (#636) | open #636 | no (fake suite only) | P2 unit at 3.0 m and 3.1 m from a host unit. |
| arena-teleport (item 31) | In progress | arena-teleport (#636) | open #636 | no (fake suite only) | Party moved into a fight area by script. |
| day-triggered-talk (item 32) | In progress | day-triggered-talk (#634) | open #634 | no (fake suite only) | Talk queued by a kingdom day. |
| companion-required (items 12, 18, 32) | In progress | companion-required (#634) | open #634 | no (fake suite only) | Story area entered without the named companion. |
| quest-order (items 12, 33) | In progress | quest-order (#634) | open #634 | no (fake suite only) | Two open quests; compare every flag. |
| throne-queue (item 9) | Covered | throne-queue (this round, fixture ch4-synth) | branch claude/project-thread-4b72pb | no (fake suite only) | Coronation start may SKIP on the synthetic fixture (Betrayer's Flight not done). C* lines: 2 to 4 copies. |
| align-shift (item 10) | Partial | dialog-story-state (#616) reads alignment | merged #616 | no (fake suite only) | Reads alignment; no scenario shifts it. |
| energy-drain (item 13) | Covered | energy-drain (#611) | merged #611 | no (fake suite only) | See item 13. |
| check-chain (item 15) | Partial | dialog-check-chain (#616) | merged #616 | no (fake suite only) | Only when a conversation offers a second check. |
| auto-check-memory (item 15) | Partial | dialog-check-twice (#616) | merged #616 | no (fake suite only) | Header records no conversation found yet. |
| berserk-round (item 14) | In progress | berserk-round (#634) | open #634 | no (fake suite only) | Nearest-creature berserk, save DC +1 each round. |
| rations-out (item 26) | In progress | camp-rations (#609); rest-resources (#633) | merged #609; open #633 | no (fake suite only) | Covers no rations; not a P2 order waiting. |
| tb-scripted (item 27) | In progress | tb-scripted (#634) | open #634 | no (fake suite only) | Turn-based plus scripted reinforcements. |
| size-change (item 28) | In progress | size-change (#634) | open #634 | no (fake suite only) | Enemy size buff; compare reach and position. |
| candle-puzzle (item 22) | In progress | candle-puzzle (#634) | open #634 | no (fake suite only) | Two toggles from both copies; compare seven states. |
| timed-buff (item 25) | In progress | buffends (#606 draft), clock-jump (main); cutscene-buff, timed-buff-clock (#630, #631) | main; merged #606; open #630, #631 | no (fake suite only) | Clock jump not combined with the buff. |
| alliance-projects (item 34) | Partial | choice-alliance (#623); kingdom-projects (#617) | merged #617, #623 | no (fake suite only) | Project list against the dialogue answer not compared. |
| exit-event (item 35) | Covered | choice-exit-event (#623) | merged #623 | no (fake suite only) | Needs owner-made ch3-tomb-exit fixture. |
| faction-quest (item 36) | Covered | choice-faction (#623) | merged #623 | no (fake suite only) | Needs owner-made ch3-renown fixture. |
| unrecruit-return (item 37) | Covered | choice-unrecruit (#623) | merged #623 | no (fake suite only) | Runs on a normal save with a companion. |
| kingdom-interrupt (item 24) | In progress | kingdom-interrupt (#634) | open #634 | no (fake suite only) | Host in kingdom screen when a P2 talk starts. |
| dialog-pay (item 20) | Covered | dialog-pay (main) | main | no (never run) | Never run in the game. |
| edge-split (item 21) | In progress | edge-split (#634) | open #634 | no (fake suite only) | P2 unit 40 m behind at a map exit. |
| rejoin-in-dungeon (item 11) | In progress | rejoin-in-dungeon (#634) | open #634 | no (fake suite only) | Needs a no-exit area; goto-area could find one. |
| portal-oneway (item 11) | In progress | portal-oneway (#634) | open #634 | no (fake suite only) | One-way portal with P2 unit 30 m behind. |
| post-Coronation attribute check (item 30) | In progress | coronation-stats (#634) | open #634 | no (fake suite only) | Crown stat check after the Coronation. |

## walkthrough-late.md

| Item (doc ref + short name) | Status | Covered by (switch / scenario / PR#) | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| #25 Hard day deadlines (Pitax 1249, AAC 1500/1600) | In progress | switches questclock, hostgameover, showgameover; scenarios clock-jump, kingdom-day, ch2-kingdom-day (main); deadline-ladder (#621); deadline-ladder-late (#646) | main; merged #621; open #646 | no (fake suite only) | Troll ladder on ch2 fixture only. Late game-over days and the 14-day penalty untested. |
| #25 suggested late-deadline-warning | In progress | deadline-ladder-late (#646) | open #646 | no (fake suite only) | Needs a late-chapter save we lack. deadline-ladder covers only the chapter 2 ladder. Late save still needed unless #632 fixtures work. |
| #25 suggested dlc-flag-day | In progress | dlc-missing-guest (#611) covers a copy without the DLC, not the enable-day flag; dlc-flag-guest (#643); docs #639 | merged #611; open #639, #643 | no (fake suite only) | Enable-day story flag and a guest without the DLC passing it: not written. #611 covers the companion case only. |
| #26 Romance counters gate late scenes | In progress | story.flags compares counters by exact value (main); romancecheck report and romance-print (#622); influence-check (main); romance-cutoff (#643) | main; merged #622; open #643 | influence-check: passed run E | Repair of counter flags exists; naming and conversation reactions are #622 or untested. Cutoffs unverified. |
| #26 suggested romance-counter-sync | In progress | scenario romance-counter-sync (#622); romance-cutoff (#643) | merged #622; open #643 | no (fake suite only) | Bumps a counter on the host only; not a conversation answered by player 2. Flag name is a guess. |
| #27 Kingdom event results rolled at finish | In progress | scenario kingdom-roll, kingdom-chain, kingdom-gameover (#617); kingdom, ch2-kingdom-events (main); kingdom-finish (#633) | main; merged #617; open #633 | no (fake suite only) | Kingdom thread part two owns the follow-up. Reload-until-good rule and advisor-in-party state not covered. |
| #27 suggested event-roll-finish | In progress | kingdom-finish (#633) | open #633 | no (fake suite only) | Coverable from code. Kingdom part two may pick it up; nothing names it yet. |
| #28 Ravaged Capital random allies | In progress | switches scriptrolls, scriptunits, dlgdecide (main); scenario script-roll (main); build-ravaged-capital (#642) | main; open #642 | no (fake suite only) | Random picks are the host's. Arcana check, one-way handovers, enemies behind party not covered. No Ravaged fixture. |
| #28 suggested random-ally-arrival | In progress | scenario random-ally-arrival (#622); build-ravaged-capital (#642) | merged #622; open #642 | no (fake suite only) | Checks host pick and allies listed; arrival checked by eye. No Ravaged Capital save exists. |
| Addendum item 3 House at the Edge of Time (world-state toggle, chambers) | Not coverable | none; no World State code in src | none | no (fake suite only) | Needs a chapter 6 save we lack. Nothing reads World State. Perception and Fortitude checks untested. Fixture builder build-late in #632 may help; no scenario. |
| Addendum item 6 companion fates (Pludok at the House) | Not coverable | none | none | no (fake suite only) | Death is a story choice plus a Strength 17 check on a late save; needs a human answer. |
| Addendum item 7 curse timer (15 days, timeout unknown) | Partial | switch questclock; quest-deadline (main); deadline-rest (#609); chapter-strand (#621) | main; merged #609, #621 | quest-deadline: passed run E (4 steps skipped, no deadline objective) | Timeout outcome and whether the timer pauses are unknown. No curse fixture. |
| Addendum item 7 curse tiers (percent auto-miss and auto-hit per d20) | In progress | switch attackhost; scenario attack-agree (main) covers host attack dice; curse-buff (#641); lantern-curse-rolls, switch d20chance (#654); ch7-curse-aura (the aura buff, 2026-12-08) | main; open #641, #654 | no (fake suite only) | Per-roll percent curse rolls not covered; whether they use the host's dice is unknown. |
| Addendum item 8 Irovetti (fight, Engelidis revival cutscene) | In progress | scenarios fight, deaths-door (main); cutscene-steps (#618); irovetti-forms (#649); build-irovetti (#642) | main; merged #618; open #642, #649 | cutscene: FAILED runs D, F | Boss fight and revival cutscene untested. Cutscene timing belongs to the #618 thread. |
| Addendum item 9 Nyrissa fight (summons, form flags) | In progress | switches scriptunits, scriptrolls (main); scenario summon-owner (main); pairclosest (#619); nyrissa-forms (#649); nyrissa-branch-flags (#643); build-nyrissa (#642) | main; merged #619; open #642, #643, #649 | summon-owner: FAILED run F | Summon-count pick and evil/good final scene branch not covered. No Nyrissa fixture. |
| Addendum item 10 Lantern King phases and Battle of Words | In progress | pairclosest for clones (#619); no phase scenario; lantern-forms (#649); lantern-phase-flags (#643); lantern-curse-rolls (#654); ch7-lantern-clones, ch7-word-battle, ch7-prize-choice (2026-12-08, never run) | merged #619; open #643, #649, #654 | no (fake suite only) | Clone pairing is #619 (in-progress thread). Four phases and dialogue contest untested; contest rules unknown. |
| Addendum item 11 Rushlight skill-check chains | Partial | switch dlgdecide; scenarios dialog-check, dialog-check-decide (main); dialog-check-chain, dialog-check-twice (#616) | main; merged #616 | dialog-check-decide: FAILED runs E, F | Check pairing covered. Chain outcomes, boasting choices and permanent branch from one roll not. |
| Addendum item 22 Varnhold's Lot DLC save import | In progress | switch dlcimporthost; scenario dlc-import (main); dlc-missing-guest (#611); dlc-scene-capital (#657) | main; merged #611; open #657 | no (fake suite only) | Import window is host-owned. Gear from differing DLC saves and a DLC-missing companion not covered. |

## wiki-systems.md

| Item (doc ref + short name) | Status | Covered by (switch / scenario / PR#) | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| 1 Kingdom events: rolls, deadlines, ignored penalties | Partial | kingdom-chain, kingdom-roll, kingdom-auto (617); main: kingdomhold, kingdom, kingdom-day, ch2-kingdom-events | main; merged #617 | no (fake suite only) | Multi-event chain and roll-at-finish are in 617 only. Periodic penalty timer on the joined copy is not named by any switch. |
| 2 Advisors quit, die or are recruited | Partial | kingdom-advisor-quit (617); main: storybox, repair-roster | main; merged #617 | no (fake suite only) | Quit is forced with the game's remove call, not a rank-up dialogue. Joined copy's lost-advisor case is in 617 only. |
| 3 Camping: rations, hunting, cooking, watch, ambush | Partial | camp-meal, camp-rations, camp-watch (609); main: camp-ambush, camp-ask, camp-jobs, rest-encounter | main; merged #609 | no (fake suite only) | Cooking, hunting, watch and ambush covered. Camouflage (Stealth) roll and Amiri/Valerie first-battle bonuses not named. |
| 4 Quest deadlines, time-limited objectives | Partial | quest-deadline (main); deadline-rest (609) | main; merged #609 | quest-deadline: passed run E (4 steps skipped, no deadline objective) | deadline-rest needs a real deadline objective; the test save has none, so nothing has run with one. |
| 5 Weather and time of day | Covered | weather (switch and scenario, main); time-weather-leg (609) | main; merged #609 | no (fake suite only) | Weather copy is in main. A world-map leg across a weather change is only in 609. |
| 6 Encumbrance, items, crafting | Partial | encumbrance (609); main: itemstate, copyitem, item-enchant, stash-put, sell-table; artisans in 617 | main; merged #609, #617 | item-enchant: FAILED run F (passed run E); itemstate: passed run E | Inventory weight covered in 609. Artisan items are in 617 (in-progress). Movement speed and crafting are not compared. |
| 7 Companion death, resurrection, lost list | Partial | repair-roster, repair-party (main); deaths-door, party-wipe, savedie (main) | main | no (fake suite only) | Raise-after-death path and a companion lost on one copy only are not covered by any scenario. raise-after-death merged (#626); #631 adds it again (name overlap). |
| 8 Romance, influence, companion quests | Partial | romance-counter-sync (622); influence-check (main); dialog-gated-answer (616) | main; merged #616, #622 | influence-check: passed run E | Counter check only. No romance dialogue crosses a conversation. Influence is compared but never corrected. |
| 9 Mounts and animal companions | Covered | pet-owner (611) | merged #611 | no (fake suite only) | Ownership, level and size growth. Revive-on-rest and carry-weight addendum not covered. |
| 10 Summons and polymorph | In progress | summon-owner, summon-death, spawn-* (main); polymorph (611); summon-lists (624); summon-party (#655) | main; merged #611, #624; open #655 | summon-owner: FAILED run F | Summons covered. Polymorph has no scenario in main; only 611 adds one. summon-death not yet run in game. |
| 11 Fatigue, exhaustion, ability damage | Covered | rest-fatigue (609); abil, statdamage switch (main) | main; merged #609 | no (fake suite only) | Weariness after a camp is compared in 609. Ability damage is in main. |
| 12 Kingdom economy (build points, buildings, income) | Partial | kingdom-artisan (shop built by kingdom AI), kingdom-projects (617); main: kingdom | main; merged #617 | no (fake suite only) | No PR reads a built structure's income over two days yet. Alignment-gated buildings not covered. |
| 13 Random world-map encounters, travel, bugs list | Partial | map-encounter, map-travel, map-hop (main); encounterfollow switch | main | no (fake suite only) | The wiki bugs list was not read, so bug-list items are uncovered. Player 2 map clicks (#615) are a separate item. |
| A Story events scheduled by kingdom day, throne room | Partial | kingdom-coronation (617); main: kingdom-screen, kingdomhold | main; merged #617 | no (fake suite only) | Checks the event queue only. Witnessed-flag case and player 2 standing in the throne room are not covered. |
| B Advisors: displeasure counter, exclusive choices, gear bonus | Partial | kingdom-coronation, kingdom-advisor-quit (617) | merged #617 | no (fake suite only) | Gear-driven advisor bonus not covered. Hidden displeasure counter is not coverable from the game's named fields (not-coverable part). |
| C Artisans: random item factory on a day timer | Partial | kingdom-artisan, kingdom-artisan-gift (617) | merged #617 | no (fake suite only) | Forced gift makes an item arrive once. Tier bug (stat value vs rank) is not compared. |
| D Party-wide weight | In progress | encumbrance (609); encumbrance-speed (#646) | merged #609; open #646 | no (fake suite only) | Compares inventory weight after a camp. Party move speed is not compared. |
| E Known game bugs that matter on save and load | In progress | combat-check (main); buffends (606, draft); NOTES entry (#631) | main; merged #606; open #631 | no (fake suite only) | No note marks the Magic Fang and Combat Expertise save-load effects as a known false alarm. |
| F Third pass: romance, animal companions, polymorph, fatigue, respec, projects | Partial | romance-counter-sync (622); pet-owner, polymorph, dlc-missing-guest (611); rest-fatigue (609); kingdom-projects (617); respec fix in progress | merged #609, #611, #617, #622 | no (fake suite only) | Spread over five open PRs and one fix still in progress. Respec ownership (player 2 can respec host's characters) is not yet fixed. Respec ownership refused by #628 (merged). |
| G Game-over calendar (fixed days, one-way) | Partial | deadline-ladder, chapter-strand (621); main: quest-deadline, hostgameover, showgameover switches | main; merged #621 | quest-deadline: passed run E (4 steps skipped, no deadline objective) | Day-based ladder is in 621 only. kingdom-gameover (617) covers collapse, not the ladder. |
| H Quests with skill checks, timers, chapter order | Partial | chapter-strand (621); dialog-check-chain, dialog-check-twice (616); dialog-check-decide (main) | main; merged #616, #621 | dialog-check-decide: FAILED runs E, F | No named-quest scenario (Second Breath, Price of Curiosity, Honor and Duty) in any PR. |
| I Companion-gated rows (party composition picks outcome) | Partial | advisor-row (611); dialog-gated-answer (616); dlc-missing-guest (611) | merged #611, #616 | no (fake suite only) | Advisor assignment and DLC-flag events not covered together. Conversation rows only in 616. |
| J Irreversible choices spread over pages | Partial | choice-alliance, choice-curse-branch, choice-exit-event, choice-faction, choice-unrecruit (623); kingdom-projects (617); storybox (main) | main; merged #617, #623 | no (fake suite only) | Cancel button and joined player's exclusive project pick not tested. Story answers themselves are human choices. |
| K Weekly and monthly randomness on the kingdom tick | Partial | kingdom-weeks (617); rng-gens (main, report only) | main; merged #617 | no (fake suite only) | Buff names not compared. Events fire per tick and are not compared by name. |
| L Claimed-region state decides buffs and encounters | Partial | kingdom-weeks (617); kingdom-view (main) | main; merged #617 | no (fake suite only) | Regions list compared in 617. Region buff list and encounters inside a claimed region not covered. |
| M Per-copy combat dice (saves, poison, disease, initiative) | In progress | poison-stack (626); attack-agree, savedie, deaths-door (main); tb-init (#645); attack-wait (#656) | main; merged #626; open #645, #656 | no (fake suite only) | 626 covers poison stacking and a disease day tick. Raise Dead after a death effect and initiative still to come. |
| Addendum to 1/A: event result fixed at finish, penalties | Partial | kingdom-auto, kingdom-roll (617) | merged #617 | no (fake suite only) | Save-before-finish re-roll case is not a scenario. Results at finish are in 617. |
| Addendum to 4: per-quest warnings and "Fails" events | Uncovered | none | none | no (fake suite only) | Warnings that depend on companions agreeing and AND/OR fault in "Fails" events: no scenario or switch. |
| Addendum to C: artisan timers, tiers, rank-up gifts | Partial | kingdom-artisan-gift (617) | merged #617 | no (fake suite only) | Gift on rank-up and tier chances are not named in 617. |
| Addendum to 8/F: romance counter cutoffs, Tuskdale square trigger | Partial | romance-counter-sync (622); zone-edge (614, trigger zones) | merged #614, #622 | no (fake suite only) | Cutoffs and witnessed scenes not tested. Square trigger is the zone thread's work (in-progress). |
| Addendum to 9/F: pets revive on rest, carry weight, upgrades | Uncovered | pet-owner (611) | merged #611 | no (fake suite only) | Level and size growth only. Revive on rest, cleansing and carry weight not covered. |
| Addendum to F: companions leave; DLC separate save | Partial | dlc-import (main); dlc-missing-guest, story-guest-leaves, companion-away (611) | main; merged #611 | no (fake suite only) | DLC import is the host's (main). Companions leaving on their own has no rule in the wiki and is only partly covered. |

## game-data-scan.md (with PR 613 items)

| Item (doc ref + short name) | Status | Covered by (switch / scenario / PR#) | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| Scan 1 script zones fire per copy | Covered | zonehost (switch, opt-in, must match), zone-edge (branch only) | main | no (fake suite only) | Host decides enters and exits; the switch and scenario exist on #614 (merged). |
| Scan 2 cutscenes run per copy | Covered | scenesteps, cutscene-steps (branch); cutscene scenario on main | main | cutscene: FAILED runs D, F | Host steps and random values to joined copy; mechanism is not on main. |
| Scan 3 map-object uses by player 2 | Covered | clickhost, p2-lever (branch) | main | no (fake suite only) | Direct non-rolling uses sent to host as local.interact; not on main. |
| Scan 4 script units and summon pools | Partial | scriptunits, spawn-onesided, script-lists (main); pairclosest, poolsync, pool-wave (#619) | main; merged #619 | script-lists: passed run E (smoke) | Main gives script units host ids; pool membership copied on #619 (merged). |
| Scan 5 state on non-party units | Partial | npccheck, bot npc-print (#619, report only) | merged #619 | no (fake suite only) | Report-only; hidden units and faction changes are not copied; no scenario. |
| Scan 6 buff and item triggers skipped on joined copy | Partial | healthtrig switch (main) for four level triggers; healthtrig scenario only on #606 draft | main; merged #606 | no (fake suite only) | Buff-trigger actions (counter-buffs, resources) not carried; onhit-proc not written. |
| Scan 7 the kingdom | Partial | kingdom, kingdomhold (main); kingdom-day, ch2-kingdom-day, ch2-kingdom-events (main); kingdom-auto, kingdom-weeks (#617) | main; merged #617 | partly: kingdom-day parts ran in an earlier pass; ch2 scenarios never (runs A-C; not rerun in D-F) | Plain values repaired in place; events and buildings still by host save. |
| Scan 8 random picks in scripts and effects | Partial | scriptrolls (main); savebuffhost extended to ContextActionSkillCheck and Demoralize (#619) | main; merged #619 | no (fake suite only) | Conflict between PROGRESS and HANDOFF on script-roll; rng-gens not extended. |
| Scan 9 story travel not on guarded list | Covered | scripttravel (main); IL read in #619: no new entries needed | main; merged #619 | no (fake suite only) | Unnamed actions do not load areas, per #619 IL reading. |
| Scan 10 party changes by the story | In progress | partyask, repairparty, repairroster, partymemory (main); companion-away, forced-party-two, story-guest-leaves (#611); detach-reattach-owner (#638) | main; merged #611; open #638 | no (fake suite only) | Detach-and-reattach ownership scenario not written. |
| Scan 11 items and inventory events | Partial | itemtrig switch (#619); rewardhost (main) | main; merged #619 | no (fake suite only) | ItemTrigger skipped on joined copy and run once at host moment; no item-trigger scenario. |
| Scan 12 rest, time and camp from scripts | Partial | clock, clockjump, camp hooks (main); ch2-camp-rest (main, never run); camp-meal, rest-fatigue, time-weather-leg (#609) | main; merged #609 | no (fake suite only) | Bot scenarios on #609 not compiled against the game. |
| Scan 13 forced UI on joined copy | Partial | storybox (main) for message boxes; vendorstock, vendorprice (main) for trade | main | no (fake suite only) | Two local-only triggers left as is (no type trees); ShowTutorial (77 uses) not addressed. |
| Scan 14 dungeon DLC | Partial | IL read in #619 (seed in save, stage initialised on first load only) | merged #619 | no (fake suite only) | No DLC-save scenario written; deeper-stage boons not tested. |
| Scan 15 conversations and books | Covered | dlgdecide (main); book-event, dialog-check-decide (main); five dialog scenarios (#616) | main; merged #616 | dialog-check-decide: FAILED runs E, F; book-event: passed run F | Relayed answers and checks; #616 adds more dialogue cases. |
| Scan 16 flags, quests, romance | Covered | repair-party, repair-levels, repair-roster, quest-deadline (main); deadline-ladder, chapter-strand (#621) | main; merged #621 | quest-deadline: passed run E (4 steps skipped, no deadline objective) | Romance counters are a separate item (see L26). |
| Scan 17 traps | Covered | traps, field-traps* (main) | main | no (fake suite only) | Trap effects shown and results copied from host. |
| Scan 18 cosmetic and per-player only | In progress | achievements-copy (#633) | open #633 | no (fake suite only) | Achievements unlock per copy only when its own trigger ran; low risk; doc suggests no scenario. |
| Gap: field values not readable | Uncovered | none (no type-tree reader on any branch) | none | no (fake suite only) | Needs a type-tree reader or in-game field logging; brief's remaining-gaps thread not found on any branch. |
| Gap: area-level placement | In progress | area-parts, tools/game-data-scan/areas.py (#641) | open #641 | no (fake suite only) | Build settings naming level scenes not read; no branch mentions it. |
| Gap: code paths outside content types | Partial | docs/research/rng.md and scripted-actions.md (main); not a scenario | main | no (fake suite only) | Other research docs own this; no scenario maps to it here. |
| PR 613 E17 Ancient Curse calendar, branch choices | Partial | clock, clockjump, questclock, kingdomhold (main); ch2-kingdom-day, ch2-kingdom-events | main | no (fake suite only) | ch2-taxes-alignment (alignment-forced guest) not written. |
| PR 613 E18 companion-presence gates | In progress | repairparty, repairroster, partyask, influencecheck (main); repair-party; gate-area-needs-companion (#635) | main; open #635 | no (fake suite only) | gate-area-needs-companion not written. |
| PR 613 E19 save state differs per copy | Partial | skipautosave, savedelta, buffparams, savebuffhost, diskroom, readysave (main) | main | buffparams: passed run F | reload-modifier-count not written. |
| PR 613 E20 turn-based initiative and surprise round | In progress | turns, tbhost (main); tb-join, turns scenarios; tb-surprise-round (#635, #645) | main; open #635, #645 | no (fake suite only) | Order and mode covered; initiative and surprise rolls per copy not compared; tb-surprise-round not written. |
| PR 613 M34 Hour of Rage alliance choice | In progress | choice-alliance (#623); kingdom, dlgdecide (main); build-ch4-rage-end (#642) | main; merged #623; open #642 | no (fake suite only) | alliance-projects list check not written. |
| PR 613 M35 event on leaving a dungeon | In progress | choice-exit-event (#623); dlcimporthost, dlc-import, questclock (main); build-ch3-tomb-exit (#642) | main; merged #623; open #642 | no (fake suite only) | DLC flag and clock cases on #623 (merged). |
| PR 613 M36 alignment-keyed faction quests | In progress | choice-faction (#623); build-ch3-renown (#642) | merged #623; open #642 | no (fake suite only) | Alignment not in state check; choice-print reads it (#623). |
| PR 613 M37 companions removed or returned by event | Covered | choice-unrecruit (#623); repairroster, party-change (main) | main; merged #623 | party-change: passed run E | unrecruit-return (8-day re-recruit) not written. |
| PR 613 L25 hard day deadlines, DLC-enable days | In progress | quest-deadline (main); deadline-ladder (#621); deadline-ladder-late (#646) | main; merged #621; open #646 | quest-deadline: passed run E (4 steps skipped, no deadline objective) | Warning-day case (late-deadline-warning) not written; DLC enable days have no table. |
| PR 613 L26 romance counters gate late scenes | In progress | romancecheck switch, romance-counter-sync (#622); romance-cutoff (#643) | merged #622; open #643 | no (fake suite only) | Counter values now named in state check on #622. |
| PR 613 L27 kingdom event roll at finish | In progress | kingdom, kingdomhold (main); ch2-kingdom-events (main, never run); kingdom-weeks (#617); kingdom-finish (#633) | main; merged #617; open #633 | no (fake suite only) | Roll-at-finish and reload rule not tested; event-roll-finish not written. |
| PR 613 L28 Ravaged Capital random allies | In progress | scriptrolls, scriptunits (main); random-ally-arrival (#622); build-ravaged-capital (#642) | main; merged #622; open #642 | no (fake suite only) | Real arrival needs a Ravaged Capital save; fake-game scenario only. |
| PR 613 wiki G game-over calendar | Partial | questclock, hostgameover, showgameover (main); deadline-ladder (#621) | main; merged #621 | no (fake suite only) | Ladder scenario on #621; trigger-less start days unresolved. |
| PR 613 wiki H quests, skill checks, chapter order | Partial | repair scenarios (main); chapter-strand (#621) | main; merged #621 | no (fake suite only) | Stranded-quest comparison on #621. |
| PR 613 wiki I companion-gated rows | Partial | repairroster, repairparty (main); advisor-row (#611) | main; merged #611 | no (fake suite only) | Regent-loss case on #611 (merged). |
| PR 613 wiki J irreversible choices | Partial | storybox, kingdomhold (main); choice-* (#623) | main; merged #623 | no (fake suite only) | kingdom-chain (exclusive project cancel by joined player) not written. |
| PR 613 wiki K weekly and monthly kingdom randomness | Partial | kingdom-day, ch2-kingdom-day (main); kingdom-weeks (#617) | main; merged #617 | no (fake suite only) | Weeks test on #617 (merged). |
| PR 613 wiki L claimed region state | Partial | mapcheck, encounterfollow, combatcheck (main); map-encounter | main | no (fake suite only) | Region-claim scenario (kingdom-chain) not written. |
| Addendum early item 2 (checks, Stag Lord's Fort numbers) | In progress | ch1-fort-checks (#635) | open #635 | no (fake suite only) | Fact (DCs) only; checkable only by a game run. |
| Addendum early item 3 (clock, day-90 outcome) | Not coverable | none | none | no (fake suite only) | No source for the outcome; needs a game run or a source. |
| Addendum early item 4 (kingdom events, advisor rolls visible) | Partial | kingdom, ch2-kingdom-events (main); kingdom-auto (#617) | main; merged #617 | no (fake suite only) | Advisor-resolved events on #617 (merged). |
| Addendum early item 5 (camp, rest; healing touch hang) | Uncovered | none | none | no (fake suite only) | Fixed bug (2.0.5); no scenario names charged healing touch rest. |
| Addendum early item 6 (bandit flees and sounds alarm) | In progress | ch1-stag-lord-wine (#635) | open #635 | no (fake suite only) | Fight-script alarm case not named by any scenario; spawn-fight is adjacent only. |
| Addendum early item 10 (DLC unavailable until game loaded) | Covered | dlcimporthost, dlcitems, dlc-import (main) | main | no (fake suite only) | DLC availability on joined copy covered by switches. |
| Addendum early item 11 (three-way envoy choice, end of ch1) | Uncovered | none (no envoy scenario in main or #623 names) | main; merged #623 | no (fake suite only) | Choice names on #623 do not include the envoy choice. |
| Addendum early item 14 (kingdom destroyed during transition crash) | Partial | hostgameover, showgameover (main) | main | no (fake suite only) | Game-over shown; the area-transition crash case is not tested. |
| Addendum early item 16 (old bugs list) | Uncovered | none | none | no (fake suite only) | Listed, not triaged into scenarios. |
| Addendum middle item 1 (countdown to throne room) | Partial | deadline-ladder (#621) | merged #621 | no (fake suite only) | Exact days from throne-room page; ladder on #621. |
| Addendum middle item 5 (Hour of Rage 13 sequential fight) | Uncovered | none | none | no (fake suite only) | Sequential fight not named by any scenario. |
| Addendum middle item 6 (Chase my Shadow timing) | In progress | day-triggered-talk (#634) | open #634 | no (fake suite only) | Timing from one page, unverified; no scenario. |
| Addendum middle item 7 (raven: refuse the name) | Uncovered | none (choice-print on #623 reads flags only) | merged #623 | no (fake suite only) | Choice not named by any scenario on main or #623. |
| Addendum middle item 8 (book events, Trial of Strength) | Covered | book-event (main) | main | book-event: passed run F | Check values come from one wiki page; unverified. |
| Addendum middle item 9 (Coronation event) | Partial | kingdom-coronation extended (#617) | merged #617 | no (fake suite only) | Loyalty and event on #617. |
| Addendum middle item 12 (irreversible choices, Vordakai remains) | Partial | choice-* (#623) | merged #623 | no (fake suite only) | Remains and soul jars not named by any choice scenario. |
| Addendum middle item 15 (Shrewish Gulch escape check) | Uncovered | none | none | no (fake suite only) | Automatic check escape not named by any scenario. |
| Addendum middle items 18 and 32 (party-gated quests) | Partial | repairparty, repairroster (main); advisor-row (#611) | main; merged #611 | no (fake suite only) | Gated quest outcomes not scenario-tested. |
| Addendum middle item 25 (timed buffs, Vordakai cutscene) | Partial | cutscene-steps (#618) for cutscene part | merged #618 | cutscene: FAILED runs D, F | Buff timing during the cutscene not covered. |
| Addendum late item 3 (House, mist trips toggle world state) | Uncovered | none | none | no (fake suite only) | Mist trips not named by any scenario. |
| Addendum late item 6 (companion fates, Pludok death) | Uncovered | none | none | no (fake suite only) | Diplomacy path ending in a death; late save needed. |
| Addendum late item 7 (kingdom clock: curse timer 15 days) | Partial | deadline-ladder (#621) | merged #621 | no (fake suite only) | Curse timer is a deadline; #621 covers the ladder. |
| Addendum late item 7 (curse tiers, d20 auto-miss) | In progress | curse-buff (#641); lantern-curse-rolls (#654) | open #641, #654 | no (fake suite only) | Curse roll effects on d20 not named by any scenario. |
| Addendum late item 8 (Irovetti, two Pitax Wardens) | In progress | irovetti-forms (#649) | open #649 | no (fake suite only) | Late-chapter story fight; needs a late save and story choices. |
| Addendum late item 9 (Nyrissa fight numbers) | In progress | nyrissa-forms (#649) | open #649 | no (fake suite only) | Late-chapter fight; needs a late save. |
| Addendum late item 10 (Lantern King clones, Battle of Words) | In progress | pairclosest (#619) for clones; dialogue part not covered; lantern-forms (#649); ch7-lantern-clones, ch7-word-battle (2026-12-08, never run) | merged #619; open #649 | no (fake suite only) | Clone pairing on #619; Battle of Words not scenario-tested. |
| Addendum late item 11 (skill-check chains, Rushlight) | Partial | dlgdecide (main); dialog-check-chain (#616) | main; merged #616 | no (fake suite only) | Chain case on #616 (merged). |
| Addendum late item 22 (Varnhold's Lot separate save) | Partial | dlc-import, dlcimporthost (main) | main | no (fake suite only) | Separate DLC save needed for the full chain. |
| Addendum wiki A (events fixed when finished) | Partial | kingdom, kingdomhold (main); kingdom-weeks (#617) | main; merged #617 | no (fake suite only) | Same as L27: finish-time roll not tested. |
| Addendum wiki item 4 (per-quest deadline warnings) | Partial | quest-deadline (main); deadline-ladder (#621) | main; merged #621 | quest-deadline: passed run E (4 steps skipped, no deadline objective) | Warnings that depend on a companion on #621 (merged). |
| Addendum wiki C (artisan delivers at kingdom day timer) | Partial | kingdom-artisans, kingdom-artisan-gift words; -artisan scenario (#617) | merged #617 | no (fake suite only) | Artisan timer case on #617 (merged). |
| Addendum wiki 8/F (romance counter names) | Partial | romancecheck (#622) | merged #622 | no (fake suite only) | Counter names read on #622. |
| Addendum wiki 9/F (pet revives on every rest) | Uncovered | pet-owner (#611) covers owner's player and level-up, not revive | merged #611 | no (fake suite only) | Revive-on-rest not named by any scenario. |
| Addendum wiki F (companion leaving) | Partial | story-guest-leaves (#611) | merged #611 | no (fake suite only) | Leaving-companion case on #611; no companion-leave rule on the wiki. |


## blueprint-scan-random.md (PR 654, open: dice and random picks; added since the audit)

| Item (doc ref + short name) | Status | Covered by (switch / scenario / PR#) | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| R1 Lantern King curse rewrites d20s (ModifyD20) | In progress | curse-buff (#641); lantern-curse-rolls, switch d20chance (#654); lantern-forms (#649) | open #641, #649, #654 | no (fake suite only) | Switch d20chance is on #654 only. Chapter 7 final fight; never run. |
| R2 RandomAction inside area-effect rounds (Wild Gaze) | Partial | scriptrolls (main); gaze-random-pick suggested, not written | main | script-roll: passed run E | Run-count keying per element not exercised. |
| R3 Random-encounter area scripts roll composition | Partial | encounterfollow (main); map-encounter (main) | main | map-encounter: passed 0.8.7 | re-trader-pick not written. |
| R4 Camping tasks roll skills (hunt, build, cook) | Partial | camp-meal, camp-watch (#609); camp-hunt-roll suggested, not written; rest-resources (#633) | merged #609; open #633 | no (fake suite only) | Whether the joined copy rolls its own hunt or cook is unread. |
| R5 Rules with a roll and no hook (SR, dispel, stabilise, weapon procs) | Partial | attackhost, savebuffhost (main); dispel-sr-roll suggested | main | no (fake suite only) | Each needs its own hook; none written. |
| R6 Random area-effect picks (gazes, storm calls) | Partial | areahost (main); storm-call-pick suggested | main | no (fake suite only) | Display-level risk; low. |
| R7 Dialogue random picks (CueSelection, CharacterSelection, barks) | In progress | dlgdecide (main); random-pick-name (#636) | merged main; open #636 | no (fake suite only) | Random-strategy cues not dumped yet (bp-dump asked). |
| R8 Loot rolled on the joined copy | Partial | lootlists, lootwait (main); loot-chest, loot-differs (main) | main | loot-chest: passed 0.8.8 | spawned-body-loot not written. |
| R9 Dungeon DLC random source (stages, traps, chests) | Uncovered | none | none | no (fake suite only) | dungeon-deeper not written; needs the DLC. |
| R10 Non-party movement rolls (roaming units) | Partial | motion, glide (main) | main | motion: yes, run A | Snapshots make positions follow the host; add roaming units to glide. |
| R11 Kingdom rolls (SkipRoll, event margins, stat checks) | Partial | kingdom-roll, kingdom-projects (#617) | merged #617 | no (fake suite only) | kingdom-resolve-p2 (player 2 resolves an event) not written. |

## blueprint-scan-state.md (PR 657, open: timers and copy-local state; added since the audit)

| Item (doc ref + short name) | Status | Covered by (switch / scenario / PR#) | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| S1 Scene sets chosen per copy at area load (dynamic entries) | In progress | dlc-scene-capital (#657, reads by eye) | open #657 | no (fake suite only) | dynscene-dlc and dynscene-companion need a scenes-print word; not written. |
| S2 DLC ownership read by area, kingdom and upgrade logic | In progress | dlcsave, dlcitems, dlc-missing-guest (main); dlc-flag-guest (#643); dlc-scene-capital (#657) | merged #611; open #643, #657 | no (fake suite only) | Nothing follows the DLC difference into scene sets or cutscene triggers. |
| S3 TimeSkip run by each copy | Uncovered | none (clock-jump covers the behind direction only) | main | no (fake suite only) | clock-client-ahead needs clock-ahead allowed on a joined copy. |
| S4 Time-of-day triggers fire on each copy's own clock | Uncovered | none | none | no (fake suite only) | zone-night and tavern-24 need saves and a date-set word. |
| S5 Area-load triggers read state before the copy has caught up | Uncovered | none | none | no (fake suite only) | seen-cues needs a bot word (dialoghist-print). |
| S6 Rest and camp scripted per area (OverrideCampingAction) | Partial | camp-ambush, camp-jobs (main); camp-meal (#609) | merged #609 | no (fake suite only) | Town camps (camp-town) not written. |
| S7 Area effects: per-round and enter/exit actions, permanent buffs | Partial | area-follow, areahost (main) | main | area-follow: yes, run A | Permanent area buff at the area edge not covered. |
| S8 Conditions on what this copy sees (PerceptionTrigger) | Uncovered | none | none | no (fake suite only) | perception-trigger not written. |
| S9 Local UI actions in game actions (ShowPartySelection) | Uncovered | none | none | no (fake suite only) | party-selection-gate needs saves. |
| S10 Kingdom-day conditions in area triggers | Partial | kingdomhold, hostwindows (main) | main | no (fake suite only) | Kingdom buffs added by area triggers not compared. |
| S11 Group size and companion checks (CompanionInParty) | Partial | repairroster (main); summon-party (#655) | main; open #655 | no (fake suite only) | In-between party states at area load not covered. |

Row S12 of that scan (settings and difficulty) found nothing in the data and is not listed. PR 633's `coverage-late-wiki-scan.md` maps existing rows, it adds no new risks.

## walkthrough-fifth-pass.md (fifth pass, 2026-12-08: wiki data read through the built-in browser; R1 to R23)

Statuses are assigned from `docs/generated/features.md` and the scenario list on main, not from a run. None ran in the game.

| Item (doc ref + short name) | Status | Covered by (switch / scenario / PR#) | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| R1 staged and multi-wave encounters | Partial | encounterfollow, spawnpace, campunits | main | no | no scenario counts waves; `encounter-waves` |
| R2 camp-ambush group sizes are ranges | Partial | camp-ambush, campunits | main | no | `camp-ambush-sizes` |
| R3 flag-gated special encounters | Partial | encounterfollow, repair | main | no | `special-encounter-gate` |
| R4 world-map Perception DC and claimed-region halving | Partial | map-encounter, encounterfollow | main | no | halving not checked; `encounter-region-claimed` |
| R5 book-event check chains (same skill, rising DC) | Partial | dlgdecide, dialog-check-chain, dialog-check-twice | main | no | `bookevent-escalation` |
| R6 book-event flags and once-only locks | Partial | repair, hostlists | main | no | `bookevent-flags` |
| R7 Rushlight result sets the war timer (240/210/150) | Uncovered | none | none | no | Calendar omits this ladder; `war-timer-result` |
| R8 kingdom event expiry and per-day stat loss | Partial | kingdom, kingdomhold, kingdom-finish | main | no | `kingdom-expiry` |
| R9 advisor choice and DC +3/+4 per advisor | Partial | kingdom-advisor-quit, kingdom-roll | main | no | `kingdom-advisor-pick` |
| R10 errand failed by its parent's choice | Partial | chapter-strand, questclock | main | no | `errand-expiry` |
| R11 curse chapter rules (no level-up, 6-hour portal texts) | Partial | levelcheck, clock | main | no | needs a ch6 fixture; `curse-levelup` |
| R12 Varnhold's Lot as its own campaign with save import | Uncovered | none | none | no | needs two DLC saves; `dlc2-import` |
| R13 Beneath The Stolen Lands floor unlock timers | Uncovered | none | none | no | `dlc3-floor-open` |
| R14 Sound of a Thousand Screams companion tests | Not coverable | none | none | no | needs a chapter 7 fixture |
| R15 repeatable XP line (So Shall You Reap) | Partial | dlgdecide, partyxp | main | no | `dialog-repeat-xp` |
| R16 known game bug: Trickery DC 50 Rushlight check | Not coverable | none | none | no | add to a known-differences list; not a mod bug |

| R17 Lantern King as five unit blueprints | Partial | spawnpace, scriptrolls, dlgdecide; ch7-lantern-clones | main | no | needs ch7 fixture; `lantern-phases` |
| R18 Nyrissa Call Minions picks 2-3 of 8 summons | Partial | summon-owner (failing runs D-F), scriptrolls | main | no | `nyrissa-minions` |
| R19 ignored problem copies an advisor's failure; BP and Unrest at once | Partial | kingdom, kingdomhold | main | no | `kingdom-ignored` |
| R20 endings from hidden conditions, game ends ch6 or ch7 | Partial | showgameover; epilogue-end (Won copied: gameover-won), ch7-prize-choice, ch7-curse-deadline (2026-12-08, never run) | main | no | needs ch7 fixture; `ending-slides` |
| R21 hidden and repeated-skill checks in one conversation | Partial | dialog-check-chain, dlgdecide | main | no | `dialog-hidden-checks` |
| R22 kingdom projects: timed, exclusive pairs, region claims | Partial | kingdom-projects, kingdomhold | main | no | `kingdom-project-exclusive` |
| R23 advisor stat from the advisor's own ability scores | Partial | kingdom, levelcheck | main | no | `advisor-stat-shift` |

These 23 rows are not in the totals above (283 rows); they would make it 306. Data behind them is in `fifth-pass/`.
