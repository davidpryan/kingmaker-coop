# Risk coverage audit (2026-12-07)

Read-and-document only. Every risk item in `docs/risks/` (walkthrough-early, -middle, -late, wiki-systems,
game-data-scan including the fourth-pass items of PR 613) checked against main, the open PRs 606-626 and the scenario
headers. Nothing here ran; "covered" means a switch, fix or scenario exists, not that it passed in the game.

## Totals

| Status | Rows |
|---|---:|
| covered | 31 |
| in-progress (owned by a thread still working) | 56 |
| partial (part covered, part not) | 104 |
| uncovered (coverable from code, nothing addresses it) | 61 |
| not-coverable (needs saves, human choices or game-side data we lack) | 9 |

Rows are items, their "suggested scenario" lines and addenda. The same risk can appear in two documents, so the counts
are rows, not unique risks. Run-in-game column: only what PROGRESS.md/HANDOFF.md record; otherwise "no (fake suite only)".

## Caveats

- Update 2026-12-08: the PR-state column of the rows below was refreshed against GitHub (606, 609, 611, 614-619, 621-626 are merged). Statuses were not re-audited: a row still reads "partial" or "in-progress" until someone checks that its scenario now exists on main and ran.

- Almost every switch and scenario a "covered" or "in-progress" row names is on an **open PR** (606, 609-611, 614-619,
  621-626), not on main. Until the merge queue clears, main holds none of it.
- Rows marked covered by 617/623 need owner-made fixtures (ch2-curse, ch3-tomb-exit, ch3-renown, ch4-rage-end) that are
  not in the repo; they cannot run yet. Late-chapter rows (Day 1000+, Ravaged Capital, Nyrissa) need late-chapter saves.
- HANDOFF.md and PROGRESS.md disagree on whether `script-roll` and `save-game-auto` ran in the game; the tables follow PROGRESS.
- In-progress owners: kingdom risks part two (PR 617), combat dice (PR 626: Raise Dead, initiative), respec ownership fix
  (no PR yet), trigger zones (614), cutscene timing (618), player 2 map clicks (615), remaining game-data-scan gaps (619 does rows 4-14).

## Uncovered, by name

Early (walkthrough-early): prologue-join-by-dialog; prologue hallway-trap; Akiros fixture at Thorn Ford; ch2-region-claim-skip;
ch2-audience-stuck; camp-cutscene-interrupt; Oleg's defence and Stag Lord mid-fight joiners; prologue-split-travel;
ch1-end-chapter-switch; ch1-thylacine-fork; jaethal-quest-needs-party; ch1-stag-lord-choice; key-companion-death;
ch2-taxes-alignment; gate-area-needs-companion; tb-surprise-round; Stag Lord's Fort DCs and patch drift; bandit alarm, poisoned wine,
owlbear swap; Ch1 envoy choice, Dovan, cartloads.

Middle: held-switch; boss-phase; boss-leaves; crowd-allies; random-pick-name; duel-lock; book-chain; npc-brawl; proximity-buff;
arena-teleport; day-triggered-talk; companion-required; quest-order; berserk-round; tb-scripted; size-change; candle-puzzle;
kingdom-interrupt; edge-split; rejoin-in-dungeon; portal-oneway; post-Coronation attribute check; Hour of Rage outcome by time or route;
Chase my Shadow day-725 timing; Shrewish Gulch companion-death check.

Late: event-roll-finish (forced seed, reload before finish).

Wiki: per-quest warnings depending on companions agreeing, and AND/OR faults in "Fails" events (item 4 addendum).

Game-data scan: row 18 (achievements per copy); field values unreadable (no type-tree reader); area-level placement unknown;
plus PR 613 addenda: charged healing touch on rest, Pludok death, House mist trips, curse tiers on d20 rolls, raven name refusal,
old-bugs list, pet revives on rest.

## Not coverable from code

ch3-kingdom-queue and throne-queue (need an owner-made chapter 3-4 save); late-deadline-warning and other Day 1000+ rows
(no late save); three late rows needing Ravaged Capital, Nyrissa or Irovetti fixtures; four scan rows (see its table).
Items the coordinator named as human-only (kingdom displeasure counter, story dialogue answers) are flagged "partial"/"not-coverable" in the tables where the sweeps found them.


## walkthrough-early.md

