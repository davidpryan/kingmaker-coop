# Co-op risks in the late chapters, from walkthroughs and wikis (2026-12-07)

Research only; no mod code changed. Built from six web research passes (chapter 5, chapter 6, chapter 7 and epilogue,
the two story DLCs, the dungeon DLC, and late-game wiki systems). The full per-item notes with source URLs are in
`docs/risks/walkthrough-late-sources/`; this page is the merged, ranked list. Tags as in `docs/game/README.md`:
**[web]** read in a walkthrough or wiki, **[guess]** inferred from the mod's design. Nothing here was seen in the game.
Web fetches were summarised by a small model, so DCs, HP and exact trigger names are approximate.

## Corrections to what we assumed

- **Chapter names** (Gamerguides): ch4 "Twice-Born Warlord", ch5 "War of the River Kings" (Pitax, Irovetti, Rushlight
  Tournament), ch6 "Sound of a Thousand Screams" (First Crown, House at the Edge of Time, Nyrissa), ch7 "The Cursed
  King" (only on the branch where the Lantern King is angered). Fextralife uses "Act I to V". Where Tuskdale and the
  Gray Garrison fall was not confirmed. [web]
- **Kingmaker has no mythic paths** (Azata, Lich, Aeon and the rest are Wrath of the Righteous). `chapter-coverage.md`
  lists "mythic level-up" as a risk and a `late-mythic-levelup` scenario; both look wrong for this game. Medium confidence:
  it rests on search results and two walkthrough sets that mention none. [web]
- **DLCs that exist:** The Wildcards (Tiefling race, Kineticist class, companion Kaessi/Kanerah), Varnhold's Lot, and
  Beneath the Stolen Lands (the "Endless Dungeon"). No separate Tiefling pack. Both story DLCs need the Enhanced Plus
  Edition. [web]
- Few real-time timers were found anywhere; the deadlines are kingdom-day and chapter clocks. No co-op bug reports for
  these places were found (Steam threads returned only page shells).

## What the existing scenarios cover (so the "covered?" column means something)

Every scenario in `tests/scenarios/` starts from the early save except the three `ch2-*` ones (a chapter-2 fixture).
Most were never run in the game. Relevant ones: `cutscene`, `interchapter`, `book-event` (a generic illustrated book
event), `party-change`, `party-wipe`, `repair-party`, `script-teleport`, `story-box`, `dialog-check*`, `quest-deadline`,
`kingdom-*`, `ch2-kingdom-*`, `camp-*`, `rest-encounter`, `spawn-onesided`, `confusion*`, `pit`, `dlc-import`,
`influence-check`, `save-load-cross`. None touches a chapter 5+ story place, a solo or two-person forced party, the
House's world state, a multi-phase boss, or a generated dungeon. "Partly" below means the generic mechanism has a
scenario on early content but the late-chapter instance does not.

## Ranked list

Severity is my guess for 2-player sync damage; "Covered" is against the scenario list above.

