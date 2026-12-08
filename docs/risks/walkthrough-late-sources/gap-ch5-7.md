# Gap-fill: Chapters 5-7, epilogue, companion quests (Pathfinder: Kingmaker)

Scope: fills gaps left by ch5.md, ch6.md and ch7-epilogue.md. It does not repeat them. Items already listed there (Irovetti opening tactics, Engelidis restart, Lantern King 4 phases, 15-day timer) get only the NEW detail.
Method: web fetches summarised by a small model, so numbers may be off. The fetch budget (100/hour shared) ran out partway, so several planned pages were NOT read (see "Not verified"). Everything is walkthrough-derived. Nothing was observed in a running game. Severity and confidence are my guesses.

Source keys:
- GG-P  https://venatus.gamerguides.com/pathfinder-kingmaker/guide/walkthrough/chapter-5-war-of-the-river-kings/war-of-the-river-kings-pitax-royal-palace (mirror of www.gamerguides.com page; this mirror returned the page tail at offset 30000, the www host did not)
- GG-L  https://gamerguides.com/pathfinder-kingmaker/guide/walkthrough/chapter-7-the-cursed-king/the-cursed-king-showdown-with-the-lantern-king (also https://venatus.gamerguides.com/.../the-cursed-king-showdown-with-the-lantern-king)
- GG-C7 https://venatus.gamerguides.com/pathfinder-kingmaker/guide/walkthrough/chapter-7-the-cursed-king  (also https://gamerguides.com/pathfinder-kingmaker/guide/walkthrough/chapter-7-the-cursed-king)
- GG-DA https://www.gamerguides.com/pathfinder-kingmaker/guide/walkthrough/chapter-7-the-cursed-king/the-cursed-king-a-dangerous-apology
- LUDO  https://www.ludo.guide/guide/pathfinder-kingmaker/walkthrough/chapter-7-the-cursed-king/the-cursed-king-lifting-the-curse
- FX    https://pathfinderkingmaker.wiki.fextralife.com/Walkthrough (only text up to the end of the Act V section and some location pages was readable)
- PCG   https://pcgamer.com/the-long-road-to-the-secret-ending-of-pathfinder-kingmaker

## A. Chapter 5: Royal Palace end, Irovetti, chapter-end state

### A1. Irovetti: Engelidis tactics detail and mid-fight "defeat then heal" (extends ch5 item 30)
- Trigger: Irovetti's throne room (NE room, door locked until the alarm in his Treasure Chambers fires).
- What happens: Irovetti brings 2 Pitax Wardens and 2 Troll Guard Veterans. Cycle: Overwhelming Presence, Displacement, Dominate Person, 2 rounds of Storm of Razors, repeat, then Good Hope and melee. After his FIRST defeat he summons Engelidis, who heals him, and the fight restarts. She buffs with Seamantle (AC above 50). The guide suggests Insanity, Baleful Polymorph or Feeblemind on her. Second defeat ends the fight.
- Why risky: new facts beyond ch5.md. (a) Dominate Person on a party member makes the AI control that member. If that member is the joined player's character, the host AI would act for a human-owned unit while the joined copy skips AI. (b) Her Seamantle and the heal-restart are scripted state resets that must replicate as corrections, not as a death or resurrection. (c) Insanity/Feeblemind/Baleful Polymorph on her are status effects whose saves roll on the host only.
- Severity: high. Confidence: medium-high.
- Source: GG-P

### A2. After the second defeat: moral choice that "does not change the outcome"
- Trigger: Irovetti talks again after the second defeat.
- What happens: the guide says the moral choice does not change the outcome. The Paizo thread title "Beating Irovetti and Letting Him Continue His Rule" (tabletop AP) is NOT about the CRPG. In the CRPG the guide gives no kingdom effect.
- Why risky: a dialogue choice with no mechanical branch is low risk, but it still writes story flags (alignment shifts are possible, unknown). Who chooses (host or joined player) must be defined. The choice may shift alignment, which gates later dialogue (Nyrissa, Lantern King battle of words).
- Severity: low-med. Confidence: medium (guide statement) / low (hidden flags unknown).
- Source: GG-P

