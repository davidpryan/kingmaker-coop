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
| 14 | Game-over calendar (throne-room deadlines) | one copy ends alone, or a timer starts on one copy | `questclock`, `hostgameover`, `showgameover` | no real deadline fixture; "X days after an unknown trigger" |
| 15 | Quests with checks, timers and chapter order | per-character rolls, stranded quests | `dialog-check`, `scriptrolls`, `storybox`, `quest-deadline` | no named-quest scenario |
| 16 | Companion-gated kingdom and throne-room rows | party composition picks the outcome | `repairroster`, `kingdom` | no scenario with a missing companion |
| 17 | Weekly and monthly kingdom randomness (buffs, trade projects) | host-only dice on the kingdom tick | `kingdom-day` family, `rng` (report only) | buff and project rolls not named |
| 18 | Per-copy combat dice (saves, poison, disease, initiative) | different outcomes in the same fight | `clog`, `combatcheck`, `turns` | not run with a real poison or disease |
| 19 | Claimed-region state | combat buffs and random encounters depend on it | `mapcheck` (world map only) | region and buff list not compared |

---

## Fourth pass (2026-12-07): pages from the research handoff

**Sources.** Read 2026-12-07 on the fandom wiki (`https://pathfinderkingmaker.fandom.com/wiki/<title>`): *Throne room
events* (re-read in full, about 159 000 characters; the first saved copy was cut at 120 000 and is not used where it
differs), *Kingdom projects*, *Kingdom events* (rules and the later tables; the middle problem tables were not
re-read), *Kingdom opportunities*, *Kingdom problems* (read to its Trade Taxes entry; the tail was read by another
reader), *Kingdom Buffs*, *Artisans*, *Romance*, *Animal Companions*, *Companions*, *How to Build a Kingdom*,
*Second Breath*, *On the Edge*, *Honor and Duty*, *The Price of Curiosity*, *A Matter of Principle*, *Poison*,
*Disease*, *Death Effect*, *Initiative*, *Saving throws*, *Patch Notes*, plus *Stag Lord*, *Nyrissa* and *Varnhold's
Lot* (chapter facts for the walkthrough files; only cross-referenced here). Failed: *The Cursed King* and *The Cursed
Queen* (F: HTTP 404 on both titles). Not read: random encounters / world map (budget), weather (404 earlier), cooking
and recipes, summons, mounts (T/N: none loaded). No page shows a date; several cite "last version bug was seen:
2.1.7b", so none is known to be older than 27 May 2021, and none is known to be newer either. Several of the notes
are lossy summaries and the wiki marks *Romance*, *Companions*, *Kingdom projects* and *Animal Companions* as
incomplete or needing cleanup. Nothing here has run in the game.

Ranking = likelihood of a desync in normal play x how hard it is to notice and repair. Items G to L are new; the
addenda at the end sharpen items 1, 4, 6, 8, 9 and A to F.

### G. The game-over calendar: fixed days, one-way, and some start from a trigger no page names [web, read, unverified]
- *What / where:* *Throne room events* gives each story deadline as a warning ladder and then a game-over event. Troll
  Trouble: warnings at day 218, 248, 257, 264, 271, then "Massive Troll Attack" at day 278 (Community, Military,
  Stability -50). Season of Bloom: warnings from day 427 to 480, "Capital Lies in Ruins" 486 and "Barony Consumed by
  the Bloom" 487 (-75 on three stats). The Varnhold Vanishing: warnings 630 to 683, "Call of Abaddon" 690 (Community
  -250). The Twice-Born Warlord: 880 to 933, "Barbarians Overrun the Barony" 940 (Military -100, Stability -100).
  War of the River Kings: warnings at "X+30" to "X+53" and "Pitax Emerged Victorious" at "X+60 days after unknown
  trigger" (the page prints day 1189 to 1249 but says the trigger is unknown). Against All Odds: 1540 to 1594, then
  day 1600 (-200 on six stats). The Bald Hilltop attacks (Ancient Curse) fall on days about 42, 236, 515, 747, 1034,
  1247, 1512 (computed from the page's "N days until AAC" lines), each paying gold if repelled (+2 800 first, +57 800
  last). Patch Notes: since 2.0.0 a quest with a time limit shows a timer once two months remain; 1.2 lengthened the
  last chapter's limit; 1.2 also moved Ancient Curse events earlier (warnings two weeks ahead). [web, read, unverified]
