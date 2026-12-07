# Co-op risks from the game's systems (wiki pass): ranked list (2026-12-07)

Research only: nothing here ran in the game and no code changed. Question: which mechanics of Pathfinder: Kingmaker
could break 2-player sync, and what in this repository already covers them? Companion to the chapter-walkthrough risk
passes; this one reads by system, not by chapter.

**Sources and limits.** Tags as in `docs/game/README.md`. **[wiki]** = read on the Pathfinder: Kingmaker fandom wiki
this session. Read in full or nearly: *Kingdom*, *Kingdom events*, *Advisors*, *Camping*, *Encumbrance* (a stub),
*Condition*, *Romance* (first part: general rules, Tristian), *Animal Companions* (first part), *Companions* (main
table), *Respec*, *Polymorph* (the spell page), the whole Kingmaker part of *Bugs*. Read in part: *Throne room
events* (first ~5 000 characters), *Artisans* (first ~6 000), *Kingdom projects* (first ~4 500). **[knowledge]** =
general knowledge of the game, not re-checked on a page. **[guess]** = inference about the mod. Not found: a weather
page (404), pages for hunting, cooking, mounts, summons and fatigue by those names (hunting and cooking are sections
of *Camping*, fatigue is a row of *Condition*; summons and mounts have no mechanics page in the *Mechanics* category).
The cloud container cannot reach the wiki (proxy refuses); pages were read through the built-in browser on the
owner's computer. Treat every [knowledge] line as a lead to check, not a fact. "Corruption" is a Wrath mechanic and
is left out. Coverage was checked by grepping `src/`, `tests/`, `tests/scenarios/` and `NOTES.md`, and reading the
headers of the camp and kingdom scenarios; the in-game status of every scenario is "never run in the game" unless its
header says otherwise (CONTEXT.md: seen working only on one Mac, plus one early two-computer session).

Ranking = likelihood of a desync in normal play x how hard it is to notice and repair. Format per entry: what happens,
why it is risky, coverage, suggested scenario.

---

## 1. Kingdom events: rolls, deadlines and "ignored" penalties on the game clock

- **What happens [wiki].** About 300 events and 100 projects. An advisor resolves an event by rolling a die plus the
  advisor's post bonus plus 2 per stat rank against the event's difficulty: Disaster (8+ below), Failure, Success,
  Triumph (7+ above). The roll happens *when the event resolves*, days later. An ignored problem costs stats, and the
  story chains (Bald Hilltop: "-1 Community, -1 Loyalty every 2 days until resolved", up to -10/-19 on ignore) tick
  with the days. Projects (rank-ups take 14 days) speed time up "automatically until completed".
- **Why risky.** The roll, the day count and the periodic penalties all run off the game clock. A joined copy that
  rolls its own event result or ticks its own penalty ends with different stats, build points, unrest and later
  event pools (the pool depends on stats and flags). Unrest decides a +1 to -4 modifier on every later roll, so one
  differing roll compounds. Time sped up by a project is a long unattended stretch on both copies.
- **Coverage.** Good on the "view-only" side: `kingdomhold` (player 2 stays out of the screens, loads nothing),
  `kingdom` (plain values corrected in place, else the host's save), `kingdom-day`, `ch2-kingdom-day`,
  `ch2-kingdom-events` (host starts an event, assigns, passes days, resolves; compares both copies), `kingdom.txt`,
  `kingdom-screen`, `kingdom-view`, `src/Kingdomsteps` / `KingdomstepsTest`. Gaps: the scenarios compare *one* event;
  none holds a multi-event chain with a periodic penalty running across a long speed-up, none checks that the
  *roll* is the host's only (the host resolves it, so by design yes, but a joined copy's own timer for
  "every 2 days" penalties is not named in any switch), and every one of these is fake-game only.
- **Suggested scenario.** `kingdom-chain`: from the ch2-kingdom fixture start a multi-day story problem (the Bald
  Hilltop chain is a good one), leave it ignored for 6+ days on the host through a long project speed-up, resolve one
  of the three with a non-default advisor, then `expect-same` for stats, unrest, build points and event list on both
  copies, with `kingdom-loads` at most 1.