| # | Risk | Where | What happens | Why risky for co-op | Covered? | Suggested scenario |
|---|---|---|---|---|---|---|
| 1 | Generated dungeon floors | Beneath the Stolen Lands (Tenebrous Depths) | Endless roguelike; rooms, treasure, boons, shop stock are "random but seeded" per one guide; one-way stairs; hub returns you to the deepest floor | If generation uses a per-copy RNG or the seed is not in the save, the two copies get different floors, so every unit id, trap and chest differs. Unknown where the seed lives [web, one source] | No (`chapter-coverage.md` calls it "likely needs a host-authoritative generation check") | `dungeon-floor-seed`: enter floor 1 on both copies from the same save, `expect-same` unit lists, chests and traps; then take stairs. First read-only: log the seed source and the RNG it uses |
| 2 | DLC ownership mismatch | Wildcards, Varnhold's Lot, dungeon | A copy without the DLC lacks Kaessi, Tiefling/Kineticist blueprints, the dungeon entry, Varnhold-flagged items (mod already swaps in stand-ins for items) | Host hero or party can reference a blueprint the guest lacks; story flags set by DLC content; Varnhold's General appeared hostile in ch7 before patch 1.3 [web] | Partly (`dlc-import`, stand-in items) | `dlc-missing-guest`: host with a Tiefling/Kineticist or Kaessi in the party, guest without the DLC; join, assert a clear refusal or stand-in rather than a desync |
| 3 | House at the Edge of Time: world state | Ch6 | Walking into mist with the Magic Lantern unequipped toggles the House between two worlds (different encounters, loot, companion locations); the lantern's equip state also routes the wells | The parity is hidden state that must be in the host snapshot; an equipment difference sends the copies to different layers [web] | No | `house-worldstate`: toggle the mist on the host, assert the joined copy's layer, units and loot match; then a lantern equip/unequip difference |
| 4 | Forced solo entry and forced party | Ch6 House arrival; ch5 Path of the Dreams | You arrive alone in the House (Evindra respawns even if killed); the Dreams path cuts the party to the protagonist and Linzi | Player 2's character is not in the party; unclear who controls the second unit; the party-select and ownership tables must survive a forced party and the return [web] | Partly (`party-change`, `repair-party`, `solo-backup`) | `forced-party-two`: story-break a party down to two members (one owned by player 2), fight, restore; assert owners and orders both ways |
| 5 | Path of the Dreams | Ch5 | Nyrissa's dream realm: forced fights, scripted heal and teleport, a ghost "double of the protagonist", ghost minion finale, an Illustrated Book choice | Scripted one-sided actors, a cloned protagonist, per-copy dialogue rolls, exit back to the real world [web, high confidence] | No | `dream-path` on a fixture just before the path; checkpoints at entry, clone spawn, finale, exit, comparing units and story key |
| 6 | Companion rescue and fates | Ch6 House | Valerie, Harrim, Nok-Nok, Jubilost, Octavia/Regongar, Amiri, Ekundayo, Tristian/Jaethal live or die by loyalty, romance and alignment flags; Linzi's death is forced | Outcomes are story-flag outcomes; a joined copy missing one flag, or recomputing it, differs permanently and may remove a character player 2 owns | No (`influence-check` is report only, unrun) | `companion-fates`: set loyalty flags on the host only, run the rescue, assert roster and flags equal; extra twin with one flag differing on the guest |
| 7 | Kingdom clock timers | Ch5 Pitax lock, Irovetti assault, "Pitaxian Influence" repeats; ch6 downtime (~6 months) and Bloom/Lure penalties; ch7 ~15-day curse countdown | They fire from kingdom days, which a joined copy skips; project auto-acceleration moves the clock | Double-firing or missed firing; the clock jump on a skipped day [web] | Partly (`kingdom-day`, `ch2-kingdom-*`, `clock-jump`, `quest-deadline`) | `late-kingdom-timer`: a fixture with a pending timed event; pass days on host; assert the event fires once on both. Needs a ch5 fixture |
| 8 | Irovetti's two-stage boss | Ch5 Royal Palace | He is defeated, Engelidis appears and heals him, he restarts; Dominate Person, Baleful Polymorph, Storm of Razors on the party | A first "defeat" can be read as a final kill; control-changing spells hit player 2's units | Partly (`confusion*`, `prone`, `deaths-door`) | `boss-reset`: spawn a unit that "dies" and returns at the host; assert the joined copy shows one life; add dominate on a player-2 character |
| 9 | Nyrissa fight and branches | Ch6 | Summons, teleport, heal threshold, Rays of Annihilation; Wild Hunt Monarch's minions die only with him; her ending branches (spare, finish, alliance to ch7) | Summons and teleports are one-sided on a joined copy (the mod makes the host's units under host ids); branch choices are host decisions with romance-gated lines per character | Partly (`spawn-*`, `crowd-*`, `story-box`) | `multi-summon-boss` with teleport and a summon wave; then the branch choice taken by player 2 vs the host |
| 10 | Lantern King, 4 phases | Ch7 | A four-phase fight with a Battle of Words | Phases are scripted state; a debate with checks per speaking character | No | `phased-boss` and `dialog-checks-multi` |
| 11 | Skill-check chains | Ch5 Rushlight Tournament, Fisher's Triathlon, Boasting Contest, Pitax faction scene, the Illustrated Book Episodes | A DC that rises by +5, a won/lost count that decides the finale, eviction branch, a paid lockpick contest with a trap chest | Which character is checked, and the rolls, are exactly what a joined copy skips | Partly (`dialog-check*`, `book-event`, `influence-check`) | `ibe-chain`: run three escalating checks with player 2's character as the speaker; assert same count and finale |
| 12 | Scripted arena and teleported melee | Ch5 Drunken Brawl, Mephit arena | The party is teleported into an arena melee | Area transition with forced positions and a one-sided area load | Partly (`script-teleport`) | `arena-teleport` |
| 13 | Ordered puzzles | Ch6 Mirror Memories (mirrors in order across floors and world states, a mistake restarts), three keys, Witch ambush by loot order; ch5 Royal Palace candlesticks, statue illusion, three chests, Golden Golem riddle; ch4 Abandoned Keep candle puzzle | Puzzle state is a sequence of clicks and item uses | Click order across two controllers; item state; a step done on one copy only | No | `puzzle-order`: the host clicks, player 2 clicks wrong; assert the host's state wins |
| 14 | Reinforcement on alarm | Ch5 Royal Palace | A door locked until the alarm fires; delayed summons | Timers on one side | Partly (`spawn-onesided`, `crowd-*`) | `alarm-wave` |
| 15 | Suramgamin trials | Ch6 | Puja's trial forbids resting; Vidya asks three random questions; Visaka's fight must not kill the enemies | Random questions, a forbidden-action rule, AI that kills when it should not | No | `trial-no-rest` and `random-question` |
| 16 | Kingdom game over and stat collapse | Ch6, ch7 | A stat at or below 0, or a DC 40 event, ends the kingdom; advisors quit after arguments; hidden agenda scores; unrest modifier | Hidden counters and a game-over screen | Partly (`party-wipe` for game-over, `ch2-kingdom-events`) | `kingdom-gameover` and a counters check in the state fingerprint |
| 17 | Chapter transition and the Illustrated Book | Ch6 portal after the Horned Hunter and Jabberwock fight; ch7 start | An illustrated page is the chapter-switch choice | Chapter and clock must agree | Yes, generically (`interchapter`, `book-event`) | Re-run on a late fixture |
| 18 | Secret ending | Ch7 | 13 of 16 curses researched, hidden skill checks that fail silently, the Briar | Long-lived counters and silent checks | No | Fixture-only; low priority |
| 19 | Bard defections and takeovers | Ch5 Littletown (Trebricent), Menagerie (Nyrd), River Blades' Camp | Bards switch sides on alignment and Diplomacy; Mind Fog, Confusion, Dominate; a Perception 36 ambush; summoning cleric | Faction changes mid-fight; units changing owner | Partly (`confusion*`) | `faction-flip` |
| 20 | The Gardener | Ch5 Whiterose Abbey | Attacks follow a scripted sequence tied to spell uses; ends by shapechanging into a bear | Shapechange and scripted attacks | No | covered by `phased-boss` |
| 21 | Wildcards: Kaessi and Kanerah | Tuskdale | One body, two personalities, random switches, separate stat blocks; Sorrowflow quest forces a two-person party; an irreversible keep-or-lose choice; Treant fight with HP set by earlier choices | Per-copy random switch; forced party; irreversible decision | No | `shared-body-companion` (needs DLC on both) |
| 22 | Varnhold's Lot | DLC | A separate campaign with a new hero who serves Maegar Varn; choices import into the main game; Varn later invites the hero to Lostlarn Keep | Different premise from "one host save is the truth"; import is already host-only; a Rogue familiar and 18 class features exist only with the DLC | Partly (`dlc-import`) | `dlc-campaign-start`; likely out of scope for the first release |
| 23 | Camp and rest in the late game | All | Night encounters and guard Perception rolls; Puja's no-rest rule; rations and meal state unverified | Per-copy randomness | Yes, on the early save (`camp-*`, `rest-encounter`, `ch2-camp-rest`) | Re-run on a ch5/ch6 fixture |
| 24 | Dungeon extras | Dungeon DLC | Elite fights give an 8-hour rest icon; hub rest once per level; skill-check pillars give a party buff; hub merchant and shared chest; meta-progression across runs (save or global profile unknown); minibosses on floor 10 and every 5th floor | Shop and relic loot rolls, a profile stored outside the save, killed bosses reappearing | No | Part of `dungeon-floor-seed` |