- *Risk:* the day is the kingdom day, which a camp, a travel leg, a project's fast-forward (14 days per rank-up or
  region claim, *How to Build a Kingdom*) and the kingdom screen's skip all move. The game over is permanent. If the
  joined copy's day runs ahead even on a ladder rung (a warning event is a throne-room dialogue that creates a
  quest-state change), the copy shows a warning, a failed objective or a game over alone. The "X+60" chain has no
  readable start, so a test cannot place it. [inferred]
- *Covered:* Partial. `questclock` (deadlines from the host), `hostgameover`, `showgameover`, `clock`, `kingdom` repair,
  `quest-deadline` scenario (its header: skipped on the test save for lack of an objective with a deadline; never run
  in the game). `grep -il "game over" tests/scenarios` finds only `quest-deadline` and `party-wipe`. Gap: no
  scenario uses a day-based game over; the ladder events are throne-room events, not objective timers, and `questclock`
  is about objective timers. Whether the ladder events run through the same code is [guess].
- *Suggested scenario:* `deadline-ladder`: from the ch2-kingdom fixture jump the host's kingdom day to just before the
  first Troll Trouble warning, have the host pass it, and compare the event list, the journal and the day on both copies;
  repeat with the joined copy's clock set a day ahead (as `quest-deadline` does for seconds). Check that a game-over
  event on the host reaches the joined copy through `showgameover` and not by its own tick.

