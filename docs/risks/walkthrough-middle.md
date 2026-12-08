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
*Corrected by item 38 (2026-12-08).*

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

## Fourth pass (2026-12-07): pages from the research handoff

**Sources.** Read 2026-12-07 (web, through a summariser): Gamer Guides
[events, projects and regions](https://www.gamerguides.com/pathfinder-kingmaker/guide/kingdom-information/kingdom-development/events-projects-and-regions)
(stored copy "Updated 21 April 2022"; no numbers on it); Gamer Guides *Hour of Rage* early and late; Fextralife
[Walkthrough](https://pathfinderkingmaker.wiki.fextralife.com/Walkthrough) from character 100,000 to the end;
Fextralife *The Lost Relic* and *The Lost Brother*. Wiki pages (fandom, saved or browser copies, **no date shown on any**):
*Throne room events* (day-fixed story events), *Kingdom projects*, *Varnhold's Lot*, *Honor and Duty*, *On the Edge*.
Fextralife stub pages *Judgment of the Gods*, *Nok-Nok and Great Mother*, *Nok-Nok and the Trouble with Goblins*,
*Unbreakable Metal*, *Shallow Gulch*, *Precipice Trail*, *Collapsed Passage*: **older than 27 May 2021 (2.1.7b)**,
October 2018 to April 2020, and thin; I use them only for who must be in the party. **Failed:** ludo.guide events page
(T/S: an index, no mechanics); Fextralife *Varnhold* and *Hour of Rage* (S: empty fields); Gamer Guides *Chase my
Shadow* (N: the Jaethal page that came back is *Investigate My Death*, which is not a chapter 3 or 4 quest, so unused);
the Fextralife Candlemere and Twice-Born Warlord sections (not in the second chunk); the `/comments` pages, the
Candlemere and *Traitor and the Invader* pages, Steam threads (N). *Second Breath* is a Season of Bloom (chapter 2)
quest and is not placed here. Nothing here has run in the game.

**Repo checks.** [repo, read]
- *Alignment in the state check (handoff question 1).* **No.** `grep -rn -i alignment src` finds nothing in
  `src/Session.cs`, `src/Net/` or any state-summary code. The only hits are: `src/Botpick.cs:66-79` (the bot skips a
  conversation whose lines shift alignment; `Mut.On("botpick_alignment_plain")` is its mutant), `src/Game/GameBridge.Botpick.cs:26,41,148,155`
  (reads `AlignmentShift` on cues and answers for that picker), `src/Mercask.cs:24` and `src/Game/GameBridge.Mercask.cs:323`
  (a mercenary level-up sets `Alignment.TrueNeutral`), `src/Game/GameBridge.BotKingdom.cs:66` (a comment naming
  `AlignmentMaskType` in a kingdom-event signature), and `tests/BotpickTest.cs:52-53`. (`grep -i align` also matches
  `OrdinalIgnoreCase` in `Session.cs`; those are not alignment.) No `alignmentvector`, `.Alignment` or `GetAlignment`
  read anywhere. The story key (`CONTEXT.md:81`) lists chapter, hours, levels, party, roster, quests, flags, kingdom;
  alignment is not named, and the kingdom's own alignment (item 36) is not either. Whether the game keeps alignment
  inside something the key does hash is **unknown** [inferred: the game stores it as a vector on the main character, so
  it is probably not a quest flag].
- *Item 10 "rests on a grep only" (handoff question 2).* **Still holds.** I ran the grep again today and got the same
  set as above: the bot's conversation picker and the mercenary level-up note. Two small corrections to item 10's text:
  the hits also include a comment in `GameBridge.BotKingdom.cs:66` (nothing reads it), and the earlier "confirm in
  `src/Session.cs`" is now confirmed: zero alignment lines there. It rests on a grep still, not on a run; a state line
  that reports alignment would settle whether the copies drift.

### Addenda to existing items

- **Addendum to item 1 (countdown).** The exact days from the throne-room page [web, read, unverified; one page, no
  date]: Jamandi's message Day 510 (*Begins The Varnhold Vanishing*); the *Magical Energy* warnings Day 630, 660, 669,
  676, 683; **Call of Abaddon Day 690**, Community -250, then **game over** ("running out of time to do The Varnhold
  Vanishing quest"). Chapter 4: *Barbarian Threat* Day 880 (begins The Twice-Born Warlord), 910 (reveals Armag's
  Tomb), 919, 926, 933; **Barbarians Overrun the Barony Day 940**, Military -100, Stability -100, game over. Day 510 to
  690 is 180 days, about six months, not "about five months" as item 1 says (the item may count from the curse event).
  Ladders like these end in a game over on whichever copy's clock reaches them; `questclock` and `hostgameover` are
  built for that (scenario `quest-deadline`), but only on a started objective on the early save. The "AAC" day numbers
  (AAC3 = 515, AAC4 = 747, AAC5 = 1034) were computed by the reader from "N days until" lines, not printed [inferred].
  The kingdom events page [web, read, unverified] adds: events are cards that appear at random as time passes, some
  repeat ("festivals and bandit attacks aren't always one-time"), a main-quest threat "deteriorates faster" when
  ignored, and a leader's success is a skill check in a relevant field (a Regent is diplomatic, a General military,
  and the choice changes difficulty and reward). No odds are given.
- **Addendum to item 5 (Hour of Rage).** The late page [web, read, unverified] lists the fight as **13 sequential
  groups** (Gwart's barbarians west; Jamandi's captors southwest, "seriously under-powered"; a manticore pack that
  may ambush; wolves; a Cleric of Gorum with two archers; a mixed group against Restovic survivors; the Dallirun scene;
  four Hill Giants; and so on to the camp entrance), with no timers. It says Jamandi's army is lost "due to your
  tardiness" and cannot be saved (Restov still can): an outcome that depends on **elapsed time or route**, which each
  copy would measure on its own clock [inferred]. The early page says "if the deserters act as intended, the battle
  goes well" [web, read, unverified]. The early and late pages agree on route and checks but differ on the order of
  groups; Fextralife says only that Betrayer's Flight done first "changes this quest a little" [web, read, unverified;
  stub, 2018].
