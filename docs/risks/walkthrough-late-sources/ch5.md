# Chapter 5 co-op sync risks: "War of the River Kings" (Pitax / Irovetti)

## Chapter naming (verified from sources)
- Gamerguides TOC: Ch.4 The Twice-Born Warlord, **Ch.5 War of the River Kings**, Ch.6 Sound of a Thousand Screams, Ch.7 The Cursed King. Source: https://gamerguides.com/pathfinder-kingmaker/walkthrough
- The brief's "Tuskdale / Lake Silverstep / Nyrissa-era" does NOT match Chapter 5. Chapter 5 is the Pitax war (Rushlight Tournament, River's Justice, Irovetti's assault, Path of the Dreams, Whiterose Abbey, Pitax, Royal Palace). Tuskdale is not covered by the pages I read, and I did not verify where it falls. Lake Silverstep Village is only referenced as an earlier-choice flag (Ivar). Nyrissa's dream-realm is in Ch.5. Her final showdown is Ch.6.
- Fextralife's walkthrough labels "The Twice-Born Warlord" as "ACT V", so numbering differs by site. I use Gamerguides numbering.
- Source quality: 5 Gamerguides pages (one site, stored copies) plus 1 Fextralife page (which covered Ch.4 text, not Ch.5). Steam threads returned only the page shell. I did not get 4 truly independent walkthroughs for Ch.5. Everything below is walkthrough text and nothing was observed in a running game. Severity and confidence are my guesses.

Abbreviations: GG = Gamerguides base https://www.gamerguides.com/pathfinder-kingmaker/guide/walkthrough/chapter-5-war-of-the-river-kings/ ; "IBE" = Owlcat "Illustrated Book Episode" (text/skill-check event with no map).

## Items

### 1. Rushlight Tournament: arrival and travel chain
- Trigger: Irovetti's invitation. Route Ford Across the Skunk River, Ruined Watchtower, Verdant Chambers, East Sellen River, Rushlight Lake. Ends with a return to the world map.
- What happens: multi-leg world-map travel, then a scripted lake area with about 15 NPC stops. Some stops are party-dependent (Valerie, Octavia, Tristian).
- Risk: world-map travel is host-only in this architecture. Companion-triggered branches depend on who is in the party and on alignment (Octavia: LG prevents the theft, LN reprimands, CN has you distract). The joined copy must receive the resulting dialogue state and flags.
- Severity: med. Confidence: med.
- Source: GG the-rushlight-tournament

### 2. Fisher's Triathlon and Boasting Contest (IBE skill-check chains)
- Trigger: talk to the tournament NPCs (Nunzio for the boast).
- What happens: 3-stage and 2-3-stage skill chains. A failed check raises later DCs by +5 and can disqualify or evict you. Cheat vs honest branches. Outcomes are tracked as won/lost.
- Risk: rolls and "best party member" selection are outcomes the joined copy skips. DC-escalation state and the stage position must be mirrored exactly. The "events won" count drives the finale, so a desync here propagates.
- Severity: high. Confidence: med.
- Source: GG the-rushlight-tournament

### 3. Drunken Brawl (teleported arena melee)
- Trigger: the third tournament event.
- What happens: the party is teleported into an arena fight with no skill check. The Pitax Brawler is the main threat.
- Risk: forced teleport and positioning, a one-off combat zone, and a result counted toward the finale. The party is moved by script.
- Severity: med. Confidence: med.
- Source: GG the-rushlight-tournament

### 4. Tournament finale (branching speeches)
- Trigger: after the three events.
- What happens: Irovetti's speech. Bluff/Intimidate/Diplomacy 27, and a Tartuccio's Present fallback if all fail. Lose 2 or more means Pitax wins (Diplomacy 35 to insult). Win 2 means he claims the prize (Diplomacy 25 stops him). Win all 3 gives the closing remarks (22/27 DCs) and a Lesser Ring of Ultimate Protection.
- Risk: a long chain of dialogue checks with a reward item. The inventory grant must reach both copies once. The Tartuccio's Present branch depends on an item or flag from Ch.1-2.
- Severity: high. Confidence: med.
- Source: GG the-rushlight-tournament

