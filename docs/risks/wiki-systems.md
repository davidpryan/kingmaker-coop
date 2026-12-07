# Co-op risks from the game's systems (wiki pass): ranked list (2026-12-07)

Research only: nothing here ran in the game and no code changed. Question: which mechanics of Pathfinder: Kingmaker
could break 2-player sync, and what in this repository already covers them? Companion to the chapter-walkthrough risk
passes; this one reads by system, not by chapter.

**Sources and limits.** Tags as in `docs/game/README.md`. **[wiki]** = read on the Pathfinder: Kingmaker fandom wiki
this session: the *Kingdom*, *Kingdom events* and *Camping* pages (the wiki also covers Wrath of the Righteous, so
Wrath-only items were left out). **[knowledge]** = general knowledge of the game, not re-checked on a page. **[guess]**
= inference about the mod. The built-in browser failed ("policy check unavailable") before the pages for advisors,
artisans, weather, encumbrance, crafting, mounts/animal companions, summons, polymorph, fatigue, romance and the bug
list could be read, and the wiki's host is blocked from the cloud container, so those are **[knowledge]**. Treat every
[knowledge] line as a lead to check, not a fact. "Corruption" is a Wrath mechanic and is left out. Coverage was
checked by grepping `src/`, `tests/`, `tests/scenarios/` and `NOTES.md`, and reading the headers of the camp and
kingdom scenarios; the in-game status of every scenario is "never run in the game" unless its header says otherwise
(CONTEXT.md: seen working only on one Mac, plus one early two-computer session).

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
| 8 | Romance and companion quests | crossed answers | `dlg*`, `influencecheck` | romance dialog |
| 9 | Mounts/animal companions | ownership | `entitytable` | untested |
| 10 | Polymorph | body differs | none | untested |
| 11 | Fatigue and ability damage | rest results | `statdamage` | thin |
| 12 | Kingdom economy | build and income | `kingdom` | no build scenario |
| 13 | Bugs list | unknown | various | list not read |