- **Addendum to item 6 (Chase my Shadow).** Timing from the throne-room page [web, read, unverified]: *Jaethal Has
  News* Day 725 (agree begins it, refuse fails it); warning Day 975. Still no page for the quest body.
- **Addendum to item 7 (raven).** *The Lost Relic* (Fextralife, April 2020 copy) agrees with the item: refuse the name
  and a random party member speaks up, and that character later fights one-on-one [web, read, verified]. It adds that
  the door past the raven in Vordakai's Tomb is a point of no return until the quest ends (item 11).
- **Addendum to item 8 (book events).** Fextralife [web, read, unverified]: Trial of Strength is Athletics 35, or
  Perception 35 "with pain", or Intelligence 18 then several Athletics 25 checks; Trial by Pain panels (cold,
  electrical, fire) take Mobility 25 to push, Trickery 35 to avoid damage or a Strength check to punch; Abandoned Keep
  Perception 25 (secret door), Knowledge (Arcana) 25 (the golem control word), Mobility 25 (scrolls). The Lost Relic
  adds a Vordakai book event on Trickery or Perception whose failure is a zombie fight, and a soul-bottle book event
  whose outcome depends on alignment (item 12).
- **Addendum to item 9 (Coronation).** The Coronation event "Everything Is Ready for the Coronation" (Loyalty +3,
  Relations +3, Culture +3) requires **both** Betrayer's Flight and The Twice-Born Warlord completed [web, read,
  unverified, throne-room page]. The two answers Natala and Jamandi are given (appease, contempt, or a check for a
  Neutral character) agree between the early and late Hour of Rage pages [web, read, verified]; the crown's +6 Int,
  Wis, Cha is in the Fextralife walkthrough [web, read, verified with item 9's own source].
- **Addendum to item 12 (irreversible choices).** Vordakai's remains and soul jars [web, read, unverified, Lost Relic
  and Kingdom projects]: an Evil character may spare Vordakai (he becomes an advisor), otherwise Maegar is freed; the
  soul-bottle event lets a Neutral Good character free the citizens (most XP, a kingdom bonus) and a Neutral Evil one
  sell the souls through a "whole 90 day project" that gives too little BP "to be worth it"; the project *Repopulate
  Varnhold* (300 BP, 90 days) exists **only if the jars were not broken**; *Sell the Soul Jar* gives +250 BP and +2500
  gold and says "we can sell the next one in 2 months". Several *Research into the Nature of Curses* projects are
  gated by these outcomes (Vordakai defeated; the Oculus of Abaddon shattered; Armag defeated; Tristian forgiven after
  Betrayer's Flight). A one-copy difference in a ch3 flag therefore shows up as a missing project 300 days later.
- **Addendum to item 15 (automatic checks).** Fextralife names a *Shrewish Gulch* escape (Lore (Nature), Mobility or
  Stealth 35) where "failing costs a companion's life" [web, read, unverified, summariser; **possibly a mix-up** with
  the *Shallow Gulch* page, which only says to bring high-Perception companions]. If real it is the highest-damage
  check in these chapters: one roll, on one copy, kills a unit.
- **Addendum to items 18 and 32 (party-gated quests).** Who must be in the party [web, read, unverified, 2018 to 2020
  stubs]: *The Lost Brother* needs "companions with high perception" in Shallow Gulch, cannot finish before Varnhold
  can be explored alone (chapter 4), and ends early if you accuse Edrist of being a spy (the event *Visitor Waits
  (Edrist Hanvaki 2)* fails it); *Unbreakable Metal* needs Harrim in the Lost Dwarven Fortress; *Nok-Nok and Great
  Mother* needs Nok-Nok at the Goblin Clearing and has a Lamashtu shrine choice; *Judgment of the Gods* needs Valerie
  at the Temple of Prisms and a Diplomacy check "to remove her scar" (no DC given). Day starts from the throne-room
  page: Octavia and Regongar Day 495 (Cruel Justice; 20 days before AAC3, which agrees with item 32 [web, read,
  verified]), Harrim Day 531, Nok-Nok Day 545, Linzi Day 720 (Judgment of the Gods).
- **Addendum to item 25 (timed buffs).** The Lost Relic says the Vordakai fight includes a cutscene that **counts as
  real time**, so short buffs expire during it, and Vordakai gains an extra spell [web, read, unverified]. That is a
  cutscene that runs the buff clock on both copies; `cutscene` and `buffends` exist but not together.

Fifth pass (2026-12-08, overnight web pass); nothing here has run in the game.
- **Item 5 (Hour of Rage):** see item 38 above; the "allied mass battle with waves" reading is not supported by the Gamer Guides page; it is five consecutive skirmishes with allies.
- **Collapsed Passage (Fextralife, a stored copy read 2026-12-06 per the fetch note):** the tomb has zombies and a Cyclops and a trap that "channels negative energy repeatedly"; the trap is turned off by four switches. The page says nothing about timers or whether switches are held. Other fields "??". Lure the zombies out or use negative-energy resistance. Still unresolved.
- **Nok-Nok and the Trouble with Goblins (Fextralife, stub):** at Oleg's Trading Post with Nok-Nok, drunken goblins and a Giant; if Nok-Nok handles the Giant he sends it to the capital, "which creates a new problem for your barony"; otherwise kill it. This is a chosen branch that adds a kingdom problem; rewards and trigger are "??". [web, unverified]
- **Patch 1.3 (steamdb.info/patchnotes/3697177, read 2026-12-08):** "Skill checks in the Candlemere dialogue could be repeated for XP" (fixed): remembered check results (item 15 shape). A Maegar Varn copy stayed in Vordakai's Tomb after becoming a capital advisor (fixed): duplicated NPC on advisor appointment. "Maegar Varn and his warriors could flee to random map locations before the final Varnhold dialogue" (fixed): a random-location behaviour in this area. [web]
- **Patch 2.1.2 (gogdb, read 2026-12-08):** fixed "impossible to exit the Abandoned Keep" after Betrayer's Flight; fixed Tristian stuck at Candlemere Tower during Betrayer's Flight; fixed Nok-Nok and the Great Mother not completable if the Goblin Clearing was entered without Nok-Nok. (Partly in earlier passes; the Abandoned Keep exit and Tristian items are new here.) Patch 2.1.5: *A Bard's Calling* at Rushlight Fields could be impossible to complete "when certain conditions weren't met" (fixed).
- **Hotfix 1.2.6 (gogdb):** Jaethal's "Chase My Shadow" finale: siding with Enneo led to an unkillable Jaethal fight (fixed). Already noted in `walkthrough-early.md`; confirmed by gogdb.

### Added in the fourth pass

**34. Hour of Rage ending: an exclusive alliance choice that seeds a project chain [ch4]**
- *What / where:* the end of Hour of Rage picks who the barony allies with (declare independence, Brevoy, Natala
  Surtova, Jamandi Aldori or neutral). Each option unlocks different kingdom projects and excludes the others: Border
  Guards, Enhanced Border Control (Relations +10), Lighter Border Control (Relations +5), Aldori Fighting School,
  Trading with Restov, Lighter Customs Control, Enhanced Trade with New Stetven (650 BP), Strategic Partnership with
  Brevoy (300 BP), Independence (300 BP, Loyalty +10, Espionage +5), a Garrison option that needs an Evil answer
  [web, read, unverified; the Kingdom projects page; the notes call the set "mutually conditional"]. The choice sits
  in a conversation with a skill check for a Neutral character (item 9) and the projects run for days.
- *Risk:* one answer, many later kingdom states. If the copies read the answer differently (an alignment gate, item
  10), the projects on offer differ and a repair can take a whole save to fix.
- *Covered:* partial. `kingdom`, `kingdomhold`, `dialog-crossed`, `dlgdecide`. Gap: a project list that depends on an
  earlier dialogue answer.
- *Suggest:* `alliance-projects`: on a chapter 4 fixture, take each answer on the host and compare the list of
  available projects on both copies; add a wrong click from P2.

**35. An event keyed to leaving a dungeon, and the DLC flags it sets [ch3 end to ch4]**
- *What / where:* *Troubles in the Barony* fires when the party **exits Vordakai's Tomb** after The Varnhold
  Vanishing: it begins Betrayer's Flight and Hour of Rage, fails Pariah if not done (else begins Blood Calling), and
  starts clocks: Maegar Varn's audience 1 day later (only if the *Varnhold's Lot* DLC flag is on), the Darkness
  Retreats and Tenebrous Depths floors IX to XII +3 days, an Unexpected Visitor +7 days (only if *The Wildcards* flag is
  on; decline fails A Matter of Principle) [web, read, unverified, throne-room page]. The Varnhold's Lot DLC imports
  its save "during The Varnhold Vanishing chapter" and asks to import back afterwards ("some of the choices and gear
  will have effects on your main game"); the best time is before the chapter [web, read, unverified, Varnhold's Lot
  page]. *Linzi Waits in the Castle* follows Hour of Rage.