### 5. Drunk Bully / eviction branch
- Trigger: lake NPC, DC 25 Intimidate/Bluff or 20 Stealth. Or pay 500 GP, or Tristian defuses it.
- What happens: failing the check evicts you from the area. Picking a fight also gets you evicted.
- Risk: a forced, scripted area exit and a gold transaction. Eviction mid-tournament changes quest state.
- Severity: med. Confidence: med.
- Source: GG the-rushlight-tournament

### 6. Lockpicking contest (paid, trap chest)
- Trigger: lockpicking barker, 500 GP per attempt. Chests need Trickery 24/36/46 plus a trap (Perception 40, Trickery 40) for Trapspringer's Gloves.
- What happens: gold is spent and loot is rolled or awarded on checks.
- Risk: gold and loot must be single-authority. Joined-copy skill rolls are skipped, so loot or gold could double up or desync.
- Severity: med. Confidence: med.
- Source: GG the-rushlight-tournament

### 7. Mephit arena (Octavia scroll option)
- Trigger: Mephit fight at the tournament. Octavia can offer to disrupt it with a scroll.
- What happens: a party-member-specific scripted action in an arena fight.
- Risk: a companion-only dialogue option and a consumed item.
- Severity: low. Confidence: med.
- Source: GG the-rushlight-tournament

### 8. The River's Justice: ambush the river pirates (IBE then combat)
- Trigger: accept Eimar's proposal at Rushlight. Pitax River Bend is marked on the map.
- What happens: approach checks (Athletics/Mobility/Lore Nature 32), then Trickery or Stealth 32 for a good start position. Sentries die or not. A fire-setting option is available. A failed or rushed approach starts you at the eastern end. Fight: 8 Pirate Brawlers, 2 Alchemists, 2 Bards, 1 Cleric. The battle halts when enough foes are slain.
- Risk: the IBE result sets the start position and enemy count (variable spawn). A "battle ends when enough are slain" condition is a scripted halt. The count must match on both copies or the end condition never fires for one side.
- Severity: high. Confidence: med.
- Source: https://www.gamerguides.com/pathfinder-kingmaker/guide/walkthrough/chapter-5-war-of-the-river-kings/the-river-s-justice

### 9. Renshala Vascari confrontation (post-fight)
- Trigger: after the pirate fight.
- What happens: a Knowledge (World) check identifies her. Diplomacy/Bluff checks at DC 25/32/38. Implicating Walsh helps. Success gives a Note From Celvoway. Failure means a fight with Renshala, 2 Brawlers, a Necromancer and a Cleric. She drops the Riversong Amulet.
- Risk: dialogue-check outcomes branch into a fight. The "implicate Walsh" flag comes from earlier knowledge. Loot differs by branch. Renshala's survival also decides who appears later (see item 18).
- Severity: med. Confidence: med.
- Source: GG the-river-s-justice