| Item (doc ref + short name) | Status | Covered by (switch / scenario / PR#) | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| 1. Party composition by alignment dialogue | partial | party-ask, party-ask-out, repair-party, repair-roster, party-notes (partyask, repairparty, repairroster, partynote); dialog-gated-answer (#616) | merged; #616 open | yes, party-ask runs B and E (pass); story joins no | Recruits tested by shortcut, not the story's own joins. Alignment-gated answers untested. |
| 2. Skill checks in conversations and scripts | partial | dialog-check-decide, script-roll, script-lists, influence-check (main); dialog-check-chain, dialog-check-twice (#616) | merged; #616 open | yes, script-roll passed 0.9.2; dialog-check-decide skipped run B, traced run F | script-lists is smoke only. Hallway traps and Akiros branch untested. |
| 3. Global day clock, deadlines, time-skips | partial | clock, clockjump, questclock, hostgameover (main); clock-jump, quest-deadline, interchapter (main); deadline-ladder, chapter-strand (#621); deadline-rest (#609) | merged #621, #609 | yes, clock-jump passed 0.9.2; quest-deadline run C (fixed) | Day-90 outcome unsourced. Region-claim skip not tested. |
| 4. Kingdom events, dice, advisors, audiences | in-progress | kingdom, kingdomhold, hostwindows (main); kingdom-auto, kingdom-roll, kingdom-advisor-quit, kingdom-chain (#617) | merged #617 (kingdom thread still working) | partly: kingdom-day, kingdom-screen, kingdom-view ran 0.8.7; ch2 never | Stuck audience card after reload has no scenario. |
| 5. Camp, rest, camp ambush | partial | camp-ambush, camp-jobs, camp-ask, rest-encounter, ch2-camp-rest (main); camp-meal, camp-rations, camp-watch, rest-fatigue, encumbrance, deadline-rest (#609) | merged; #609 open | yes, camp-ask passed 0.8.8; rest. others no | Hunt and cook rolls now in #609. Cutscene during rest and companion camp abilities uncovered. |
| 6. Scripted fights, reinforcement waves, boss phases | partial | healthtrig (switch on main; scenario #606); pool-wave (#619); fight, pit, spawn-fight (main) | merged #606, #619 | yes, spawn-fight passed 0.8.7; pit failed r92a | Stag Lord joiners, Oleg's defence, Tartuccio waves have no scenario. |
| 7. Cutscenes, forced travel, chapter switches | in-progress | cutscene, script-teleport, interchapter (main); cutscene-steps (#618, scenesteps) | merged #618 (cutscene timing thread) | yes, script-teleport 11/11 0.8.8; cutscene passed 0.8.7 | Real chapter switch and prologue split travel untested. |
| 8. World-map travel, hex exploration, random encounters | partial | maptravel, encounterfollow (main); map-travel, map-encounter, ch2-map-travel (main); time-weather-leg (#609) | merged; #609 open | yes, map-encounter passed 0.8.7 (real random encounter) | Scripted "random" fight not told apart from rolled. Thylacine fork not written. |
| 9. Companion quests gated on party membership | partial | dialog-gated-answer (#616); advisor-row, companion-away (#611) | merged #616, #611 | no (fake suite only) | Quest starts gated on party membership have no scenario. |
| 10. DLC-gated content differs between copies | partial | dlc-import, dlcimporthost (main); dlcitems (switch on main, scenario #606); dlc-missing-guest (#611) | merged #606, #611 | no (fake suite only) | Kaessi and Tenebrous Dreams quest gating untested. |
| 11. Moral choices that rewrite later options | partial | storybox, dialog-crossed (main); choice-alliance, choice-faction, choice-unrecruit, choice-exit-event, choice-curse-branch (#623) | merged; #623 open | yes, story-box passed 0.8.7 | Stag Lord four-way choice and Dovan outcome not covered. |
| 12. Order-dependent quests, area-visit order | in-progress | area-follow, areahost (main); zone-edge (zonehost, #614) | merged; #614 open (trigger zones thread) | yes, area-follow run A (rerun pending) | Quest side effects of arrival-triggered scripts still untested. |
| 13. Traps, hidden objects, puzzles, secret doors | partial | traps, field-trap-hunt, field-traps* (main); p2-lever (clickhost, #615) | merged; #615 open | yes, traps skipped 0.8.8 (no trap in reach) | Statue puzzle and secret doors not covered. Player 2 clicks owned by #615. |
| 14. Game-over conditions | partial | hostgameover, showgameover, party-wipe, deaths-door, quest-deadline (main); deadline-ladder (#621); kingdom-gameover (#617) | merged #621, #617 | yes, party-wipe run C; deaths-door passed 0.8.7 | No scenario for a key companion dying. |
| 15. Vendors, loot, mercenaries | partial | vendor, vendor-price, sell-table, mercenary-ask, stash-put, loot-chest, loot-differs (main) | merged | yes, loot-chest, loot-differs, stash-put passed 0.8.8 | Gold-to-BP conversion (80 GP each) not covered by any scenario. |
| 16. Known 1.0.x-era bugs (changelog) | partial | respec, reload-state (#611); respec ownership fix (thread, in progress) | merged #611 | no (fake suite only) | Most listed fixes (Jaethal skeletons, Kergan dialogue, Linzi teleport) have no scenario. |
| 17. Ancient Curse calendar, exclusive Ch2 choices | partial | clock, questclock, kingdomhold (main); choice-curse-branch (#623); kingdom-weeks (#617); deadline-ladder (#621) | merged #623, #617, #621 | no (ch2 kingdom scenarios never run) | Problem with Taxes branch and alignment-dependent options uncovered. |
| 18. Companion-presence gates, controlled list | partial | repairparty, repairroster, partyask, influencecheck (main); advisor-row, companion-away, story-guest-leaves (#611) | merged; #611 open | no (fake suite only) | Entering companion-gated areas with split ownership not tested. |
| 19. Save and load state that differs per copy | partial | savedelta, save-load-cross, buffparams, item-enchant (main); reload-state (#611) | merged; #611 open | yes, save-load-cross passed 0.8.7 | Save DCs, portrait and capital-roster save fixes have no scenario. |
| 20. Turn-based initiative and surprise round | in-progress | turns, tb-join, host-turns (main); initiative and Raise Dead in combat dice (#626, still to cover) | merged; #626 open | no (host-turns needs two accounts) | Surprise round not named by any scenario. |
| S: 1 prologue-join-by-dialog (item 1) | uncovered | none | none | no (fake suite only) | Needs a prologue save; nothing written. |
| S: 2 prologue hallway-trap scenario (item 2) | uncovered | none | none | no (fake suite only) | Needs skill-check object and trap near both copies. |
| S: 2 fixture Akiros branch at Thorn Ford (item 2) | uncovered | none | none | no (fake suite only) | Needs Thorn Ford fixture; not written. |
| S: 3 ch2-region-claim-skip (item 3) | uncovered | none | none | no (fake suite only) | Clock, BP and pending events after the skip not asserted. |
| S: 4 ch2-event-expiry (item 4) | in-progress | kingdom-auto (#617) covers advisor resolution; expiry comparison not confirmed | merged #617 | no (fake suite only) | Owned by kingdom thread; check once #617 merges. |
| S: 4 ch2-audience-stuck (item 4) | uncovered | none | none | no (fake suite only) | Reload with open audience card not written. |
| S: 5 camp-cook-hunt (item 5) | covered | camp-meal (#609) | merged #609 | no (fake suite only) | Hunter and cook roles; food and buff comparison unconfirmed. |
| S: 5 camp-cutscene-interrupt (item 5) | uncovered | none | none | no (fake suite only) | Cutscene during first rest not written. |
| S: 6 healthtrig scenario (item 6) | covered | healthtrig.txt (#606; switch on main) | merged #606 | no (fake suite only) | Scenario exists only on #606; PR needs a Mac build. |
| S: 6 Oleg's defence and Stag Lord mid-fight joiners (item 6) | uncovered | none | none | no (fake suite only) | Needs Ch1 fixtures; not written. |
| S: 7 prologue-split-travel (item 7) | uncovered | none | none | no (fake suite only) | Forced travel after prologue not written. |
| S: 7 ch1-end-chapter-switch (item 7) | uncovered | none | none | no (fake suite only) | Real chapter switch; mid-cutscene-chapter-switch not on any branch. |
| S: 8 ch1-thylacine-fork (item 8) | uncovered | none | none | no (fake suite only) | Not written. |
| S: 9 jaethal-quest-needs-party (item 9) | uncovered | none | none | no (fake suite only) | Not written. |
| S: 10 DLC join check, one copy lacks DLC (item 10) | covered | dlc-missing-guest (#611) | merged #611 | no (fake suite only) | Guest lacking DLC is covered; Kaessi quest gating is not. |
| S: 11 ch1-stag-lord-choice (item 11) | uncovered | none | none | no (fake suite only) | Two players click different options; not written. |
| S: 14 key-companion-death (item 14) | uncovered | none | none | no (fake suite only) | Not written; summon-death is a different case. |
| S: 17 ch2-taxes-alignment (item 17) | uncovered | none | none | no (fake suite only) | Not written. |
| S: 17 ch2-aac-day-offset (item 17) | partial | choice-curse-branch (#623) lets kingdom days pass; pending event list not asserted | merged #623 | no (fake suite only) | One-day offset check on pending events not written. |
| S: 18 gate-area-needs-companion (item 18) | uncovered | none | none | no (fake suite only) | Needs Tuskgutter's Lair fixture. |
| S: 19 reload-modifier-count (item 19) | covered | reload-state (#611) | merged #611 | no (fake suite only) | Covers modifiers applied on load; per-copy buff count to confirm. |
| S: 20 tb-surprise-round (item 20) | uncovered | none | none | no (fake suite only) | Initiative part is #626's job; surprise round not written. |
| A: item 2 addendum, Stag Lord's Fort DCs and patch DC drift | uncovered | none | none | no (fake suite only) | Needs fixture; the version guard was not checked here. |
| A: item 3 addendum, clock day-tick rules | partial | clock, questclock (main); deadline-ladder (#621) | merged #621 | no (fake suite only) | Negative BP and story timer rules not tested. |
| A: item 4 addendum, advisor visibility, mercenary advisors, stuck events | in-progress | kingdom-auto, kingdom-projects, kingdom-roll (#617) | merged #617 | no (fake suite only) | Owned by kingdom thread; mercenary-advisor case not named. |
| A: item 5 addendum, rest bugs | partial | deadline-rest, rest-fatigue (#609); rest-encounter (main) | merged #609 | no (fake suite only) | Healing-touch hang and curse at camp not covered. |
| A: item 6 addendum, bandit alarm, Stag Lord poisoned wine, owlbear swap | uncovered | none | none | no (fake suite only) | Poison choice must match on both copies; not written. |
| A: item 10 addendum, DLC items and portraits | partial | dlc-import (main); dlcitems (#606); dlc-missing-guest (#611) | merged #606, #611 | no (fake suite only) | The 2.1.7b premium-item fix has no scenario. |
| A: item 11 addendum, Ch1 envoy choice, Dovan, cartloads | uncovered | none | none | no (fake suite only) | Not written; choice-alliance is a different choice. |
| A: item 14 addendum, kingdom destroyed at area change, Troll Raids | in-progress | kingdom-gameover (#617) | merged #617 | no (fake suite only) | Owned by kingdom thread. |
| A: changelog facts bearing on 2.1.7b | partial | respec, reload-state (#611); turns (main); combat dice (#626) | merged #611, #626; turns merged | no (fake suite only) | Deal with the Devil soft-lock and controlled-list entries have no scenario. |

## walkthrough-middle.md

| Item (doc ref + short name) | Status | Covered by (switch / scenario / PR#) | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| 1 Kingdom countdown cascade after curse quest [ch3] | in-progress | ch2-kingdom-day, ch2-kingdom-events, quest-deadline, kingdom (main); kingdom-chain, kingdom-roll, kingdom-gameover, kingdom-weeks (#617) | merged #617, #621 | no (fake suite only) | Owned by kingdom thread (#617). No ch3 queue scenario; all fixtures chapter 2. |
| 2 Held and timed switches, doors splitting party | partial | traps, hostlists (main); p2-lever (#615, instant Direct click only) | merged #615 | no (fake suite only) | Held and timed switches not modelled; held-switch not built. |
| 3 Temporary companion joins, interrupts, leaves | partial | party-change, repairparty, repairroster, party-wipe (main); story-guest-leaves, forced-party-two (#611) | merged #611 | yes for party-change (0.8.9, 0.9.0: 30/30); #611 no | #611 uses dismiss (RemoveCompanion), not the story's RemoveFromParty action. |
| 4 Scripted scenes and phases inside boss fights | in-progress | cutscene (main); cutscene-steps (#618); healthtrig (#606 draft); pool-wave (#619) | merged #618, #619, #606 (draft) | cutscene: yes, run F (failed on baseline, fixed) | Cutscene timing is the in-progress part. boss-phase and boss-leaves not built. |
| 5 Hour of Rage: allied mass battle, teleports, companion leaves | partial | crowd-40, crowd-100, crowd-aoe, scripttravel, travelsave, orderhost, confusion (main); companion-away (#611) | merged #611 | crowd-delta: yes, run A; others no | Friendly NPCs in a scripted battle not covered; companion-away covers only control loss. |
| 6 Companions turn hostile or fight each other | partial | confusion, confusion-orderhost, orderhost (main); faction-swap (#611); npccheck (#619, report only) | merged #611, #619 | confusion: yes (0.8.9, 0.9.0, 0.9.2 passed); faction-swap no | Siding choice in Chase my Shadow is unread; faction-swap tests the script switch only. |
| 7 Raven and Horagnamon name demands; locked duels | partial | scriptrolls, dlgdecide, refusals, killhost (main); random-ally-arrival (#622) | merged #622 | script-roll: yes (0.8.9, 0.9.0, 0.9.2 passed) | random-pick-name and duel-lock not built. |
| 8 Illustrated book events: check chains, splits, resets | partial | book-event, interchapter, dlgdecide, scriptrolls (main) | merged | book-event, interchapter: yes, run F (passed) | book-chain not built; no one-go reset test. |
| 9 Coronation and throne-room chain | partial | storybox, dlgdecide, dlgcross, rewardhost, dialog-reward, dialog-crossed (main); kingdom-coronation (#617) | merged #617 | dialog-reward, story-box: yes, run A (failures fixed, not rerun) | Kingdom side only in #617. throne-queue not built (needs ch4 save). |
| 10 Alignment decides answers and is not compared | partial | dialog-story-state (#616, reads alignment by reflection, may SKIP); choice-curse-branch (#623) | merged #616, #623 | no (fake suite only) | State check still has no alignment line; no digest key names it. |
| 11 One-way and "cannot leave" regions, scripted teleports | partial | join-handoff-rejoin, travelsave, travelfollow, scripttravel, rescue, solobackup, script-teleport (main) | merged | no (fake suite only) | rejoin-in-dungeon and portal-oneway not built. |
| 12 Order-dependent quests and irreversible choices | partial | repair, journalrefresh, influencecheck, interchapter (main); choice-curse-branch (#623) | merged #623 | interchapter: yes, run F (passed) | quest-order not built; choice-curse-branch needs owner-made ch2-curse fixture. |
| 13 Energy drain and negative levels | covered | energy-drain, reload-state (#611) | merged #611 | no (fake suite only) | Level applied by reflection, skips if method absent. Death Ward case not scripted. |
| 14 Permanent and per-round conditions | in-progress | roundsavehost, savebuffhost, confusionhost, statdamage, buffends, buffstacks, killhost, orderhost (main); roundsave (#625); poison-stack (#626, combat dice) | merged #625, #626 | roundsave never; poison-stack not run | Combat dice thread owns the open part. berserk-round not built. |
| 15 Automatic and chained skill checks | partial | hostlists, scriptrolls, dlgdecide, inspecthost, traps, stealthhost, field-trap-hunt, dialog-check (main); dialog-check-chain, dialog-check-twice (#616) | merged #616 | dialog-check-decide: run A (failed), run F (traced to summon-owner) | Shrewish Gulch companion-death check not covered. Chain forms only if a second check exists. |
| 16 Trigger zones, provoked spawns, ambush rooms | in-progress | scriptunits, spawn-onesided, onesided, healthtrig, spawnpace, facing (main); zone-edge (#614); pool-wave (#619) | merged #614, #619 | no (fake suite only) | Zone part owned by #614. Provoked spawns and ambush waves not covered. |
| 17 NPC-versus-NPC battles and neutral actors | partial | motion, facing, onesided, scriptunits (main); npccheck (#619, report only) | merged #619 | motion: yes, run A | Neutral-against-neutral fights not covered; npc-brawl not built. |
| 18 Options gated by who is in the party | covered | dialog-gated-answer (#616); repairparty, partyask, influencecheck (main) | merged #616; merged | no (fake suite only) | Compares answer counts with and without a companion. |
| 19 Proximity-based effects | partial | combatcheck, buffends (main); buffends scenario (#606 draft) | merged #606 | no (fake suite only) | proximity-buff not built. pairclosest (#619) pairs units, not buffs. |
| 20 Payments inside conversations | covered | dialog-pay (main, from #603) | merged | no (never run) | Watches gold on both copies with a real nearby talker; never run. |
| 21 Area edges and split parties | partial | travelsave, travelfollow, scripttravel, floors, map-hop, party-ask-out (main) | merged | no (fake suite only) | edge-split not built. |
| 22 Global puzzle state | partial | object state host-owned (client-requests row B); p2-lever (#615) | merged #615 | no (fake suite only) | candle-puzzle not built. |
| 23 Gated gear and special encounters | partial | wearer, gearowner, itemanswers, encounterfollow (main switches); wearer scenario (#606 draft) | merged #606 | no (fake suite only) | Perception, alignment and Strength gates not checked. |
| 24 Throne-room interruptions during kingdom work | in-progress | kingdomhold, hostwindows, ch2-kingdom-* (main); kingdom scenarios (#617) | merged #617 | no (fake suite only) | Kingdom thread part two. kingdom-interrupt not built. |
| 25 Timed buffs | partial | buffstacks, clockjump (main); buffends (#606 draft); buff-add (#626, no scenario) | merged #606, #626 | clock-jump: yes (0.8.9 and 0.9.2 passed) | Joined-copy expiry in #606. Cutscene clock interaction not covered. |
| 26 Rations, rests and no-hunting dungeons | partial | camp-jobs, ch2-camp-rest, rest-encounter (main); camp-rations, deadline-rest (#609) | merged #609 | no (fake suite only) | Running out of rations while a P2 order waits: rations-out not built. |
| 27 Turn-based mode in scripted fights | partial | tb-join, turns, hostturns, tbhost, spawn-turns (main) | merged | no (fake suite only) | tb-scripted not built. host-turns needs two Steam accounts. |
| 28 Unique and large enemies | partial | buffparams, buffstacks, roundsavehost, crowd-aoe, facing, motion, summon-owner (main); polymorph (#611) | merged #611 | buffparams: yes, run F (passed) | polymorph covers a party member's size, not an enemy size buff. size-change not built. |
| 29 Large XP and one-time loot | covered | partyxp, lootwin, loot-differs, loot-chest (main) | merged | levelup-owner: yes (0.9.0 34/34) for XP; loot no | Chained-conversation XP check not separately built. |
| 30 Vendor and item oddities | covered | loot-differs, vendor, vendor-price, itemenchant (main); dlcitems (#606) | merged #606 | no (fake suite only) | Post-Coronation attribute check not built. |
| 31 Rushlight Tournament: chained contests, finale | partial | book-event (main); scriptrolls, dlgdecide, scripttravel | merged | book-event: yes, run F (passed) | Stage-dependent DCs and arena-teleport not built. |
| 32 Companion quests started by a day count | partial | quest-deadline, partyask, scripttravel, repairparty (main) | merged | quest-deadline: yes, run A | day-triggered-talk and companion-required not built. |
| 33 Prior-outcome combinations feeding a later scene | partial | repair, hostlists, scriptrolls (main) | merged | no (fake suite only) | Folded into quest-order, which is not built. |
| 34 Hour of Rage ending: exclusive alliance choice | covered | choice-alliance (#623); kingdom-projects (#617) | merged #623, #617 | no (fake suite only) | Needs owner-made ch4-rage-end fixture, not in repo. Alignment compare may SKIP. |
| 35 Event keyed to leaving a dungeon, DLC flags | covered | choice-exit-event (#623); dlc-missing-guest (#611); dlc-import, dlcitems | merged #623, #611; merged | no (fake suite only) | Needs owner-made ch3-tomb-exit fixture. Guest-without-DLC case in the header. |
| 36 Alignment-keyed faction quests | covered | choice-faction (#623) | merged #623 | no (fake suite only) | Needs owner-made ch3-renown fixture. Alignment is outside the state check (item 10). |
| 37 Companions removed or returned by a refused event | covered | choice-unrecruit (#623); repairroster, party-change (main) | merged #623; merged | party-change: yes (0.8.9, 0.9.0) | Normal save with a companion; 8-day return checked in #623. |
| Addendum 1 Countdown ladders (Varnhold days 510 to 690; Hour of Rage 880 to 940) | partial | deadline-ladder (#621, Troll Trouble ladder); kingdom-gameover (#617); quest-deadline (main) | merged #621, #617; merged | no (fake suite only) | Ladder mechanism covered; the Varnhold and Hour of Rage day numbers are not built. |
| Addendum 5 Hour of Rage late page: 13 groups, outcome by elapsed time or route | uncovered | none | none | no (fake suite only) | Outcome depends on time or route per copy; no scenario. |
| Addendum 6 Chase my Shadow timing (Jaethal Has News, Day 725) | uncovered | none | none | no (fake suite only) | Needs day-triggered-talk; quest body unread. |
| Addendum 7 Raven: point of no return door (The Lost Relic) | partial | dlgdecide, scriptrolls (main); random-ally-arrival (#622) | merged #622 | no (fake suite only) | Door as one-way point not tested. |
| Addendum 8 Book events: Trial of Strength, Trial by Pain, Abandoned Keep checks | partial | book-event (main) | merged | book-event: yes, run F (passed) | book-chain not built; DCs unverified. |
| Addendum 9 Coronation prerequisites and crown stats | partial | kingdom-coronation (#617); storybox, dlgdecide (main) | merged #617; merged | no (fake suite only) | Crown +6 stat check not built. |
| Addendum 12 Vordakai remains, soul jars, project gates | partial | kingdom-projects (#617); choice-curse-branch (#623) | merged #617, #623 | no (fake suite only) | Soul-jar choice not covered. |
| Addendum 15 Shrewish Gulch companion-death check | uncovered | none | none | no (fake suite only) | Source may be a mix-up with Shallow Gulch. Single roll kills a unit; no scenario. |
| Addendum 18 and 32 Party-gated quests (Lost Brother, Unbreakable Metal, Nok-Nok) | partial | dialog-gated-answer (#616); partyask, repairparty (main) | merged #616; merged | no (fake suite only) | One conversation gate tested; quest-level party gates not built. |
| Addendum 25 Cutscene counts as real time for buffs | partial | cutscene (main); cutscene-steps (#618); buffends (#606 draft) | merged #618, #606 | cutscene: yes, run F (failed on baseline) | Buff clock during a cutscene not tested together. |
| Suggested scenario (doc name) | Status | Covered by | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| ch3-kingdom-queue (item 1) | not-coverable | none | none | no (fake suite only) | Needs a chapter 3 save (owner-made fixture); none in repo. |
| held-switch (item 2) | uncovered | none | none | no (fake suite only) | No model for held switches; needs a spawnable switch. |
| story-guest-leaves (item 3) | covered | story-guest-leaves (#611) | merged #611 | no (fake suite only) | Uses dismiss, not the story's removal action. |
| boss-phase (item 4) | uncovered | none (healthtrig #606 is nearest) | none | no (fake suite only) | Spawn boss, cross threshold on host. |
| boss-leaves (item 4) | uncovered | none | none | no (fake suite only) | Scripted despawn while P2 targets the unit. |
| crowd-allies (item 5) | uncovered | none (crowd-40, crowd-100 size only) | none | no (fake suite only) | 40 friendly plus 40 hostile under AI with a wave timer. |
| companion-away (item 5) | covered | companion-away (#611) | merged #611 | no (fake suite only) | Control hold by script; P2 order refused. |
| faction-swap (item 6) | covered | faction-swap (#611) | merged #611 | no (fake suite only) | Script SwitchFactions on a P2 unit. |
| random-pick-name (item 7) | uncovered | none | none | no (fake suite only) | Conversation node picking a random party member. |
| duel-lock (item 7) | uncovered | none | none | no (fake suite only) | Locked 1v1 duel rule not modelled. |
| book-chain (items 8, 31) | uncovered | none (book-event is one page) | none | no (fake suite only) | Chain with 3+ checks and a fight branch. |
| zone-trigger (item 16) | in-progress | zone-edge (#614, P2 walks in alone) | merged #614 | no (fake suite only) | Host and P2 crossing together not covered. |
| npc-brawl (item 17) | uncovered | none | none | no (fake suite only) | Two hostile neutral factions near the party, no player order. |
| gated-answer (items 18, 23) | covered | dialog-gated-answer (#616) | merged #616 | no (fake suite only) | Compares answer counts with and without a companion. |
| proximity-buff (item 19) | uncovered | none | none | no (fake suite only) | P2 unit at 3.0 m and 3.1 m from a host unit. |
| arena-teleport (item 31) | uncovered | none | none | no (fake suite only) | Party moved into a fight area by script. |
| day-triggered-talk (item 32) | uncovered | none | none | no (fake suite only) | Talk queued by a kingdom day. |
| companion-required (items 12, 18, 32) | uncovered | none (named in #616 header; no file) | none | no (fake suite only) | Story area entered without the named companion. |
| quest-order (items 12, 33) | uncovered | none | none | no (fake suite only) | Two open quests; compare every flag. |
| throne-queue (item 9) | not-coverable | none | none | no (fake suite only) | Needs a chapter 4 throne-room save. |
| align-shift (item 10) | partial | dialog-story-state (#616) reads alignment | merged #616 | no (fake suite only) | Reads alignment; no scenario shifts it. |
| energy-drain (item 13) | covered | energy-drain (#611) | merged #611 | no (fake suite only) | See item 13. |
| check-chain (item 15) | partial | dialog-check-chain (#616) | merged #616 | no (fake suite only) | Only when a conversation offers a second check. |
| auto-check-memory (item 15) | partial | dialog-check-twice (#616) | merged #616 | no (fake suite only) | Header records no conversation found yet. |
| berserk-round (item 14) | uncovered | none | none | no (fake suite only) | Nearest-creature berserk, save DC +1 each round. |
| rations-out (item 26) | partial | camp-rations (#609) | merged #609 | no (fake suite only) | Covers no rations; not a P2 order waiting. |
| tb-scripted (item 27) | uncovered | none | none | no (fake suite only) | Turn-based plus scripted reinforcements. |
| size-change (item 28) | uncovered | none (polymorph #611 is party-side) | merged #611 | no (fake suite only) | Enemy size buff; compare reach and position. |
| candle-puzzle (item 22) | uncovered | none | none | no (fake suite only) | Two toggles from both copies; compare seven states. |
| timed-buff (item 25) | partial | buffends (#606 draft), clock-jump (main) | merged #606 | no (fake suite only) | Clock jump not combined with the buff. |
| alliance-projects (item 34) | partial | choice-alliance (#623); kingdom-projects (#617) | merged #623, #617 | no (fake suite only) | Project list against the dialogue answer not compared. |
| exit-event (item 35) | covered | choice-exit-event (#623) | merged #623 | no (fake suite only) | Needs owner-made ch3-tomb-exit fixture. |
| faction-quest (item 36) | covered | choice-faction (#623) | merged #623 | no (fake suite only) | Needs owner-made ch3-renown fixture. |
| unrecruit-return (item 37) | covered | choice-unrecruit (#623) | merged #623 | no (fake suite only) | Runs on a normal save with a companion. |
| kingdom-interrupt (item 24) | uncovered | none | none | no (fake suite only) | Host in kingdom screen when a P2 talk starts. |
| dialog-pay (item 20) | covered | dialog-pay (main) | merged | no (never run) | Never run in the game. |
| edge-split (item 21) | uncovered | none | none | no (fake suite only) | P2 unit 40 m behind at a map exit. |
| rejoin-in-dungeon (item 11) | uncovered | none (join-handoff-rejoin is an ordinary area) | none | no (fake suite only) | Needs a no-exit area; goto-area could find one. |
| portal-oneway (item 11) | uncovered | none | none | no (fake suite only) | One-way portal with P2 unit 30 m behind. |
| post-Coronation attribute check (item 30) | uncovered | none | none | no (fake suite only) | Crown stat check after the Coronation. |

## walkthrough-late.md

| Item (doc ref + short name) | Status | Covered by (switch / scenario / PR#) | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| #25 Hard day deadlines (Pitax 1249, AAC 1500/1600) | partial | switches questclock, hostgameover, showgameover; scenarios clock-jump, kingdom-day, ch2-kingdom-day (main); deadline-ladder (#621) | #621 open | clock-jump yes (0.9.2 pass); deadline-ladder no | Troll ladder on ch2 fixture only. Late game-over days and the 14-day penalty untested. |
| #25 suggested late-deadline-warning | not-coverable | none (needs a Day 1000+ save) | none | no (fake suite only) | Needs a late-chapter save we lack. deadline-ladder covers only the chapter 2 ladder. |
| #25 suggested dlc-flag-day | partial | dlc-missing-guest (#611) covers a copy without the DLC, not the enable-day flag | #611 open | no (fake suite only) | Enable-day story flag and a guest without the DLC passing it: not written. #611 covers the companion case only. |
| #26 Romance counters gate late scenes | partial | story.flags compares counters by exact value (main); romancecheck report and romance-print (#622); influence-check (main) | #622 open | no (fake suite only) | Repair of counter flags exists; naming and conversation reactions are #622 or untested. Cutoffs unverified. |
| #26 suggested romance-counter-sync | partial | scenario romance-counter-sync (#622) | #622 open | no (fake suite only) | Bumps a counter on the host only; not a conversation answered by player 2. Flag name is a guess. |
| #27 Kingdom event results rolled at finish | in-progress | scenario kingdom-roll, kingdom-chain, kingdom-gameover (#617); kingdom, ch2-kingdom-events (main) | #617 open | no (fake suite only) | Kingdom thread part two owns the follow-up. Reload-until-good rule and advisor-in-party state not covered. |
| #27 suggested event-roll-finish | uncovered | none in any branch (no forced seed, no pre-finish reload check) | none | no (fake suite only) | Coverable from code. Kingdom part two may pick it up; nothing names it yet. |
| #28 Ravaged Capital random allies | partial | switches scriptrolls, scriptunits, dlgdecide (main); scenario script-roll (main) | none (main) | script-roll yes (0.9.0 and 0.9.2 passes; HANDOFF says never run) | Random picks are the host's. Arcana check, one-way handovers, enemies behind party not covered. No Ravaged fixture. |
| #28 suggested random-ally-arrival | partial | scenario random-ally-arrival (#622) | #622 open | no (fake suite only) | Checks host pick and allies listed; arrival checked by eye. No Ravaged Capital save exists. |
| Addendum item 3 House at the Edge of Time (world-state toggle, chambers) | not-coverable | none; no World State code in src | none | no (fake suite only) | Needs a chapter 6 save we lack. Nothing reads World State. Perception and Fortitude checks untested. |
| Addendum item 6 companion fates (Pludok at the House) | not-coverable | none | none | no (fake suite only) | Death is a story choice plus a Strength 17 check on a late save; needs a human answer. |
| Addendum item 7 curse timer (15 days, timeout unknown) | partial | switch questclock; quest-deadline (main); deadline-rest (#609); chapter-strand (#621) | #609, #621 open | quest-deadline skipped in run B (no deadline objective) | Timeout outcome and whether the timer pauses are unknown. No curse fixture. |
| Addendum item 7 curse tiers (percent auto-miss and auto-hit per d20) | partial | switch attackhost; scenario attack-agree (main) covers host attack dice | merged (main) | attack-agree: one step failed in run r92a (0.9.2); rerun pending | Per-roll percent curse rolls not covered; whether they use the host's dice is unknown. |
| Addendum item 8 Irovetti (fight, Engelidis revival cutscene) | partial | scenarios fight, deaths-door (main); cutscene-steps (#618) | #618 open | no (fake suite only) | Boss fight and revival cutscene untested. Cutscene timing belongs to the #618 thread. |
| Addendum item 9 Nyrissa fight (summons, form flags) | partial | switches scriptunits, scriptrolls (main); scenario summon-owner (main); pairclosest (#619) | #619 open | script-roll yes (0.9.2); Nyrissa fight no | Summon-count pick and evil/good final scene branch not covered. No Nyrissa fixture. |
| Addendum item 10 Lantern King phases and Battle of Words | partial | pairclosest for clones (#619); no phase scenario | #619 open | no (fake suite only) | Clone pairing is #619 (in-progress thread). Four phases and dialogue contest untested; contest rules unknown. |
| Addendum item 11 Rushlight skill-check chains | partial | switch dlgdecide; scenarios dialog-check, dialog-check-decide (main); dialog-check-chain, dialog-check-twice (#616) | #616 open | dialog-check-decide skipped in run B (no talker) | Check pairing covered. Chain outcomes, boasting choices and permanent branch from one roll not. |
| Addendum item 22 Varnhold's Lot DLC save import | partial | switch dlcimporthost; scenario dlc-import (main); dlc-missing-guest (#611) | #611 open | no (fake suite only) | Import window is host-owned. Gear from differing DLC saves and a DLC-missing companion not covered. |

## wiki-systems.md

| Item (doc ref + short name) | Status | Covered by (switch / scenario / PR#) | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| 1 Kingdom events: rolls, deadlines, ignored penalties | in-progress | kingdom-chain, kingdom-roll, kingdom-auto (617); main: kingdomhold, kingdom, kingdom-day, ch2-kingdom-events | merged #617 (main: merged) | no (fake suite only) | Multi-event chain and roll-at-finish are in 617 only. Periodic penalty timer on the joined copy is not named by any switch. |
| 2 Advisors quit, die or are recruited | in-progress | kingdom-advisor-quit (617); main: storybox, repair-roster | merged #617 | no (fake suite only) | Quit is forced with the game's remove call, not a rank-up dialogue. Joined copy's lost-advisor case is in 617 only. |
| 3 Camping: rations, hunting, cooking, watch, ambush | partial | camp-meal, camp-rations, camp-watch (609); main: camp-ambush, camp-ask, camp-jobs, rest-encounter | merged #609 (main: merged) | no (fake suite only) | Cooking, hunting, watch and ambush covered. Camouflage (Stealth) roll and Amiri/Valerie first-battle bonuses not named. |
| 4 Quest deadlines, time-limited objectives | partial | quest-deadline (main); deadline-rest (609) | merged (quest-deadline); merged #609 | yes, run B: skipped (no started objective with a deadline) | deadline-rest needs a real deadline objective; the test save has none, so nothing has run with one. |
| 5 Weather and time of day | covered | weather (switch and scenario, main); time-weather-leg (609) | merged #609 for the leg across a change | no (fake suite only) | Weather copy is in main. A world-map leg across a weather change is only in 609. |
| 6 Encumbrance, items, crafting | partial | encumbrance (609); main: itemstate, copyitem, item-enchant, stash-put, sell-table; artisans in 617 | merged #609, #617; main for the rest | no (fake suite only) | Inventory weight covered in 609. Artisan items are in 617 (in-progress). Movement speed and crafting are not compared. |
| 7 Companion death, resurrection, lost list | partial | repair-roster, repair-party (main); deaths-door, party-wipe, savedie (main) | merged | repair-party and repair-levels ran in run A (not rerun); repair-roster no | Raise-after-death path and a companion lost on one copy only are not covered by any scenario. |
| 8 Romance, influence, companion quests | partial | romance-counter-sync (622); influence-check (main); dialog-gated-answer (616) | merged #622, #616; influence-check merged | no (fake suite only) | Counter check only. No romance dialogue crosses a conversation. Influence is compared but never corrected. |
| 9 Mounts and animal companions | covered | pet-owner (611) | merged #611 | no (fake suite only) | Ownership, level and size growth. Revive-on-rest and carry-weight addendum not covered. |
| 10 Summons and polymorph | partial | summon-owner, summon-death, spawn-* (main); polymorph (611); summon-lists (624) | merged (summons); merged #611, #624 | summon-owner ran in game run F (failed, fixed, not rerun); no for the rest | Summons covered. Polymorph has no scenario in main; only 611 adds one. summon-death not yet run in game. |
| 11 Fatigue, exhaustion, ability damage | covered | rest-fatigue (609); abil, statdamage switch (main) | merged #609; main for abil | no (fake suite only) | Weariness after a camp is compared in 609. Ability damage is in main. |
| 12 Kingdom economy (build points, buildings, income) | in-progress | kingdom-artisan (shop built by kingdom AI), kingdom-projects (617); main: kingdom | merged #617 | no (fake suite only) | No PR reads a built structure's income over two days yet. Alignment-gated buildings not covered. |
| 13 Random world-map encounters, travel, bugs list | partial | map-encounter, map-travel, map-hop (main); encounterfollow switch | merged | no (fake suite only) | The wiki bugs list was not read, so bug-list items are uncovered. Player 2 map clicks (#615) are a separate item. |
| A Story events scheduled by kingdom day, throne room | in-progress | kingdom-coronation (617); main: kingdom-screen, kingdomhold | merged #617 | no (fake suite only) | Checks the event queue only. Witnessed-flag case and player 2 standing in the throne room are not covered. |
| B Advisors: displeasure counter, exclusive choices, gear bonus | partial | kingdom-coronation, kingdom-advisor-quit (617) | merged #617 | no (fake suite only) | Gear-driven advisor bonus not covered. Hidden displeasure counter is not coverable from the game's named fields (not-coverable part). |
| C Artisans: random item factory on a day timer | in-progress | kingdom-artisan, kingdom-artisan-gift (617) | merged #617 | no (fake suite only) | Forced gift makes an item arrive once. Tier bug (stat value vs rank) is not compared. |
| D Party-wide weight | partial | encumbrance (609) | merged #609 | no (fake suite only) | Compares inventory weight after a camp. Party move speed is not compared. |
| E Known game bugs that matter on save and load | partial | combat-check (main); buffends (606, draft) | merged #606 | combat-check ran in run A (notes only) | No note marks the Magic Fang and Combat Expertise save-load effects as a known false alarm. |
| F Third pass: romance, animal companions, polymorph, fatigue, respec, projects | partial | romance-counter-sync (622); pet-owner, polymorph, dlc-missing-guest (611); rest-fatigue (609); kingdom-projects (617); respec fix in progress | merged #622, #611, #609, #617; respec fix has no PR | no (fake suite only) | Spread over five open PRs and one fix still in progress. Respec ownership (player 2 can respec host's characters) is not yet fixed. |
| G Game-over calendar (fixed days, one-way) | in-progress | deadline-ladder, chapter-strand (621); main: quest-deadline, hostgameover, showgameover switches | merged #621 | no (fake suite only) | Day-based ladder is in 621 only. kingdom-gameover (617) covers collapse, not the ladder. |
| H Quests with skill checks, timers, chapter order | in-progress | chapter-strand (621); dialog-check-chain, dialog-check-twice (616); dialog-check-decide (main) | merged #621, #616; main for dialog-check-decide | dialog-check-decide: yes, run B skipped (no one near with a check) | No named-quest scenario (Second Breath, Price of Curiosity, Honor and Duty) in any PR. |
| I Companion-gated rows (party composition picks outcome) | partial | advisor-row (611); dialog-gated-answer (616); dlc-missing-guest (611) | merged #611, #616 | no (fake suite only) | Advisor assignment and DLC-flag events not covered together. Conversation rows only in 616. |
| J Irreversible choices spread over pages | partial | choice-alliance, choice-curse-branch, choice-exit-event, choice-faction, choice-unrecruit (623); kingdom-projects (617); storybox (main) | merged #623, #617; storybox merged | storybox: yes, run A (rerun pending) | Cancel button and joined player's exclusive project pick not tested. Story answers themselves are human choices. |
| K Weekly and monthly randomness on the kingdom tick | in-progress | kingdom-weeks (617); rng-gens (main, report only) | merged #617 | no (fake suite only) | Buff names not compared. Events fire per tick and are not compared by name. |
| L Claimed-region state decides buffs and encounters | in-progress | kingdom-weeks (617); kingdom-view (main) | merged #617; main for kingdom-view | no (fake suite only) | Regions list compared in 617. Region buff list and encounters inside a claimed region not covered. |
| M Per-copy combat dice (saves, poison, disease, initiative) | in-progress | poison-stack (626); attack-agree, savedie, deaths-door (main) | merged #626; main for the rest | no (fake suite only) | 626 covers poison stacking and a disease day tick. Raise Dead after a death effect and initiative still to come. |
| Addendum to 1/A: event result fixed at finish, penalties | in-progress | kingdom-auto, kingdom-roll (617) | merged #617 | no (fake suite only) | Save-before-finish re-roll case is not a scenario. Results at finish are in 617. |
| Addendum to 4: per-quest warnings and "Fails" events | uncovered | none | none | no | Warnings that depend on companions agreeing and AND/OR fault in "Fails" events: no scenario or switch. |
| Addendum to C: artisan timers, tiers, rank-up gifts | in-progress | kingdom-artisan-gift (617) | merged #617 | no (fake suite only) | Gift on rank-up and tier chances are not named in 617. |
| Addendum to 8/F: romance counter cutoffs, Tuskdale square trigger | partial | romance-counter-sync (622); zone-edge (614, trigger zones) | merged #622, #614 | no (fake suite only) | Cutoffs and witnessed scenes not tested. Square trigger is the zone thread's work (in-progress). |
| Addendum to 9/F: pets revive on rest, carry weight, upgrades | partial | pet-owner (611) | merged #611 | no (fake suite only) | Level and size growth only. Revive on rest, cleansing and carry weight not covered. |
| Addendum to F: companions leave; DLC separate save | partial | dlc-import (main); dlc-missing-guest, story-guest-leaves, companion-away (611) | merged #611 | no (fake suite only) | DLC import is the host's (main). Companions leaving on their own has no rule in the wiki and is only partly covered. |

## game-data-scan.md (with PR 613 items)

| Item (doc ref + short name) | Status | Covered by (switch / scenario / PR#) | PR state | Run in game? | Note |
|---|---|---|---|---|---|
| Scan 1 script zones fire per copy | in-progress | zonehost (switch, opt-in, must match), zone-edge (branch only) | merged #614 | no (fake suite only) | Host decides enters and exits; the switch and scenario exist only on #614. |
| Scan 2 cutscenes run per copy | in-progress | scenesteps, cutscene-steps (branch); cutscene scenario on main | merged #618 | partly: cutscene ran in runs D-F; scenesteps never | Host steps and random values to joined copy; mechanism is not on main. |
| Scan 3 map-object uses by player 2 | in-progress | clickhost, p2-lever (branch) | merged #615 | no (fake suite only) | Direct non-rolling uses sent to host as local.interact; not on main. |
| Scan 4 script units and summon pools | in-progress | scriptunits, spawn-onesided, script-lists (main); pairclosest, poolsync, pool-wave (#619) | merged in part; merged #619 | no (script-lists smoke only) | Main gives script units host ids; pool membership copied only on #619. |
| Scan 5 state on non-party units | in-progress | npccheck, bot npc-print (#619, report only) | merged #619 | no (fake suite only) | Report-only; hidden units and faction changes are not copied; no scenario. |
| Scan 6 buff and item triggers skipped on joined copy | partial | healthtrig switch (main) for four level triggers; healthtrig scenario only on #606 draft | merged in part; #606 draft | no (fake suite only) | Buff-trigger actions (counter-buffs, resources) not carried; onhit-proc not written. |
| Scan 7 the kingdom | partial | kingdom, kingdomhold (main); kingdom-day, ch2-kingdom-day, ch2-kingdom-events (main); kingdom-auto, kingdom-weeks (#617) | merged in part; merged #617 | partly: kingdom-day parts ran in an earlier pass; ch2 scenarios never | Plain values repaired in place; events and buildings still by host save. |
| Scan 8 random picks in scripts and effects | in-progress | scriptrolls (main); savebuffhost extended to ContextActionSkillCheck and Demoralize (#619) | merged in part; merged #619 | script-roll passed on 0.9.2 per PROGRESS; HANDOFF lists it never run | Conflict between PROGRESS and HANDOFF on script-roll; rng-gens not extended. |
| Scan 9 story travel not on guarded list | covered | scripttravel (main); IL read in #619: no new entries needed | merged; read in merged #619 | no | Unnamed actions do not load areas, per #619 IL reading. |
| Scan 10 party changes by the story | partial | partyask, repairparty, repairroster, partymemory (main); companion-away, forced-party-two, story-guest-leaves (#611) | merged in part; merged #611 | no | Detach-and-reattach ownership scenario not written. |
| Scan 11 items and inventory events | in-progress | itemtrig switch (#619); rewardhost (main) | merged in part; merged #619 | no | ItemTrigger skipped on joined copy and run once at host moment; no item-trigger scenario. |
| Scan 12 rest, time and camp from scripts | in-progress | clock, clockjump, camp hooks (main); ch2-camp-rest (main, never run); camp-meal, rest-fatigue, time-weather-leg (#609) | merged in part; merged #609 | no (ch2-camp-rest never run) | Bot scenarios on #609 not compiled against the game. |
| Scan 13 forced UI on joined copy | partial | storybox (main) for message boxes; vendorstock, vendorprice (main) for trade | merged | storybox ran in an earlier pass; trigger lists no | Two local-only triggers left as is (no type trees); ShowTutorial (77 uses) not addressed. |
| Scan 14 dungeon DLC | partial | IL read in #619 (seed in save, stage initialised on first load only) | merged #619 (read only) | no | No DLC-save scenario written; deeper-stage boons not tested. |
| Scan 15 conversations and books | covered | dlgdecide (main); book-event, dialog-check-decide (main); five dialog scenarios (#616) | merged #616 | book-event passed run F; dialog-check-decide ran in run F (failed, traced) | Relayed answers and checks; #616 adds more dialogue cases. |
| Scan 16 flags, quests, romance | covered | repair-party, repair-levels, repair-roster, quest-deadline (main); deadline-ladder, chapter-strand (#621) | merged #621 | repair-* in run A; quest-deadline in run C | Romance counters are a separate item (see L26). |
| Scan 17 traps | covered | traps, field-traps* (main) | merged | traps skipped in an early-save game pass; field-traps never | Trap effects shown and results copied from host. |
| Scan 18 cosmetic and per-player only | uncovered | none | none | no | Achievements unlock per copy only when its own trigger ran; low risk; doc suggests no scenario. |
| Gap: field values not readable | uncovered | none (no type-tree reader on any branch) | none | no | Needs a type-tree reader or in-game field logging; brief's remaining-gaps thread not found on any branch. |
| Gap: area-level placement | uncovered | none | none | no | Build settings naming level scenes not read; no branch mentions it. |
| Gap: code paths outside content types | partial | docs/research/rng.md and scripted-actions.md (main); not a scenario | merged (docs) | no | Other research docs own this; no scenario maps to it here. |
| PR 613 E17 Ancient Curse calendar, branch choices | partial | clock, clockjump, questclock, kingdomhold (main); ch2-kingdom-day, ch2-kingdom-events | merged | no (ch2 scenarios never run) | ch2-taxes-alignment (alignment-forced guest) not written. |
| PR 613 E18 companion-presence gates | partial | repairparty, repairroster, partyask, influencecheck (main); repair-party | merged | repair-party ran in run A | gate-area-needs-companion not written. |
| PR 613 E19 save state differs per copy | partial | skipautosave, savedelta, buffparams, savebuffhost, diskroom, readysave (main) | merged | savebuff passed run E; buffparams passed run F | reload-modifier-count not written. |
| PR 613 E20 turn-based initiative and surprise round | partial | turns, tbhost (main); tb-join, turns scenarios | merged | no | Order and mode covered; initiative and surprise rolls per copy not compared; tb-surprise-round not written. |
| PR 613 M34 Hour of Rage alliance choice | in-progress | choice-alliance (#623); kingdom, dlgdecide (main) | merged #623 | no | alliance-projects list check not written. |
| PR 613 M35 event on leaving a dungeon | in-progress | choice-exit-event (#623); dlcimporthost, dlc-import, questclock (main) | merged #623 | no | DLC flag and clock cases on #623 only. |
| PR 613 M36 alignment-keyed faction quests | in-progress | choice-faction (#623) | merged #623 | no | Alignment not in state check; choice-print reads it (#623). |
| PR 613 M37 companions removed or returned by event | in-progress | choice-unrecruit (#623); repairroster, party-change (main) | merged #623 | no | unrecruit-return (8-day re-recruit) not written. |
| PR 613 L25 hard day deadlines, DLC-enable days | in-progress | quest-deadline (main); deadline-ladder (#621) | merged #621 | quest-deadline ran in run C | Warning-day case (late-deadline-warning) not written; DLC enable days have no table. |
| PR 613 L26 romance counters gate late scenes | in-progress | romancecheck switch, romance-counter-sync (#622) | merged #622 | no | Counter values now named in state check on #622. |
| PR 613 L27 kingdom event roll at finish | partial | kingdom, kingdomhold (main); ch2-kingdom-events (main, never run); kingdom-weeks (#617) | merged #617 | no | Roll-at-finish and reload rule not tested; event-roll-finish not written. |
| PR 613 L28 Ravaged Capital random allies | in-progress | scriptrolls, scriptunits (main); random-ally-arrival (#622) | merged #622 | no | Real arrival needs a Ravaged Capital save; fake-game scenario only. |
| PR 613 wiki G game-over calendar | in-progress | questclock, hostgameover, showgameover (main); deadline-ladder (#621) | merged #621 | no | Ladder scenario on #621; trigger-less start days unresolved. |
| PR 613 wiki H quests, skill checks, chapter order | in-progress | repair scenarios (main); chapter-strand (#621) | merged #621 | no | Stranded-quest comparison on #621. |
| PR 613 wiki I companion-gated rows | in-progress | repairroster, repairparty (main); advisor-row (#611) | merged #611 | no | Regent-loss case on #611 only. |
| PR 613 wiki J irreversible choices | in-progress | storybox, kingdomhold (main); choice-* (#623) | merged #623 | no | kingdom-chain (exclusive project cancel by joined player) not written. |
| PR 613 wiki K weekly and monthly kingdom randomness | in-progress | kingdom-day, ch2-kingdom-day (main); kingdom-weeks (#617) | merged #617 | no | Weeks test on #617 only. |
| PR 613 wiki L claimed region state | partial | mapcheck, encounterfollow, combatcheck (main); map-encounter | merged | map-encounter ran in an earlier pass | Region-claim scenario (kingdom-chain) not written. |
| Addendum early item 2 (checks, Stag Lord's Fort numbers) | not-coverable | none | none | no | Fact (DCs) only; checkable only by a game run. |
| Addendum early item 3 (clock, day-90 outcome) | not-coverable | none | none | no | No source for the outcome; needs a game run or a source. |
| Addendum early item 4 (kingdom events, advisor rolls visible) | partial | kingdom, ch2-kingdom-events (main); kingdom-auto (#617) | merged #617 | no | Advisor-resolved events only on #617. |
| Addendum early item 5 (camp, rest; healing touch hang) | uncovered | none | none | no | Fixed bug (2.0.5); no scenario names charged healing touch rest. |
| Addendum early item 6 (bandit flees and sounds alarm) | uncovered | none | none | no | Fight-script alarm case not named by any scenario; spawn-fight is adjacent only. |
| Addendum early item 10 (DLC unavailable until game loaded) | covered | dlcimporthost, dlcitems, dlc-import (main) | merged | no | DLC availability on joined copy covered by switches. |
| Addendum early item 11 (three-way envoy choice, end of ch1) | uncovered | none (no envoy scenario in main or #623 names) | none | no | Choice names on #623 do not include the envoy choice. |
| Addendum early item 14 (kingdom destroyed during transition crash) | partial | hostgameover, showgameover (main) | merged | no | Game-over shown; the area-transition crash case is not tested. |
| Addendum early item 16 (old bugs list) | uncovered | none | none | no | Listed, not triaged into scenarios. |
| Addendum middle item 1 (countdown to throne room) | in-progress | deadline-ladder (#621) | merged #621 | no | Exact days from throne-room page; ladder on #621. |
| Addendum middle item 5 (Hour of Rage 13 sequential fight) | uncovered | none | none | no | Sequential fight not named by any scenario. |
| Addendum middle item 6 (Chase my Shadow timing) | uncovered | none | none | no | Timing from one page, unverified; no scenario. |
| Addendum middle item 7 (raven: refuse the name) | uncovered | none (choice-print on #623 reads flags only) | merged #623 (print only) | no | Choice not named by any scenario on main or #623. |
| Addendum middle item 8 (book events, Trial of Strength) | covered | book-event (main) | merged | book-event passed run F | Check values come from one wiki page; unverified. |
| Addendum middle item 9 (Coronation event) | in-progress | kingdom-coronation extended (#617) | merged #617 | no | Loyalty and event on #617. |
| Addendum middle item 12 (irreversible choices, Vordakai remains) | in-progress | choice-* (#623) | merged #623 | no | Remains and soul jars not named by any choice scenario. |
| Addendum middle item 15 (Shrewish Gulch escape check) | uncovered | none | none | no | Automatic check escape not named by any scenario. |
| Addendum middle items 18 and 32 (party-gated quests) | partial | repairparty, repairroster (main); advisor-row (#611) | merged in part; merged #611 | no | Gated quest outcomes not scenario-tested. |
| Addendum middle item 25 (timed buffs, Vordakai cutscene) | in-progress | cutscene-steps (#618) for cutscene part | merged #618 | no | Buff timing during the cutscene not covered. |
| Addendum late item 3 (House, mist trips toggle world state) | uncovered | none | none | no | Mist trips not named by any scenario. |
| Addendum late item 6 (companion fates, Pludok death) | uncovered | none | none | no | Diplomacy path ending in a death; late save needed. |
| Addendum late item 7 (kingdom clock: curse timer 15 days) | in-progress | deadline-ladder (#621) | merged #621 | no | Curse timer is a deadline; #621 covers the ladder. |
| Addendum late item 7 (curse tiers, d20 auto-miss) | uncovered | none | none | no | Curse roll effects on d20 not named by any scenario. |
| Addendum late item 8 (Irovetti, two Pitax Wardens) | not-coverable | none | none | no | Late-chapter story fight; needs a late save and story choices. |
| Addendum late item 9 (Nyrissa fight numbers) | not-coverable | none | none | no | Late-chapter fight; needs a late save. |
| Addendum late item 10 (Lantern King clones, Battle of Words) | partial | pairclosest (#619) for clones; dialogue part not covered | merged #619 | no | Clone pairing on #619; Battle of Words not scenario-tested. |
| Addendum late item 11 (skill-check chains, Rushlight) | in-progress | dlgdecide (main); dialog-check-chain (#616) | merged #616 | no | Chain case on #616 only. |
| Addendum late item 22 (Varnhold's Lot separate save) | partial | dlc-import, dlcimporthost (main) | merged | no | Separate DLC save needed for the full chain. |
| Addendum wiki A (events fixed when finished) | partial | kingdom, kingdomhold (main); kingdom-weeks (#617) | merged #617 | no | Same as L27: finish-time roll not tested. |
| Addendum wiki item 4 (per-quest deadline warnings) | in-progress | quest-deadline (main); deadline-ladder (#621) | merged #621 | no | Warnings that depend on a companion on #621 only. |
| Addendum wiki C (artisan delivers at kingdom day timer) | in-progress | kingdom-artisans, kingdom-artisan-gift words; -artisan scenario (#617) | merged #617 | no | Artisan timer case on #617 only. |
| Addendum wiki 8/F (romance counter names) | in-progress | romancecheck (#622) | merged #622 | no | Counter names read on #622. |
| Addendum wiki 9/F (pet revives on every rest) | uncovered | pet-owner (#611) covers owner's player and level-up, not revive | merged #611 (other case) | no | Revive-on-rest not named by any scenario. |
| Addendum wiki F (companion leaving) | in-progress | story-guest-leaves (#611) | merged #611 | no | Leaving-companion case on #611; no companion-leave rule on the wiki. |