- *Risk:* the trigger is an area exit, so which copy "exited" first matters; the DLC flags decide whether events
  exist at all, so a guest without the DLC may get a different queue [inferred]; a failed or started quest
  differs by an earlier optional quest.
- *Covered:* partial. `dlcimporthost`, `dlcitems`, `dlc-import`, `interchapter`, `scripttravel`, `questclock`.
  Gap: an event that fires on leaving a no-return area; DLC-flag events with a guest who lacks the DLC.
- *Suggest:* `exit-event`: leave a tomb-like area with P2 lagging by 30 m; compare the quest log, event list and DLC
  flags; repeat with the guest's DLC off.

**36. Alignment-keyed faction quests from Renown Across Golarion [ch3 Day 490, ch4 Day 800]**
- *What / where:* *Renown Across Golarion* (Day 490, again Day 800 and Day 1250) "changes your kingdom's alignment to
  match your own" and begins the faction quest closest to your alignment vector [web, read, unverified, throne-room
  page]. *Honor and Duty* starts only if Lawful Good criteria are met; an evil regent or a neutral or evil general
  evicts the crusaders [web, read, unverified, Honor and Duty page]. *On the Edge* starts for Chaotic Neutral;
  Neutral Good and Lawful Neutral choices start it, Chaotic Evil skips it; at the camp a Chaotic Neutral Diplomacy
  DC 24 check gives +120 XP and "will progress the quest regardless" of the result; a deal with Invri gives a
  problem event after 21 days (not on the kingdom screen). Honor and Duty has a "peasant" encounter in North
  Narlmarches that cannot be avoided, and an upgraded region removes it [web, read, unverified, each one page, 2.1.7b
  bug notes].