### 10. "Awaiting Irovetti's Next Move": Pitax locked and timed wait
- Trigger: after the River's Justice. Pitax closes and Walsh rebuffs entry, returning you to the throne room.
- What happens: passive quests advance with time (A Bard's Calling, An Ancient Curse Part Five, then Part Six later). Runaway Throne and The Path of the Dreams begin as time passes. Irovetti launches propaganda, beasts and bandits "after enough time".
- Risk: this is kingdom-day driven. Timers and quest starts are tied to the kingdom calendar, which the joined copy skips. The quest-start event and the war unlock must come from the host's story keys. Any local kingdom-day tick on the joined copy that fires the same events would double-fire them.
- Severity: high. Confidence: med (the exact trigger is vague in the source).
- Source: GG the-river-s-justice

### 11. Irovetti's recurring "Pitaxian Influence" kingdom events
- Trigger: while the war is pending, especially if you delay Whiterose Abbey.
- What happens: repeating events lower kingdom stats over time.
- Risk: kingdom events with stat penalties and an ongoing timer. The joined copy skips kingdom days and relies on host correction. Penalties should apply once and arrive as a snapshot.
- Severity: high. Confidence: med.
- Source: https://gamerguides.com/pathfinder-kingmaker/guide/walkthrough/chapter-5-war-of-the-river-kings/the-path-of-the-dreams

### 12. Path of the Dreams: forced two-person party
- Trigger: the Storyteller signals readiness. Talk to them and pick "I am ready" (needs the related kingdom project completed first).
- What happens: ONLY the protagonist and Linzi enter the dream realm. The rest of the party is removed. The guide says to hard save first.
- Risk: the biggest chapter risk. Forced party reduction means the second human player's character may not be in the scene, so there is a control and ownership problem. Does the joined player control Linzi, or nothing? Companion removal and restoration must also be reconciled on exit.
- Severity: high. Confidence: high (clearly stated).
- Source: GG the-path-of-the-dreams

### 13. Dream realm: Defaced Sisters fight and Evindra
- Trigger: northeast to the ghost nymphs and Evindra. The fight is forced whatever you say.
- What happens: 3 Defaced Sisters (Stunning Glance, Fortitude save). Afterward you are healed and returned near the entry point.
- Risk: a forced fight, a scripted teleport and heal-reset, and an illusion-realm area. Illusory enemies and Linzi's spells (Phantasmal Web) are summons-like entities.
- Severity: high. Confidence: med.
- Source: GG the-path-of-the-dreams

### 14. Dream: Nyrissa vs Lesser Jabberwock and the Will-o-Wisps/Lantern King scene
- Trigger: continue northeast. The Jabberwock fight is optional. The wisp scene is forced, and your judgment choice triggers a wisp fight (electricity-weak).
- What happens: a scripted cutscene, then an optional or choice-gated fight.
- Risk: a cutscene on one copy only. A dialogue choice triggers combat, so the choice owner (host or joined) must be defined.
- Severity: med. Confidence: med.
- Source: GG the-path-of-the-dreams

### 15. Dream: "Briar" dialogue and the Illustrated Book Episode (form choice)
- Trigger: nymphs searching for "Briar". Choices lead to 2 Defaced Sisters, to info only, or (good alignment) to the Book Episode.
- What happens: pick a form. Dragon (Constitution 20, optional Athletics 35), fossegrim (Charisma 20) or tree (Lore Nature 30). Linzi's form is cosmetic, but the "shiny casket" memory matters later. Then persuasion questions to influence Nyrissa, and attacking ends the dream.
- Risk: the character whose stats are checked, hidden-flag memory (the casket), and a path that can end the dream abruptly. Alignment gates (Good) affect which branch is available.
- Severity: high. Confidence: med.
- Source: GG the-path-of-the-dreams

### 16. Dream finale: Nyrissa's minions (ghost chamber)
- Trigger: forced.
- What happens: ghosts of the Stag Lord, a double of your protagonist, Tristian, Armag and Irovetti. Irovetti self-buffs (Overwhelming Presence, Displacement, Haste, Good Hope). Nyrissa starts the fight and the enemies have low HP. Fleeing down the southwest hallway shakes off some of them.
- Risk: a "protagonist double" clone and ghost duplicates of NPCs. The clone's equipment and identity could collide with the sync's actor mapping (two copies of one unit id are possible). A scripted fight start by Nyrissa.
- Severity: high. Confidence: med.
- Source: GG the-path-of-the-dreams

### 17. Dream exit and reality return
- Trigger: leave through the southwest portal.
- What happens: Nyrissa reappears, guesses your plan, and sends you to Irovetti's evidence at Whiterose Abbey. The full party is restored to the real world.
- Risk: a scripted exit and area change that restores the party. The joined copy's party list must be rebuilt.
- Severity: med. Confidence: med.
- Source: GG the-path-of-the-dreams

### 18. War locations: Menagerie, River Blades' Camp, Littletown (unlocked after "enough time")
- Trigger: Irovetti's assault. Rushlight Fields hub gives access to the three locations. The Rushlight Tournament quest ends when this starts.
- What happens: three combat maps in any order. The Path of the Dreams unlocks when the last threat is dealt with, per the River Blades' page. The unlock order is not fully clear from the pages.
- Risk: a hub with order-dependent unlock and quest state. A quest ends on a world event, and the joined copy must not advance it itself.
- Severity: med. Confidence: med-low.
- Source: GG river-blades-camp, the-river-s-justice

### 19. Menagerie: Nyrd's gate scene, wyverns and trolls
- Trigger: approach Nyrd's gate. The southern gate needs Trickery (about +20). Hidden passage Perception 38. Token of the Dryad Perception 10.
- What happens: a cutscene shows Nyrd teleporting monsters toward your lands. If you spared Karga and Argadd in Ch.2, they appear in the side chamber. The Smith Overseer buffs with Greater Invisibility, Displacement and Mirror Image. Nyrd opens with Mind Fog, Dominate Person and Hideous Laughter. Troll Guards have about 300 HP each. Wyverns can wander toward the exit.
- Risk: earlier-chapter choice flags (spared trolls). Dominate Person and Mind Fog on party members mean mind-control and AI of a party unit, which could be the joined copy's player character. Failure of the lock check sends you through the other entrance, so the route differs.
- Severity: high. Confidence: med.
- Source: GG war-of-the-river-kings-the-menagerie

### 20. River Blades' Camp: Ilora Nuski fate and the Urtenea ambush
- Trigger: after Ilora's bandits fall. Urtenea hails you.
- What happens: a dialogue choice: spare Ilora (Neutral Good) or kill her (Lawful Good or Chaotic Evil). If Perception 36 fails, hidden companions ambush you when you attack or spare Urtenea. The eastern camp's Bandit Cleric summons critters. Traps in the camp.
- Risk: an ambush driven by a check result and alignment-gated dialogue. Summoned critters need the same ids on both copies. Ilora is also a faction in the Pitax faction scene (item 25), so her fate carries over.
- Severity: med. Confidence: med.
- Source: GG river-blades-camp

### 21. Littletown: Trebricent battle (bard defections)
- Trigger: return to the tavern and enter the building.
- What happens: dozens of Bards. Neutral protagonists, or a Chaotic Good one passing Diplomacy 10, can peel Bards off to the player's side or neutral. Northeastern Bards turn on Trebricent. If Ivar was spared at Lake Silverstep Village, he is in the tavern and helps. Trebricent casts Mind Fog, Song of Discord, Resonating Word (Fortitude 23) and repeated Confusion. Hidden Skymetal Cogwheel (Perception 30), Token of the Dryad (30), Righteous Punishment (35).
- Risk: mass faction flip mid-fight (units change side), many enemies and fleeing behavior, and Confusion/Song of Discord forcing random AI actions on party units. A cross-chapter flag (Ivar). Hostile-to-neutral transitions are an AI event the joined copy must follow.
- Severity: high. Confidence: med.
- Source: GG war-of-the-river-kings-littletown

### 22. Whiterose Abbey: Dripping Clock and Lake Depth scenes
- Trigger: interact with the hourglass (Strength 18). Dive in the lake (Knowledge World 30, Athletics 30 for the dive).
- What happens: frees the nereid Evindra, who speaks in Nyrissa's voice. You choose whether she stays in your capital (a persistent NPC placed in the kingdom). Diving reveals Irovetti's secret and gives the Fox Signet Ring, and a deeper dive gives Dark Wind.
- Risk: item grants from checks, and an NPC placed in the capital. A pickup could be granted twice, or a deferred "stays in capital" flag could only update on the host.
- Severity: med. Confidence: med.
- Source: GG war-of-the-river-kings-whiterose-abbey

### 23. Whiterose Abbey: The Gardener (phased fight) and hallway traps
- Trigger: cavern threshold.
- What happens: phases are Breath Weapon, then repeated Empowered Lightning Bolt (hits multiple party members), Dragon's Breath (Blue), Magic Missile for several rounds, then Beast Shape III into a bear. He can break free of debuffs. Minions near the southeast trap. Several traps (Trickery or Perception to disarm), crate Trickery 28.
- Risk: scripted AI phase sequence tied to spell-slot counts ("once bolts run out"). A shapechange mid-fight (the unit's model and stats change). The AI runs on the host only, so the joined copy must follow the transformation. Trap triggers by position.
- Severity: high. Confidence: med.
- Source: GG war-of-the-river-kings-whiterose-abbey

### 24. Whiterose Abbey exit: Pitax Envoy
- Trigger: return to the throne room.
- What happens: an envoy invites you to surrender to Irovetti. A Bard's Calling updates. The book's completion advances only when you progress the main story.
- Risk: a cutscene or dialogue in the capital that starts when the party arrives, which one copy might fire alone.
- Severity: low-med. Confidence: med.
- Source: GG whiterose-abbey

### 25. Pitax city entry: Eimar's confrontation and the faction scene
- Trigger: entering Pitax. Renshala (if alive, else Jhofre Vascari) appears, then Walsh Celvoway and Talwyn Halmarion arrive and accuse you. Approaching the barricades traps you into the Irovetti confrontation. Options: surrender, declare a fight, or (Chaotic) implicate Stefano Moskoni.
- What happens: dialogue choices decide whether Talwyn defies orders and whether a fight breaks out. The faction scene follows. Each faction declares for a king depending on whether you won them over: river bandits (Ilora and 2 Pirate Brawlers), thieves' guild, Calistria's church, city guard, trade families, the Academy (Atalia and 2 Bards). Stefano and 3 Temple Guards oppose you unless you sowed dissent. Renshala and Talwyn can fight on your side. Walsh's goons are weak.
- Risk: the fight composition is built from dozens of earlier flags (faction wins, NPC deaths, spared NPCs). This is a "reconstructed from story keys" case, and a missing key on the joined copy yields different enemies or allies. A trap-style forced transition at the barricades. Overthrowing Captain Martyn fails The Impatient Pirates of Pitax.
- Severity: high. Confidence: med.
- Source: GG war-of-the-river-kings-pitax

### 26. Pitax area transitions (compass rose, Academy of Arts, docks, palace gates)
- What happens: several sub-areas. You can leave at any time to rest on the world map. Diplomacy/Intimidate at DC 35-45 for key information, hidden items by Perception.
- Risk: a rest on the world map during an active siege. Rest interruptions and a state reset of the area (NPC positions) are possible.
- Severity: low-med. Confidence: low (the pages are brief).
- Source: GG war-of-the-river-kings-pitax

### 27. Royal Palace: alarm-triggered summons and reinforcements
- Trigger: triggering the alarm after the unhidden door, provoking the second Golden Golem pair, or the Zottenropple room alarm. Fighting in the troll pit wakes the gargoyle Gedovius.
- What happens: after a delay, 2 Troll Guard Berserkers, 2 Pitax Wardens and a Pitax Herald are summoned. The pit adds 4 Ferocious Smilodons with Gedovius. The northeastern door to Irovetti stays locked until the alarm triggers. Avinash relocates to the hallway on alarm.
- Risk: delayed scripted spawns plus state-gated doors. A delay timer on spawns running on only one copy duplicates or loses units. The door unlock is a trigger flag.
- Severity: high. Confidence: med.
- Source: GG war-of-the-river-kings-pitax-royal-palace

### 28. Royal Palace: mini-bosses (Avinash, Gaetane, Alasen, Zottenropple brothers)
- What happens: Avinash buffs (Displacement, Vampiric Shadow Shield, Mirror Image) then Hellfire Ray twice, then melee. Gaetane buffs while goons fight. A Chaotic Good dialogue makes 5 Wardens and a Herald abandon him. Alasen opens with Dazzling Display. The Zottenropples cast 2 spells per round (Weird, Prismatic Spray, Shout Greater) and two Golden Golems join. Golem death releases toxic fumes.
- Risk: dialogue that removes enemies mid-fight, AI buff-then-attack scripts, illusions (Mirror Image, Displacement) that spawn extra images, and Weird and Prismatic Spray, which have effects like death, paralysis and petrification on party members.
- Severity: med-high. Confidence: med.
- Source: GG royal-palace

### 29. Royal Palace puzzles (statue illusion, three chests, candlesticks, Golden Golem riddle)
- What happens: Irovetti's statue is an illusion (Knowledge Arcane check). Place the Cup of the Victor (south chest), Vulgar Statuette (central) and Silver-Stringed Lute (north), then manipulate three candlesticks in order. The third opens the treasure chamber secret door. The golem asks questions (name Mandalarucio, surname Bellander, origin Hajoth Hakados). A candle sconce in Avinash's room opens a northeastern door. The northwestern puzzle needs items from the southeast first.
- Risk: item-placement and ordered-interaction puzzles. Both copies would need to apply the same placements, in the same order, from one authority. Hidden dialogue answers, with the right answer chosen in a typed-text or choice UI on one copy only.
- Severity: high. Confidence: med-high.
- Source: GG royal-palace

### 30. Irovetti's boss fight (multi-phase, two-stage with Engelidis)
- Trigger: approach him alone to talk. A fight is inevitable.
- What happens: he is backed by 2 Pitax Wardens and 2 Troll Guard Veterans. His opener is Overwhelming Presence, Displacement, Dominate Person, then two Storm of Razors, repeated twice before Good Hope and melee. On first defeat, the naga Engelidis appears and heals him, and he restarts with the same tactics. She buffs (Seamantle), Heals, and casts Baleful Polymorph. On second defeat the fight ends and he talks. The moral choice after does not change the result.
- Risk: scripted "defeat then restart" with a reinforcement entering mid-fight, Dominate Person on party members, Baleful Polymorph (changes a party member's unit type and model), and a fight-end condition tied to two health depletions. The sync must treat the first "defeat" as non-final and the host's health reset as a correction, not a death.
- Severity: high. Confidence: med-high.
- Source: GG royal-palace

### 31. Ending dialogue and post-chapter state (not verified)
- What happens: the Irovetti moral choice (kill or let rule, per a Paizo thread title "Beating Irovetti and Letting Him Continue His Rule"). Kingdom effects of the war result were not stated on any page I could read. The Palace page was truncated before the loot list and ending.
- Risk: big story-key and kingdom changes at chapter end.
- Severity: high. Confidence: low. NOT VERIFIED.

## Not verified or gaps
- No page I read gave a hard real-time timer. "Timers" are kingdom-calendar delays only (item 10, 11).
- Tuskdale and Lake Silverstep content is not in this chapter, as far as I could tell. Lake Silverstep appears only as the Ivar flag (item 21). If the owner wants Tuskdale, check Ch.4 ("Twice-Born Warlord", which Fextralife labels Act V). Ch.4 has the Temple of the Elk/Abandoned Keep candle puzzle, Amiri's duel with Armag, a solo-control switch, and Lander Lebeda's betrayal. These are strong risks, but I did not cover them as Ch.5. Source: https://pathfinderkingmaker.wiki.fextralife.com/Walkthrough
- Kingdom events and the war: the page text shows only the "Pitaxian Influence" stat-drop events (item 11) and the Irovetti-assault timing. Kingdom-event specifics and the kingdom project required for Path of the Dreams were not described.
- The Whiterose Abbey and Royal Palace pages were truncated at 100k chars, with only the first extra 20k read for the Palace. Endings and loot are missing.
- Companion-specific quests: Linzi's "A Bard's Calling" is the only one I could confirm in this chapter. Other companions' Ch.5 quests were not on these pages.
- No co-op or mod bug reports were found. Steam thread fetches returned only page shells.
