# Co-op risks from walkthroughs: Prologue, Chapter 1, Chapter 2 (2026-12-07)

Research only. Nothing here was played or run. Sources are public walkthroughs (Gamer Guides, Fextralife, rpgsite, a GOG
changelog). The fandom wiki and Steam/Reddit threads could not be fetched, so **no community bug report is cited** and
every "why risky" is inference from the mod's design (`CONTEXT.md`, `docs/generated/features.md`), tagged [guess]
unless a source says otherwise. The three raw lists (34 to 35 items each, with URLs) are in `docs/risks/raw/`.
Chapter boundaries differ between sources; Varnhold Vanishing starts after the kingdom exists and belongs to the
Ch3-4 report. "Scenario" means a file in `tests/scenarios/`; **almost all were never run in the game** (HANDOFF.md),
so "covered" means a scenario exists, not that it passed.

Rank = likelihood a two-player session hits it early x how badly a desync would hurt (lost save, dead-end quest).

## Ranked list

### 1. Party composition decided by alignment-gated dialogue (Prologue end, Ch1 recruits)
- **What / where:** The Tartuccio accusation scene and earlier answers set alignment, which decides who joins:
  Valerie or Harrim, Linzi or Jaethal; Amiri always. Companions also join or leave by script (Tartuccio's temporary
  stay, Octavia and Regongar freed together at the Technic League camp, Tristian at the Temple of the Elk, an old
  companion lured back at the Ancient Tomb only if you arrive before Thorn Ford).
- **Why risky:** Roster and who-owns-whom change with no party screen involved; the order in which areas are visited
  changes who exists. A joined copy that rolls a different answer or visits in a different order has a different party.
- **Covered:** Partly. `party-ask*`, `repair-party`, `repair-roster`, `party-notes` (switches `partyask`, `repairparty`,
  `repairroster`, `partynote`) test recruits via shortcuts, not the story's own joins.
- **Suggest:** `prologue-join-by-dialog`: both copies at the accusation scene, host answers, assert roster and owners
  on both. Needs a prologue save (the start of a new game is enough).

### 2. Skill checks and random picks inside conversations and scripts
- **What / where:** Dozens: hallway traps (Perception 5, Trickery 10), rubble (DC 7), Valerie rescue (Athletics or
  Diplomacy), Harrim's dying dialogue, Akiros (Diplomacy 23, Religion 18 or Intimidate 18, else he fights and calls
  bandits), Kressle talk-down, fort wall (Athletics/Mobility 20, failure alerts the fort), Lost Child (Perception 26,
  Trickery 37), Candlemere (DC 19 to 30).
- **Why risky:** A different roll on the joined copy means a different branch, a different fight or a lost reward.
- **Covered:** Switches `dlgdecide`, `scriptrolls`, `hostlists`, `inspecthost`; scenarios `dialog-check-decide`,
  `script-roll`, `script-lists`, `influence-check`. `dialog-check-decide` skips when nobody near has a skill check.
- **Suggest:** Prologue hallway-trap scenario (a skill-check object plus a trap, both copies near it) and a
  fixture-based Akiros branch at Thorn Ford.

### 3. Global day clock, quest deadlines and time-skips
- **What / where:** Three-month deadline against the Stag Lord from 11 Rova (Ch1). In Ch2 the kingdom runs on a day
  timer where events fire at fixed days left; region claims and projects auto-skip two weeks; rest and camp advance days.
- **Why risky:** One copy ahead by a day fires an event or a deadline early. Time skips from kingdom screens change
  the clock for everyone.
- **Covered:** `clock`, `clockjump`, `questclock`, `hostgameover`, `kingdomhold`; scenarios `quest-deadline`,
  `clock-jump`, `ch2-kingdom-day`, `ch2-kingdom-events`, `interchapter`.
- **Suggest:** `ch2-region-claim-skip`: claim a region (about 225 to 400 BP) and assert the clock, BP and the pending
  event list on both copies after the two-week skip.

### 4. Kingdom events: dice, advisor auto-resolution, audiences
- **What / where:** Event cards: the leader rolls a skill check, Crisis Points add +5. Expiring events are resolved
  by an auto-assigned advisor with a hidden outcome (Eight-Legged Plague: -10 Community, -10 Loyalty). Every 20
  stat points an advisor asks for an audience with a problem; repeated displeasure makes the advisor quit.
  A GOG forum report says the "Advisor Requesting an Audience" card does not clear even after a reload.