## 2. Advisors who quit, die or are recruited: the roster is irreversible

- **What happens [wiki].** Ten stats each need an advisor in a post; an advisor who thinks you argue too much "will
  quit forever" when you rank up a stat. Companions are assigned to posts; a post-ranking project needs the advisor
  present. Advisors have alignment-dependent outcomes (the event tables list per-advisor differences).
- **Why risky.** A quit is permanent, so a one-sided quit (the joined copy resolving the discussion itself) is not
  repairable by a state check that only corrects "plain values". The throne-room conversation is a *dialogue*, so it
  also goes through the dialogue-answer paths. If player 2's party holds a companion that is also the advisor, the
  advisor's availability (busy on an event) changes who can be recruited or reassigned.
- **Coverage.** `kingdom-advisors` (bot fills the seats), `GameBridge.Kingdom.cs` handles advisors (LeaderState
  facts), `storybox` and `dlgdecide` for answers, `repairroster` for lost recruits. No scenario drives the
  rank-up *discussion* with a refusal that makes an advisor quit, and nothing checks the lost-advisor case on the joined copy.
- **Suggested scenario.** `kingdom-advisor-quit`: host opens a rank-up discussion and picks the answer that angers the
  advisor; player 2 must see the advisor leave without loading (or with one load) and `kingdom-state` must match.

## 3. Camping: rations, hunting, cooking, watch and ambush, one random pile

- **What happens [wiki].** Camping needs one ration per party member. One member hunts (Lore (Nature) vs a terrain DC;
  3 hours per extra ration, 1 hour per point of margin; a fail by 5+ ends the camp in an attack), one cooks
  (Knowledge (World); a 24-hour party buff, favourite recipes give companion-specific extras), one camouflages
  (Stealth, lowers attack chance), two keep watch (Perception vs the enemies' Stealth: the winner wakes the party,
  the loser takes a surprise attack), one uses a special ability (Harrim lowers the attack chance each night shift;
  Jaethal brings two undead guards that fight; Linzi, Jubilost, Ekundayo, Tristian, Valerie, Amiri change rations,
  time, healing or the first battle's bonus; Nok-Nok/Maegar set traps; Octavia/Cephal an alarm). Dungeons forbid
  hunting and cooking and raise the attack chance. A camp can be attacked, then resumed.
- **Why risky.** Every one of these is a skill check or random roll that a joined copy would roll by itself, and the
  results change the host's *clock* (hunting hours), rations, buffs (24 h meal buff, +damage next battle) and who is
  in a fight. A meal buff or "+1 damage in the next battle" present on one copy only is a real hit-point
  difference an hour later. The ambush spawns units, which is the already-known "one-sided units" problem.
- **Coverage.** Strong for the camp screen and its roles: `campnote` (camp requests answered, roles sent as
  "camp.roles"), `campunits` (attackers made on both copies under host ids), `campwire`, `camp-ask`, `camp-jobs`,
  `camp-ambush`, `field-camp`, `field-camp-go`, `ch2-camp-rest`, `rest-encounter`, `restheal`/ration flags in
  `precheck`. `hostlists`/`scriptrolls` cover scripted skill checks. Gaps: no scenario exercises *cooking* or
  *hunting* by name (grep: no scenario mentions them; only `field-trap-hunt`, which is a trap hunt), the 24 h meal
  buff and the "first battle" buffs (Amiri, Valerie) are covered only by the general buff checks (`combatcheck`,
  `buffends`), and the camouflage/watch roll is not named in any feature switch. [guess] They are rolled by the game on
  the host's side because the camp is host-driven, but this has never been compared on the joined copy.
- **Suggested scenario.** `camp-meal`: host assigns a cook and a hunter in the camp screen, rests 8 h; after the camp
  `expect-same` rations, hours, party buffs (with their end times), and Amiri's/Valerie's first-battle bonus, then
  a fight on a joined copy to see the bonus consumed once on both.

## 4. Quest deadlines and "time-limited" story objectives

- **What happens [knowledge].** Several quests and events fail after N days (AutoFailDays); the kingdom's day passes
  by travel, rest and the kingdom screen's skip. Missing one ends the quest's branch for good, and a few chapter
  gates (the late Stolen Lands deadlines, the main-quest assaults) can end the game.
- **Why risky.** Each copy's clock moves differently (a camp is hours on the host only; `clock` and `clockjump` ease
  the difference). A deadline that fails on one copy alone changes story flags, and a "game over" action is permanent.