## Gap-fill round (same day)

Second pass over unread sub-pages; per-item detail with URLs is in `walkthrough-late-sources/gap-ch5-7.md` and
`gap-dlc.md`. The web-fetch budget ran out partway, so it is incomplete. New or changed points:

- **Gray Garrison is a Wrath of the Righteous place**, not Kingmaker; drop it. Tuskdale appears under chapter 2. [web]
- **Irovetti** (row 8): after the second defeat the moral choice does not change the outcome; the chapter end adds an
  Academy riot event and a Linzi quest update. Boss loot includes the Briar (secret ending item). [web]
- **Chapter 7 curse** has exact tiers (spell-level caps change after Oleg's Trading Post, Varnhold, Flintrock and lift
  after Irovetti's palace), so the countdown is a clock-driven rule on caster state. Ally arrival (Armag or Dugath,
  Jamandi or Natala Surtova, Gasperre or Evindra) depends on earlier flags. What happens when the 15 days run out was
  not found. [web]
- **Lantern King** (row 10): four phases, five clones that share one name (a name-keyed lookup is unsafe), a Nyrissa
  counter-offer, a "Champion in the Game of Words" buff, and options gated on alignment or a kingdom stat of 10. [web]
- **Fextralife-only items:** Shrewish Gulch (a companion dies on a failed escape check) and the forced Jaethal kill
  ("Chase my Shadow"): a failed check is a per-copy roll with a permanent result. [web]
- **Secret ending** (row 18) has a hidden time limit on the barbarian quest. [web]
- **Companion quests:** no per-quest expiry rule found; unfinished loyalty quests decide who dies in chapter 6. [web]
- **Dungeon DLC** (row 1): guide says several runs from the same save give identical dungeons, so the seed likely comes
  from the save, but the field is unknown and two live copies are untested. Boon offers depend on the seed and the
  previous run. Hire about 3 to 4 party members. Patch notes (2.0.x) fixed chests respawning, secret rooms without
  chests and walking through walls; a GOG report says 2.1.7 turned the Tenebrous Depths map black (that is the
  version this mod targets, so check it first). Meta-progression storage still unknown. [web, medium]
- **Varnhold's Lot** (row 22): an opening faction choice; skill-check branches (cyclops grave, Willas Gunderson); a
  centaur text quest whose outcome carries into the Aekor Silverfire fight; the Lostlarn Keep portal puzzle, where
  backtracking through a portal "often sends you to a new place" and a missed panel can soft-lock the run. This is a
  new high row: **portal destination randomness** (suggested scenario `portal-puzzle`). [web, medium]
