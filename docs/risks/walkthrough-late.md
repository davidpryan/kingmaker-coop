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

Still not found: epilogue slides and new game plus, Irovetti's kingdom effects, Battle of Words rounds, DCs and the
failure penalty, the curse timeout, floor modifiers in the dungeon. These need a real run or a reachable source.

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