- *Risk:* the quest started depends on the main character's alignment, which the state check does not compare
  (repo check above). The Regent or General roll (Disaster, Failure, Success, Triumph) picks quest state, and the
  pages' own bug tables say the quest then updates wrongly for some outcomes on the stock game, so a copy that
  rolled differently diverges permanently [web, read, unverified; 2.1.7b, "fixed by a bugfix mod"].
- *Covered:* gap for alignment; partial for the roll (`kingdom`, `ch2-kingdom-events`).
- *Suggest:* `faction-quest`: set a Chaotic Neutral main character on the host only, pass Day 490, compare the quest
  begun and the kingdom alignment; add the alignment line first (item 10).

**37. Companions removed, returned or killed by a refused event [ch3 Day 545, 590; ch4 Day 950]**
- *What / where:* *Nok-Nok Has Something in Mind* (Day 545): "send him to prison or execute him without meeting him"
  **temporarily unrecruits** Nok-Nok and "You'll Never Guess Who Is Back" re-recruits him 8 days later; *Nok-Nok Is
  Confused* (Day 950): refuse and "Nok-Nok dies". *Elina Begs for an Audience* (Day 590): refuse and *Ekun Has
  Returned* 14 days later fails Bury the Past. *Nok-Nok and the Trouble with Goblins* choice: let Nok-Nok handle the
  giant and the giant is sent to the capital as a new problem [web, read, unverified, throne-room page; Fextralife
  stub, 2018].