- **Why risky:** The check must be the host's roll only, and the card state (open, expired, cleared) must match.
- **Covered:** `kingdom`, `kingdomhold`, `hostwindows`; scenarios `kingdom*`, `ch2-kingdom-*` (one early save, never run).
- **Suggest:** `ch2-event-expiry`: let an event card expire with advisors assigned, compare outcome and stat changes;
  `ch2-audience-stuck`: open the audience card, reload the joined copy, assert the card is the host's.

### 5. Camp, rest and camp ambush
- **What / where:** Camp placement, rations (4 given, one per camp), hunting and cooking rolls (Lore Nature vs area
  DC; Knowledge World vs DC 20 buffs), watch shifts, random attack with the party prone, Guardian of the Bloom cutscene
  that interrupts the first rest at Oleg's, companion camp abilities (Jaethal undead). Short rations make hunters
  stay out and lengthen camp. In the fort you cannot rest: exit to the map first.
- **Why risky:** Camp rolls and the night event are random; units spawn on one copy; a cutscene fires during rest.
- **Covered:** `campnote`, `campunits`, `rng` ; scenarios `camp-*`, `rest-encounter`, `ch2-camp-rest`, `book-event`.
  No scenario covers hunting or cooking rolls, companion camp abilities or a cutscene that interrupts rest.
- **Suggest:** `camp-cook-hunt` (assign roles, compare food and buffs on both copies) and `camp-cutscene-interrupt`.

### 6. Scripted fights with reinforcement waves and boss phases
- **What / where:** Prologue bedroom ambush, garden fire, final assassin wave (archers, a Mirror Image and Cause Fear
  caster, three Rift Channelers); Oleg's defence (about ten bandits, archer, traps, tar, Alchemist Fire); Tartuccio
  (Fireball, kobold waves); Stag Lord with priestess, Kressle and Akiros may join mid-fight; Bear-like Treant at the
  Temple of the Elk (hard at level 2); Dazzleflare, Seed of Sorrow.
- **Why risky:** Wave timing, health-triggered calls for help, last-survivor-rings-the-alarm AI, and allies joining
  mid-fight are all scripted state that must come from the host.
- **Covered:** `scriptunits`, `healthtrig` (no scenario runs `healthtrig`), `mirrorhost`, `confusionhost`, `pithost`,
  `spawn-*`, `crowd-*`, `fight`.
- **Suggest:** Fight-by-name scenarios on a Ch1 fixture: Oleg's defence, Stag Lord mid-fight joiners. First give
  `healthtrig` a scenario.

### 7. Cutscenes, forced travel and chapter switches
- **What / where:** Party split after the prologue with forced travel (you to Oleg's, Tartuccio's group elsewhere);
  Jamandi chapter switch; end-of-chapter banquet; kingdom founding; Ch3 hand-off.
- **Why risky:** A story teleport on one copy only, or both copies reaching the cutscene at different times.
- **Covered:** `scripttravel`, `travelsave`, `travelfollow`, `repair`; scenarios `script-teleport`, `cutscene`,
  `interchapter`, `field-cave-go`. The real chapter switch is not covered (`book-start` is a shortcut).
- **Suggest:** `prologue-split-travel` and `ch1-end-chapter-switch` (already planned as `mid-cutscene-chapter-switch`
  in `docs/research/chapter-coverage.md`).

### 8. World-map travel, hex exploration and random encounters
- **What / where:** Fixed-route travel to Oleg's (return to Restov allowed), scripted "random" Thylacine fight at the
  fork, Technic League near the hut, random Goblin Ambush, Stefano Moskoni encounter, a 3 to 4 day Silverstep trip.
- **Covered:** `maptravel`, `mappawn`, `encounterfollow`, `mapcheck`; scenarios `map-*`, `ch2-map-travel`.
  A scripted "random" fight versus a rolled one is not distinguished.
- **Suggest:** `ch1-thylacine-fork`: travel the fixed route and compare the encounter on both copies.

