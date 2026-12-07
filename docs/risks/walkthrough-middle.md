# Co-op risks from the walkthroughs: chapters 3 and 4 (2026-12-07)

Research only; no mod code changed. Nothing here has run in the game.

**Sources.** Web guides, read through a page summariser and so unverified in detail: the
[Gamer Guides walkthrough](https://www.gamerguides.com/pathfinder-kingmaker/walkthrough) (chapter 3 "Varnhold
Vanishing", chapter 4 "The Twice-Born Warlord": events overview, Investigating Varnhold, Varnhold Stockade, The Traitor
and the Invader, Armag's Tomb part 2, Coronation) and the
[Fextralife walkthrough](https://pathfinderkingmaker.wiki.fextralife.com/Walkthrough) (its "Act IV" and "Act V" are
these two chapters; its act numbers differ from Gamer Guides'). Sub-pages not fetched: Hour of Rage (early and late),
Betrayer's Flight (three parts), Armag's Tomb parts 1 and 3, Overgrown Cavern, Kellid Barbarian Camp, Along the Cold
Trail, Vordakai's Tomb. Anything from those is marked **[unread]**. Repo side read: `CONTEXT.md`,
`docs/generated/features.md`, `docs/research/chapter-coverage.md`, `tests/scenarios/*` headers, `docs/design/*`.

**What the repo already has for these chapters.** No fixture later than `ch2-kingdom` exists, so nothing below is
covered *on a chapter 3 or 4 state*. "Covered" below means a scenario or switch exists for the mechanism on the early
save or the chapter-2 fixture, never seen in the game (`CONTEXT.md`: most switches are on by default but unrun).
"Partial" means the mechanism is covered but not this shape of it. "Gap" means no switch or scenario found by grep.

Ranking is by (chance it breaks sync) x (damage when it does: a stuck story, a lost save, a desync that repair cannot
fix). Chapter in brackets.

## Ranked list

### 1. Kingdom countdown cascade after the curse quest [ch3] — High
- **What:** after *An Ancient Curse* part 3 the game starts a dated queue: Jamandi's message (+5 days), Legendary
  Scourge (+14, assign an advisor or lose stats repeatedly), companion-quest starts at +20/+65/+135 (Cruel Justice, The
  Lost Brother, Pariah), letters at +205/+230, then a second queue after the curse (undead sightings at +207/+177,
  Undead Cyclopes at +147/+127, Scandal in the Capital +187, Crestfallen Linzi +157 which *fails* A Feast of Feasts,
  Magical Energy warning +117). The barony falls about five months in.
- **Where:** the throne room and kingdom screen; quests start from kingdom events.
- **Why risky:** many events due in the same day tick, recurring stat loss until handled, quest failure by expiry
  (a story-state change nobody clicked), a game over at the end of the clock. Kingdom day, event roll and quest
  failure must all be the host's.
- **Covered:** partial. `ch2-kingdom-day`, `ch2-kingdom-events` (one event, one advisor), `quest-deadline`
  (`questclock`, `hostgameover`), `kingdomhold`, `kingdom` repair. Scripted kingdom actions run on both copies
  (`docs/research/scripted-actions.md`: "the kingdom day is the host's only").
- **Suggested scenario:** `ch3-kingdom-queue` on a chapter-3 fixture (or the ch2 fixture with `kingdom-*` shortcuts and
  several pending events). Advance 30 days in steps with 3 events due on one tick, leave one unassigned so it recurs,
  let one expire. `expect-same` events, quests, kingdom stats, story key after each step. Add a day-count run to the
  barony-falls game over (`showgameover`).

### 2. A temporary companion joins and leaves mid-story [ch3, Valley of the Dead / Vordakai]
- **What:** Tristian joins before Vordakai's tomb, steals Vordakai's eye mid-fight and leaves (Fextralife). **Ranking:
  High.**
- **Why risky:** a forced party change by script, in combat, with no party screen. Who owns the newcomer, and removal
  while P2 may be giving orders to the departing unit.
- **Covered:** partial. `party-change`, `partyask`, `partynote`, `repairparty`, `repairroster` handle recruits and the
  party screen; `party-wipe`. No scenario removes a unit from the party by script during a fight.
- **Suggested:** `story-guest-leaves`: host spawns a guest with `recruit`, gives it to P2 for an order, then removes it
  from the party by a script action mid-fight (the game's own RemoveFromParty). Both copies: roster, party, ownership
  table (`entitytable`), no orphaned order.

### 3. Mid-fight scripted boss phases [ch3 Vordakai + Horagnamon; ch4 Guardian of the Bloom, Zorek, Armag] — High
- **What:** Vordakai's fight includes a companion's theft and exit; the Guardian of the Bloom "may appear" at the
  Abandoned Keep and "escapes after you defeat her" (a defeated enemy that is removed); Armag arrives with Greater
  Skeletal Champions; Zorek is a low-HP fight or a dialogue skip. **[unread]** for Vordakai's tomb page.
- **Why risky:** a unit vanishes or a wave spawns at a health threshold; each copy rolling its own damage would cross
  the threshold at a different moment. A unit that "escapes" must also vanish on P2's copy.
- **Covered:** partial. `healthtrig` (health and damage triggers from the host), `scriptunits`, `spawn-onesided`,
  `killhost`, `visiblehold`.
- **Suggested:** `boss-phase` (spawn a boss with `spawn`, set its HP across a threshold on the host, check wave ids
  agree), and `boss-escape` (a scripted despawn at low HP while P2 targets it).

### 4. Companions turn hostile or two companions fight [ch4, "Chase my Shadow"] — High (**[unread]** detail)
- **What:** Enneo forces a fight with Jaethal and the player chooses a side; Taneka's fate is decided
  (Fextralife, Act V).
- **Why risky:** party members change faction mid-scene. `docs/design/order-origin.md` treats charm and domination as
  host-run AI, but a story faction switch with a P2-owned member is a different path (`ChangeFaction` from a script,
  and the companion's later return to the party).
- **Covered:** partial (`confusion*`, `orderhost`, `charm-p2` is planned in the design, not built).
- **Suggested:** `faction-swap`: a P2-owned party member switched to an enemy faction by script, fights a party
  member, then switched back. Check ownership, AI origin, and that the joined copy runs none of the brain.

### 5. Hour of Rage: a large battle and a choice that changes by quest order [ch4] — High (**[unread]**)
- **What:** "a major battle is expected on the Glenebon Uplands"; Hour of Rage plays out in an Early or Late version
  depending on whether Betrayer's Flight was done first; the chieftain choice and the clan tension at the end. What the
  battle actually is (field battle with allied units, or only dialogue) was not read; this is the most important page
  to read next.
- **Why risky:** if it is a large script-driven allied/enemy battle, it is a crowd problem plus scripted waves; if it
  forks by flag, two copies that took different quest orders is a story difference, not a rolled difference.
- **Covered:** partial. `crowd-40`, `crowd-100`, `crowd-aoe`, `snapdelta`, `spawnpace` for size; story repair for flag
  drift; nothing for an order-dependent quest.
- **Suggested:** `quest-order`: on a fixture with both quests open, finish them in each order; compare every flag in
  the state check against the host. Plus `crowd-allies`: 40 friendly NPC units and 40 enemies under AI.

### 6. Coronation and the throne-room-triggered chain [ch4] — High
- **What:** starts automatically the next time the party visits the throne room; benefactors (Jamandi or Natala with
  an envoy) arrive depending on earlier choices; unrelated throne-room events may interrupt; the alliance choice
  (about four options, some locked by earlier choices); an outdoor speech with several moral choices; the crown
  gives +6 Int, Wis, Cha. Rushlight invitation arrives later by letter.
- **Why risky:** a story chain triggered by an area entry, many global choices (faction standing, alignment) that every
  copy must agree on, an item that changes the main character's stats, and interruptions that nest conversations.
- **Covered:** partial. `storybox`, `dlgdecide`, `dlgcross`, `scripttravel`, `rewardhost`, `dialog-reward`,
  `dialog-crossed`. No scenario has two scripted conversations queued in one area.
- **Suggested:** `throne-queue`: the host starts a conversation while a second event is queued (spawn two `talker`s
  that both trigger on entry); P2 clicks the wrong way at the wrong time. Check chapter, flags, and stats after.

### 7. Alignment is not compared [ch3 + ch4] — High, a silent gap
- **What:** many answers shift or gate by alignment (Agai: fight if Lawful Evil, spare if Chaotic Good, talk down if
  Lawful; the raven; the Kellid payment; crown and speech choices). Some answers exist only at certain alignments.
- **Why risky:** if P2's copy shows an answer list the host's does not, or the two main-character alignments drift,
  a click picks a different node. `grep alignment` over `src/` finds only the bot's conversation picker and the
  mercenary level-up note; **no state-check line for alignment turned up** (confirm in `src/Session.cs`).
- **Covered:** gap.
- **Suggested:** add alignment to the state summary (report only), then `align-shift`: run a conversation with an
  alignment-shifting answer on the host (the bot already flags those: `Botpick.PlainConversation`) and
  `expect-same align`.

### 8. Pressure-plate and timed puzzles [ch3 Sepulchre, Vordakai's Tomb, Collapsed Passage; ch4 Armag's Tomb] — High
- **What:** colored floor panels open and close doors in the Sepulchre; switches in Vordakai's Tomb; four switches
  disable the negative energy trap in the Collapsed Passage; in Armag's Tomb *Trial by Pain* is an illustrated book
  event with three plates pressed "in one go" and "stopping mid-way will reset the panels"; Elemental Fury brazier
  lowers a wall on a delay and the party must pass while it is open; multi-Fireball traps have dormant periods; lightning
  traps hide a secret door. **[unread]** for exact mechanics of the panels.
- **Why risky:** a plate is pressed by *whichever unit stands on it*, and P2's units are walked by P2's copy and
  corrected towards the host's snapshots, so the press, the reset and the timed wall can disagree in time. A pause,
  a stall or a reconnect resets a book-event puzzle.
- **Covered:** partial. Doors and levers: `docs/design/client-requests.md` row "B", the host's state wins. `traps`,
  `field-trap-*`, `hostlists`. No pressure plate, delayed wall or multi-step book event.
- **Suggested:** `plate-puzzle` (find a pressure-plate or switch object in an area with `H people`-style listing, step
  a P2 unit onto it, check the door state on both copies), and `timed-wall` (a delay of N seconds with a 200 ms lag
  injected by `lag-moderate`).

### 9. Illustrated book events with skill checks and choose-character [ch3 Kellid word event; ch4 Trial of Strength, Trial by Pain, Rushlight Tournament series] — Medium-High
- **What:** book events answered by a skill check (Athletics, Perception, Mobility, Trickery; "pass one high check or an
  Intelligence check then several lower Athletics checks"); the tournament is a chain of them.
- **Why risky:** who rolls, and with which character's skill, in a chain.
- **Covered:** partial. `book-event` (one page, one choose-character), `dlgdecide`, `scriptrolls`, `interchapter`.
- **Suggested:** `book-chain`: open one book event with two or more successive checks and a branch, P2 picks the
  character in each; `expect-same` flags and weariness. Needs a real event with that shape (`H list-dialogs book`).

### 10. Automatic skill checks and hidden objects [ch3 and ch4 everywhere] — Medium-High
- **What:** perception checks (DC 8 to 40) reveal hidden chests, secret doors and the spying bird; Trickery 25 to 35 on
  chests and traps; the Lore (Nature) 27 tracks check gives a different text on failure; Mobility 18 to cross the
  fallen tree into the Spriggan fort.
- **Why risky:** passive checks run per unit per copy; a hidden door found on one copy only is a map difference and a
  different set of clickable objects. Pass or fail changes dialogue text.
- **Covered:** partial. `hostlists` ("Results of the host's skill-check objects and traps"), `scriptrolls`, `traps`,
  `inspecthost`, `field-trap-hunt`, `stealthhost`, `loot-differs`.
- **Suggested:** `hidden-objects`: in an area with a hidden chest or secret door (the Varnhold area, or any with
  Perception objects), have both copies list interactable objects, compare, then walk the party past the DC. Also
  `check-fail-text` for a check whose failure still continues.

### 11. Undead energy drain and negative levels [ch3 Vordakai's tomb, ch4 Armag's tomb spectres] — Medium-High
- **What:** Spectres, wraiths and similar drain levels or ability score; Death Ward is the guide's counter.
- **Why risky:** the repo says it itself: `Combatprint.cs` "#324 item 4: energy drain is rolled on each copy". A
  negative level changes max HP, saves and to-hit.
- **Covered:** partial. `statdamage` (ability damage and drain from the host) is separate; negative levels are only
  *measured* (`info.party.<who>.negl`, report only).
- **Suggested:** `energy-drain`: host applies a negative level to P2's character with a spectre's touch (spawn one);
  `C ... negl` must equal the host's; add a Death Ward cast first and check the drain is refused on both.

### 12. Trigger zones and reinforcement spawns [ch4 Armag's Tomb] — Medium-High
- **What:** two Spectres in the entry hall; "if you venture too far into the room" another pair appears; enemies "may
  run right past you"; Web and summons used to delay waves.
- **Why risky:** a trigger fires when *a* unit of the party enters; P2's units sit at slightly different places on each
  copy. A trigger firing on one copy only doubles or drops the wave.
- **Covered:** partial. `scriptunits` (host names units its scripts make), `spawn-onesided`, `onesided`, `healthtrig`.
- **Suggested:** `zone-trigger`: P2's character crosses a trigger zone at the same time a host unit does; one wave, on
  both copies, same ids.

### 13. Area edges and split parties [ch3 Varnhold east edge to Stockade; ch4 guides recommend splitting] — Medium
- **What:** leaving by the map edge; the guide has you leave part of the party in a passage and send the fastest ahead.
- **Why risky:** an edge transition needs the party (or the leader) in the zone; P2 may be elsewhere on its copy when the
  host walks off. A loading screen while P2 is in an own-owned fight.
- **Covered:** partial. `travelsave`, `travelfollow`, `scripttravel`, `floors`, `area-follow`(spells, not areas),
  `map-hop`, `party-ask-out`. No scenario splits the party before an area change.
- **Suggested:** `edge-split`: P2's character 40 m behind the host, host takes an area exit; check where both land.

### 14. Quest order, branch flags and the story fingerprint [ch3 and ch4] — Medium
- **What:** Hour of Rage Early or Late; Betrayer's Flight stays open after Coronation; A Bard's Calling starts only if
  Turncoats was done; The Lost Brother opens at +5 days; the chapter lists about a dozen overlapping quests.
- **Covered:** partial. `repair` (flags, quests, chapter in place), `journalrefresh`. See also 5.
- **Suggested:** fold into `quest-order` (item 5).

### 15. Other World detour and alternative areas [ch3 opening] — Medium
- **What:** leaving the throne room can drop the party into an Other World area with the Guardian of the Bloom; choices
  there affect which endings stay open.
- **Why risky:** a special area with a different map and fog; a story transition from the throne room, the same place as
  items 1 and 6.
- **Covered:** gap (no mention of Other World in `src/` or tests; `scripttravel` is the generic cover).
- **Suggested:** `story-teleport`: `script-teleport` already exists on the early save; repeat it from the throne room
  with P2's character in a different room.

### 16. Alignment-, strength- and class-gated actions [ch3 and ch4] — Medium
- **What:** Korgath's Shackled Fury's Rage only for Lawful characters; Warpainted Skull needs Strength 15; a random
  Kellid encounter needs someone who can Channel Positive Energy; Amiri passes the barbarian guards at Overgrown Cavern
  (companion-specific dialogue option).
- **Why risky:** a requirement read on each copy against that copy's own member list or alignment (see item 7); an
  answer shown on one copy only.
- **Covered:** partial. `wearer`, `gearowner`, `itemanswers`, `encounterfollow`.
- **Suggested:** `gated-answer`: open a conversation whose answer needs a named companion; compare the answer list
  (`H dialog-state` vs `C dialog-state`) with and without that companion in the party.

### 17. Throne-room interruptions during kingdom work [ch3, ch4] — Medium
- **What:** "unrelated throne room events can interrupt the proceedings at any point"; the Old Prison choice (Clinic or
  Guard Headquarters) costs BP and an advisor; Silverstep claim (two weeks, 375 BP); Expert Mountaineering (about 20
  days). Linxia's uprising keeps lowering stats until resolved.
- **Covered:** partial. `kingdomhold`, `hostwindows`, `ch2-kingdom-*`.
- **Suggested:** `kingdom-interrupt`: the host is in the kingdom screen when a throne-room conversation starts for P2;
  and a region claim or project with a multi-day build across a day tick.

### 18. Unique and large enemies [ch3 and ch4] — Medium-Low
- **What:** Spriggans "grow large before attacking" (size change); Raven Swarms (area spells only); Greater Cyclops,
  Ancient Bulette, Mature Athach (reach, large footprint); Clerics of Gorum cast Hold Person and summon; Iron Golem
  (DR/adamantine); Bloody Bones Beasts.
- **Covered:** mostly. `buffparams`, `buffstacks`, `roundsavehost`, `area*`, `crowd-aoe`, `facing`, `motion`, `summon-owner`.
  Large-size reach and flanking are the host's by design.
- **Suggested:** `size-change`: apply an Enlarge-like buff to an enemy on the host mid-fight; compare position and
  reach lines. Low priority.

### 19. Rests and camps in dungeons and with ration limits [ch3 camp near Kellid; ch4 barbarian camp] — Medium-Low
- **What:** resting at the barbarian camp, or leaving to the world map to save rations; recommendation to rest in
  Silverstep.
- **Covered:** yes on the early save and the ch2 fixture: `camp-*`, `ch2-camp-rest`, `rest-encounter`, `client-save-hold`.
  Not tested inside a dungeon where camping is refused or interrupted.
- **Suggested:** a camp refused by the area (`camp-ask` in an area that forbids it), covered by an existing refusal path;
  only a fixture will tell.

### 20. Vendor and item oddities [ch3 and ch4] — Low
- **What:** loot differs by version (the Hodag Hide set vs a Frost Scythe +2 in the same chest), Hassuf's Trapspringer's
  Gloves and Eyes of the Eagle, the crown's +6.
- **Covered:** `loot-differs`, `vendor*`, `itemenchant`, `dlcitems`.
- **Suggested:** none beyond a post-Coronation state check of the main character's attributes (`partyxp`-style).

## Things the walkthroughs suggest are *not* a risk here
Chapter 3 and 4 have no mythic path, no army/crusade layer (the "war" and "Rushlight" systems are later:
War of the River Kings), no DLC dependency beyond the optional Varnhold's Lot import (`dlc-import`).

## Gaps this list found in the repo (for the owner)
1. **Alignment** has no state-check line (item 7). Cheapest, most valuable fix.
2. **Negative levels** are measured but not host-owned (item 11).
3. **No fixture past chapter 2.** Every "partial" above needs one real chapter-3 and one chapter-4 save to run
   (`docs/research/chapter-coverage.md` section 2). The owner has none yet.
4. **Script-driven party removal** in a fight (item 2) and **faction swap of a P2 character** (item 4) have neither a
   switch nor a scenario.

## Next reading (not done here)
Hour of Rage Early and Late, Betrayer's Flight (3 pages), Armag's Tomb parts 1 and 3, Vordakai's Tomb 1 and 2, Overgrown
Cavern, Kellid Barbarian Camp, Sepulchre of Forgotten Heroes. Item 5 and item 8 depend on them most.