- *Risk:* a recruit and unrecruit by a day tick, with P2's unit possibly assigned or in the party at that moment; a
  companion death by an unanswered card; a party list that differs for 8 days.
- *Covered:* partial. `repairroster`, `party-change`, `party-wipe`, `quest-deadline`. Gap: an unrecruit and a re-recruit
  by day count.
- *Suggest:* `unrecruit-return`: unrecruit a P2-owned companion by script, pass 8 days, re-recruit; roster, owner table
  and orders agree at each step.

Fifth pass (2026-12-08, overnight web pass); nothing here has run in the game.

**38. Hour of Rage is five fights, not a timed wave battle (corrects item 5) [web]**
- *What / where:* Gamer Guides *Hour of Rage (early)*, read 2026-12-08 (a stored copy). Jamandi takes command and sends the player to the barbarian camp. Fights in order:
  manticore pack in the southeast (poisonous; may ambush), barbarian skirmish with Brevoy soldiers, Barbarian Hill Giants, a larger combined battle with giants, clerics of Gorum and
  Brevoy casters (reinforcements from the northeast; the guide says to wait for lines to form so the soldiers absorb damage), then Byrk's Hill Giants and the camp. The player commands
  the party; Jamandi's forces fight alongside. No timer, wave count or soft-lock is described. Perception DCs of 24, 25, 26, 29 and 33 reveal hidden loot and ambushes.
  Ending: Armag has fled but lives, the barbarian army is routed, Jamandi and Natala Surtova meet the player, and one of them suggests kingship by earlier choices; then *The Twice-Born Warlord* and *Coronation* start.
- *Risk:* The ally AI fights run on the host (see item 5), and "wait for the lines to form, then intervene" makes the timing of the player's entry decide how many allies survive. The two copies see the same
  fight only if ally positions and HP are synced; the surviving-ally count feeds nothing the guide names, so the risk is the fight's own state, not a story flag. The camp-ending suggestion (king or queen) depends on earlier
  choices and is the same shape as item 10's earlier-choice branches.
- *Covered:* **Partial.** `build-ch4-rage-end` and `boss-phase` exist; no scenario found by grep that starts the larger combined battle and checks allied survivor counts on both copies.
- *Suggested scenario:* `rage-allies-sync`: from `build-ch4`, start the combined battle, let the host enter after the lines form; at the end assert the allied soldier count, the remaining HP of Jamandi's group and the offered king/queen line are equal on both copies.