### A3. Irovetti and Engelidis loot drops (big inventory grant)
- Trigger: death of each.
- What happens: Irovetti drops Gilded Key, Briar, Rod of Razors, adamantine Halberd +5 (Keen), Lesser Quicken Metamagic Rod, Singing Steel Breastplate, Breastplate +5, Belt of Physical Perfection +6, Headband of Mental Perfection +6, Amulet of Natural Armor +5, Ring of Protection +5, Ring of Luck, Cloak of Resistance +5. Engelidis drops Headband of Alluring Charisma +6 and Charm of Deep Waters.
- Why risky: the Briar is a quest item that feeds the Nyrissa endgame (the secret ending needs the "Briar" per PCG). Loot-on-death from the boss must be created once on the host and replicated. If the joined copy rolls its own, or a Dominate'd/polymorphed kill path differs, the Briar could be missing or duplicated. A missing Briar could block an ending branch.
- Severity: high (Briar). Confidence: medium (Briar-to-ending link from PCG, item list from GG-P).
- Source: GG-P, PCG

### A4. Palace mini-boss loot and unique-item scatter
- Trigger: killing Avinash Jurrg, Gaetane, Alasen, the Zottenropples, and opening the treasure chambers and the Golden Golem room.
- What happens: large fixed drop lists, e.g. Avinash: General's Bedroom Key, Unstoppable Khanda, Full Plate +4, Cup of the Victor (needed for the chest puzzle), Skymetal Cog, Maya's Charm. Gaetane: Conservatory Key, Token of the Dryad, Piece of Skymetal. Treasure chambers: Silver-Stringed Lute (puzzle item), Vulgar Statue (puzzle item), Irovetti's Notebook. Golem room: Lost Key, Sovereign (Heavy Mace +5).
- Why risky: puzzle items (Cup, Lute, Statuette) double as keys for ordered chest puzzles (ch5.md item 29). Key items dropped by mini-bosses must exist on both copies with the same identity, or the puzzle sequence breaks on one side. Keys (Bedroom, Conservatory, Gilded, Lost) gate doors.
- Severity: med-high. Confidence: medium.
- Source: GG-P (first fetch of the same page, offset 20000)

### A5. Chapter end: leave palace, riot at Academy, Linzi quest update
- Trigger: after Irovetti's death, leave the palace and return to the capital.
- What happens: Linzi's "A Bard's Calling" updates. Eobald asks you to resolve a riot at the Academy before you leave (an extra scripted event). The guide says to sell loot and rest. It notes Nyrissa "still wants one more fallen kingdom," i.e. the chapter hands over to Ch6 via the kingdom downtime.
- Why risky: the "chapter end" is not a single cutscene. It is a set of quest updates plus a dialogue in the capital plus the next-chapter kingdom start. Quest stage writes on the joined copy could fire twice. The Eobald riot is a capital-area event.
- Severity: med. Confidence: medium.
- Source: GG-P

### A6. Kingdom effects of the Pitax victory
- NOT found. The guide text read does not name kingdom stat or territory effects of killing Irovetti. FX warns that ignored monster invasions and kingdom projects "can end the game" (kingdom ruin timer, already in ch7-epilogue.md item 2).

## B. Chapter 7 "The Cursed King" in detail