- **Coverage.** Good on paper: `questclock` (host runs deadlines, the joined copy runs none), `hostgameover`,
  `showgameover`, `QuestclockTest`, `quest-deadline` scenario. Gap: the scenario's own header says Run B on 0.9.4
  skipped because the test save had no started objective with a deadline; the "objective-start" members are marked
  GUESSED. So the best-covered item on the list is also one that has not run.
- **Suggested scenario.** Already written (`quest-deadline`); the missing piece is a fixture with a real deadline
  objective, plus a *long rest across the deadline* variant so the host's camp clock, not a bot shortcut, is what
  passes the days.

## 5. Weather and the time of day

- **What happens [knowledge].** Random weather (rain, snow, fog, storms) changes the Perception bonus, adds party buffs,
  and the world-map travel speed. The game rolls it on its own clock.
- **Why risky.** Independent rolls per copy. A buff difference reaches the state check as a one-sided buff list.
- **Coverage.** `weather` switch (client takes the host's weather and stops rolling), `WeatherTest`, `weather.txt`.
  NOTES line 296 flags "whether weather written on the joined copy eases cleanly" as guessed, not seen.
- **Suggested scenario.** `weather.txt` exists. Add a world-map leg across a weather change, with both copies
  comparing the weather *and* the weather buffs after arrival.

## 6. Encumbrance, items and crafting (artisans, recipes, scroll copying)

- **What happens [wiki+knowledge].** The party's weight slows movement (`encumbrance` is a difficulty option; the
  mod's precheck reads it). The kingdom's artisans craft items for you over days, including masterpieces
  ("collect 5+" is an ending condition [wiki, Kingdom page]). Companions' favourite recipes and recipes the party
  learns give cooking options. Scrolls and recipes can be copied into spellbooks.
- **Why risky.** Item arrival from an artisan is an inventory change at a kingdom-day boundary, not a loot window:
  it reaches neither the loot nor the stash relays. Weight differs per copy if an item differs, so one copy can
  be encumbered and run slower, which shifts positions and everything after.
- **Coverage.** `copyitem` (scroll and recipe copies are made on the host), `itemstate`, `itemenchant`, `dlcitems`,
  `stash`, `lootlists`, `sell-table`, `precheck` (reads the encumbrance option, no scenario drives it). Artisan
  items: `GameBridge.Kingdom.cs` lists artisans as kingdom state but no test names them. No test of crafting.
- **Suggested scenario.** `kingdom-artisan`: host's artisan finishes an item across two kingdom days; after the day,
  `expect-same` on the party's inventory and weight, then both copies walk the same path and compare positions
  (encumbrance on).

## 7. Companion death, resurrection and the "lost list"

- **What happens [knowledge].** A companion who dies in a chapter story beat, or is dismissed or recruited
  out of order, can be lost for good; others come back through a quest or a resurrection scroll.
- **Why risky.** A death is a rule outcome the host owns; an in-place repair of the *roster* is the hardest of the
  story repairs because it needs the companion's saved state, not just a flag.
- **Coverage.** `repairroster` (a recruit corrected in place from the lost list), `deathdoor`, `deaths-door`,
  `party-wipe`, `killhost`, `pausedeath`, `repair-roster` scenario. Gap: nothing covers "dead and later raised" as
  a single path, or a companion permanently lost on one copy only.
- **Suggested scenario.** `companion-raise`: host kills a companion, resurrects with a scroll, player 2 compares
  roster, hit points, death's-door mark and portrait.

## 8. Romance, influence and companion quests (flags, not mechanics)

- **What happens [knowledge].** Companion quests move on flags and conversation answers; romances are exclusive
  per companion and decided by dialog choices over several chapters. Influence is a number per companion.
- **Why risky.** Every one is a conversation answer, so the risk is a crossed answer (`dlgcross`, `dlgdecide`) or a
  skill check in a talk. A wrong repair of a romance flag is invisible until a scene weeks later.
- **Coverage.** `influencecheck` (influence figures listed in the state check, report only), `dialog-check`,
  `dialog-reward`, `dialog-crossed`, `dialog-check-decide`, `repair` (flags in place). Gap: no scenario crosses a
  romance dialogue, and influence is compared but never corrected.
- **Suggested scenario.** `romance-split`: both players are in the same conversation; player 2 answers a romance
  line on the host's turn; check flags and influence after.

## 9. Mounts and animal companions

- **What happens [knowledge].** Animal companions are separate units that follow an owner and are controlled with
  them; a mounted rider and mount are two units that move as one.
- **Why risky.** Ownership of the companion unit must follow the owner's player, and its position follows the rider.
- **Coverage.** `summonowner`, `summonids`, `entitytable` handle summons and who controls whom. No scenario or test
  names an animal companion or a mount (grep: no hits for "animal companion"; "mount" hits in `src/` are the word
  inside "amount" etc.).
- **Suggested scenario.** `pet-owner`: a druid/ranger's companion given to player 2 with its owner; both copies
  order it, and the entity table and positions are compared.

## 10. Summons and polymorph/wildshape (many units, changed bodies)

- **What happens [knowledge].** Summons are host-made units that arrive and expire on timers; polymorph and
  wildshape swap the unit's body, weapons and action bar.
- **Why risky.** Units made on one copy alone, bodies that differ in ability scores, and an action bar that no
  longer matches the host's.
- **Coverage.** Strong for summons: `summonids`, `summonowner`, `enternow`, `spawnpace`, `summon-owner`, `spawn-*`,
  `scriptunits`. Weak for polymorph: `src/Game/GameBridge.Players.cs:441` skips a polymorphed unit when changing
  hand sets; `Botcombat.cs` names the dire-wolf wildshape form for a test unit; no suite, no scenario.
- **Suggested scenario.** `polymorph`: a party member casts a polymorph (Beast Shape) on the host; compare the
  body, hit points, attack and ability scores on both copies, then end it and compare again.

## 11. Fatigue, exhaustion and ability damage

- **What happens [knowledge].** Fatigue and ability damage come from spells, poison, forced travel and some camp
  fails, and are removed by rest.
- **Coverage.** `statdamage` (ability damage and drain are the host's), `castcheck`, `restheal` read from the
  precheck, `fatigue` mentioned in a test and a scenario, but only in passing.
- **Suggested scenario.** None new; extend `rest-encounter` to compare ability scores and conditions after the rest.

## 12. The kingdom economy (build points, treasury, buildings)

- **What happens [wiki].** Build points, income and treasury events (corrupt advisors can embezzle; the ending
  texts name a "Clerks" threshold) are kingdom state, and kingdom buildings are alignment-gated.
- **Coverage.** `kingdom` repair, `kingdomhold`, `vendor-*`, `sell-table`, `vendorprice`. No scenario exercises
  building a structure and reading its income on both copies after a day (the ch2 scenario only reads build points).
- **Suggested scenario.** Extend `kingdom-day` with a build action and compare income after two days.

## 13. Random world-map encounters, travel, and the notable bugs list

- **What happens [knowledge].** Random encounters on the world map and in camp; the game's own bug list includes
  save corruption, stuck quests, lost companions and area-load crashes (the wiki list was not read: see the
  limits above).
- **Coverage.** `encounterfollow`, `maptravel`, `mappawn`, `mapcheck`, `map-encounter`, `map-hop`, `map-travel`,
  `ch2-map-travel`, `save-*` scenarios and the save-delta/worker work.
- **Suggested step.** Re-run this pass with the wiki's *Bugs* and *Patch Notes* pages read in full once a browser or
  an allowed host is available.

## Second pass (added after reading Advisors, Artisans, Throne room events, Encumbrance and Bugs)

Findings from the pages read later; they sharpen entries 1, 2, 6 and 13 above.

### A. Kingdom story events are scheduled by kingdom day and need the throne room [wiki]
The *Throne room events* page lists story events by day ("The Return of the Bard", day 6; "Harrim Has a Request",
day 10; "Troll Invasion", day 27; "Tenebrous Dreams" unlocks a dungeon; Bald Hilltop follow-ups at day 44, and so
on), each with a dialogue and a rule such as "ignored: -1 Community, -1 Loyalty ... every 14 days". Some events
start only if an earlier one was witnessed or a quest objective is incomplete.
- Risk: the day counter, the "witnessed" flag and the 14-day penalty tick are per-copy state unless the host's
  story keys carry them. A joined copy that did not watch a throne-room dialogue may lack the flag, so a later event
  that needs it never starts there (or starts there alone).
- Coverage: `kingdomhold` and `storybox` keep player 2 out of the screens and let the host answer; `repair` corrects
  flags. No scenario plays a *scheduled* throne-room event dialogue with player 2 standing in the room.
- Scenario: `throne-room-event`: from the ch2-kingdom fixture advance days to a scheduled story event, let the host
  take its dialogue with a choice that sets a flag, then compare flags, day and the next event on both copies.

### B. Advisors: displeasure counter, exclusive choices, and equipment-driven bonuses [wiki]
- An advisor's rank-up bonus uses the character's ability score (enhancement, base and racial count; alchemical,
  morale, fatigue and drain do not). Rolls therefore depend on *gear on the host's copy*. Gear on the joined copy is
  host-owned already (`wearer`, `gearowner`), but nothing compares advisor bonuses.
- Each rank-up throne-room decision moves a hidden per-advisor "displeasure" counter (leaves for good at 3, can go
  negative; hidden in game). It is kingdom state; whether the joined copy's counter is carried by `kingdom` repair
  is unknown. [guess] A mismatch is invisible until an advisor quits on one copy.
- Exclusive, irreversible choices: the coronation emissary (Kassil Aldori, Shandra Mervey or Lander Lebeda: the
  other two are lost), forgiving or ejecting Tsanna. Mercenaries cannot quit and take fixed choices.
- Scenario addition for entry 2: have the host pick a rank-up answer a chosen advisor dislikes three times and
  compare "advisor present" and the counter (if readable) afterwards.

### C. Artisans are a random item factory on a day timer [wiki]
Artisans bring an item every 63-112 days (the first 22-45), tier drawn by chance (requested type: 10% / 70% / 20%
for current, -1, -2 tiers; unrequested: 30% / 45% / 25%), a masterpiece with chance 33% x (1 + turns without one)
unlocked only when quests, shop and tier 5 are met, taking 180 days. Requests may be ignored and a hidden production
queue refills the next day. Items and gifts arrive in the throne room at rank-ups. A game bug makes tier checks use
stat *values* not ranks, so a stat difference of a point or two between copies changes an artisan's tier.
- Risk: item generation is a random roll at a kingdom-day boundary, and it creates items (new ids, enchantments).
  If it ran on the joined copy it would diverge; it should run only on the host, then arrive with `itemstate` and
  `itemenchant`. Not covered by any test (grep "artisan" hits only a comment in `GameBridge.Kingdom.cs`).
- Scenario: the `kingdom-artisan` scenario above, plus a long speed-up (60+ days) with a built artisan shop.

### D. Party-wide weight [wiki]
*Encumbrance* says the shared inventory burdens every member, and encumbrance slows and fatigues. So a single extra
item on one copy (a rolled artisan item, a loot difference, a stand-in DLC item) slows the whole party on that copy
only. Existing `itemstate`, `lootlists` and `dlcitems` cover the item side; the speed side is not compared.
Scenario: after any inventory test, compare the party's total weight and its move speed on both copies.

### E. Known game bugs that matter because the mod saves and loads [wiki, Bugs list, version 2.1.7b]
The mod loads the host's save on the joined copy whenever story keys differ, and the host saves for others. These
bugs bite exactly on a save and a load:
- *Magic Fang*, *Greater Magic Fang* and similar effects "fade if you change druid form or save the game"; for
  alchemists under a feral mutagen the effect is lost on load. *Marksman's Headset* needs a save or a toggle to work.
  *Combat Expertise* is turned on again after every save for some characters. A joined copy that loaded a save
  and a host that did not may differ in these buffs and attack bonuses, a mismatch the state check (`combatcheck`)
  would flag as a real difference that is really the game's own save/load behaviour. Worth a "known false alarm" note.
- *Alchemist* cognatogen: companions take ability damage every time they move between capital locations while it
  runs, and "can easily kill" them over a long kingdom project. Fits `statdamage` (host decides ability damage)
  but needs a long-project scenario.
- *Second Breath* and *Honor and Duty* quests can become unfinishable or fail to update depending on order or
  advisor result; *On the Edge* always fails an objective; *Disintegrate* despawns a corpse so its loot is
  unreachable. These produce quest and loot states the host owns; a joined copy that repairs "toward" the host
  should not try to fix the game's own broken state. [guess] `repair` is silent about this.
- *Flamewarden* triggers an instant Game Over for the main character; relevant to `hostgameover`.
- *Hemlock Island* and *Rushlight Tournament*: skill-check rewards scale with *difficulty*; **both copies must be on
  the same difficulty** or XP and DCs differ (the mod's `precheck` reads difficulty options; check it names the
  difficulty).
- Raise Dead does not apply negative levels to a resurrected companion (or stops after level 1): relevant to entry 7.
- The rest of the Kingmaker list (read after the first pass) adds only a few relevant items: *Unbreakable Heart*'s
  suppression effect "is lost on load, so save before buffing"; *Unrest in the Streets* does not trigger Nok-Nok's
  dialogue when he is not "part of your party" (alone in Tuskdale), a party-composition-dependent dialogue that a
  split party makes likelier; *Treasurer Requests Your Attention 6* gives two choices' results when the treasurer
  decides alone; several throne-room rank-up events give the wrong or no bonus (Treasurer 9 with Kanerah, Regent 4b);
  *High Priest Seeks Your Advice 6* with Abadar and *Temple of Abadar*, *Thieves Guild*, *Assassins' Guild* cannot be
  built. All are the game's own state; none is something the mod should "repair" towards.

### F. Third pass: romance, companions, animal companions, polymorph, fatigue, respec, projects [wiki]
- **Romance is a set of exact-value counters.** Romance lives in key flags `RomanceCounter`, `LowerCutoff`,
  `UpperCutoff`; stages advance only at *exact* values (Tristian: exactly 59 to start stage 2, exactly 60 to
  continue, exactly 100 for the last) and only if scenes were *witnessed* (Tuskdale main square, camp dialogues,
  the companion's reactions in *other* NPCs' conversations, which need the romanceable companion in the party). A
  romance cannot go down a stage, only end ([-1;-1]), and "ending it" is irreversible until the House at the Edge of Time.
  Risk: a counter that differs by one point between copies blocks the next stage on one copy; and the reactions
  are triggered inside *dialogues*, which on a joined copy are the host's. Whose party member reacts (a character
  controlled by player 2) is the weak spot. Coverage: `influencecheck` compares "influence figures and the flags
  named like influence" report-only, `repair` corrects flags in place, `dlg*`. Nothing names romance counters or
  stages. Scenario `romance-counter`: a conversation in which the romanceable companion is player 2's character
  reacts; compare the counter flags on both copies (the existing `flags` compare may already list them).
- **Companions can leave on their own** ("if they don't like you, they can and will hit the road"), and the party
  holds six including the protagonist. Mercenaries (hired from a named NPC) have the protagonist's level. DLC
  companions (Kalikke and Kanerah from The Wildcards, Maegar Varn and others from Varnhold's Lot) exist only for
  copies that own the DLC; `dlcitems` and `dlcimporthost` cover items and imports, `repairroster` covers recruits,
  but a DLC companion in the host's party and not installed on player 2's copy is a case no scenario names.
- **Animal companions level with their owner** (a table from owner's effective level, upgrades at levels 4 and 7
  that change size and stats; ten kinds). A companion that grows after the owner's level-up changes size on the host
  at the moment of the level-up, which on player 2's copy happens only through the level-up repair. `repairlevels`
  replays missed level-ups, nothing checks the companion's size, level or stats. Ekundayo's wolf is an animal
  companion from the start, so every co-op party with Ekundayo has one.
- **Polymorph** (Polymorph, Beast Shape, Elemental Body, Baleful Polymorph): 1 minute per level, ends by the
  "Turn Back" ability, and bugs on the list say polymorph forms lose effects on loading a save (Magic Fang).
  A polymorph that exists on the host when the joined copy loads the host's save is exposed to both the game's own
  save bug and the mod's `buffends`/`buffstacks` correction. `src/Game/GameBridge.Players.cs:441` skips polymorphed
  units for hand-set changes. No suite.
- **Fatigue and exhaustion** are conditions removed by "a complete rest"; doing something that causes fatigue to a
  fatigued character makes it exhausted (half speed, -6 Str and Dex). The *Encumbrance* stub says weight "increases
  fatigue". So an encumbrance difference becomes a fatigue difference after enough walking, a slow drift the state
  check would see only as a speed or condition difference.
- **Respec** (the difficulty option "character retrain"): a whole character rebuilt in the level-up dialog that must
  be finished before play resumes; preserves experience, flags and quests. It is a level-up with no level change, so
  `levelcheck`/`levelup-owner` may not recognise it as a level-up that belongs to one player; there is no scenario.
- **Kingdom projects** have build-point cost, a 14-day time, no deadline, and several are exclusive choices ("Choice
  at Military I event"): irreversible, so a one-sided choice is not repairable. Companion level training and advisor
  training are projects too. Same coverage as entry 1; add a projects pass to `kingdom-chain`.
- **Alignments matter for outcomes:** event outcomes differ by advisor alignment, and "all mercenaries count as True
  Neutral". An alignment shift on one copy (an answer that moves it) would change event results, but events are
  host-rolled, so only the *state* that feeds them (alignment) needs to match; `repair` covers alignment only if it
  is in the story keys. Not checked.

---

## Summary table

| Rank | System | Main risk | Covered by | Gap |
|---|---|---|---|---|
| 1 | Kingdom events and chains | independent rolls and penalties on the clock | `kingdom*`, ch2 events | chains and long speed-ups |
| 2 | Advisors quitting | permanent one-sided loss | `kingdom-advisors`, repair | no quit scenario |
| 3 | Camp hunting/cooking/watch | rolls, clock, buffs, ambush | `campnote`, `campunits`, `camp-*` | cooking, hunting, meal buffs |
| 4 | Quest deadlines | one-sided fail | `questclock`, `quest-deadline` | never ran with a real deadline |
| 5 | Weather | independent rolls | `weather` | map leg across a change |
| 6 | Encumbrance, crafting, artisans | inventory change off the loot path | `itemstate`, `copyitem` | artisans, weight |
| 7 | Companion death/resurrection | roster repair | `repairroster`, `deathdoor` | raise path |
| 8 | Romance and companion quests | exact-value counters, witnessed scenes | `dlg*`, `influencecheck`, `repair` | no romance scenario |
| 9 | Animal companions (Ekundayo's wolf; level growth) | ownership, size and level | `entitytable` | untested |
| 10 | Polymorph | body differs | none | untested |
| 11 | Fatigue and ability damage | rest results | `statdamage` | thin |
| 12 | Kingdom economy | build and income | `kingdom` | no build scenario |
| 13 | Bugs list (save/load quirks) | game behaviour looks like drift | `combatcheck`, `statdamage`, `hostgameover` | save/load effect loss, partly read |