**39. Judgment of the Gods needs Valerie; diplomacy can remove her scar; the follow-up fight size depends on performance [web, thin]**
- *What / where:* Fextralife *Judgment of the Gods*, a stored copy read 2026-12-08, mostly "??" fields. Steps: go to the Temple of Prisms with Valerie, face the trial with her, optionally use diplomacy to help Valerie (success "removes her scar"),
  and "depending on your performance in the trial" face some or all of Shelyn's followers, then return to the capital and talk to Valerie. No DC, timer or trigger is given.
- *Risk:* "Performance" is a skill-check count made by whichever character speaks; who speaks, and Valerie's presence, can differ between copies. The number of followers fought and the scar flag are state both copies need to agree on.
- *Covered:* **Gap** (by grep: no scenario for the Shelyn trial). `dialog-check-chain` covers the shape of several checks in a row.
- *Suggested scenario:* `valerie-trial-checks`: host with Valerie in party, player 2 controls a character with a different Diplomacy; run the trial; assert the number of followers spawned and the scar flag match on both copies.
- Confidence: [web, unverified], one thin source.

**40. Amiri's *Pariah*: a timer from An Ancient Curse Part 3 and a combat gate on the cutscene [web, steamdb]**
- *What / where:* Gamer Guides *Pariah*, read 2026-12-08: starts when "about 135 days" are left on *An Ancient Curse, Part 3* (Amiri asks to meet in the tavern); the quest "expires a few months after The Varnhold Vanishing begins",
  margin "uncomfortably close", no exact date. Amiri must be in the party. Skeletons, then the ghost Fionn (incorporeal giant, high AC, cold-immune), loot, then Nilak and Chief Akaia. Patch 2.0.2 (steamdb.info/patchnotes/3904764, read 2026-12-08):
  "the cutscene where Amiri kills the Defaced Sister at Flintrock Grassland failed to start if Amiri was in combat"; fixed. Patch 1.3 (steamdb.info/patchnotes/3697177): companions who were not in the party were speaking in dialogues
  (Tristian, Valerie); fixed. Patch 2.0.8: after an `Investigate My Death` save and reload at Capital Square, Jaethal disappeared until the area was re-entered (this is already in item 12's neighbourhood; see the earlier entry).
- *Risk:* A day-count trigger ("135 days left") and a companion-in-combat gate are both "what each copy sees at that moment" conditions. The deadline here is day arithmetic on the shared clock; the combat gate is per-copy combat state.
- *Covered:* **Partial.** `jaethal-quest-needs-party` and the deadline scenarios (`deadline-rest`) cover the shape; not this combination.
- *Suggested scenario:* `amiri-pariah-gate`: advance the clock on the host to the trigger day with Amiri in combat on one copy only (fake); assert the talk is offered on neither or both, and that the cutscene starts on both once combat ends.

### Not an item

The Fextralife pages *Precipice Trail* (Mature Athach, Belt of Physical Might +4) and *Collapsed Passage* (a trap that
"channels negative energy repeatedly", four switches to disable it; no positions, order or timer given) add nothing
beyond items 2 and 13; the switches are the only new fact (held or timed is not stated) [web, read, unverified,
2018 stubs]. Loot lists (Armag's Ovinrbaane, Belt of Physical Might +4, Ring of Protection +4 and others) are item 30.

### Still unread after this pass

Fifth pass (2026-12-08, overnight web pass); nothing here has run in the game.
- Collapsed Passage switch mechanics (page is a stub); *Nok-Nok and the Trouble with Goblins* trigger.
- Fextralife Candlemere and Twice-Born Warlord sections of the Walkthrough (not re-fetched in this pass); `/comments` pages.
- Kingdom event card pages: the Gamer Guides `events-projects-and-regions` page was read and is general only (events are partly random, main-quest events have time limits "measured in weeks, if not months", unresolved threats cause growing stat damage and "ignoring the problem entirely will cause the situation to deteriorate faster", some projects need the leader and the protagonist and "automatically skip the time"). No numbers. ludo.guide mirror not fetched separately.
- Steam discussions: S (content-preference wall; thread 6765053077089123621 tried again).