### B1. The 15-day curse countdown: consequences of expiry
- Trigger: arriving in the Ravaged Capital after the Chapter 6 end. The Storyteller says "a mere fifteen days." The quest "The Cursed King" tracks the time left.
- What happens: three guide pages (GG-C7, LUDO, search snippet) all state the 15 days and that the quest shows the remaining time. NONE says what happens when the days run out. GG-C7 says some mishaps are "game-ending" and recommends hard saves before fights. I found no source stating a hard timeout game over. I also found none stating it is safe.
- Why risky: if a timeout exists, it is a game-time clock. Time passes by travel and rest on the host only. The joined copy must not advance its own clock. A rest during the countdown on one copy only would diverge.
- Severity: high (unknown rule). Confidence: low (rule unknown).
- Source: GG-C7, LUDO

### B2. Curse effects by stage (exact tiers)
- Start: your d20 rolls auto-roll a 1 about 40% of the time, enemies roll a 20 about 40% of the time. Damage, BAB, saves and HP are cut by 60%. Casters only cast 0-level spells.
- After Oleg's Trading Post: reductions 30% / 30% / 45%, 1st-2nd level spells.
- After Varnhold: 20% / 30%, spells up to 4th level.
- After Flintrock Grassland: 10% / 15%, spells up to 6th level.
- After Irovetti's Palace: the curse is lifted.
- Why risky: the curse is a game-driven modifier that changes rolls (forced 1s/20s) and caps spell level. The joined copy skips rolls, so the forced-1/20 results come from the host's RNG. The stat reductions, max spell level and the stage counter must be in the snapshot. A spell-level cap affects spell UI (the joined player must see the same legal spells). Stage changes fire on kills or conversations, so a duplicate stage advance would lift the curse early on one copy.
- Severity: high. Confidence: medium-high (two sources agree).
- Source: GG-C7, LUDO

### B3. Four-location "aid" structure and ally arrival rules
- Trigger: quest "The Cursed King" needs aid at Varnhold, Pitax, Flintlock Grassland and Oleg's Tavern.
- What happens: Oleg's Trading Post, the Stag Lord appears and attacks; afterwards talk to Oleg to send forces to the capital. Varnhold: Maegar Varn demands you liberate it; agreeing makes Vordakai spawn across the river; after Vordakai falls Varn joins. Flintrock: mist brings barbarians and Brevoy soldiers; Armag or Dugath joins based on earlier choices; later Jamandi Aldori or Natala Surtova appears (based on the Ch5 alliance) and a follow-up talk decides whether they reinforce the capital. Irovetti's Palace (Ch7 version): antechamber, hallway, throne room; Irovetti summons Immortals and Cunnings; after he falls, talk to Gasperre or Evindra (depending on earlier choices) to end the curse.
- Why risky: the ally identity (Armag vs Dugath, Jamandi vs Natala, Gasperre vs Evindra) is derived from flags set many chapters earlier. Wrong flags on the joined copy spawn the wrong NPC. Each "talk to X afterwards" is a one-time state advance. Stag Lord and Vordakai spawns are triggered encounters that must run once on the host.
- Severity: high. Confidence: medium-high.
- Source: GG-C7, LUDO, GG-DA

### B4. Fextralife act-V warnings that interact with Ch7 allies
- Flintrock Grassland: if you visit after "Betrayer's Flight," Nilak is dead and Jamandi's troops are slaughtered (ordering of two quests changes state). This is from the Fextralife "Act V" (which is the Gamerguides Ch4 era, i.e. the Chapter 5/earlier ally setup).
- Hour of Rage and Betrayer's Flight: completing one first changes the other. Chasing Tristian to the Temple of the Elk means you do not reach Amiri in time. Tristian leaves the party during the Vordakai fight.
- Why risky: order-dependent quest outcomes. Both copies must see the same ordering because it only takes one party-member click on the world map by whichever player drives travel.
- Severity: high. Confidence: medium (relabeled act numbering, see ch5.md).
- Source: FX