### 9. Companion-specific quests, gated on party membership
- **What / where:** Jaethal's quest needs her in the party; Harrim's "Unwanted Legacy" starts only with Harrim;
  Amiri's Tuskgutter hunt may force a solo segment [guess]; Jubilost, Ekundayo, Bartholomew (vanishes if Troll Trouble
  ends before Guiding Beacon); Ekundayo can leave over sparing a king; Valerie, Linzi, Kaessi quests.
- **Why risky:** A quest starts or does not depending on who is in each copy's party at that moment.
- **Covered:** `influencecheck` only reports influence. No scenario for quest-gated-by-companion.
- **Suggest:** `jaethal-quest-needs-party`: try the quest start with her in and out of party, assert both copies agree.

### 10. DLC-gated content differs between copies
- **What / where:** Kaessi's quest needs "The Wildcards"; "Tenebrous Dreams" needs "Beneath the Stolen Lands".
- **Covered:** `dlcitems`, `dlcimporthost`; scenario `dlc-import`. Quest and companion gating by DLC is not.
- **Suggest:** Join check scenario with one copy lacking a DLC (needs the owner to say which test copy has which).

### 11. Moral choices that rewrite later options
- **What / where:** Oleg's shakedown (extort gold or fight), Old Sycamore faction choice (neutral needs neutral
  alignment), Tartuccio relic truth-or-lie with a delayed faction attack, spare or kill Dovan, four-way choice after
  the Stag Lord, Letter from Brevoy (six Aldori projects, Problem with Taxes), Troll Lair branch, Kingdom of the
  Cleansed.
- **Why risky:** One click; a crossed click or two players answering decides the branch. Delayed consequences appear
  days later.
- **Covered:** `storybox`, `dlgcross`, `dlgdecide`, `hostask`; `dialog-crossed`, `story-box`.
- **Suggest:** `ch1-stag-lord-choice` fixture scenario: both players click different options, host's wins, check flags.

### 12. Order-dependent quests and area-visit order
- **What / where:** Akiros appears at Thorn Ford only if you arrive before the Ancient Tomb; Tristian depends on
  whether Tartuccio was dealt with; Quest handoffs (Nugrah's note, Svetlana's Ring, Fangberry, Bokken ingredients).
- **Why risky:** If the host and joined copy travel in different order (the joined copy follows with a delay), the
  scripts that run on arrival differ. The mod mostly follows the host's area changes, which should help, but
  nothing tests arrival-triggered scripts.
- **Covered:** `areafollow`, `areahost`, `scripttravel`; `area-follow`. Not the quest side effect.

### 13. Traps, hidden objects, puzzles, secret doors
- **What / where:** Prologue statue puzzle, secret doors, hidden stone block, armory door; Oleg's invisible oil trap
  (1.0.x hotfix, may be fixed); owlbear and Auchs traps; Old Sycamore trapped dungeon and root-door fight.
- **Covered:** `traps`, `floors`, `hostlists`; `traps`, `field-trap*`, `script-lists`. Puzzle state (statue) not covered.