- **Wildcards** (row 21): Kaessi's trigger depends on chapter progress and DLC ownership; companions are forced away
  at the Sorrowflow entrance; the treant fight has four branches and starts at half HP if the elementals join; the
  Disk of the Eclipse choice is irreversible and shifts alignment; Kalikke and Kanerah level separately. [web]

Still not found: epilogue slides and new game plus, Irovetti's kingdom effects, floor modifiers in the dungeon. These
need a real run or a reachable source. Updated in the fourth pass (see the last section): the curse timer is 15 days per
the Storyteller, and no source says what happens at the timeout; the Rushlight Tournament boasting contest is the closest
match to "Battle of Words" (the page never uses that term), so rounds, DCs and the failure penalty of the Lantern King's
verbal contest are still unknown.

## Gaps in the research

- The ch5 Royal Palace page was truncated, so the chapter's end state is unverified. Irovetti's boss phases are second-hand.
- The epilogue slide list, new game plus, and post-credit behaviour were not found.
- Whether companion quests can expire, and whether the ch7 curse countdown is a hard game over, are unverified.
- Fandom pages (Nyrissa, Cursed King, kingdom build) and most Varnhold's Lot walkthroughs could not be fetched; the dungeon DLC rests on one community guide.
- Only about three of five wiki pages were read for the systems pass.

## What to do first (suggested)

1. A read-only log of the dungeon's seed source and RNG, since it decides whether item 1 is a catastrophe or a non-issue. Needs the DLC on a test copy.
2. Remove "mythic" from `chapter-coverage.md` plans once the owner agrees it does not exist in this game.
3. A fixture from a real ch5 and a real ch6 start (the plan in `chapter-coverage.md` section 2), since most rows need one.
4. Build `house-worldstate`, `forced-party-two` and `dlc-missing-guest` first: they have the clearest fake-game test and the highest severity.

## Fourth pass (2026-12-07): pages from the research handoff

Read 2026-12-07: Gamer Guides *Royal Palace* (second half, from character 100,000), *Showdown with the Lantern King*,
*The Rushlight Tournament*, *Chapter 7 The Cursed King* (overview, curse timer), *Lifting the Curse*, *A Dangerous
Apology* (Ravaged Capital), *Exploring the House at the Edge of Time*, and the base-game *Varnhold Vanishing* page
(chapter 3 only, not the DLC). Fandom wiki through the built-in browser: *Nyrissa*, *How to Build a Kingdom*,
*Varnhold's Lot*, *Throne room events* (late-game and DLC-flag rows), *Romance* (Nyrissa and Maegar rows). Gamer Guides
pages are stored copies: guide released 28 January 2020 (before 2.1.7b, 27 May 2021), last updated 21 April 2022, copies
retrieved October 2026. Fandom pages carry no date. Failed: Fextralife *Lantern King*, *Irovetti* and *Endings* (F in
the fetcher, S 404 stubs in the browser too); Fextralife *Camping* and the *Patch Notes* 2.1.7 and 2.1.7b rows (S, empty);
Fandom *The Cursed King* and *The Cursed Queen* (F, 404 on both titles); Reddit searches (R, the browser pane refused);
Steam discussions (S, content-preference wall); Owlcat forum (F, expired certificate; the main site search gave a 404).
Gamer Guides *Whiterose Abbey* had nothing past 100,000 characters (the page is about 80,000, already read). Nothing
here has run in the game.

### 25. Hard day deadlines and DLC-enable days [web]