### B5. Optional and dangerous: Trobold and Shrine of Lamashtu
- Trigger: optional side trips. Trobold: Trolls, Kobolds, Tartuk, Hargulka. Shrine of Lamashtu: 4 Greater Primal Treants (owlbear-like), Poisonous Primal Hydra, Tsana (16th-level Cleric).
- What happens: the guide says no real reward and does not say whether the curse stage changes. The 15-day timer keeps running.
- Why risky: optional fights under the curse (60% HP cut) can cost the run. Tsana is a caster boss with summons.
- Severity: med. Confidence: medium.
- Source: GG-C7, LUDO

### B6. "A Dangerous Apology": scripted separations, spawns, and Weren Degar
- Trigger: the three-fragment hunt for the Storyteller (partially in ch7-epilogue.md items 14, 16-19).
- NEW details: (a) The gold chest (32,323 gold) spawns three Vilderavn behind the party when taken. (b) Vilderavn disguised as guards on the vine platform. Only warriors should cross first. (c) Wild Hunt Archers "gate in behind you" and enemies "teleport in around you." Two Scouts spawn after the Second Fragment. (d) Allied reinforcements (Armag/Dugath, Jamandi/Surtova) stop advancing once the wave is cleared. (e) The Storyteller destroys each fragment after turn-in. (f) A hasted single character can run past the Jabberwocks to the Fragment of the Apology; this forfeits the Composite Longbow +5 chest. Darven may occupy the northern Jabberwock. (g) Jabberwock: 455 HP, DR 15/-, SR 31; Burble requires protection from mind-affecting effects. (h) Adamantine Golem: over 700 HP, DR 15/epic, 6d10+15 per hit, Caustic Eruption and Stormbolts.
- Why risky: pickup-triggered ambush spawns, a position-dependent "run past" path (a single unit leaving the group, which the follower copy must track), a persistent AI-allied wave, and quest-item destruction on turn-in.
- Severity: high. Confidence: medium.
- Source: GG-DA

## C. Lantern King (Ch7 finale) in detail

### C1. Four phases, exact numbers and enemy lists (extends ch7-epilogue.md item 28)
- Trigger: entering the castle (north-central map). The Lantern King, disguised as Remus, "will seek to enforce his preferred ending."
- Phase 1 (Remus disguise): summons 4 Vilderavn. About 500 HP, AC 50, DR 10/Chaotic. The guide says Baleful Polymorph has about a 5% one-shot chance on him.
- Phase 2 (Bard): returns with five 20th-level Fighters, all named "The Lantern King" (clones). The Bard casts Sunburst, Hold Monster, Dominate Monster, Weird. Fighters have poor Will saves.
- Phase 3 (Horned Hunter): Wild Hunt Scouts, Archers and a Wild Hunt Monarch. 575 HP; six bow attacks per round, attack bonus high enough that AC is irrelevant.
- Phase 4 (true form): 710 HP, few attacks, no minions; at least half the damage is fire. He resists fire and acid.
- Why risky: five clones with the same name (name-keyed unit lookup collides), form changes between phases that swap the unit's model, HP pool and AI (a "same boss, new body" transition), Dominate Monster and Hold Monster on party members, Weird (a death/fear effect with saves rolled by the host). Nyrissa, if allied, uses Ray of Annihilation: an NPC ally acting under host AI. Order of phase triggers is ambiguous in the guide (one section vs an image caption disagree).
- Severity: high. Confidence: medium.
- Source: GG-L

