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

## 5. Still unread after this pass

- The text of the Game Over events themselves and what the mod's `showgameover` does when two copies sit on different
  day numbers.
- Fextralife pages (Lantern King, Irovetti, Endings) and Reddit/Steam/Owlcat forum: not retried; the wiki now holds most of
  the same facts. Use the wiki pages `The_Lantern_King`, `Castruccio_Irovetti`, `Nyrissa` next.
- The 74 `Dialogue_(...)` pages (the wiki has per-dialogue pages with cue and check blueprint names), which would give
  every check's blueprint name; only the book events were taken.
- Per-event outcome text of the 193 kingdom events (kept only days and DC).
- Whether "(R)" on an opportunity means repeatable.
