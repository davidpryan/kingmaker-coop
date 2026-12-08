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

## Fourth pass (2026-12-07): pages from the research handoff

**Sources.** Read 2026-12-07 (as page text; the fetch tool returns a condensed paraphrase, so wording is the reader's):
GOG forum changelog pages 1 (tail from 100,000 characters: 1.0.13 and hotfix 1.0.13b), 2, 3, 4, 5, 6
(gog.com/forum/pathfinder_kingmaker/changelog/pageN; page 2 and 4 each have a small unread gap, see the end);
Gamer Guides *Stag Lord's Fort*, *Baronation*, *Chapter 1 overview* (first 100,000 of 118,731), *Season of Bloom events
overview*, *Troll Trouble events overview* (first 100,000 of 112,769), *The Bloom in Tuskdale*, and the walkthrough
index; the fandom wiki pages *Stag Lord* and *Patch Notes* (page current to 2.1.7b, 27 May 2021) through the built-in
browser. Failed: Fextralife *Camping* (F in the web fetch; 404 with "no text in this page" in the browser, S); Fextralife
*Patch Notes* (S: index rows for 2.1.7 and 2.1.7b with empty cells, edited 7 Feb 2022); Steam discussions (S: content
preference wall); Reddit search pages (R: the browser pane refused them as "safety restrictions"); Owlcat forum (F:
expired TLS certificate, not bypassed; the site search redirected to a 404). No source was found for: a day-90 Stag Lord
game over; Chapter 1 hex claiming; Nok-Nok and Linzi recruitment in the second half of Chapter 1. Every GOG entry is
dated before 27 May 2021 (older than 2.1.7b) except 2.1.7 (20 May 2021), and is marked so below where it matters.
**Nothing here has run in the game.**

### 17. Ancient Curse calendar and exclusive branch choices in Chapter 2 [web]
- **What / where:** Chapter 2 runs on day counters of the quest "An Ancient Curse" (AAC). Troll Trouble: AAC starts at
  41 days; Troll Invasion appears at 15 days left; Tenebrous Dreams AAC +15 (needs *Beneath the Stolen Lands*), Sorrowflow
  +14, Eight-Legged Plague +13 and then every two days until handled [web, read, unverified: Troll Trouble overview].
  Part Two offsets from its start: Stefano Moskoni +191, Lost Child +186, Problem with Taxes +171, Shelyn's Chosen +156,
  Jaethal in Fury +146, Letter from Brevoy +141, Troll Raids +166/+136/+106/+91 [web, read, unverified]. Season of
  Bloom, days left on AAC3: 260 Monster Invasion, 255 Monster Sightings, 250 Linzi Has a Suggestion, 230 Letter from
  Maegar Varn, 205 Letter for the Baron, 135 Amiri Wants to Talk, 88 barony collapsing, 82/75/67 Dark Epidemic
  [web, read, unverified: Season of Bloom overview]. Both pages are stored copies from Oct 2026 and one reader's group
  lost control about 45 days past the last count. Warnings show two weeks ahead, and some curse events were moved
  earlier in 1.2 (Jan 2019) [web, read, verified: GOG page 3 and fandom *Patch Notes*].
  Exclusive choices carried by those events: Problem with Taxes (Lawful Evil gives no XP and taxes Oleg twice; Neutral
  Good forgives Oleg; Neutral cedes taxation to the Aldori) decides which Letter from Brevoy projects appear (six, for
  example Build Road 80 BP / 30 days, Fortify Trading Post 125 BP / 30 days, Pay Aldori 65 BP / 15 days); from 1.2.5 the
  outcome depends on alignment: Good, Neutral or Evil each give a different project set [web, read, verified: Troll
  Trouble overview and GOG page 3]. "Jaethal in Fury": the answer "I don't care to waste my time on this" ends her
  questline before it starts. Bartholomew stops appearing if Guiding Beacon is not finished before Troll Trouble ends.
  In the Bloom in Tuskdale, saving Jhod can mean Kesten dies; a Lawful-only option restrains Kesten [web, read,
  unverified].
- **Risk:** The calendar is deterministic only if both copies hold the same day count. A one-day offset fires an event
  card, a stat loss or a curse attack on one copy first [inferred]. The branch choices are one click, irreversible, and
  hidden behind alignment: if the joined copy computes the option list from its own alignment, it shows different
  buttons than the host [inferred]. Alignment may not be part of the state check (HANDOFF section 4b says to verify in
  `src/Session.cs`; not done here).
- **Covered:** Partial. `clock`, `clockjump`, `questclock`, `kingdomhold`; scenarios `ch2-kingdom-day`,
  `ch2-kingdom-events`, `quest-deadline`. No scenario picks a Problem with Taxes branch under different alignments.
- **Suggested scenario:** `ch2-taxes-alignment`: Ch2 fixture, host Neutral Good, guest copy forced to a different
  alignment value; open Problem with Taxes; assert both copies list the same options and the same Letter from Brevoy
  projects. `ch2-aac-day-offset`: advance the host one day past an offset, assert the joined copy shows the same
  pending event list.

### 18. Companion-presence gates and the controlled-character list [web]
- **What / where:** Quests and areas that need a companion in the party: Tuskgutter's Lair only opens with Amiri in
  the group (1.2); Nok-Nok could be added to the party too early in Goblin Village (2.0.8) and the Great Mother quest
  could not finish if Goblin Clearing was entered without him (2.1.2); locations needing certain companions could be
  entered without them (2.1.1); Harrim stayed in the party but lost dialogue after being sent away (2.0.7); Tristian
  spoke in dialogue when not in party (1.3.0m III); Stag Fort bandits now leave when you do; in 2.1.7 Linzi and
  Tartuccio were not added to the controlled-characters list after joining (fixed) [web, read, verified: GOG pages 3 to 6
  and fandom *Patch Notes* agree on the 2.1.7 entry]. Older: Jubilost's quest reduced the party to the main character
  (1.3.0m I); the Wildcards DLC installed after the prologue makes Kanerah and Kalikke skip a conversation; companions
  not in the roster could appear at Oleg's after a Guardian of the Bloom night visit (1.1.1c); all companions could
  vanish on loading during A Feast of Feasts (1.1.1c) [web, read, unverified, older than 2.1.7b].
- **Risk:** The gate reads "who is in my party and who do I control" at the moment of entry or dialogue. The joined
  copy has a different controlled list (it owns only its assigned members) and may arrive a moment later, so a gate
  can pass on one copy and fail on the other [inferred]. The 2.1.7 entry shows the list is itself a fragile fact.
  A quest a companion starts only in a copy that sees him in the party never reaches the other copy's journal [inferred].
- **Covered:** Partial. `repairparty`, `repairroster`, `partyask`, `influencecheck`; scenarios `repair-party`,
  `repair-roster`, `party-ask*`. Nothing tests entering a companion-gated area with the party split by owner.
- **Suggested scenario:** `gate-area-needs-companion`: host with Amiri owned by the guest, both copies enter Tuskgutter's
  Lair (fixture needed), then send Amiri away and try again; assert both copies agree on whether the entrance opens.

### 19. Save and load state that differs per copy [web]
- **What / where:** Fixes that show save data carries hidden state: enemy modifiers applied again on loading an
  autosave (2.0.4; "some effects may not clear" from old saves, 2.0.2); some item enchantment parameters such as save
  DCs not saved (1.1.6); a failed save could corrupt the previous one (2.1.2); quicksave and autosave count set to 1
  (2.1.1); the party roster not saved correctly when entering and leaving the Capital (1.0.13b); exit during a save
  write could corrupt it (1.0.13b); duplicated or missing portraits; loading in kingdom management could break it
  (1.1.3); some affected saves "cannot be fixed", workaround is to reload before the cutscene (2.0.6); Throne Room
  saves displayed the throne wrongly after 1.3 (1.3.2) [web, read, unverified: GOG pages 1, 3, 4, 5].
- **Risk:** The host sends a save; the joined copy loads it. Values the game did not store (a save DC, a modifier
  count) come out different after load on one copy and nothing in the state check names them [inferred]. A local
  autosave on the joined copy is a second writer of state [guess].
- **Covered:** Partial. `skipautosave`, `savedelta`, `buffparams`, `savebuffhost`, `diskroom`, `readysave`; scenarios
  `save-game-auto`, `save-load-cross`, `save-delta`, `buffparams`, `item-enchant`. No scenario saves and loads a
  character carrying a modifier twice.
- **Suggested scenario:** `reload-modifier-count`: host and guest each save and reload twice in a fight with a
  timed buff; compare buff counts and DCs on both copies.

### 20. Turn-based mode: initiative and the surprise round [web]
- **What / where:** Turn-based mode arrived in 2.1.0h (18 Aug 2020). Later fixes: starting turn-based combat with a
  full attack delayed the Initiative roll, wrongly computing flat-footed (2.1.5c); pre-battle commands cancel only when
  the battle starts and "allow you to get a significant advantage in the surprise round" (2.1.5d); characters could
  lose turns in a surprise round and enemies might not use all actions (2.1.7, both pages); a compound-shape AoE could
  freeze the fight (2.1.7) [web, read, verified: GOG pages 5 and 6 with fandom *Patch Notes*].
- **Risk:** Each initiative roll, who is surprised and the order of pre-battle commands are per-copy unless the host
  sends them [inferred]. A fight begun while one copy is in a cutscene is the likeliest split [guess].
- **Covered:** Covered for the order and mode: `turns`, `tbhost`, `hostturns`; scenarios `tb-join`, `turns`,
  `host-turns`. Partial for the surprise round: no scenario names it.
- **Suggested scenario:** `tb-surprise-round`: a scripted ambush on a Ch1 save with turn-based mode on; assert both
  copies agree on who was surprised and on the first turn order.

Fifth pass (2026-12-08, overnight web pass); nothing here has run in the game.

### 21. Nok-Nok recruitment is a choice gated by alignment and populace goodwill; Jaethal in the party forces hostility [web]
- *What / where:* Chapter 2, quest *Mother of Monsters* (starts after the Monster Invasion event is active and *The Seed of Sorrow* is done;
  Goblin Village location depends on whether the plague's cause was hidden at the end of *An Amusement for the Nobles*, otherwise it is found through the
  Illustrated Book at Lonely Mill). The player saves Nok-Nok from a Ferocious Owlbear (the guide says it shreds AC under 35), then chooses to recruit him or
  not (not recruiting lowers the coming civil unrest). The guide says recruiting is "safe" if the protagonist is evil, or good with enough populace goodwill
  (talked sense into Remus, told the truth about the plague, saved Madla, exiled or executed Tsanna). Sparing the goblin villagers (300 XP), the quest-giver or
  the trapper (67 XP each) is a choice; "Jaethal, if in your party, forces hostility in both cases" (the quest-giver and the trapper).
  Source: gamerguides.com `.../chapter-2-season-of-bloom/mother-of-monsters`, read 2026-12-08, a stored copy (retrieved Oct 2026, so possibly stale). Perception 23 and Trickery 23 and 25 are listed for caches (500 GP; 200 GP and a Potion of Cure Serious Wounds).
- *Risk:* Three inputs that the two copies can hold differently decide the branch: the alignment of the protagonist (the mod's state check may or may not
  include alignment: see the question in the handoff, section 4b), a populace-goodwill counter built from earlier choices, and whether Jaethal is in the party at that
  moment (player 2's controlled character set can change who is "in the party"). A different Jaethal state flips whether the villagers can be spared at all.
  The checks (Perception 23, Trickery 23/25) are per-character rolls.
- *Covered:* **Partial.** `jaethal-quest-needs-party` exists for the quest gate; no scenario found by grep for Jaethal's forced hostility in this talk or for the
  recruit-or-not choice's civil-unrest follow-up.
- *Suggested scenario:* `nok-recruit-jaethal`: host save at Goblin Village with Jaethal in the party, player 2 has no Jaethal in its own control list; run the
  spare-villagers dialogue on the host; assert the offered answers and the flag set (spared, hostile, Nok-Nok recruited) are identical on both copies after the
  talk, and that the Monster Invasion unrest event is the same on both after one day.
- Confidence: [web, unverified]: one page.

### 22. Auras bound to a point or an NPC, and modifiers re-applied on autoload [web, steamdb and gogdb patch notes]
- *What / where:* Patch 2.0.2 (10 June 2019): "autoloads no longer apply some modifiers to enemies multiple times, though some lingering effects may remain in
  affected saves." Patch 2.1.5 (13 Oct 2020): fixed permanent effects from auras tied to a point or NPC (the notes name Guarded Hearth) disappearing after the game was
  restarted. Patch 2.1.1 (1 Sep 2020): "issues with Nereids' aura in game saves". Sources: steamdb.info/patchnotes/3904764 (2.0.2) and gogdb.org release notes
  (2.1.5, 2.1.1), read 2026-12-08. All of these predate 2.1.7b, so they should be fixed in the target build, but the notes say old saves may keep lingering effects.
- *Risk:* The joined copy loads the host's save. Anything the engine rebuilds at load (area-bound aura buffs, re-applied enemy modifiers) is the part most likely to
  come out different between the copies after a load, and "may remain in affected saves" means a long-lived save can carry it forward. It shows up as a
  buff count, an AC or a save that differs by a small amount, which is hard to notice.
- *Covered:* **Partial.** `savebuff`, `reload-state`, `save-load-cross` and `load-mem` exist for buffs across load; none is named for an area-bound aura (Guarded Hearth,
  Nereid) on a point or NPC.
- *Suggested scenario:* `aura-after-load`: host stands in a Guarded Hearth aura, saves, quits and loads, then the joined copy loads the same save; assert both
  copies list the same aura buff on the same characters and that stat totals (AC, saves) match.

### 23. Failed save must not damage the previous save; quicksave and autosave slot counts [web, gogdb]
- *What / where:* Patch 2.1.2 (9 Sep 2020): "a failed save attempt could corrupt the previous save, so the old save is no longer affected". Patch 2.1.1: the number of quicksaves
  and autosaves "had been set to 1" and was fixed. Source: gogdb.org release notes, read 2026-12-08.
- *Risk:* Low in 2.1.7b if the fixes held. It matters only because the mod's host-save handoff and backups depend on a save file being complete; a save that fails
  halfway on the host (disk full, path) must not be the one shipped to the guest.
- *Covered:* **Partial** (`backup-restore`, `backup-events`, `backup-rolling` exist). Not known whether one covers a save that fails midway.
- *Suggested scenario:* `save-fail-handoff`: make the host's save write fail once (fake fault), then ask for a join; assert the guest gets the last complete save or a clean refusal, not a partial file.

### Addenda to existing items
- **Addendum to item 2 (checks):** Stag Lord's Fort numbers: front gate Bluff 21; west wall Athletics 20 (breach) or
  Mobility 20 (climb; a failed Athletics alerts the fort, a failed Mobility removes the option); boxes Athletics 19
  (else "four hours" pass); Perception 6, 16, 21, 22 with Trickery 17; chests Trickery 15 and 21; owlbear: Trickery 14
  seals it, Stealth 19 kills it (failure alerts the Stag Lord), Lore (Nature) 18 pacifies it; Akiros Lore (Religion) 18
  automatic, Diplomacy 23 (Neutral Good), Intimidate 18; Nugrah's cell Trickery 15; bandit bard's Hideous Laughter Will
  14; Ezvanki Keeg Diplomacy 18 or Lore (Religion) 18 [web, read, unverified: Stag Lord's Fort, Baronation]. Stag Lord:
  Lore (Nature) DC 17 analyse [web, read, unverified: fandom *Stag Lord*]. Patches changed rolls: lockpicking and
  trapwork use the highest total Trickery, not rank (Enhanced Edition, 7 Jun 2019); Diplomacy in the Littletown tavern was
  made harder twice (1.3.0m II and 7 Jun 2019); Darven's dialogue Diplomacy and Amiri's Flintrock DCs were changed
  (1.2) [web, read, unverified, older than 2.1.7b]. Two copies on different patches would roll different DCs
  [inferred]; the mod's version check is the guard [guess].
- **Addendum to item 3 (clock):** No source for the day-90 outcome (see the sources paragraph). Day-tick rules from
  the changelog: kingdom events after the 20th of a month stay resolvable to the end of the next month, shown wrongly
  on the card (1.1h); going into negative BP raises unrest only from the next day (1.1h); story quests with a time limit
  show a timer once two months remain (2.0.0); "Arrest Morhalan" got more time (1.1h); Valerie's start event was active
  only 10 days (1.0.10, extended) [web, read, verified for the first two and the timer: GOG page 2 and fandom *Patch
  Notes*; unverified for the rest]. A guide comment says finishing Chapter 1 within 30 days gives a +2 dueling sword
  [web, comment].
- **Addendum to item 4 (kingdom events):** Advisor rolls became visible with their modifiers in 2.0.0, and mercenaries
  can be advisors; mercenary advisors failed to resolve events (2.0.4, again 2.0.6) [web, read, verified: GOG page 5 and
  fandom]. Events and projects can be cancelled (events count as failed; projects refund 90%) from 1.1.3 [web, read,
  verified]. Stuck states reported fixed: Amiri Wants to Talk, a councilor leaving as an event fires, Letter from
  Jamandi Aldori, Economy rank-up event, Tsanna's choice at Loyalty Rank 7 doubling the rank-up project (2.1.0h),
  projects stuck "failed" for an unknown cause (1.2.4) [web, read, unverified]. A large mercenary count froze the
  automatic kingdom calculation (2.1.3). Players who loaded old saves got no Crisis Points (2.0.5) [web, read,
  unverified]. Crisis Points and the event roll stay host-only if `kingdom` and `kingdomhold` hold [guess].
- **Addendum to item 5 (camp, rest):** Rest bugs fixed: resting with a charged healing touch hung the game (2.0.5);
  Ring of Circumstances bonuses resume after rest (2.0.6/2.0.7); Slayer's Studied Target stops after rest (2.1.4);
  companions died suddenly from a curse at the Camp at the Capital Gates (2.1.5c, both pages); rest took no time and did
  not cure Death's Door there (1.1h); animal companions stayed petrified after rest (1.1.1c); resting in a hub took 7
  hours instead of 8 (2.0.0 era post); rest banter could stick about a minute, Space skips it [web, read, unverified].
  Random encounter strength near the Shrike River, the Outskirts and the Northern Narlmarches was adjusted in 1.1
  [web, read, verified: GOG page 2 and fandom]. Fextralife *Camping* gave nothing.
- **Addendum to item 6 (scripted fights):** If one bandit survives at Stag Lord's Fort he flees and sounds the alarm;
  the guide says to "reload"; Kressle and Akiros join only when the Stag Lord is met or the alarm sounds [web, read,
  unverified, Stag Lord's Fort and Chapter 1 overview agree on the alarm note]. The Stag Lord: Chaotic Evil ranger 8, 92
  HP, AC 21, Savage Bow +12/+12/+7 for 1d8+9; he is Sickened if the player poisoned his wine at Thorn Ford earlier
  [web, read, unverified: fandom]. That earlier choice carries into the fight, so it must be one choice on both copies
  [inferred]. Greater Primal Owlbear in Tuskdale: about 450 HP, three attacks of about 30 to 40; "a guard may turn into an
  owlbear" and a peasant into a wyvern: random spawn swaps [web, read, unverified]. Fixes: the owlbear cage trapped
  players (2.0.7); the fence jump at the fort could not repeat (1.1.1c); Goblin Ambush and Technic League Hideout
  traps (1.1.1c) [web, read, unverified].
- **Addendum to item 10 (DLC):** DLC content could be unavailable until a game was loaded (1.1.4, GOG); Tiefling
  portraits showed without the DLC (1.1.5); 2.1.7b itself fixed "some premium edition and DLC items did not appear"
  [web, read, unverified for the first two; verified for 2.1.7b: fandom *Patch Notes* only, one page]. Kaessi
  appears only with The Wildcards; Tenebrous Dreams needs *Beneath the Stolen Lands* [web, read, verified: three pages].
- **Addendum to item 11 (moral choices):** The end of Chapter 1 is a three-way envoy choice: Kassil Aldori, Shandra
  Mervey (Surtova side) or Lander (neutral), made in Jamandi's dialogue, then a second talk ends the chapter. Joseph
  Sellemius gives 500 cartloads (1 cartload = 1 BP) tied to the Restov builders. Dovan: spare for a diamond (1,250 GP)
  and an amulet, or kill for different loot; Stag Lord outcome "is the same either way" [web, read, unverified:
  Baronation, Stag Lord's Fort].
- **Addendum to item 14 (game over):** A kingdom destroyed during an area transition crashed to the main menu (2.0.2);
  a destroyed kingdom could not view the last event (2.1.5c); events now name the quest that saves a dying kingdom
  (Enhanced Edition) [web, read, unverified]. In Chapter 2, unhandled Troll Raids and Eight-Legged Plague cause
  recurring stat loss; stats too low means a lost kingdom [web, read, unverified: Troll Trouble overview].
- **Addendum to item 16 (old bugs):** see the list below, which replaces the "unread from 1.0.12" caveat except for
  the pages named at the end.

#### Changelog facts that bear on 2.1.7b
Dates are the changelog's. "Any chapter" marks fixes in systems used everywhere. All [web, read, unverified] unless
stated; all but 2.1.7 are older than 27 May 2021. The 2.1.7b entry is on the fandom page only (item 10).
- **2.1.7 (20 May 2021, the build just before 2.1.7b) [web, read, verified: GOG page 6 and fandom *Patch Notes*]:**
  Deal with the Devil events at the capital square could fail to start (possible soft-lock); Edrist Hanvaki's reward
  could be claimed more than once; errors in Jamandi Aldori's dialogue at Flintrock; Linzi and Tartuccio not added to the
  controlled list; turn-based freezes and lost turns after a surprise round; excess saves in Last Azlanti mode. Fandom
  adds: XP given wrongly at the House at the Edge of Time, Troll's Lair entrance sometimes missing. Any chapter: the
  turn-based and controlled-list entries.
- **2.1.5c/2.1.5d (Oct 2020):** Mobility checks at the Castle of Knives could be made once; in Unfair mode the real
  check did not match the log; characters stuck on the Capital Inn second floor; aura effects tied to a point
  disappeared after restart. Any chapter: the Unfair-mode check mismatch, aura loss on restart.
- **2.0.x (2019):** Boggards' idle animation start randomised (2.0.6); Kalannah's final dialogue could end early;
  after loading an autosave modifiers applied several times (2.0.2/2.0.4); Harrim lost dialogue after being sent away
  (2.0.7); Ekundayo's pet uncontrollable after he left (2.0.5); respec fixes for Kanerah, Kalikke, Jaethal (2.0.1 to
  2.0.3). Any chapter: modifiers on autosave load, respec. Respec and polymorph have no switch in this repository.
- **1.1 to 1.3 (2018 to 2019):** Technic League Hideout could trap the party if entered first after "Cruel Justice"
  failed (1.1.1c); The Seed of Sorrow could stick after leaving the Old Prison (1.1.1c); Troll Trouble could not
  complete if Hargulka and Tartuk died together (1.1.1c); Tuskgutter's Lair needs Amiri (1.2); Jaethal's "Chase My
  Shadow" no longer leaves her unkillable (1.2.6); Amiri made barbarian chief while dead or absent stuck "The
  Twice-Born Warlord" (1.2.3, Chapter 4); two region upgrades did not count (1.2); Kassil Aldori vanished from the
  Throne Room when Kesten Garess died (1.1h); coronation skipped on leaving the Throne Room now starts on its own (1.3.2).
  Any chapter: Throne Room events, region upgrade count, coronation.
- **Nothing found** in pages 2 to 6 on: a day-90 game over, hex claiming, Nok-Nok recruitment beyond the entries
  in item 18, or a randomness change in Prologue to Chapter 2 beyond the Addendum to item 2.

Fifth pass (2026-12-08, overnight web pass); nothing here has run in the game.
- **Item 16 (known bugs fixed before 2.1.7b):** hotfix 2 of Sept 2018 (gamebanshee.com/k4h3d, read 2026-12-08, article date 29 Sep 2018) lists, among others, "random encounters
  with creatures too difficult to the current average party level could be rolled" and "monsters in random encounters gave incorrect XP", both fixed. Random-encounter level
  is therefore chosen from the average party level: two copies with a different party list or levels could roll different encounter strength. [web, unverified; one source]
  Also "some companions joined the party fatigued and damaged in Ancient Tomb and Old Sycamore areas" (fixed). `GOG 1.2.4`: automatic unsticking for kingdom projects stuck in a
  "failed" state; `1.2.5`: "Problem with Taxes" and "Letter from Brevoy" events could get stuck if started on 1.0.9 (gogdb.org, read 2026-12-08).
- **Camping (new detail from gameplay.tips, a stored copy, read 2026-12-08):** a hunter "goes out for a random time and returns with a random amount of rations"; the
  slider caps camp time (a 9-hour need with a 14-hour slider leaves the hunter 5 hours); a helper adds a flat +2 to the lead's skill check; a failed watch Perception
  check leaves medium and heavy armor off and gives the enemy the first rounds; Camp Camouflage (Stealth) lowers the odds of a random attack. These are rolls of the
  camping copy; the existing note (`blueprint-scan-random.md` item 4) already treats the camp as host-only. [web, unverified]
- **Chapter 1 end (Baronation, gamerguides `.../chapter-1-claiming-the-stolen-lands/baronation`, read 2026-12-08):** the envoy choice (Kassil Aldori, Shandra Mervey, or Lander the
  neutral) is a political choice; talking to Jamandi again "to earn your due" ends Chapter 1. Checks: Diplomacy 18 (Ezvanki Keeg, free shrine), Lore (Religion) 18 (90 XP option).
  A reader comment mentions a +2 Dueling Sword for finishing within 30 days; the page does not confirm it, so it is a [web, comment, unverified] 30-day reward timer, not a source for the day-90 question.

### Judged wrong or in tension with other lines
- The "(fandom wiki)" label on the Camping read is wrong: the URL is Fextralife.
- The Troll Trouble overview lists Troll Sightings at AAC +2 and also "about two weeks" in; left unresolved.
- Dates differ by a day: 2.1.5c is 13 Oct 2020 on the fandom page and 14 Oct on GOG.
- Second Breath failing before Season of Bloom is dated 2.0.6 on the fandom page and 2.1.0h on GOG page 5.
- The sword for finishing in 30 days is a user comment only; the second-pass text treats it as a fact.
- The existing item 16 says the changelog was read to about 100,000 characters; pages 2 to 6 are now read.

### Still unread after this pass

Fifth pass (2026-12-08, overnight web pass); nothing here has run in the game.
- Fextralife Camping and the Fandom *Stag Lord* page: both returned "client_error" from the cloud fetch (R/F, second try, stopped).
- The page for Chapter 1 hex claiming, the day-90 outcome and Linzi's recruitment: still no source (the Baronation page has none).
- GOG changelog entries older than 1.2 and gogdb's tail (read only to about 1.2).
- Steam, Reddit, Nexus and Owlcat forum bug reports: Steam is an interstitial shell (S); Reddit and Owlcat were not reachable by the search tool (a domain-restricted search was rejected by the proxy).