### C2. Battle of Words
- Trigger: between the fight phases (the guide's text puts it after phase 2 in one place and after phase 3 in a caption). You face the true form "whether you win or lose."
- What happens: the Lantern King recites the excuse you gave a gnome in the First World during the first Bloom (a callback to an earlier choice). Dialogue responses are gated by alignment or by a Kingdom Stat reaching 10. Passing skill checks grants a buff, "Champion in the Game of Words." The guide does not give the number of rounds, the DCs or the failure penalty.
- Why risky: (a) a skill-check dialogue chain whose rolls come from the host and whose buff is applied to the party. The joined copy must receive the buff, not roll it. (b) The excuse text reads an earlier-chapter choice. (c) Options gated by kingdom stats mean the joined copy's kingdom snapshot must match, or the list of choices differs. (d) The party-to-dialogue speaker selection (best skill party member) is an outcome the joined copy skips. (e) Win or lose leads to the same fight, so a desync here is not self-correcting at the fight.
- Severity: high. Confidence: medium (exchange details unknown).
- Source: GG-L, venatus mirror of GG-L

### C3. Final prize choice
- Trigger: after the true-form fight.
- What happens: the Lantern King offers a prize and an ending he approves of (prize contents NOT given). If Nyrissa is present, she makes a counter-offer with many of the same perks but binding you to "perpetual war against the Lantern King." The third option is refusing and returning to oversee your kingdom, "finally free from fey influence." Killing the demi-god is "not within your power." Choosing sets the epilogue variant.
- Why risky: a one-time irreversible dialogue choice. Only one player's click may count. The result must be sent to both copies and the epilogue chosen from the host's flag. Whether Nyrissa is present depends on the earlier Ch6 outcome (spared, allied or dead).
- Severity: high. Confidence: medium.
- Source: GG-L

## D. Epilogue, endings, NG+, post-credits

### D1. Secret ending requirements and gating (new detail beyond ch7-epilogue.md item 27)
- Requirements (PCG): non-aggressive Nyrissa dialogue even after her betrayal; research 13 of 16 curses (any 13); talk to the kobold chief (only after killing the troll king and passing an Intimidate check) OR the barbarian king (quest done within a hidden time limit); pass a hidden skill check in conversation with the undead cyclops (the failure is visible only in the log); bring a specific companion to a dungeon where he destroys an artifact, which leads to the Briar; return the Briar to Nyrissa instead of beheading her. Advanced Curse Knowledge plus hidden checks convince her. It makes the optional multi-stage Lantern King fight mandatory.
- Lockout: romancing another NPC, or suggesting abdication to Nyrissa, locks you out completely.
- Why risky: many silent hidden checks and flags with a hidden time limit (barbarian quest). The chain depends on the joined copy's skill-check outcomes being host-owned. A missed hidden check is invisible, so a bug here would not be noticed.
- Severity: high. Confidence: medium (one source, PCG).
- Source: PCG

### D2. Epilogue slides, ending variants, post-credits, NG+
- NOT found in any page I could read. The search for these returned only Steam shells, the Wrath of the Righteous ending guide (a different game), and store pages. I could not confirm whether Kingmaker has a New Game Plus, a post-credits scene, or what the per-companion fate slides are beyond ch7-epilogue.md item 30.
- Why risky (generic): the epilogue book reads dozens of flags. The joined copy must display the same slides, which means rendering from host state, not local reads. After credits the game returns to the main menu or continues; either way, the joined player's session must end cleanly.
- Severity: med. Confidence: low.

## E. Companion quests: can they expire?

### E1. Evidence found
- Companion fate in Ch6 depends on loyalty quests done earlier (Valerie lost without loyalty, Harrim dies by choice, Nok-Nok killed by Nyrissa; from ch6.md item 4). So an unfinished companion quest is effectively "expired" at the House at the Edge of Time. I did not find a specific per-quest wall-clock deadline.
- FX warns Act I must be finished within 3 months and "several quests change if you wait too long," and kingdom events have deadlines. Ch5 "Pitaxian Influence" events run on the kingdom calendar (ch5.md items 10-11).
- A Steam search for "companion quest can't be completed" gave links, but the pages came back as shells, so no player reports were read.
- FX Act V: some quest orderings (Betrayer's Flight vs Hour of Rage; Tristian chase vs Amiri) make companion-related content fail or change.
- Why risky: if quest expiry is flag/time-driven, the joined copy must not tick its own calendar. The host's snapshot must carry quest state and calendar day. A second player could trigger a quest-order change by travelling first.
- Severity: high. Confidence: medium-low (no explicit rule found).
- Source: FX, ch6.md

### E2. Linzi: "A Bard's Calling" continuing through Ch5-7
- Updates at several steps (after Pitax, after the Ch5 end, the Ch6 punishment scene). Already partly in ch5.md. Risk: a quest that updates on world events; repeated writes could mis-order stages.
- Severity: med. Confidence: medium.
- Source: GG-P

## F. Placement checks (Gray Garrison, Tuskdale)

- Gray Garrison: the search returned a Wrath of the Righteous Fextralife page, not a Kingmaker page. It is a Wrath of the Righteous location, not Kingmaker. Drop it from Kingmaker lists. Source: https://pathfinderwrathoftherighteous.wiki.fextralife.com/Gray+Garrison (search result listing only; page not read)
- Tuskdale: the search showed Gamerguides "Season of Bloom: The Bloom in Tuskdale" under Chapter 2, so Tuskdale belongs to Ch2, not Ch5-7. Source: https://gamerguides.com/pathfinder-kingmaker/guide/walkthrough/chapter-2-season-of-bloom/season-of-bloom-the-bloom-in-tuskdale (search result listing only; page not read). Confidence: medium-low.

## G. Other Ch5-7 items not yet listed

### G1. Shrewish Gulch escape checks kill a companion
- Trigger: Shrewish Gulch (Ch4 era per Fextralife). Failing the escape checks (Lore, Mobility or Stealth 35) causes one companion to die.
- Why risky: a permanent companion death decided by one roll. The joined copy must not roll its own. The dead companion's removal from roster and inventory transfer must replicate.
- Severity: high. Confidence: medium (Ch4 era; outside Ch5-7, noted for completeness).
- Source: FX

### G2. "Chase my Shadow": Enneo requires killing Jaethal
- Trigger: Jaethal's quest, forced side pick. Already related to ch6 item 5 (Tristian vs Jaethal). Risk: a forced companion kill choice.
- Severity: high. Confidence: medium.
- Source: FX

### G3. Rushlight Tournament: crown carried
- Trigger: fighting in the tournament while carrying the crown gets you thrown out by Irovetti. Risk: an inventory-state-dependent eviction (an item on only one copy changes the outcome).
- Severity: low-med. Confidence: medium.
- Source: FX

### G4. Guardian of Bloom if Hour of Rage unfinished
- Trigger: Abandoned Keep. If Hour of Rage is unfinished, the Guardian appears and makes the battle harder; she escapes when beaten. Risk: a quest-flag-dependent boss and an escape (despawn) that must be mirrored.
- Severity: med. Confidence: medium.
- Source: FX

### G5. Armag's Tomb trials
- Trial of Strength has three routes, one with a cost (Perception 35). Trial by Pain: each panel deals a different element of damage unless you pass a check. Risk: panel damage, check-gated, host-only rolls.
- Severity: med. Confidence: medium.
- Source: FX

### G6. Launch-era bugs that can stop Act 5 from ending
- PCG mentions "launch bugs that could stop Act 5 from ending," and that entering Vordakai's tomb without supplies is "basically game over." Risk: a mod that desyncs state could amplify such soft locks.
- Severity: med. Confidence: low (a passing mention).
- Source: PCG

## Not verified
- Irovetti kingdom effects and any mechanical effect of the moral choice (A2, A6).
- Lantern King Battle of Words: round count, DCs, failure penalty, prize contents (C2, C3).
- What happens when the 15 days expire (B1). No source states it.
- Epilogue slides, post-credits scene, New Game Plus existence (D2).
- Companion-quest per-quest expiry rules (E1).
- Fextralife Lantern King, Irovetti and Endings pages returned client errors. Steam threads returned only shells. The fetch budget ran out before the Kaessi companion-quest page, the Paizo threads (these are tabletop AP forum), and the GOG forum threads could be read.