### H. Quests with skill checks, timers and chapter order: per-character rolls and stranded states [web, read, verified where marked]
- *What / where:* five quests, each an example of one pattern.
  - *Second Breath:* Lore (Nature) DC 20 on the berries decides which options exist; advancing to the next chapter
    without giving him the berries leaves the quest unfinishable ("not failed, not solved", the man vanishes); Patch
    2.0.6 adds that Second Breath fails after Kesten is talked to if it was not completed. The Lawful Good choice also
    feeds *Unrest in the Streets*. [web, read, verified: *Second Breath* page and *Patch Notes*]
  - *The Price of Curiosity:* five checks (Perception DC 20, Intimidate DC 30, Wisdom DC 20, Lore (Religion) DC 30,
    plus a Tentacles curse that depends on clicking signposts); the check results set a debate score and so the number
    of questions (score 0 to 6 gives 1 to 4); needs Jubilost and Linzi both in the party; a time-out fail ("Request
    canceled"; no day count on the page); answer text names characters with romance 40+. [web, read, unverified]
  - *A Matter of Principle:* must take Kalikke (not Kanerah); a high Persuasion check (DC not given) to keep both
    twins after (Chaotic Good) or (Lawful Evil); all three Sweet Teeth must stay alive; declining or attacking at the
    throne room fails the quest for good. [web, read, unverified]
  - *On the Edge:* a deal with Invri starts a problem 21 days later; the hidden camp opens "14 days later"; Diplomacy DC
    24 only affects XP; the Regent or Warden tier decides the ending; the Assassins' Guild objective always fails
    (2.1.7b). [web, read, unverified]
  - *Honor and Duty:* the Regent or General roll tier decides the quest state, with the known bug that a Regent triumph
    gives no quest and a Regent failure starts "Wait for the news"; a random peasant encounter that cannot be avoided,
    and that is gone for good if the North Narlmarches region was upgraded. [web, read, verified: the quest page and
    the *Kingdom opportunities* bug note agree]
- *Risk:* each check is a per-character d20 and the quest-state change after it is a story flag. In a conversation the
  host answers and the joined copy follows, so the *roll* is probably the host's. [guess] The weaker points are the
  ones outside dialogues: a quest that depends on *which companion is in the party* (Kalikke; Jubilost and Linzi), on
  a chapter change taken by the host, on whether a region was upgraded on one copy only, and on a kingdom roll tier.
  A joined copy that repairs "towards" the host would copy the host's broken quest state, which is correct; one that
  repairs a *failed* objective back to active would be wrong. [inferred]
- *Covered:* Partial. `dialog-check` (a conversation with a skill check and a joined player's answer), `dialog-reward`,
  `scriptrolls` and `script-roll` (scripted skill checks and random picks outside conversations are the host's), `storybox`
  (yes/no boxes answered by the host), `repairroster`, `quest-deadline`, `inspecthost` (monster knowledge). No scenario
  names a quest above; `grep -il` on `Jubilost`, `Kalikke`, `berries` finds nothing in `tests/scenarios`.
- *Suggested scenario:* `chapter-strand`: the host advances a chapter with a time-limited errand open, then compare
  the journal on both copies and check that the joined copy does not "fix" the unsolved state. Cheapest first step:
  none of these needs the game's own quests; the ordering rule can be tested with any open objective.

### I. Companion-gated rows: party composition picks the outcome [web, read, unverified]
- *What / where:* *Throne room events*, *Kingdom opportunities* and *Kingdom problems* name companions in their rows:
  "(Tsanna only)", "(Jaethal only)", "(Regongar only)", "(Kanerah only)", "(Bartholomew Delgado only)", conditions
  "Have Companion Ekundayo", "Not Companion Jaethal is lost", "Have Companion Octavia and Regongar". Advisor-specific
  rows exist for about every opportunity and problem (Tristian/Shandra, Linzi/Valerie, Harrim/Jhod, Ekundayo/Jubilost,
  Kesten and Regongar in the Warden row; "Any Merc" is a separate row; mercenaries take a -4 on checks per *How to
  Build a Kingdom*; "Mercenary follows X's choices" for Councilor, Curator, Grand Diplomat and Magister rank-ups).
  Outcomes in the same event differ by row (Like Livestock: Treasurer Maegar Varn -50 BP, Kanerah or Jaethal +100 BP;
  Dead Man's Gold: +100 BP and +2 BP per week for Tsanna or Bartholomew, +50 BP and "Advisor Stat +3" for the rest).
  Some answers change the roster: Nok-Nok is temporarily un-recruited then returns 8 days later, or "dies" on a
  refusal at day 950; refusing Elina brings "Ekun Has Returned" 14 days later and fails the quest; "Execute Edrist
  Hanvaki" fails The Lost Brother. Events set DLC flags: "Enabled Beneath The Stolen Lands DLC",
  "Varnhold's Lot DLC enabled", "The Wildcards DLC enabled", and the DLC-gated events read them. [web, read, unverified]
- *Risk:* the advisor row is chosen from who is assigned, which is kingdom state; the "present" check is party state,
  and a co-op split puts a companion under player 2's control or leaves it behind. If two copies disagree on who is
  assigned, in the party, lost or recruited, the same event takes a different row on each. A DLC flag on a copy that
  does not own the DLC is a case where the same event cannot even appear. [inferred] A mercenary row also shifts the
  DC (-4), so the "same" roll yields a different tier. [web, read, unverified: *How to Build a Kingdom*]
- *Covered:* Partial. `repairroster`/`repairparty` (the joined copy's recruited and lost lists follow the host's),
  `kingdom` repair, `dlcimporthost`, `dlcitems`, `mercenary-ask`. Gap: nothing compares the *advisor assignment* or
  names a row, and nothing makes a DLC-flag event on a copy without the DLC (already open at item F).
- *Suggested scenario:* `advisor-row`: with a companion assigned as Regent on the host, make the joined copy lose that
  companion with `story-break roster` (the shortcut in `repair-roster`), then compare the assignment and the next
  event's advisor row.

### J. Irreversible choices spread over several pages [web, read, unverified]
- *What / where:* the exclusive picks are many and a one-sided pick has no way back. *Kingdom projects*: Military I
  (three), III (two), VII (three), VIII (two); Arcane V; the Hour of Rage ending picks one of independence, Brevoy,
  Surtova or Aldori and each opens its own projects; the Oleg's Trading Post letters (Forgiven, Left For Brevoy,
  Secured); Pillage versus Rebuild the Temple of the Elk; Razmiran trade at Relations II versus the 500 BP branch at VI;
  Repopulate Varnhold needs the Soul Jars not broken. *Throne room events*: Pitaxian governor and academy picks;
  Renown Across Golarion (days 490, 800, 1250) sets the *kingdom's alignment to the ruler's* and starts the faction
  quest nearest the alignment vector; Coronation emissary (see B). *Patch Notes* (1.1): unfinished events and projects
  can be cancelled (event counts as failed; project returns 90% of its cost). Research into the Nature of Curses
  needs 13 of 16 for the secret ending, each with a condition on an earlier choice (for example "forgive Tristian").
- *Risk:* because the answers are throne-room dialogues and project choices, the host takes them; the fear is a
  joined copy that is shown a choice (a story box, the kingdom screen) and answers with its own. Beyond `storybox`,
  a copy that has the other branch's *flag* gets different later events. A cancel is also a button on the kingdom
  screen. [inferred]
- *Covered:* Partial. `storybox`, `kingdomhold` (player 2 stays out of the screens), `kingdom` repair. Gap: nothing tests
  the cancel button or a project choice by the joined player.
- *Suggested scenario:* addendum to `kingdom-chain`: the joined player tries to pick an exclusive project and to cancel
  a running one; expect both refused, both copies unchanged.

### K. Weekly and monthly randomness on the kingdom tick [web, read, verified where marked]
- *What / where:* *Kingdom Buffs*, *Kingdom projects* and *Throne room events* agree on a set of effects that roll on
  the tick, not on an event: Import Taxes (7.5% a week of rioting, Unrest worsens), Wealth Taxes (a random stat +1 each
  week), Blessing of Cayden Cailean (10% a week per 20 Loyalty above 200 that Unrest improves), Minting Half-Weight
  Coins (an Espionage DC 25 check each week; on a fail -3 to Economy, Loyalty, Community and Relations), Trade in Wine
  (1d10 BP a month, up to 5d10; an editor note says 7d10), Capital of Crime (every 30 days -1 on three stats, +50 BP
  and a project for a random item), Trade with the Outer Planes and Goods from the Black Market (a random item; the
  Outer Planes project returns only while Kanerah is Treasurer), Trade Agreement with Cheliax (+4 BP per month the
  conditions held, a monthly figure that "cannot decrease"). [web, read, verified for the first four and the Cheliax
  line: *Kingdom Buffs* with *Kingdom projects* or *Throne room events*] Several buffs roll *two* checks and keep
  the better or the worse ("Reign of Terror", "Butcher", "Banning Arcane Experiments", "Enforced Border with Brevoy",
  "Gorum's Favor", "Reinforced Guard"). Artisan item draws (item C) and "birthday" rings (four variants, "which fires
  is not stated") are on the same tick. Advisor rolls became visible to the player in 2.0.0.
- *Risk:* every one is a dice roll at a day boundary and each creates state: a stat change, a BP amount or a new item.
  If the tick runs on both copies, they diverge by the first roll. [inferred] The state check sees a stat difference
  and `kingdom` can correct plain values, but a *new item* (an artisan, Black Market or Outer Planes item) has an id and
  an enchantment and cannot be corrected by a stat repair. Kingdom *buffs* are a list: nothing in the repo lists them.
- *Covered:* Partial. `kingdom-day`, `ch2-kingdom-day` (the joined copy's day is blocked; "one-side" is expected),
  `rng-gens` (report only: a kingdom generator kind exists but "not driven here"), `kingdom`, `itemstate`, `itemenchant`.
  Gap: no scenario runs a long enough speed-up for a weekly roll, and no check compares the buff list.
- *Suggested scenario:* `kingdom-weeks`: with a project running, speed up 30 days on the host (the `ch2-kingdom-day`
  steps), then compare stats, BP, item list and `rng-gens` counters on both copies; ask the state check to print the
  kingdom buff names if it can (a [guess] that it cannot).

### L. Claimed-region state decides combat buffs and random encounters [web, read, unverified]
- *What / where:* *Kingdom Buffs* lists combat buffs that apply inside claimed regions: Land Defenders (+1 or +2
  morale to attack and damage), Protectors of the Land (+1 AC and saves), Spell Resistance Discovery (SR 16 for the ruler
  and companions), Arcane Protection from Compulsions and Divine Protection from Fear and Poison (immunities),
  Alliance with Mendevian Crusaders, Erastil's Favor (+2 vs animals). *Honor and Duty* notes that an upgraded region has
  *no random encounters* (a quest encounter becomes unfindable). Claiming a region takes 14 days; claiming
  Outskirts starts several events (*How to Build a Kingdom*).
- *Risk:* a fight on a copy whose kingdom state lacks the region (or the buff) has a different AC, saves and immunity
  from the host. The state check (`combatcheck`) lists area effects and party buffs, so a region buff on a character
  would appear, but the *claim* is a kingdom value: if `kingdom` repair does not carry the region list the buff is
  missing silently. Random encounters: a region claimed on the host only means the host rolls none and the joined copy,
  which gets encounters from the host (`encounterfollow`), gets none either; the reverse (a region claimed on the joined
  copy only) is the risk. [guess]
- *Covered:* Partial. `mapcheck` (world map and revealed locations), `encounterfollow` (`map-encounter`), `combatcheck`,
  `kingdom`. No scenario names a region claim or its buffs.
- *Suggested scenario:* addendum to `kingdom-chain`: claim a region on the host, then compare the regions list and the
  party buff list on both copies, and enter a fight in it.

### M. Per-copy combat dice: saves, poison, disease, death effects, initiative [web, read, unverified]
- *What / where:* *Saving throws*: d20 plus the save, natural 20 always passes, natural 1 always fails, sickened and
  shaken give -2; Fortitude is poison, disease and death effects. *Poison*: DC 10 + HD/2 + Con modifier for an enemy's
  attack; doses of the same poison stack only if the earlier save failed (each adds half a frequency of duration and
  +2 DC). *Disease*: onset 1 day, frequency 1 a day (Bloodfire Fever: 1d3 Str and 1d3 Dex and fatigue; cure after 2 saves
  in a row; Blinding Sickness ends in permanent blindness on a failed second save). *Death Effect*: instant kill; a
  creature killed by one cannot be raised with Raise Dead. *Initiative*: Dex check, same order each round, decides
  who is flat-footed. *Patch Notes* (2.1.0 era, turn-based mode): initiative for a full attack was rolled only after the
  hits, giving a wrong flat-footed effect; the page is a changelog, not a bug list.
- *Risk:* every one is a d20 on whichever copy computes it. In a fight the host's engine decides and the joined copy
  follows (this is the mod's design as the repo describes it [guess]), so the *roll* is the host's; the weak points are
  the daily disease tick (a day-clock event), which character a damage figure lands on in a mixed-control party, and the
  permanent results (blindness, a death effect on a companion, no raise) that arrive on one copy as "state" and not
  as an event. An ability-damage difference is then reported by `statdamage`, which is "thin" (item 11).
- *Covered:* Partial. `clog` (host's attack, damage, healing, saving-throw and skill-check results written to the joined
  log), `combatcheck`, `statdamage`, `turns`, `tb-join` (turn-based join; initiative), `spawn-onesided`, `abil`,
  `deaths-door`, `savedie`. No scenario names poison stacking, a disease's day tick or Raise Dead after a death effect.
- *Suggested scenario:* `poison-stack`: the host's character takes two doses of one poison while player 2 is
  in the fight; compare the ability damage, the condition list and the end time on both copies; then a day passes and
  compare again (the disease tick). Raise Dead after a Finger of Death can follow the same shape.

Fifth pass (2026-12-08, overnight web pass); nothing here has run in the game.

### N. Kingdom event timing as the guides state it: partly random, generous main-quest limits, escalating damage, projects that skip time [web, read, unverified]
- *What / where:* Gamer Guides *Events, Projects and Regions* (stored copy retrieved 2026-10-15, read 2026-12-08). "Many of them are random, appearing as time progresses"; some repeat "several times"; some are introduced by a stranger in the throne room; main-quest time limits are "usually generous (and usually measured in weeks, if not months)".
  Resolution assigns a leader who makes a skill check (no DC given). "The longer a main quest-related threat endures, the more damage it will cause"; "ignoring the problem entirely will cause the situation to deteriorate faster". "Some projects require the undivided attention of your assigned leader and your protagonist"; for those "you'll automatically skip the time it takes to complete the project". Regions: claiming needs a leader and BP "and forces time to advance".
- *Risk:* Two things the mod must keep identical: (1) the event roll and its day, drawn on the host's kingdom tick, and (2) a project or claim whose cost is an automatic time skip that is started by one player but moves the shared clock for both. The Nexus mod "Kingdom Management" (nexusmods.com/pathfinderkingmaker/mods/36, read 2026-12-08, targets 2.1.0) lists fixes for "event and non-baron projects auto-advancing time by one day" and "certain events auto-failing" when its one-day event option is on: a sign that event resolution and its time cost are tied together in the game's code, so a time skip made on one copy changes event expiry. [web, unverified; no numbers on any page]
- *Covered:* **Partial.** `deadline-rest` and the kingdom-tick scenarios in `COVERAGE.md` cover a clock moved by rest; no scenario found by grep for a project or claim whose time skip is started by player 2.
- *Suggested scenario:* `project-skip-clock`: player 2 starts a project that needs the protagonist and the leader; assert the clock after the skip, the event queue and the expiry days of open events are equal on both copies.

### O. Random-encounter strength is picked from the average party level; hunters and watches roll [web, unverified]
- *What / where:* Hotfix 2 notes (Sept 2018, gamebanshee.com/k4h3d): random encounters "with creatures too difficult to the current average party level could be rolled" (fixed) and "monsters in random encounters gave incorrect XP" (fixed). Camping (gameplay.tips, stored copy): hunters return from a random time with a random number of rations; watchers' Perception decides whether the party is surprised in armor; Stealth (Camp Camouflage) lowers attack odds.
- *Risk:* If the party's average level or the member list differs between copies (player 2's extra character, a companion in reserve), the encounter table the host rolls from differs from what the guest assumes. The encounter itself is created on the host, so the risk is a level-dependent spawn read from the guest's party state.
- *Covered:* **Partial.** `map-encounter`, `time-weather-leg` and `camp-ambush`, `camp-rations`, `camp-watch` exist; none is named for an encounter drawn with an uneven party.
- *Suggested scenario:* `encounter-level-uneven-party`: host with five members and player 2 with a sixth reserve member below average level; roll the same encounter seed; assert the spawned creature level range matches on both copies.

### Addenda to existing items (fourth pass)
- **Addendum to item 1 / A (events):** *How to Build a Kingdom* says an event's result is fixed *when the event is
  finished*, so saving before the finish and reloading re-rolls, and saving after returns the same result. In co-op that
  means a joined copy that loads the host's save from *before* an event finished (the mod does this when story keys
  differ) can see a different result than the one the host got, while one loaded *after* sees the host's result.
  [web, read, unverified; the consequence is inferred] Other rules from *Patch Notes*: negative BP no longer raises
  unrest until the next day (1.1); an event that appears after the 20th can be resolved until the end of the next
  month (1.1, with a display fault noted); mercenary advisors sometimes failed to resolve events (2.0.6). Ignored events
  fall back to the *first advisor row's Failure* in *Kingdom opportunities*, and "ignored" problems add cumulative
  penalties (Bald Hilltop: -10 to -95 in total, every 2 days). Per *Tragedy at the Mine*, stats change twice: when the
  event appears and when it ends. [web, read, unverified]
- **Addendum to item 4:** the quest-deadline pages above list per-quest warnings that depend on a companion
  agreeing to help ("Valerie Seems Anxious", "Jaethal Seems Annoyed", ...) and "Fails <Quest>" events with an AND/OR
  fault (Amiri's "Fails Prove Your Worth" at day 380 is flagged STUB: conditions go under AND instead of OR). The
  Valerie quest's start event stays open only 10 days (Patch 1.0.10 lengthened it). [web, read, unverified]
- **Addendum to item C (artisans):** an artisan delivers when the kingdom day reaches its timer (first item at 22 to
  45 days, then 63 to 112), and at stat rank-ups ("every time you rank up", Patch 2.0.0). A requested item's tier
  chances are 10/70/20 and an unrequested one's 30/45/25; masterpieces take 180 days with a 33% x (1 + turns without)
  chance. The tier bug (stat *value* not rank) is also in *Artisans*; Tirval needs no "Ghost Town" buff. [web, read,
  unverified; *Artisans* only, so the figures are from a single page]
- **Addendum to item 8 / F (romance):** the counter names are `RomanceCounter`, `LowerCutoff`, `UpperCutoff`; "not
  started" is [0;0], "ended" [-1;-1]. Stage advances need the counter *exactly* at the cutoff (Tristian 59/60/100;
  Valerie, Octavia, Regongar 29/59/99) *and* witnessed scenes: companion reactions inside conversations (the companion
  must be in the party), camp events on local maps (not the global map), and *entering the Tuskdale main square*. A
  Valerie or Tristian romance with an Octavia or Regongar one forces a confrontation in the square. The Nyrissa counter
  also gates a throne-room event ("Strange Happenings In The Capital", `NyrissaRomanceCounterValue` in [70;100]).
  Known faults at 2.1.7b: a Tristian romance at 100 plus sleep before the event "breaks sequences" and cannot be ended;
  Regongar's stage resets on a dialogue that sets [1;29]. Maegar's romance needs 30+ on return to Varnhold in *Ripples on
  the Water*. [web, read, unverified: *Romance*, whose dialogue tables are empty; a stub] The "Tuskdale square" trigger
  is an *area entry* on whichever copy is controlled, which is not in any scenario.
- **Addendum to items 9 / F (animal companions):** a pet *revives on every rest* even if its master is dead, and a rest
  cleanses its diseases, negative levels and "permanent effects"; pets add carry capacity even when dead, so the
  party's weight depends on which pets exist (links item D); pets are never fatigued; upgrades are at pet level 4
  or 7 (size Medium to Large) and Tough Skin every second level from 4. [web, read, unverified: *Animal Companions*,
  flagged "may need cleanup"] A level-up on the host that grows the pet in the same moment is the case already named.
- **Addendum to F (companions):** *Companions* gives no rule for a companion leaving: the wiki line is "if they
  don't like you, they can and will hit the road", with nothing behind it on the page (the earlier cut was the page
  itself). The party is six including the protagonist; mercenaries come from Anoriel Eight Eyes (main) and Kjerdi
  (Varnhold's Lot). *Varnhold's Lot*: a *separate save*; choices import from the main game into the DLC and DLC results
  back "during The Varnhold Vanishing chapter"; "with the exception of Varnhold, once a location is left, it cannot be
  returned to"; premade mercenaries add no dialogue. Two copies that import different DLC saves end with different
  items and flags (`dlcimporthost` is the guard). [web, read, unverified]

Fifth pass (2026-12-08, overnight web pass); nothing here has run in the game.
- **Patch notes (steamdb.info, read 2026-12-08):** 1.3 (1 Apr 2019), 2.0.2 (10 Jun 2019), 2.0.8 (20 Jan 2020) were read in part; none is 2.1.7b. gogdb.org's list stops at 2.1.5 (13 Oct 2020); the 2.1.7 and 2.1.7b entries were not found there. The 2.1.7b text is still missing (S/F).
- **Kingdom:** 2.1.5 fixed "after your kingdom was destroyed, you couldn't view the last event or change the automated kingdom management settings"; 2.0.2 fixed a crash to the main menu when a game over occurred during the area-transition screen after the kingdom was destroyed. Both belong to the game-over item G. 1.2.4: automatic unsticking of projects stuck in a "failed" state.
- **Rest/hunting bug in the Bugfixes mod (Nexus 36):** option names "Enable Ruler Procure Rations Everywhere", "Disable Skip Player Time" and a "Preview Random Encounters" option imply that rations procurement and random-encounter previews are separate player-time settings; if the other player runs this mod (it is a popular one), the kingdom tick differs. [guess]
- **Companions:** 1.3 fixed "Jaethal's HP could drop below zero in the House at the Edge of Time" and "characters stopped attacking their personal Souleaters after the first hit". Both are companion-state oddities.

### Contradictions and doubts in the notes
- *Kingdom events* says "the advisor must roll a number higher than the difficulty" and then lists Success as "equal
  to the difficulty or up to 6 above"; the page does not say which die. *How to Build a Kingdom* says d20. [web, read,
  unverified, internally inconsistent]
- The first saved copy of *Throne room events* ends before the Bugs section; the browser re-read has it. Where the two
  differ on a day (the notes' own AAC numbers were computed), the browser copy is used; the Bald Hilltop days above
  are *computed*, not printed.
- *Kingdom Buffs* lists "Blessing of Asmodeus" as not working and *Throne room events* says "Does nothing"; both are
  one wiki's word, not a test.

### Still unread after this pass

Fifth pass (2026-12-08, overnight web pass); nothing here has run in the game.
- Fandom pages (*Stag Lord*, others): "client_error" from the cloud fetch, same as earlier; Fextralife *Camping* the same. Not retried a third time.
- *Random encounters* and world-map pages on the wiki: no wiki hit in search; only Paizo tabletop threads came back.
- The 2.1.6, 2.1.7 and 2.1.7b release texts; Nexus Bugfixes mod pages other than mod 36; the individual spell pages for Slay Living, Finger of Death and Power Word Kill.