### 14. Game-over conditions
- **What / where:** Death of a key character (Jaethal's death was a game-over bug in 1.0.x), kingdom collapse from
  overlapping raids and epidemics, failed deadline.
- **Covered:** `hostgameover`, `showgameover`, `deathdoor`; `quest-deadline`, `party-wipe`, `deaths-door`.
  Suggest `key-companion-death` (one companion dies on the host; joined copy must show game over only with the host).

### 15. Vendors, loot, mercenaries
- **What / where:** Oleg's vendors and hidden loot, mercenary hire (Anoriel Eight-Eyes), Stag Lord/Auchs/Dovan loot,
  storyteller turn-ins, Singing Anvil 10,000 GP and Restovic 4,000 GP purchases, banquet 500 BP supplies, BP bought
  at 80 gold each.
- **Covered:** `vendorstock`, `vendorprice`, `lootlists`, `mercask`, `stash`, `rewardhost`; most `field-*`, `vendor`,
  `sell-table`, `mercenary-ask`. Gold-to-BP conversion not covered; suggest adding to the kingdom scenarios.

### 16. Known 1.0.x-era bugs (second pass: all listed as fixed before 2.1.7b)
The GOG changelog (read to about 100k characters; 1.0.12 onward unread) lists these as fixed. They show where the game's
scripts are fragile, not live bugs. Jaethal's undead summon producing too many skeletons; a Kergan dialogue after a cutscene at Thorn River Ford;
a captured companion left prone or invisible at the Technic League camp; Linzi's ring and death teleport; a Vesket +8
size bonus in Lost Child per one guide. Source: GOG hotfix changelog and one guide. Worth checking only if the
mod is run on those spots.

## Second pass (added 2026-12-07)

Findings from `docs/risks/raw/d-gaps.md` and from reading the scenario headers. Same limits: Steam, Reddit, Owlcat
forum, Nexus and the fandom Camping/Stag Lord pages did not load.

**Corrections to the list above**
- **Deadline (item 3):** the Stag Lord deadline is 90 days ("three months", before Kuthona), counted from the start of
  Chapter 1, so the Prologue costs nothing. Finishing in 30 days (60 left) gives a +2 dueling sword; Oleg's extra
  reward needs 60+ days left. Camp and rest eat into the same timer. What happens at day 90 was not found. Ch2 kingdom
  events expire on the first day of the next month. No other timed quests in Prologue to Ch2 were found.
- **Camp (item 5):** roles are hunter, cook, camouflage and guards, all dice rolls, a helper adds +2. A guard's
  Perception roll against the enemy's Stealth decides if a night attack is a surprise. One ration per member per camp
  (Jamandi gives 4). The host would have to send the role rolls, the attack outcome and ration counts; the mod's
  `camp.roles` line covers jobs, not the rolls themselves. Companion camp scenes, banter, and Ch2 camp specifics were not found.
- **Coverage column, after reading the scenario headers:**
  - `script-lists` is only a smoke check: its counts may stay 0, so it covers nothing real. Its own header says to
    walk a level with a scripted wave or hidden object.
  - `script-roll` runs synthetic checks made in code, not a story script.
  - `dialog-check-decide` is skipped when nobody near has a skill check; run C found none.
  - `cutscene` and `interchapter` use the bot's shortcuts (`play-cutscene`, `book-start`), and say a difference seen
    only after them must be checked against a real cutscene or chapter change before it is called a bug.
  - Camp: `camp-ambush`, `camp-jobs`, `rest-encounter` and `ch2-camp-rest` cover the ambush, the jobs line and slots.
    `ch2-camp-rest` needs the Ch2 fixture and was written against the fake game. Nothing covers the hunt or cook rolls.
  - `party-wipe` ends the host's game, so it must be the last scenario of a run.
- **Community-bug item:** one bug matters for co-op: Akiros's dialogue after the Stag Lord wall failed if the formation
  spread the party out (fixed in 1.0.8). Also fixed: Nok-Nok blocking departure from Oleg's (1.0.8), Linzi vanishing from
  the party (1.0.11), resting at the capital kicking players to the main menu (1.0.7) and freezing with throne-room
  events active (1.0.11). Nothing could be confirmed as still present in 2.1.7b.
- **"Thousand Voices"** was not found in any Kingmaker source: treat it as not a Kingmaker mechanic.

**Mechanics outside walkthroughs (all [guess], none sourced):** companion banter and camp dialogue, level-ups from
story XP, scripted item grants, pause during cutscenes, two players clicking in one dialogue (covered by `dlgcross`),
encumbrance, formation (the Akiros bug above is the one sourced case), summons and animal companions (`summonowner`,
`summonids`), polymorph, crafting. Formation and polymorph have no switch or scenario in the repository.

**Still not found:** Ch1 hex claiming, the end-of-Ch1 cutscene and the founding sequence, Ch2 rest details, any real
Steam or Reddit report. These need a source that loads, or a play-through.

## Gaps in this research
- No rest/camp mechanic detail from Ch2 sources; "Thousand Voices" was not found in any source and may not exist.
- Prologue/Ch1 day deadlines other than the three-month one were not found.
- Source pages were cut at about 100k characters, so late-chapter details may be missing.

## Where to start (cheapest first)
1. Items 1, 2 and 7 need only a new-game save: they sit in the prologue, which the owner can reach in minutes, and
   cover the highest-ranked risks.
2. Item 6 `healthtrig` has a switch and no scenario: build one regardless of chapter.
3. Items 3 and 4 extend the existing `ch2-*` scenarios; they only need the Ch2 fixture from `docs/research/chapter-coverage.md`.