- *What / where:* *Throne room events* lists game-over deadlines as fixed game days: War of the River Kings "Pitax
  Emerged Victorious" on Day 1249 (the page says "X+60 days after unknown trigger"; effects Community -200, Loyalty -200,
  Economy -100, Espionage -100, game over); Linzi Brought Bad News on Day 1085 starts the war (162 days until AAC6);
  Your Companions Await in the Castle on Day 1500 starts Against All Odds; its fey-attack warnings come on Days 1540,
  1571, 1580, 1587 and 1594; "The Kingdom Fell to the Fey Assault" on Day 1600 is minus 200 to six stats and game over.
  The Pitax and Against All Odds events carry the ignored-event penalty every 14 days (Day 1085 event: Community -3,
  Loyalty -3, Relations -5, Stability -3, Culture -5, Espionage -5; Day 1500 event: -5 to six stats). The same page
  turns DLC content on by story events: Beneath the Stolen Lands 3 days after Season of Bloom ("Enabled Beneath The
  Stolen Lands DLC"), Varnhold's Lot 1 day after Troubles in the Barony, The Wildcards 7 days after it.
  [web, read, verified for Day 1600 and the 14-day penalty: *Throne room events* and the chapter 6 and 7 pages agree
  on the shape; the other days are one page, unverified]
- *Risk:* a joined copy skips the kingdom day, so every one of these fires from the host's clock. A day counter that
  drifts by one on a copy, or a clock jump after an advisor rank-up (14 days, events fast-forward) or a region claim
  (14 days), can show a warning or a game-over on one copy only. The DLC flags are story-event results: a copy without
  the DLC still gets the event result "DLC enabled" from the host's repaired flags, and then meets blueprints it lacks.
  [inferred]
- *Covered:* Partial. Switches `questclock`, `hostgameover`, `showgameover`; scenarios `quest-deadline`,
  `ch2-kingdom-day`, `clock-jump`, `kingdom-day`. They run on the early fixture only; no late day was ever reached.
- *Suggested scenario:* `late-deadline-warning`: on a fixture near a deadline, pass days on the host across a warning
  day and the game-over day; assert the joined copy shows the same warnings once and the game-over screen only when
  the host's is (`hostgameover`). Needs a Day 1000+ save. Add `dlc-flag-day`: guest without the DLC, host passes the
  enable day; assert a refusal or stand-in, not a hang.

### 26. Romance counters gate late scenes [web]

- *What / where:* *Romance* and *Nyrissa* pages. Romance state is a counter with cutoffs (not started [0;0], ended
  [-1;-1]); a stage only advances up. Nyrissa: stage 2 needs a score of 30 or more, A Just Reward done, The Varnhold
  Vanishing started and not completed, and entering the Tuskdale square in a time window; stage 3 at the House at the
  Edge of Time needs 80 or more, no other romance at 100, and the Briar in the party's items. The throne event "Strange
  Happenings In The Capital" fires when `NyrissaRomanceCounterValue` is in [70;100] and War of the River Kings is done
  (ignored: Divine -1, Arcane -1 every 14 days). Maegar (Varnhold's Lot): 30 or more on return to Varnhold in Ripples on
  the Water or no more romance; a wrong line about Willas fails it; under 60 at the nightmare dialogue gives a
  Diplomacy DC 28 check; the portal dialogue sets it to 100. Kalikke, Kanerah and Nyrissa change only in their own
  scenes. The ending offer to the Lantern King's prize has a Nyrissa counter-offer that the guide calls more appealing
  if you romanced her. [web, read, unverified: one page for each number; the *Romance* page is marked stub with empty
  dialogue tables, so the cutoffs may be incomplete]
- *Risk:* the counter is a per-character hidden value. If the guest's copy replays a romance line (or its own character
  owns the speaker), the counter, the throne event and the Nyrissa scenes branch differently. A "fight her" versus
  "give her an item" outcome is a 138,240 XP difference on the Nyrissa page, which is a large party-state gap.
  [web, read, unverified; the rest inferred]
- *Covered:* Gap for the counters (grep for "romance" finds only `src/Influencecheck.cs`, a report, and scenario
  `influence-check`, which has not run in the game). Dialogue answers themselves are Partial (`dlgdecide`,
  scenarios `dialog-check*`, `dialog-reward`).
- *Suggested scenario:* `romance-counter-sync`: set a romance counter on the host only, trigger a counter line in a
  conversation answered by player 2's character, and assert both copies hold the same counter and the same
  following scene. Add the counter to the state fingerprint if it is not one. First step: a read-only report of the
  counters on both copies (`influence-check` extended).

### 27. Kingdom event results rolled at the finish, and the reload rule [web]

- *What / where:* *How to Build a Kingdom*: each event is a d20 plus the advisor bonus against the event DC; "the
  results of an event are determined at the time that the event is finished"; a save before the finish can be reloaded
  until the roll is good, and a save after the finish always returns the same result. Crisis Points (+5 to the roll) start
  at 5, plus 1 per stat rank-up (95 in total at most). Mercenaries give -4. Advisor bonus is +2 per stat rank; unrest
  lowers it. Quest-related problems (An Ancient Curse) add a growing stat penalty every day unresolved; ordinary problems
  hit once at expiry. A rank-up and a region claim each take 14 days and fast-forward events. Advisors can still be in
  the party while assigned. [web, read, unverified]
- *Risk:* an event ends when the host's clock reaches it, and the roll is the host's; a joined copy that finishes the
  event itself, or loads an older save, gets a different roll and a different result that is then permanent.
  The mod's rule "the host's game is the truth" covers this only if the joined copy never rolls. [inferred]
- *Covered:* Partial. `kingdom` and `kingdomhold` switches, scenarios `ch2-kingdom-events`, `kingdom-day`,
  `kingdom`. Not run on late-game events or on an advisor-assigned-and-in-party state.
- *Suggested scenario:* `event-roll-finish`: finish one problem event on the host with a forced seed; assert the joined
  copy shows the same d20 total, the same stat change and the same crisis-point count; then reload the host from before
  the finish and assert the mod does not let the guest keep the old result silently.

### 28. Ravaged Capital: random allies and one-way handovers [web]

- *What / where:* *A Dangerous Apology*. Three Fragments of the Apology gate progress; handing one to the Storyteller
  destroys it. Allies that join "at random" (Armag, Dugath, Jamandi, Surtova, Darven) and stop advancing after some
  fights; enemies teleport in and spawn behind the party in several places. Weren Degar is exposed as fake with
  Knowledge (Arcana) DC 48, otherwise the party dismisses him or lets him "help". Skipping the Jabberwock fragment fight
  forfeits a chest with a Composite Longbow +5. Two Jabberwocks (SR 31, DR 15/-, 455 HP) and an Adamantine Golem. The
  curse overview adds that the ally who arrives depends on earlier flags and alliance strength. [web, read, verified
  for the ally list and the flag dependence: *A Dangerous Apology* and *Lifting the Curse* agree]
- *Risk:* a "random" ally is a roll or a flag the joined copy must not repeat. The Arcana check is a per-character
  roll; the one-way handover and the chest forfeit are choices that must come from the host. Allies that stop
  advancing are AI state the mod already ships as one-sided. [inferred]
- *Covered:* Partial. `scriptrolls`, `scriptunits`, `dlgdecide`; scenarios `script-roll`, `spawn-onesided`,
  `story-box`. No late fixture.
- *Suggested scenario:* `random-ally-arrival`: on a Ravaged Capital fixture, trigger the ally arrival on the host;
  assert both copies list the same ally and the same count of enemies behind the party.

Fifth pass (2026-12-08, overnight web pass); nothing here has run in the game.

### 29. Pickup-triggered ambushes in the Apology: taking loot spawns enemies behind the party [web]
- *What / where:* Gamer Guides *The Cursed King: A Dangerous Apology*, a stored copy (retrieved 2026-10-18), read 2026-12-08: taking the 32,323-gold chest in the Castle Threshold spawns three Vilderavn behind the party; the hidden coins and
  potions in the Central Passage trigger an Ancient Will-o-Wisp and two Vilderavn ambush; the guide says "greedy detours ... trigger ambushes that can't be avoided once started". Declining the Jabberwock fight forfeits the southeast chest (Composite Longbow +5; already noted).
  Giving a Fragment to the Storyteller destroys it. Allies at the second Fragment fight: Armag or Dugath, and near the wagon Jamandi or Surtova; Darven "occupies" the northern Jabberwock for a short window.
- *Risk:* The spawn fires from the interaction of whichever character opens the chest; if that interaction is a host-only command, the spawn is created by the host copy only, and the guest copy sees the enemies appear late or not at all. The guide describes these as scripted (on triggers), not random, so the risk is the trigger being run on only one copy. The ally pair (Armag or Dugath, Jamandi or Surtova) comes from earlier choices (item 4 and the Chapter 5 flags).
- *Covered:* **Partial.** `trigger zones` shape in `walkthrough-middle.md` item 16; no scenario for a looted-container spawn in this area; `lantern-curse-rolls` and `lantern-phase-flags` cover the curse and boss flags only.
- *Suggested scenario:* `chest-spawn-sync`: in a fixture area with a chest linked to a spawn group, player 2's character opens it; assert the spawn group appears on both copies with the same count and positions within one tick.
- Confidence: [web, unverified], one stored copy.

### Addenda to existing items

- **Item 3 (House at the Edge of Time):** each mist trip with the Magic Lantern not equipped toggles the world state; the
  hub mirror shows only in World State 1; the basement is World State 0; the Ankou, a mirror and a chest holding The End
  are in the other state; a 28,173-gold chest opens after the change. The page does not say whether the toggle can be
  undone. A well needs the Lantern equipped. Entering a furnished chamber teleports Wild Hunt Scouts and Archers in; a
  mist chamber teleports the party to sealed second-floor areas. [web, read, unverified] Page also lists Perception
  36, 40, 44, 45 and Trickery 36 checks and Fortitude 21 saves (medusa gaze, Neverending Journey blinding). [web, read,
  unverified]
- **Item 6 (companion fates):** at the House, a Diplomacy option to get dirt on Nyrissa from Pludok ends in his death
  (a Strength 17 check on the waterclock frees him). The Gamer Guides numbering puts the House in chapter 6; the
  handoff brief called it chapter 7. [web, read, unverified]
- **Item 7 (kingdom clock timers):** the curse timer is **15 days** on the quest "The Cursed King", shown in the quest
  log. The Storyteller's line is the only source. **No page says what happens when the fifteen days run out**, whether
  travel, rest or fights cost days, or whether the timer pauses. Four starting objectives (Varnhold, Pitax, Flintrock
  Grassland, Oleg's Trading Post; the page also writes "Oleg's Tavern"). *How to Build a Kingdom* lists a quest "Time
  Limit: Enter House at the Edge of Time" with no day count. [web, read, verified for 15 days: overview and *Lifting the
  Curse* agree; timeout unknown]
- **Item 7, curse tiers (extends the Gap-fill round):** start: 40% of your d20 rolls auto-miss, 40% auto-hit for enemies
  (about 16% crits), 60% reduction to damage, BAB, saves and HP, cantrips only. After Oleg's: 30% and 45%, spell levels
  1-2. After Vordakai and Varnhold: 20% and 30%, up to 4th. After the Flintrock allies: 10% and 15%, up to 6th. After
  Irovetti: removed. Tiers depend on objective order. A percent chance on every d20 is a per-roll random event on
  each copy. [web, read, verified: overview and *Lifting the Curse* agree] Mark this as a new high item for
  `attackhost`: whether the auto-miss roll is made with the host's d20 or the copy's own is the question. [guess]
- **Item 8 (Irovetti):** the Royal Palace page's second half agrees with the first: Irovetti with two Pitax Wardens and
  two Troll Guard Veterans, Overwhelming Presence, Displacement, Dominate Person, two Storm of Razors (30-foot cone,
  20d6, Reflex DC 27 half); at zero HP a cutscene brings Engelidis who heals him; the second defeat ends it, and the
  moral choice is "cosmetic" both times. Engelidis casts Seamantle (AC well over 50), Heal and Baleful Polymorph on the
  party. Loot: Gilded Key, the Briar, Rod of Razors. Alarms bring Golden Golems or Troll Guard Berserkers with Wardens
  and a Herald. Traps need Perception or Trickery 32; secret door Perception 35; crumbling wall Perception 35 and
  Athletics 40. No kingdom effects, timers or bugs on the page. [web, read, unverified]
- **Item 9 (Nyrissa fight):** *Nyrissa* page: 502 HP, AC 51, DR 10/slashing, initiative +16, 46,080 XP; "Call Minions"
  summons 2 to 3 beasts "from the list" (a random pick). Two forms exist (Chaotic Evil, Guardian of the Bloom Chaotic
  Good) with two different final dungeon scenes (`FinalDungeon_NyrissaEvil`, `FinalDungeon_NyrissaGood`); other flags
  `Nyrissa_Dreamscape`, `MidBattle_Nyrissa`, `NyrissaGhost`. The page is marked a stub. [web, read, unverified] The
  fight is one-sided summons plus a flag branch, so `scriptunits` and a story-key repair apply; the pick of summon count
  is the thing to check. [inferred]
- **Item 10 (Lantern King) and Battle of Words:** *Showdown* gives four phases: disguise as Remus (about 500 HP, AC 50,
  four Vilderavn), Bard with five 20th-level Fighters (teleports, Mirror Image), Horned Hunter (575 HP, six attacks per
  round), then a **dialogue contest**, then the true form (710 HP). Winning the contest gives "Champion in the Game of
  Words" (better saves); losing it still leads to the true form. Some replies depend on alignment, others on a kingdom
  stat of ten. After the fight the Lantern King offers a prize; Nyrissa, if present, offers a counter-deal of
  perpetual war. No rounds, DCs or failure penalty are given. [web, read, unverified] The Lantern King page names
  nothing called "Battle of Words"; its closest match is the Rushlight boasting contest (below), which may be a
  different thing. Fextralife has no page (404 stub) so nothing confirms the term. [web, read]
- **Item 11 (skill-check chains), Rushlight Tournament:** boasting contest, step 1: Diplomacy 30 (call out cheating),
  Intimidate 25 (warn the bard) or, Neutral Evil only, Stealth 15 (stab him and leave). A failed Diplomacy loses only
  the success benefit, a failed Intimidate disqualifies, a failed Stealth evicts from the tournament. Step 2: Diplomacy
  25, Intimidate 20 or Bluff 20, each +5 if step 1 was not passed; winning or losing "the decision itself doesn't
  matter". Finale speech: Bluff, Intimidate or Diplomacy 27, or Tartuccio's Present as a fallback. Lost two events:
  Diplomacy 35; won two: Diplomacy 25; won all three: one or two Diplomacy 22 or Bluff 22 (DC 27 if the first check was
  failed or skipped). Drunk Bully: Intimidate 25, Bluff 25, Stealth 20, or 500 GP. Lockpick contest: 500 GP per try,
  Trickery 24, 36, 46; third chest trapped (Perception and Trickery 40). The page says you choose who rolls in the
  triathlon; it does not say that for the boasting contest. Drunken Brawl outcome depends on class and dice rolls. An
  electri tome has a 1-in-3 chance to add magical attacks. [web, read, unverified] Failed Stealth or a failed
  Intimidate is a permanent branch from one roll. [inferred]
- **Item 22 (Varnhold's Lot):** *Varnhold's Lot* page: the DLC is a separate save; choices import from the main game
  into it, and at the end the game asks whether to import the DLC save back ("some of the choices and gear will have
  effects on your main game"); best played after Season of Bloom and before The Varnhold Vanishing. Party: the hero,
  Maegar Varn, Cephal Lorentus, up to 3 mercenaries (Bruiser, Tehara, Gekkor or custom, with no companion dialogue).
  Experience settings "only active companions" and "only skill user" exist. "With the exception of Varnhold, once a
  location is left, it cannot be returned to" (10 locations, a book event with a young centaur). The Goblin Merchant
  sells imported unique items (for example Charon's Touch, Cloak of the Lion). [web, read, unverified] Two copies that
  import different DLC saves would hold different gear (`dlcimporthost` is the existing switch). [inferred]

Fifth pass (2026-12-08, overnight web pass); nothing here has run in the game.
- **Item 7 (curse):** the Gamer Guides *Cursed King* overview and the ludo.guide *Lifting the Curse* page (read 2026-12-08) again give only "fifteen days"; neither says what happens when it runs out or whether it pauses. They also state the curse's d20 effect: "40% auto-fail at the start, falling to 10% later", enemies auto-hit at the same rate, and curse reductions come in a set order from Oleg's, Varnhold, Pitax and the Flintlock Grassland. Fear Aura from Vordakai needs a Will 29 save. The runs-out question is still open.
- **Item 10 (Lantern King):** Gamer Guides *Showdown with the Lantern King* (stored copy, read 2026-12-08) agrees with the existing phase list (Remus form about 500 HP, AC 50, DR 10/Chaotic, four Vilderavn; Bard form with five 20th-level Fighters all named The Lantern King; Horned Hunter about 575 HP; then the contest; then the true form about 710 HP). New facts: the contest's options "may be gated by alignment or a Kingdom Stat reaching 10"; losing the contest still leads to the true-form fight (the only loss is the "Champion in the Game of Words" buff); Nyrissa, if allied, "stays back and uses Ray of Annihilation, which rarely hits him". Three endings: accept his prize, Nyrissa's counter-offer (if she is present; stronger if romanced, binds to perpetual war with him), or refuse and return. No rounds, DCs or failure penalty are given anywhere (still open). The page labels the Horned Hunter form "second" and "third" in different places (page inconsistency). Baleful Polymorph is "roughly a 5%" chance against the first form (a guess in the page).
- **Chapter 5 Pitax palace (Gamer Guides *Pitax Royal Palace*, offset 100,000, read 2026-12-08):** this chunk adds only check values (Perception 40 hidden chest, Trickery 38; Perception 35 and Trickery 39 door that sounds an alarm; trap Perception 32 and Trickery 32; candle mechanisms Perception 30; crumbling wall Perception 35 and Athletics 40; Golden Golem fumes Fortitude 21), and that the alarm brings Troll Guard Berserkers, Wardens and a Herald and makes Avinash Jurrg relocate "if he's still alive". Irovetti's phases and the endings are not in that chunk, so the first-chunk gap stays. Most of these numbers are already in the `walkthrough-late-sources/ch5.md` copies by grep (the Perception 40 string and the alarm occur there).
- **Chapter 5 *The River's Justice* (read 2026-12-08):** ambush approach Athletics, Mobility or Lore (Nature) 32 (any one succeeds); follow-up Trickery or Stealth 32, and an Athletics pick unlocks a boat-burning option; Vascari dialogue Diplomacy 32, 38 or 25, or Bluff 38 (marked Chaotic Neutral); naming Walsh Celvoway is believed more readily than naming Eimar Deschamps (Diplomacy 25 then 38); the Path of the Dreams project completes by itself under auto development. "Irovetti moves after enough time has passed" with no day count. The check bracket numbers are listed as check values and the page does not call them DCs. [web, unverified]
- **Patch 1.3 (steamdb.info/patchnotes/3697177):** "The Governor could fail to spawn in Irovetti's palace in the final chapter" and "the Varnhold's Lot DLC General could appear hostile in the final chapter" (both fixed): confirms the DLC/Governor shape in the existing notes. Patch 2.0.8 (steamdb.info/patchnotes/4587705): after finishing the DLC 2 campaign with a certain ending its main character could appear hostile in the player's tavern (fixed).
- **GOG 1.2.5d:** a camping encounter in Varnhold's Lot "broke the game" and an import window only allowed choosing the last save (fixed; gogdb.org, read 2026-12-08). Relevant to the DLC portal item: DLC camping is a separate encounter table.

### Notes judged wrong or contradictory

- The brief's "House at the Edge of Time is chapter 7" disagrees with the Gamer Guides numbering (chapter 6). The
  curse (chapter 7 in that numbering) is the next chapter.
- The pages give "Oleg's Tavern" and "Oleg's Trading Post", and "Invincibles" and "Immortals", for the same things:
  typos in the source.
- The *Nyrissa* page lists "Mystic Theurge" with 32 Fey levels and a stub body; do not trust numbers. Its remark that
  Irovetti loot is the Briar contradicts the *Nyrissa* biography only if two Briars exist; unresolved.
- *Throne room events* gives War of the River Kings a deadline of Day 1249 "X+60 days after unknown trigger": the
  trigger is not named, so the day is unverified.
- The Fandom wiki and Fextralife could not confirm any Gamer Guides number. Single-page numbers (DCs, HP) came from
  summarised reads and are approximate.

### Still unread after this pass

Fifth pass (2026-12-08, overnight web pass); nothing here has run in the game.
- Fextralife *Lantern King*, *Irovetti*, *Endings*; Fandom *The Cursed King/Queen* (still 404 or refused; not retried).
- The Gamer Guides Royal Palace remainder: the page loaded only to the first chunk; the second call (offset 100,000) returned the first-level notes, and Irovetti's phases and endings are probably beyond the cap of this tool.
- Varnhold's Lot and *Beneath the Stolen Lands* walkthrough pages: two searches returned only store pages.
- Battle of Words rounds, DCs and failure penalty; curse timeout; epilogue; New Game Plus; dungeon DLC seed.

