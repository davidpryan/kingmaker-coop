# Fifth pass: wiki data by blueprint name, and risks the earlier lists missed (2026-12-08)

Written overnight on 2026-12-08 from the Fandom wiki, which the cloud container cannot reach: it was read through the
built-in browser on the owner's computer (same-origin page fetches, so many pages cost few loads). Follows
`RESEARCH-HANDOFF.md` (sections 4a to 4d) and closes most of its "never opened" and "not reached" lists. Tags as in
`docs/game/README.md`: **[web]** read on a page, **[IL]**/**[run]** only where a file in this repo says so, **[guess]** an
inference. **Nothing here has run in the game.** Wiki text is lossy and some pages are marked stubs by the wiki itself.

## 1. What was read, and what it gives us

| Source (fandom wiki page) | Data file | Why it matters |
|---|---|---|
| `Random_encounters` | `fifth-pass/random-encounters.tsv` | Perception DC, `Combat_*` blueprint and `RE_*` location blueprint for every world-map encounter; camp-ambush groups |
| 37 `Book_Event_(...)` pages | `fifth-pass/book-events.tsv` | Each book event's blueprint (36 of 37 GUIDs found in `blueprint-names.tsv` as `BlueprintDialog`; Armag's Trial of Strength has none on its page), its trigger and its skill checks with DCs |
| 37 `Special_Encounter_(...)` pages | section 3 below | Quest-gated, flag-gated or unavoidable travel encounters |
| `Kingdom_problems`, `Kingdom_opportunities` | `fifth-pass/kingdom-events.tsv` | 111 problems and 82 opportunities with their days and DC |
| 56 quest pages (Kingmaker and DLC) | `fifth-pass/quests.tsv` | Quest blueprint name and GUID (all matched `BlueprintQuest` in the dump), start event, wiki time limits |
| `Beneath_The_Stolen_Lands`, `Varnhold's_Lot`, `The_Wildcards` | section 4 | How the DLCs enter the campaign |

Pages that do not exist or are stubs (so not "unread" any more): `Weather`, `Hunting`, `Mounts`, `Summons` (404 as titles),
`Kingdom_buffs` (stub). `Beneath_the_Stolen_Lands` exists as `Beneath_The_Stolen_Lands` (capital T). The wiki also holds
Wrath of the Righteous pages (Crusade, Army, ...): ignore those.

## 2. Findings that change earlier entries

- **The "X+60" and Game Over rungs now have names.** Each timed main quest has a Game Over throne-room event at a fixed
  offset on the *An Ancient Curse* (AAC) countdown: Troll Trouble "Massive Troll Attack" at 237 days before AAC3 ends;
  Season of Bloom "The Barony Was Consumed By The Bloom" at 28 days before AAC3 ends; The Varnhold Vanishing "The Call of
  Abaddon" at 57 days before AAC4 ends. `src/Calendar.cs` already holds the ladders as day numbers (218 to 278, 427 to 487,
  630 to 690, 880 to 940, 1540 to 1600), taken from the wiki; the AAC offsets above are a second statement of the same
  fact. Warnings come at fixed offsets too (Troll Threat 267, 258, 251, 244 AAC3; Season of Bloom 88, 58, 49, 42, 35 AAC3;
  Varnhold 117, 87, 78, 71, 64 AAC4). [web]
- **The War of the River Kings deadline is not fixed.** It is 240, 210 or 150 days after the quest starts, by how the
  Rushlight Tournament went (good, neutral, bad or skipped). `Calendar.cs` left this ladder out because the trigger day
  was unknown; the trigger is the throne-room event "Linzi Brought Bad News"; the Rushlight page puts its quest limit at Day 1085, 162 days before AAC6.
  So the ladder depends on a tournament result, which is a skill-check chain (see R5). [web]
- **The Cursed King/Queen curse timer is 20 days, 15 if `NyrissaAttackCounter` is 75 or more** [web]. The repo's
  `docs/progress/2026-12-08-late-recipes.md` already names the counter; this confirms why. Also on that page: no level-ups
  while cursed (feats and abilities "bug out"), no free rest except at the Storyteller, the portal shows one of 8 unique
  texts and two of them waste 6 hours, and the quest is a point of no return for the party (no replacing companions).
- **Varnhold's Lot is a separate campaign with a two-way import** [web]: it starts from "new game, Varnhold's Lot
  scenario", can import a main-game save, and after it the main game asks whether to import the DLC save; the DLC ending
  changes whether the General helps or attacks in the Merged World Varnhold. Not in the earlier DLC rows. See R12.
- **Beneath The Stolen Lands runs two ways**: the endless rogue-like mode (no import or export of characters or gear,
  100% random loot) and a campaign quest (`Quest_DLC3_KillBosses`) whose floors open 3 days after four kingdom events. [web]
- **Chapter 1's day-90 deadline gives a bonus under 30 days** ("Stolen Land": 90 days, finish within 30 for more
  reward) [web]. Closes part of the early "what happens at day 90" gap only as far as the bonus; the failure outcome is
  still not on any page read.
- **The Survivor achievement** (100 map exits after a surviving encounter) credits on exit and is not reset by a reload,
  so it can be farmed (wiki "Bug", last seen 1.0.16) [web]. It matters only for the per-copy achievement scenario.

## 3. Special encounters that depend on quest or flag state (new rows R1 to R3 use them)

From the 37 `Special_Encounter_(...)` pages [web]. Gate in the wiki's words, shortened:

| Encounter | Gate or note |
|---|---|
| Rashor | random, unavoidable; South Narlmarches water; only after Lost Child starts and before Lizardfolk village |
| Unicorn | forests; only if you agreed to kill unicorns in A Simple Favor and have not brought the horn |
| Cultist Attack | first one unavoidable, later ones avoidable; unlocks "Tristian Has Some News" (Kingdom of the Cleansed) |
| Stefano Moskoni | South Narlmarches, after the castle visit and before Troll Trouble ends; alignment choices |
| Young Dweomercat | helping it makes it return in later Narlmarches random encounters (a hidden carry-over) |
| Troll Refugees, Troll Shaming, Trolls vs Bandits, Goblins vs Monsters | random unavoidable, gated by Troll Trouble state |
| Embeth Travelers | Kamelands, after cheating or killing them in An Amusement for the Nobles |
| Tipping the Scales, Priest of Lamashtu, Urkhed | Kamelands; gated by Finding the Pathfinders / Season of Bloom / The Seed of Sorrow |
| Barbarian Hunting Party | only during The Varnhold Vanishing after visiting Varnhold; befriending needs one of several conditions |
| Spriggans vs Cyclops, Barbarians vs Monsters | unavoidable, tied to Varnhold Vanishing and Twice-Born Warlord |
| Brevoy Block, Pitax Block, Sellen River Block, Fog, Varnhold Patrol | travel blockers by chapter; Sellen River Block has a Perception DC 20 check |
| Goblin Trap | Kamelands after Mother of Monsters until Kesten at Goblin Fort; Athletics DC 14 coin-purse check |
| Goblin Trader, Goblin Trader Lostlarn | after Runaway Throne starts; Lostlarn one is guaranteed once and can finish Runaway Throne |
| Remus, Raven Visit, Dalton, Osprey, Poachers, Honor and Duty, Willas Gunderson (DLC2) | each tied to one quest step; Honor and Duty fires after the "Wait for the news" objective |

## 4. New risk rows

Ranked by likelihood of a difference in normal play times how hard it is to notice. Statuses use the vocabulary of
`COVERAGE.md`; "mechanism" names a switch on main from `docs/generated/features.md`. A row's scenario is a name to build,
not a file.

**R1. Staged and multi-wave encounters spawn later waves by script [web, guess]** (`random-encounters.tsv`: Staged01 to 05
in Forest, Hills and Plains; `Combat_HillsStaged04` lists seven waves). *Risk:* wave 2 and later are made by a script on
a trigger (wave cleared). A joined copy that makes them from its own state can lag or double. *Covered:* Partial
(`encounterfollow`, `spawnpace`, `campunits`; none says "wave N"). *Scenario:* `encounter-waves`: force
`Combat_HillsStaged04` on the host, kill wave 1, assert both copies hold the same living-unit count each wave.

**R2. Group sizes are ranges, rolled by the host [web]** (camp-ambush lists: "Bear x1-3", "Giant Frog x1-2, x5",
"Dire Boar x6 + Greater Dire Boar x2"; kobold camp ambush sizes). *Risk:* a joined copy that builds the group from its
own roll shows a different count; also 8 Ferocious Dweomercats are a fixed group of eight. *Covered:* Partial
(`camp-ambush` scenario, `campunits`). *Scenario:* `camp-ambush-sizes`: repeat the ambush on five seeds, assert the
unit count per copy.

**R3. Flag-gated special encounters are picked on the host's state [web]** (section 3). *Risk:* an encounter chosen from
quest flags that differ between copies for a moment (the state check runs a few times a second). Young Dweomercat's
"appears in future encounters" is a hidden flag. *Covered:* Partial (`encounterfollow`, flags in the state check).
*Scenario:* `special-encounter-gate`: with Lost Child started, travel the South Narlmarches water until Rashor fires on
the host; assert the joined copy enters the same location blueprint, not a random one of its own.

**R4. World-map Perception DCs run from 14 to 39 and the check is a host decision [web]** (`random-encounters.tsv`).
*Risk:* the roll that decides evade or fight uses each copy's own d20 unless the host's is sent; claimed regions halve the
encounters, upgraded ones remove them (a dice or region-state input). *Covered:* Partial (`map-encounter`,
`encounterfollow`; the 50% reduction is not checked). *Scenario:* `encounter-region-claimed`: claim a region on the
host, travel it 20 times, compare the encounter counts of both copies.

**R5. Book events chain several checks, and a miss ends or reroutes the event [web]** (`book-events.tsv`: Goblin King
Duel 12 checks; Shrewish Gulch 17 with Mobility and Stealth at 30, 34 and 38; Witch Hunt Dex 17 then Reflex 18 then end;
Rushlight Triathlon with Trickery at 20, 35, 41 and 50; Seed of Sorrow Athletics 17 or 28 as two attempts). *Risk:* the
same skill twice in one dialogue with different DCs; `dlgdecide` pairs by conversation, cue, skill and run, so a loop or
retry of one cue must not be matched with the other DC's result. *Covered:* Partial (`dialog-check-chain`,
`dialog-check-twice`, `dlgdecide`). *Scenario:* `bookevent-escalation`: run `ExplorersGraveDeathwormNest`
(`faade82b243222248884383ef2049184`), fail the 30 rung, assert both copies show the same next DC.

**R6. Book event outcomes persist as named flags [web]** (flags on the pages: `ExplorersGrave_Lock`,
`GMBEBarbariansSearchDone`, `Lizardfolks_GateAccess`, `VS_KoboldTrail_RopeTied`, `VS_LongWait_Completed`,
`Flag_seedsoflife_RightChoice`, `Flag_Seedsoflife_PatientSurvived`, `VS_LoserAmbushStealthFailed`). *Risk:* "once only"
events and locks must be set on the joined copy by repair, not by replaying the event. *Covered:* Partial (`repair`,
`hostlists`; no scenario names these). *Scenario:* `bookevent-flags`: finish a book event on the host, assert the same
flag value on the joined copy and that the dialogue cannot be started again there.

**R7. The Rushlight Tournament result sets the war timer [web]** (War of the River Kings: 240, 210 or 150 days).
*Risk:* Boasting and Triathlon are check chains (Diplomacy 40, Intimidate 35, Athletics 42, Trickery 50...); the page
notes the Trickery DC 50 check is broken on Unfair and gives only 6 XP. A difference in the result changes a deadline
that nothing compares until it fires. *Covered:* Gap (Calendar leaves this ladder out). *Scenario:* `war-timer-result`:
host sets the three outcomes in turn, read the quest's deadline on both copies.

**R8. Kingdom events: 193 types, each with days and a DC; an unanswered one resolves by itself [web]**
(`kingdom-events.tsv`; Problems have downsides if ignored or failed, Opportunities none). *Risk:* the event queue is the
host's, but a stat loss that applies per day (An Ancient Curse's -1 Community and Loyalty every other day) and the final
penalty on expiry are applied on the day tick; the joined copy must show the host's totals. *Covered:* Partial
(`kingdomhold`, `kingdom`, `kingdom-day`, `kingdom-finish`). *Scenario:* `kingdom-expiry`: queue two events, run 14 days
without answering, compare the stat sheet of both copies.

**R9. Advisor assignment changes the outcome per advisor and some DCs shift by +3 or +4 [web]** (opportunity pages:
"General (Any) DC +3", "DC +4"). *Risk:* the outcome lines differ by which advisor handles it; the unassigned
"Ignored" result copies another advisor's failure. *Covered:* Partial (`kingdom-advisor-quit`, `kingdom-roll`).
*Scenario:* `kingdom-advisor-pick`: resolve the same event with two different advisors on two seeds.

**R10. A timed errand can be failed by the choice that finishes its parent [web]** (Of Cows and Other Matters: "only
agree to go right away if Look into Willas Gunderson and Talk to Cephal are done, otherwise they fail"; A Score to Settle
and Renowned Explorer each end when another quest begins). *Risk:* the joined copy sees the failure as a revival or a
missing quest (see `chapter-strand`). *Covered:* Partial (`chapter-strand`, `questclock`). *Scenario:* `errand-expiry`.

**R11. The curse chapter changes party rules in ways the mod does not know [web]** (Cursed King: no level-up while
cursed, no free rest, 20 or 15 days, portal texts that waste 6 hours, no changing companions afterwards). *Risk:* a
level-up on a joined copy while the host is cursed (`levelcheck` exists but is not told of this rule); six lost hours per
portal use move the clock on the host, and the joined copy must follow. *Covered:* Partial (`levelcheck`, `clock`).
*Scenario:* `curse-levelup`: needs a chapter 6 fixture; assert refusal and no desync.

**R12. Varnhold's Lot is its own campaign and imports back into the main game [web]** (Wiki: new game, DLC scenario,
optional save import on both sides; effects on gear and on the General's side in the Merged World). *Risk:* the import
reads a save on one copy only; a co-op session that starts the DLC scenario has a different quest and party table;
`DLC2_*` quests and the portal book event `VarnholdVanishing_DLC2_BE` (`df8ee69f...`) are in the dump. *Covered:* Gap.
*Scenario:* `dlc2-import`: needs two DLC saves; assert the guest refuses or follows the host's import choice.

**R13. Beneath The Stolen Lands floors open on a timer from other events [web]** (3 days after Troll Invasion, Season of
Bloom, Troubles in the Barony and Linzi Brought an Invitation). *Risk:* floor unlocks are time-based quest steps; the
rogue-like mode has no import, loot is "100% random" (`DungeonLoot*` lists exist in the wiki categories). *Covered:*
Gap for the unlock days; the random source is row R9 of the scan (uncovered). *Scenario:* `dlc3-floor-open`.

**R14. Companion tests in The Sound of a Thousand Screams depend on earlier quest outcomes, and some state is wrong by
design [web]** (Kean appears about a minute after talking to Amiri regardless of her quest result; Kalikke/Kanerah,
Valerie, Ekundayo need earlier quests done). *Risk:* the House at the Edge of Time is a chapter 7 location where hidden
counters decide the outcome (existing late item 3 and 6). *Covered:* Not coverable without a chapter 7 fixture.

**R15. Repeatable XP: "So Shall You Reap" Lore (Religion) 40 line can be chosen again and again [web]** (wiki Bugs, 2.1.7b).
*Risk:* a joined copy could repeat the pick and award XP twice. *Covered:* Partial (`dlgdecide`, `partyxp`).
*Scenario:* `dialog-repeat-xp`: pick the line twice on the host, assert the joined copy's XP equals the host's.

**R16. The Trickery DC 50 Rushlight check is broken (6 XP) [web]** — a game bug the mod should not flag as a desync:
add it to the known-differences list when a check chain is compared.

## 4b. Second half of the pass: bosses, dialogue checks, kingdom event outcomes (same night)

Data: `fifth-pass/dialogue-checks.tsv` (146 of the wiki's 628 `Dialogue_(...)` pages show skill checks; every GUID was found in
`blueprint-names.tsv` as `BlueprintDialog`; four pages name none). Boss unit blueprints below were checked in the dump as
`BlueprintUnit`. [web] for all stat and phase text.

| Boss | Blueprints (name, guid) |
|---|---|
| Lantern King, five fights | `DisguisedLanternKing_sycamorecunscene` (8fca0e0b...), `FinalDungeon_LanternKing_1` (c8665280...), `_2` (adbea1ed...), `_3` (adbade24...), `_4` (0ff22a99...), `_5_final` (00087e37...), `LanternKing_Big` (3fa2c6ca...) |
| Irovetti | `Rushlight_Irovetti` (26b0157a...), `Irovetti` (8b2cbf45...), `Dreamscape_Irovetti` (757ad2fe...) |
| Nyrissa | `FinalDungeon_NyrissaEvil` (73d0c852...), `FinalDungeon_NyrissaGood` (5900064c...), `C71_NyrissaCapitalSquareFW` (603af696...) |

Facts worth keeping:
- The Lantern King's phases are different units (Monk 20 as Remus, Bard 20 as Old Gnome, Fighter 20 as Horned Hunter, then
  two Fey forms), each a separate blueprint; the first form's abilities include Become Dust (Fortitude), Doomsday and End
  of All; the bard form casts Hold Monster, Greater Invisibility, Mirror Image, Dominate Monster and Weird. Failing the
  Lore (Religion) 45 or Knowledge (Arcana) 45 check before the fight gives the Immolation Curse (fire and divine
  vulnerability). The "Game of Words" dialogue page is a 404 on the wiki. [web]
- Nyrissa's *Call Minions* summons 2 or 3 beasts picked from eight named summon blueprints: Black Dweomerowlbear, Green
  Dweomerwyvern, Owlbear-like Treant, Quickodon, Red Dweomerowlbear, Venomodon, Wyvern-like Treant (and a Quickodon
  variant) (`Nyrissa Summon`). The pick and the count are random. Fighting her gives 138,240 XP; peaceful routes give none. [web]
- Irovetti is a 19th-level Bard with Storm of Razors and a Rod of Razors; Nyrissa's Briar goes to Engelidis, who kills him,
  if the Oculus of Abaddon is not destroyed first (War of the River Kings page). [web]
- The endings page (74,000 characters) says the game ends in chapter 6 (House at the Edge of Time) or chapter 7 (Ravaged
  Capital), with three Lantern King endings and slides for 29 groups (kingdom ranks, Brevoy, Tiger Lords, Pitax, the
  Academy, Varnhold, Old Sycamore, Oleg's, Season of Bloom, and each companion with romance and Linzi). It also says there
  are "300 kingdom events"; the problem and opportunity pages list 193, the rest are throne-room events. [web]
- Kingdom problems: an unanswered problem copies a named advisor's *Failure* line ("Same as Regent Failure": Regent 15, General 16, Councilor 12, Treasurer 8, Warden 8, Magister 8, Minister 7, Curator 6, other advisors 30 of 111). Sixteen problems can raise Unrest:
  Free Thinkers (9 lines), Contagious Madness (8), Doppelganger on the Throne (6), Revolution (4), An Act of Terror (3), and
  eleven more with 1 or 2. Brazen Thieves takes 500 BP when it appears and ignoring it does not recover them. [web]
- Dialogues: 31 have two or more checks of one skill with different DCs (Zorek: Diplomacy 28, 25, 30, 32; Judgment of the
  Gods: Diplomacy 24, 27, 30, Bluff 30, 35); 38 show "Hidden" checks the player does not pick (Knurly Witch Hidden Perception
  46; Barghest Hidden Perception 27). Hidden checks run on a cue, not on an answer. [web, counted from `dialogue-checks.tsv`]

New rows:

**R17. The Lantern King is five unit blueprints, and his curse comes from two pre-fight checks [web]** *Risk:* a phase
change is a unit swap by script on the host; a joined copy that keeps the old unit, or a curse check rolled twice, differs
for the rest of chapter 7. *Covered:* Partial (`spawnpace`, `scriptrolls`, `dlgdecide`). *Scenario:* `lantern-phases`: needs
the chapter 7 fixture; assert the unit blueprint per phase on both copies.

**R18. Nyrissa's Call Minions picks 2 or 3 of eight summons at random [web]** *Risk:* the pick is a random choice inside a
unit ability; summon owner and count must come from the host. `summon-owner` is still failing (runs D to F). *Covered:*
Partial (`summon-owner` failing, `scriptrolls` covers scripts, not an ability's pick). *Scenario:* `nyrissa-minions`:
force the ability on the host, assert both copies list the same summoned blueprints.

**R19. An ignored problem copies another advisor's failure, and some cost BP or Unrest at once [web]** *Risk:* the ignored
outcome is looked up by which advisor was slotted (R9), and per-day or one-off BP loss (Brazen Thieves, 500 BP) and Unrest
changes are kingdom values the joined copy must take from the host. *Covered:* Partial (`kingdom`, `kingdomhold`).
*Scenario:* `kingdom-ignored`: let Brazen Thieves expire, compare BP and Unrest.

**R20. Endings are chosen by many hidden conditions and end the game in chapter 6 or 7 [web]** *Risk:* the end screen and
slides read allies, companion fates, romance and stat ranks on the copy that shows them. *Covered:* Partial
(`showgameover`; the slide inputs are not compared). *Scenario:* `ending-slides`: needs a chapter 7 fixture; assert both
copies show the same ending id.

**R21. Hidden checks and repeated-skill checks in one conversation [web]** (`dialogue-checks.tsv`). *Risk:* a hidden check
runs on a cue with no player click; `dlgdecide` pairs by conversation, cue, skill and run, and a conversation with four
Diplomacy checks relies on the cue part. *Covered:* Partial (`dialog-check-chain`, `dlgdecide`). *Scenario:*
`dialog-hidden-checks`: open the Knurly Witch dialogue (`KnurlyWitch_HATEOT`, 1e4782f1...) and compare the hidden results.

**R22. Kingdom projects are timed purchases with exclusive pairs [web]** (`fifth-pass/kingdom-projects-advisors.md`: about 214
projects, 7 to 120 days, 0 to 1000 BP; Pillage or Rebuild the Temple of the Elk; Ezvanki's Offer; region claims 150 to 400 BP).
*Risk:* BP spent on the host's day tick; a claim changes the region state, the encounter rate and the map; an exclusive choice
cannot be undone. A joined copy must not start or pay for one. *Covered:* Partial (`kingdom-projects`, `kingdomhold`).
*Scenario:* `kingdom-project-exclusive`: start the Elk pair from the host, try the other on the joined copy, assert refusal and
equal BP.

**R23. Advisor stats depend on the advisor's own ability scores [web]** (Advisors page). *Risk:* a gear or level-up change on
the advisor character moves a kingdom stat on the host; the state check compares kingdom stats but not why they moved, and a
joined copy that levels the advisor in its own window (`levelcheck`) could apply a difference the host never sees. *Covered:*
Partial (`kingdom`, `levelcheck`). *Scenario:* `advisor-stat-shift`: change the General's Strength by an item on the host,
compare Military on both copies after the next day.

## 5. Still unread after this pass

- The text of the Game Over events themselves and what the mod's `showgameover` does when two copies sit on different
  day numbers.
- The other 482 dialogue pages (no check text found by the pattern, or only a Result list) and the cue-level check
  blueprint names; the 'Game of Words' dialogue (404).
- Fextralife pages and Reddit/Steam/Owlcat forum: not retried; the wiki holds most of the same facts. The Lantern King,
  Irovetti and Nyrissa pages were read (section 4b) but their fight mechanics are only the stat blocks.
- Full outcome text of the 193 kingdom events (kept days, DC, ignored rule, Unrest and BP effects only).
- Whether "(R)" on an opportunity means repeatable.
