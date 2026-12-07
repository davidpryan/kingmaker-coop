# Co-op risks from the walkthroughs: chapters 3 and 4 (2026-12-07, third pass)

Research only; no mod code changed. Nothing here has run in the game.

**Sources.** Web guides read through a page summariser, so details are unverified and a few come from reader comments
on those pages (marked "comment"):
the [Gamer Guides walkthrough](https://www.gamerguides.com/pathfinder-kingmaker/walkthrough) (chapter 3 "Varnhold
Vanishing", "Along the Cold Trail", "Vordakai's Tomb"; chapter 4 "The Twice-Born Warlord") and the
[Fextralife walkthrough](https://pathfinderkingmaker.wiki.fextralife.com/Walkthrough) (its "Act IV" and "Act V" are
these chapters; its numbering differs). Pages read: events overview, Investigating Varnhold, Varnhold Stockade,
Overgrown Cavern, Kellid Barbarian Camp, City of Hollow Eyes, Sepulchre of Forgotten Heroes, Gates to the Valley of the
Dead, Vordakai's Tomb levels 1 and 2, The Traitor and the Invader, Hour of Rage (early and late), the three Betrayer's
Flight pages, Armag's Tomb parts 1, 2 and 3, Coronation.
Third pass added: Forsaken Mound, Sister's Reward, and the companion quests Pariah, Cruel Justice and Chase my Shadow
(the last is a thin wiki page), plus the Rushlight Tournament (Gamer Guides files it under chapter 5; Fextralife lists it
with act V, and the Coronation invitation starts it, so it is here).
**Still unread:** the individual kingdom-event pages (only the overview was read), the Judgment of the Gods and Nok-Nok
companion quests. The Gamer Guides pages do not explain what Hour of Rage's "battle" is beyond what item 5 says.

**Repo side read:** `CONTEXT.md`, `docs/generated/features.md`, `docs/research/chapter-coverage.md`,
`docs/design/*`, and the headers of `tests/scenarios/*`. No fixture later than `ch2-kingdom` exists, so nothing below
is covered *on a chapter 3 or 4 state*.

**Coverage words.** "Covered": a scenario or switch exists for the mechanism (on the early save or the chapter-2
fixture; most switches are on by default but unrun in the game, `CONTEXT.md`). "Partial": the mechanism is covered but
not this shape of it. "Gap": nothing found by grep. Item order is (chance it breaks sync) x (damage when it does).

## Ranked list

### High

**1. Kingdom countdown cascade after the curse quest [ch3]**
- *What / where:* after *An Ancient Curse* part 3 the game starts a dated queue: Jamandi's message (+5 days), Legendary
  Scourge (+14, assign an advisor or lose stats repeatedly), companion quests at +20/+65/+135 (Cruel Justice, The Lost
  Brother, Pariah), letters at +205/+230, then a second queue (undead sightings +207/+177, Undead Cyclopes
  +147/+127, Scandal in the Capital +187, Crestfallen Linzi +157 which *fails* A Feast of Feasts, Magical Energy
  warning +117). The barony falls about five months in. Throne room and kingdom screen.
- *Risk:* many events due on one day tick, recurring stat loss, quest failure by expiry (nobody clicked it), a game over
  at the end of the clock. Day, event roll and quest failure must all be the host's.
- *Covered:* partial. `ch2-kingdom-day`, `ch2-kingdom-events` (one event, one advisor), `quest-deadline`
  (`questclock`, `hostgameover`), `kingdomhold`, `kingdom` repair.
- *Suggest:* `ch3-kingdom-queue`: advance 30 days in steps with 3 events due on one tick, leave one unassigned so it
  recurs, let one expire; `expect-same` events, quests, stats, story key; run on to `showgameover`.

**2. Held and timed switches, and doors that split the party [ch3 Sepulchre of Forgotten Heroes, Vordakai's Tomb; ch4 Armag's Tomb]**
- *What / where:* Sepulchre floor switches: green/yellow toggle doors on each press; the blue switch opens its doors
  *only while held*; orange II is timed and "a second character must stay there"; a tri-color switch opens everything.
  "Doors can close on combatants and split the party." Vordakai L1: a central floor switch only works if the
  Astradaemon door was tried first; switches elsewhere open doors in other rooms; sealed doors stay shut until the right
  switch. Armag's Tomb: braziers lower walls on a delay; multi-Fireball traps have dormant periods.
- *Risk:* a held switch is held by a unit standing on it, and P2's units are walked by P2's copy and corrected towards
  the host's snapshots, so press, release and timeout can differ in time. A door closing between two copies' units
  splits the party differently.
- *Covered:* partial. Doors and levers: host's `local.objects` state wins (`docs/design/client-requests.md` row B);
  `traps`, `field-trap-*`, `hostlists`. Gap: held or timed switches.
- *Suggest:* `held-switch`: P2's character stands on a timed switch while the host's walks through the door; compare
  door state each second on both copies; repeat with 200 ms lag (`lag-moderate`).

**3. A temporary companion joins, interrupts and leaves [ch3 Valley of the Dead to Vordakai; ch4 Abandoned Keep]**
- *What / where:* Tristian joins at the gates (the page asks you to take him along even if he is already in the party),
  reacts in the circular room with a moral choice, takes part in a scripted scene midway through the Vordakai fight that
  "changes the battle state", and leaves (Fextralife: he steals Vordakai's eye). In the Abandoned Keep his fate is
  chosen (stay, banish, execute) and later dialogue varies with his Oculus actions.
- *Risk:* forced party changes by script, in combat, with no party screen; ownership of the newcomer; removal while P2
  may be giving orders to the departing unit.
- *Covered:* partial. `party-change`, `partyask`, `partynote`, `repairparty`, `repairroster`, `party-wipe`. No scenario
  removes a unit from the party by script during a fight.
- *Suggest:* `story-guest-leaves`: `recruit` a guest, give it to P2 for an order, remove it by the game's own
  RemoveFromParty script action mid-fight; roster, party, `entitytable` and orders agree.

**4. Scripted scenes and phases inside boss fights [ch3 Vordakai, Horagnamon; ch4 Guardian of the Bloom, Defaced Sister, Zorek, Armag]**
- *What / where:* Horagnamon heals Vordakai (kill it first); Vordakai's opening is Shield, Finger of Death, four
  Boneshatter, Fear, repeated Paralyzing Touch; the Guardian of the Bloom appears at the Abandoned Keep only if you
  arrived before finishing Hour of Rage and leaves after dialogue; the Defaced Sister offers a self-sacrifice that gives
  the party-wide 10-minute "Good Hope" buff; Armag summons Greater Skeletal Champions; Zorek is a dialogue or a fight.
- *Risk:* a unit vanishes, a wave spawns or a scene interrupts at a threshold; each copy rolling its own damage would
  cross it at a different moment; a unit that "leaves" must also vanish on P2's copy.
- *Covered:* partial. `healthtrig`, `scriptunits`, `spawn-onesided`, `killhost`, `visiblehold`, `cutscene`.
- *Suggest:* `boss-phase` (spawn a boss, push its HP across a threshold on the host, wave ids agree) and `boss-leaves`
  (scripted despawn at dialogue end while P2 targets it).

**5. Hour of Rage: an allied mass battle with waves, forced teleports and a companion who leaves [ch4]**
- *What / where:* skirmishes with Brevoy and Restovic soldiers and Jamandi's forces on your side; barbarians "trickle in
  from the northeast", then after Jamandi leaves attacks come from the east then the west; a manticore pack may start
  the fight sneakily; accepting Gwart's request teleports the party to the southwestern map edge, then to the barbarian
  camp; Jamandi and Natala appear at the coup's end; in the late version Amiri leaves to bury Nilak and "can't be
  controlled for now" (**the early page and late page differ**).
- *Risk:* a crowd of AI allies and enemies under script, forced party-wide teleports twice in one quest, a party member
  taken out of anyone's control.
- *Covered:* partial. Size: `crowd-40`, `crowd-100`, `crowd-aoe`, `snapdelta`, `spawnpace`, `msgbudget`. Teleports:
  `scripttravel`, `travelsave`. Control loss: `orderhost`, `confusion*`. Gap: friendly NPCs in a scripted battle;
  a companion removed from control for a quest scene.
- *Suggest:* `crowd-allies` (40 friendly + 40 hostile under AI with a wave timer) and `companion-away` (a party member
  made uncontrollable by script, P2's order is refused with a reason, then restored).

**6. Companions turn hostile or fight each other [ch4 "Chase my Shadow"; Amiri restraint] (Fextralife only, Chase my Shadow page unread)**
- *What:* in the Valley of the Dead, with Jaethal in the party, you decide Taneka's fate (make her undead for
  knowledge, kill her, or get the knowledge and refuse to make her undead); Enneo and his men arrive and demand you kill
  Jaethal with him, and you "choose a side and win the fight" (the wiki page is a stub: no trigger, no timer, no detail
  on what siding with Enneo does); in the Sepulchre "if Amiri is present, the Sister must be restrained", a separate
  action.
- *Risk:* party members change faction mid-scene. `docs/design/order-origin.md` treats charm and domination as host-run
  AI; a script faction switch of a P2-owned member is a different path.
- *Covered:* partial (`confusion*`, `orderhost`; `charm-p2` is planned in the design, not built).
- *Suggest:* `faction-swap`: a P2-owned member switched to an enemy faction by script, fights a party member, switched
  back; check ownership, AI origin, and that the joined copy runs none of the brain.

**7. The raven and Horagnamon demand names; named fighters are locked in duels [ch3 Varnhold, Valley of the Dead, Vordakai's Tomb]**
- *What / where:* a raven stops the party repeatedly asking for names; "if you refuse, a random party member blurts out
  a name"; at Vordakai's Tomb Soul Eaters then target named characters, and named warriors are locked in 1v1 fights
  "other characters can only assist with spells"; Ancient Soul Eaters spawn after the first wave. The raven also
  warns "later" consequences for giving your name.
- *Risk:* a random pick made on each copy gives two different names; restricted targeting makes P2's orders to a locked
  fight refused or accepted differently.
- *Covered:* partial. `scriptrolls` ("random picks"), `dlgdecide`, `refusals`, `killhost`. Gap: a locked duel.
- *Suggest:* `random-pick-name` (a conversation node that picks a random party member; `expect-same` picked name) and
  `duel-lock` (two units locked to each other by the game's own duel rule; P2 orders a third unit to attack one).

**8. Illustrated book events with chains of checks, party splits and resets [ch3 Kellid camp, Vordakai L1; ch4 Armag's Tomb, Abandoned Keep]**
- *What / where:* the Abandoned Keep desk event chains Knowledge (Arcana) 25, Knowledge (Arcane) 15, Fortitude 23,
  Mobility 25; the Vordakai L1 switch event runs Trickery 30 or Perception 26 or Strength, and a failure goes to
  Intimidate or Stealth, deciding whether the party is split between rooms or stuck fighting five zombie cyclopes;
  Trial of Strength must be finished "in one go" and "resets if you leave the room"; Trial by Pain needs three plates
  in one go; the Kellid camp book event sets Dugath's disposition (pour out or drink the wine, does the Sister eat);
  Vordakai's soul-jar choice.
- *Risk:* who rolls and with which skill, repeated in a chain; a branch that splits the party into two rooms; a pause or
  reconnect that resets a "one go" event; an event result that starts a fight.
- *Covered:* partial. `book-event` (one page, one choose-character), `interchapter`, `dlgdecide`, `scriptrolls`.
- *Suggest:* `book-chain`: a book event with 3+ checks and a branch to a fight; P2 picks the character each time;
  `expect-same` flags and positions; then a pause and a 5 s link cut in the middle (`link-cut-dialog` pattern) and
  compare reset state.

**9. Coronation and the throne-room chain [ch4]**
- *What / where:* starts the next time the party visits the throne room after The Twice-Born Warlord; benefactors
  (Jamandi or Natala with an envoy) arrive by earlier choices; unrelated throne-room events may interrupt; the
  alliance choice (about four options, some locked); an outdoor speech with several moral choices; the crown gives
  +6 Int, Wis, Cha; Rushlight invitation arrives by letter later; Linzi's dialogue has several topics. The Hour of Rage
  late page: "Coronation responses vary by alignment and by which rival you favored."
- *Risk:* a story chain started by an area entry, many global choices, an item that changes the main character's stats,
  nested conversations.
- *Covered:* partial. `storybox`, `dlgdecide`, `dlgcross`, `scripttravel`, `rewardhost`, `dialog-reward`,
  `dialog-crossed`. No scenario queues two scripted conversations in one area.
- *Suggest:* `throne-queue`: two triggers that both fire on entry; P2 clicks the wrong way at the wrong time.

**10. Alignment decides answers and is not compared [ch3 and ch4 everywhere]**
- *What:* Agai (fight if Lawful Evil, spare if Chaotic Good, talk down if Lawful); the raven; the Kellid payment;
  Willas Gunderson's fate (Lawful Good vows vengeance, Lawful Neutral condemns, Lawful Evil attacks him, Neutral leaves,
  Good forgives); an Evil protagonist can lure Vordakai into service; Dallirun's outcome (Lawful Good Diplomacy 35,
  Neutral lets him die, Neutral Evil turns the undead on you); the Defaced Sister (Chaotic Good, Neutral Evil,
  sacrifice); coronation replies.
- *Risk:* the two main-character alignments drift, one copy offers an answer the other does not, and a click picks a
  different node. `grep alignment` over `src/` found only the bot's conversation picker and the mercenary level-up note;
  **no state-check line for alignment turned up** (confirm in `src/Session.cs`).
- *Covered:* gap.
- *Suggest:* add alignment to the state summary (report only), then `align-shift` using a conversation the bot already
  flags (`Botpick.PlainConversation`); `expect-same align`.

**11. One-way and "cannot leave" regions, and scripted teleports [ch3 Valley gate, Vordakai's Tomb; ch4 Bloom portal, Gwart teleport]**
- *What / where:* "once inside, you can't leave until you finish" (Vordakai's Tomb); the Bloom portal at the Temple of
  the Elk is "a one way trip... not coming out until you're done"; Gwart's acceptance teleports to the southwestern
  edge; the tomb door at the City of Hollow Eyes "can seal shut unless it's blocked"; the Other World detour from the
  throne room (ch3 opening).
- *Risk:* a joined copy that drops and rejoins, or loads the host's save, *inside* a no-exit area; the rejoin must land
  on the host's spot, not at an exit marker. A transition that needs the whole party while P2's units lag.
- *Covered:* partial. `join-handoff-rejoin`, `travelsave`, `travelfollow`, `scripttravel`, `rescue`, `solobackup`,
  `script-teleport`; all on the early save in ordinary areas.
- *Suggest:* `rejoin-in-dungeon`: a P2 drop and rejoin inside an area with no exit (find one with `goto-area`, or use a
  fixture); and `portal-oneway`: host enters a one-way portal with P2's unit 30 m behind.

**12. Order-dependent quests and irreversible choices [ch3, ch4]**
- *What:* Hour of Rage early or late (the guides split it); Betrayer's Flight events "are different depending on which
  quest you give priority to"; the Guardian of the Bloom only appears if Hour of Rage is unfinished; the Defaced Sister
  appears only if you spared her in the Sepulchre; sparing or killing Hargulka, Tartuk, Vordakai or Armag changes later
  options; Amiri's candidacy depends on quest order; Maegar Varn's fealty depends on Vordakai's remains.
- *Risk:* a flag set on one copy only by a script that "ran here too" produces two different stories, and a repair from
  the host's save at the wrong moment erases a choice.
- *Covered:* partial. `repair`, `journalrefresh`, `influencecheck`, `interchapter`.
- *Suggest:* `quest-order` on a fixture with both quests open: finish each order and compare every flag in the state
  check with the host's.

### Medium-High

**13. Energy drain and negative levels [ch3 Astradaemon, Specters; ch4 Armag's Tomb Spectres, Defaced Sisters]**
- *What:* Astradaemon attacks and Specters inflict negative levels; Death Ward is the guide's counter; the Hand of
  Damnation deals 4d6 negative energy on crits; Cephal Lorentus uses Enervation.
- *Risk:* `Combatprint.cs` says it: "#324 item 4: energy drain is rolled on each copy". A negative level changes max HP,
  saves and to-hit.
- *Covered:* partial. `statdamage` (ability damage and drain) is separate; negative levels are only measured
  (`info.party.<who>.negl`, report only).
- *Suggest:* `energy-drain`: host applies a negative level to P2's character from a spawned Specter; `C negl` equals
  the host's; with Death Ward first, refused on both.

**14. Permanent and per-round conditions [ch3 Vordakai, Water Elementals, hydras; ch4 Ovinrbaane, Defaced Sisters]**
- *What:* Vordakai's Paralyzing Touch causes permanent paralysis until removed ("characters left permanently
  paralyzed are lost"); high-Will fear aura; Water Elementals' freezing drains HP each round on a failed Fortitude save;
  hydras' poison saps Strength; Ovinrbaane's Will save DC rises by one each round and failure forces berserk attacks on
  the nearest creature, friend or foe; Agonized Wail (Fortitude 30 or Will 20) drains attributes over a wide area; the
  Defaced Sister casts Dispel Magic on buffs; golems emit poisonous mist.
- *Risk:* per-round saves rolled by two copies; a berserk character's attack choice (the nearest target) differs.
- *Covered:* mostly. `roundsavehost`, `savebuffhost`, `confusionhost`, `statdamage`, `buffends`, `buffstacks`, `killhost`,
  `orderhost`. Partial: a rising DC and a "berserk, nearest target" order.
- *Suggest:* `berserk-round`: a unit that attacks its nearest creature each round with a DC +1 per round save; compare
  per-round outcomes. Low-cost addition to `confusion-orderhost`.

**15. Automatic and chained skill checks, per-character and persistent [ch3 and ch4 everywhere]**
- *What:* hidden Perception (DC 8 to 40) on chests, secret doors and grates; Dallirun's Lore (Nature) 33 "attempted
  automatically — if you don't see it, you didn't pass it"; Lore (Religion) 25 at the Kellid camp rolled automatically;
  Lore (Nature) 25 at the Candlemere thicket "you won't have to make the check again" (a remembered result); Zorek's trial
  is a chain of Diplomacy, Bluff and Intimidate where each success lowers the Intimidate DC; comments say Jaethal's
  presence makes one check easier.
- *Risk:* passive checks run per unit per copy; a result remembered on one copy only; a chain whose DC state differs.
- *Covered:* partial. `hostlists`, `scriptrolls`, `dlgdecide`, `inspecthost`, `traps`, `stealthhost`, `field-trap-hunt`,
  `dialog-check`.
- *Suggest:* `check-chain` (a conversation with a check whose success changes the next DC) and `auto-check-memory`
  (the same auto-check twice, after a P2 rejoin).

**16. Trigger zones, provoked spawns and ambush rooms [ch3 Vordakai, Sepulchre; ch4 Armag's Tomb, Candlemere Tower]**
- *What:* two Spectres in Armag's entry hall and another pair "if you venture too far into the room"; provoking Cephal
  Lorentus summons a hidden zombie host; provoking an Ancient Water Elemental spawns a replacement behind each one
  killed (four must die); opening a door by a toggle fills the room with Cloudkill and a cyclops ambush; a Quickwood
  attacks only if you go near it; the tower portal spawns waves in a fixed order ending with a Giant Flytrap.
- *Risk:* a trigger that fires when *a* unit enters; P2's units sit at slightly different places on each copy.
- *Covered:* partial. `scriptunits`, `spawn-onesided`, `onesided`, `healthtrig`, `spawnpace`, `facing`.
- *Suggest:* `zone-trigger`: P2's character crosses a trigger zone together with the host's; one wave, same ids.

**17. NPC-versus-NPC battles and neutral actors [ch3 City of Hollow Eyes, Kellid camp; ch4 Hour of Rage]**
- *What:* Dread Zombie Cyclops attack the barbarian camp before the party arrives; worgs turn on the bandits and then
  on you; "bandits expire during the worg fight"; two Greater Cyclops argue and may fight each other (the guide: letting
  them forfeits XP); Restovic survivors fight barbarians.
- *Risk:* fights the party did not start, between units no player owns, with both copies running motion for them.
- *Covered:* partial. `motion`, `facing`, `onesided`, `scriptunits`; gap: neutral-against-neutral fights.
- *Suggest:* `npc-brawl`: spawn two hostile neutral factions near the party, no player order; compare deaths and HP.

**18. Options gated by who is in the party [ch3 Overgrown Cavern, Sepulchre; ch4 Trial of Strength]**
- *What:* with Amiri in the party the entrance barbarians let you pass; Valerie can talk them down after a failed
  Diplomacy 20; Jaethal's presence eases a check; Linzi is slow on the bridge.
- *Risk:* the party list a conversation reads differs between copies or the reserve list is read.
- *Covered:* partial. `repairparty`, `repairroster`, `partyask`, `influencecheck`.
- *Suggest:* `gated-answer`: open a conversation with an option that needs a named companion; compare
  `dialog-state` with and without that companion.

**19. Proximity-based effects [ch4 Paragon of Defenders helmet, held switches, Quickwood]**
- *What:* the helmet gives -2 to attacks and skills unless within ten feet of a companion.
- *Risk:* positions differ by centimetres to metres between copies; a penalty that flips on one copy.
- *Covered:* partial: `combatcheck`, `buffends`.
- *Suggest:* `proximity-buff`: stand a P2 unit at 3.0 m and 3.1 m from a host unit, compare the buff on both.

### Added in the third pass (sub-pages and companion quests)

**31. Rushlight Tournament: three chained contests, then a finale [ch5 per Gamer Guides, started by the Coronation letter]**
- *What:* fisher's triathlon (a 3-stage illustrated event; "you pick which party member attempts each check": Athletics 30
  or Stealth 25, Trickery 30 or Stealth 25 or Trickery 15, Athletics 30 or Trickery 25 or Trickery 35; the Trickery 15
  option needs a Perception 25 rolled *automatically* at the start of the stage); boasting contest (Diplomacy 30,
  Intimidate 25 or Stealth 15 stage 1; stage 2 DCs rise by 5 if stage 1 failed; failing Intimidate disqualifies you and
  failing Stealth evicts you; some options lower the DC by 5 from past actions); a drunken melee (the party is
  *teleported to an arena* against brawlers); then Irovetti's finale whose checks (27, 35, 25, 22) depend on how many
  contests were won. Fighting the Drunk Bully gets you evicted. Valerie, Octavia, Tristian and Linzi each add
  situational lines.
- *Risk:* state carried between stages (a failed earlier check raises later DCs), an automatic check at stage start, an
  eviction by failure that must land on both copies, and a party teleport into an arena.
- *Covered:* partial: `book-event`, `scriptrolls`, `dlgdecide`, `scripttravel`. Gap: a book chain whose later DCs depend
  on earlier results (also item 15's chain).
- *Suggest:* the `book-chain` of item 8 with a stage-dependent DC, and `arena-teleport` (party moved into a fight area
  by script; P2's unit is 20 m away).

**32. Companion quests started by a day count and needing the companion in the party [ch3 Pariah, Cruel Justice, The Lost Brother; ch4 Chase my Shadow]**
- *What:* Pariah starts about 135 days before the curse timer ends (Amiri asks you to meet her in the tavern) and
  "expires a few months after The Varnhold Vanishing begins"; it then needs Amiri in the party at Six Bears Camp
  (Nightmare Skeletons, then the incorporeal Fionn, with the guide advising a warrior west, one south and the tankiest
  east before he arrives). Cruel Justice starts about 20 days before the curse timer ends, when Octavia and Regongar find
  you in the throne room; the hideout entry point depends on an earlier choice (Kerreg versus Kalanah); a dilemma has
  Octavia favour freeing slaves and Regongar chasing Janush; leaving by the north doors completes it.
- *Risk:* a conversation started by a day tick on the host while P2 stands elsewhere; a quest-area entry that depends
  on the party list; positioned units before a scripted arrival; two companions disagreeing in the same dialogue.
- *Covered:* partial. `quest-deadline` (`questclock`), `partyask`, `scripttravel`, `repairparty`. Gap: a conversation
  that starts because a kingdom day passed.
- *Suggest:* `day-triggered-talk` (pass a kingdom day with a talk queued for a throne-room visit; both copies show the
  same conversation and agree after) and `companion-required` (enter a story area without the named companion; the
  refusal message agrees).

**33. Prior-outcome combinations feeding a later scene [ch3 Sister's Reward, Forsaken Mound]**
- *What:* each of the three Sisters could be dead, killed afterward or shamed; Dugath's disposition comes from the camp
  book event; "two negative picks make Dugath order an attack"; the Forsaken Mound book event is finished fastest by
  saying the word the Sister gave you, and its other options are optional and give XP through per-player checks
  (Lore (Nature), Perception, Knowledge (World), Knowledge (Arcana) 25, Lore (Religion)); the Cyclops Incense Burner is
  given either way.
- *Risk:* the same inputs as item 12, with several small flags combining into one scene; optional passive checks that
  differ per copy.
- *Covered:* partial: `repair`, `hostlists`, `scriptrolls`.
- *Suggest:* fold into `quest-order`: set each Sister's outcome in a different combination on the host and compare
  every flag before and after the scene.

### Medium

**20. Payments inside conversations [ch3 Kellid camp, Hilla]** — the camp's payment answers charge 100 to 500 gp
(the guide says the price was once 100 gp); Hilla's reward depends on a lie (Bluff 30) or blame (Diplomacy 28).
*Covered:* `rewardhost` and `dialog-reward` cover *gains* only; **gap:** a conversation that *takes* gold on both copies.
*Suggest:* `dialog-pay`: a spawned talker with a "pay 100 gp" answer; gold the same on both copies afterwards.

**21. Area edges and split parties [ch3 Varnhold east edge to the Stockade; ch4 passage splitting]**
Leaving by a map edge needs the party at the zone; the guides advise leaving part of the party behind and sending the
fastest ahead. *Covered:* partial: `travelsave`, `travelfollow`, `scripttravel`, `floors`, `map-hop`, `party-ask-out`.
*Suggest:* `edge-split`: P2's character 40 m behind the host when the host takes an area exit.

**22. Global puzzle state [ch4 Abandoned Keep hexagram, ch3 incense gate, ch3 password "kheb"]**
A seven-candle puzzle where each toggle flips other groups; the Valley gate opens by lighting three incense burners and
hanging them on hooks; a circular stone door opens only to the spoken word "kheb". *Covered:* object state is the host's
(`client-requests.md` row B). *Suggest:* `candle-puzzle`: two toggles in quick succession from both copies; compare all
seven states.

**23. Gated gear and special encounters [ch3 random Kellid encounter; ch4 loot]**
A random Kellid encounter needs Perception 21 and possibly a character who can Channel Positive Energy; Korgath's
Shackled Fury's Rage only for Lawful characters; Warpainted Skull needs Strength 15. *Covered:* partial: `wearer`,
`gearowner`, `itemanswers`, `encounterfollow`. *Suggest:* the same `gated-answer` pattern as item 18.

**24. Throne-room interruptions during kingdom work [ch3, ch4]**
"Unrelated throne room events can interrupt at any point"; the Old Prison choice (Clinic or Guard Headquarters) costs BP
and an advisor; claiming Silverstep takes two weeks and 375 BP; Expert Mountaineering about 20 days; Linxia's uprising
lowers stats until resolved. *Covered:* partial: `kingdomhold`, `hostwindows`, `ch2-kingdom-*`. *Suggest:*
`kingdom-interrupt`: the host is in the kingdom screen when a throne-room conversation starts for P2; and a region
claim across a day tick.

**25. Timed buffs [ch4 "Good Hope" 10 min, "Breaker of Wills" 1 min; ch3 Haste, Invisibility for escapes]**
Expiry must match across copies. *Covered:* partial: `buffends`, `buffstacks`, `clockjump`. *Suggest:* `timed-buff`:
a 60 s buff on a P2 character, `clock-jump` mid-way, expiry the same.

**26. Rations, rests and no-hunting dungeons [ch3 Vordakai's Tomb; ch4 Armag's Tomb]**
Six rations per rest for a full party, "3 to 4 rests may be needed", hunting disabled inside; the barbarian camp is a
suggested rest; Armag's Tomb "you can leave at any time" and rest. *Covered:* yes for camps (`camp-*`, `ch2-camp-rest`,
`rest-encounter`); gap: running out of rations while a P2 order waits. *Suggest:* `rations-out`: camp with too few
rations; both copies see the refusal.

**27. Turn-based mode in scripted fights [ch3 Kellid camp]**
The guide says turn-based mode makes the camp battle "much, much easier". *Covered:* `tb-join`, `turns`, `hostturns`,
`tbhost`, `spawn-turns`. *Suggest:* `tb-scripted`: turn-based mode in a fight that also has scripted reinforcements.

### Low

**28. Unique and large enemies [ch3 Spriggans that "grow large", Raven Swarms, Greater Cyclops, Bulette, Athach; ch4 Iron Golem, Bloody Bones Beasts, Ferocious Devourer, manticores that bear-shift]**
Size change, reach, swarm area spells, DR. *Covered:* mostly: `buffparams`, `buffstacks`, `roundsavehost`, `area*`,
`crowd-aoe`, `facing`, `motion`, `summon-owner`. *Suggest:* `size-change`: an Enlarge-like buff on an enemy mid-fight;
compare reach and position.

**29. Large XP and one-time loot [ch4 Zorek's lie about Gorum, Diplomacy over combat]**
A single lie yields over 11,000 XP; chests, bodies and "Token of the Dryad" pickups are one-time. *Covered:* `partyxp`,
`lootwin`, `loot-differs`, `loot-chest`. *Suggest:* none beyond a check that XP agrees after a chained conversation.

**30. Vendor and item oddities [ch3 chest contents differ by version; ch4 Hassuf; crown +6]**
*Covered:* `loot-differs`, `vendor*`, `itemenchant`, `dlcitems`. *Suggest:* a post-Coronation attribute check.

## Not a risk in these chapters
No mythic path, no army/crusade layer (the war and Rushlight systems come later), no DLC dependency beyond the optional
Varnhold's Lot import (`dlc-import`).

## Gaps found in the repo
1. **Alignment** is not in the state check (item 10). Cheapest, most valuable fix.
2. **Negative levels** are measured but not host-owned (item 13).
3. **No fixture past chapter 2.** Every "partial" needs a real chapter 3 and chapter 4 save to run
   (`docs/research/chapter-coverage.md` section 2).
4. **A conversation started by a day count** (32), **a book chain whose DCs depend on earlier stages** (31) and
   **script-driven party removal** in a fight (3, 5), **faction swap of a P2 character** (6) and a **conversation that
   takes gold** (20) have neither a switch nor a scenario.
5. **Held and timed switches** (2) and **duels with restricted targeting** (7) have no model at all.

## Suggested order to build
1. Alignment state line + `align-shift` (10), `energy-drain` (13): small, no fixture needed.
2. `story-guest-leaves` (3), `faction-swap` (6), `random-pick-name` (7), `dialog-pay` (20): early-save, fake-game
   friendly, each closes a gap.
3. `held-switch` (2), `book-chain` (8, 31), `zone-trigger` (16), `crowd-allies` (5): need a spawnable switch or a real
   event, so the bot needs a small shortcut each.
4. `ch3-kingdom-queue` (1), `day-triggered-talk` (32), `quest-order` (12, 33), `throne-queue` (9), `rejoin-in-dungeon` (11): need chapter 3 and 4
   fixtures from a real playthrough.
