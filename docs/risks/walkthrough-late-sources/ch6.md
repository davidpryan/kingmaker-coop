# Chapter 6 co-op sync risks (Pathfinder: Kingmaker)

## Naming correction
Gamerguides names Chapter 6 **"Sound of a Thousand Screams"**: kingdom downtime, the First World push (Castle of Knives, The First Crown, Against All Odds, Secrets of Suramgamin), the **House at the Edge of Time** (companion rescue) and the **Nyrissa showdown**. Chapter 7 is "The Cursed King" (the Lantern King follow-up). Fextralife's walkthrough uses "ACT I-V" and has no Chapter 6 label.
The brief's "Gray Garrison / Tuskdale / Varnhold-adjacent" does not match this chapter. I did not find those in Chapter 6 pages and did not verify where they belong.

Sources (S1-S6):
- S1 https://www.gamerguides.com/pathfinder-kingmaker/walkthrough/chapter-6-sound-of-a-thousand-screams
- S2 https://gamerguides.com/pathfinder-kingmaker/guide/walkthrough/chapter-6-sound-of-a-thousand-screams/sound-of-a-thousand-screams-saving-allies
- S3 https://www.gamerguides.com/pathfinder-kingmaker/guide/walkthrough/chapter-6-sound-of-a-thousand-screams/sound-of-a-thousand-screams-exploring-the-house-at-the-edge-of-time
- S4 https://www.gamerguides.com/pathfinder-kingmaker/guide/walkthrough/chapter-6-sound-of-a-thousand-screams/sound-of-a-thousand-screams-mirror-memories-and-three-keys-to-the-apology
- S5 https://gamerguides.com/pathfinder-kingmaker/guide/walkthrough/chapter-6-sound-of-a-thousand-screams/sound-of-a-thousand-screams-showdown-with-nyrissa
- S6 https://gamerguides.com/pathfinder-kingmaker/walkthrough/chapter-6-sound-of-a-thousand-screams/against-all-odds
- S7 https://www.gamerguides.com/pathfinder-kingmaker/guide/walkthrough/chapter-6-sound-of-a-thousand-screams/the-secrets-of-suramgamin
- S8 https://www.ludo.guide/guide/pathfinder-kingmaker/walkthrough/chapter-6-sound-of-a-thousand-screams (landing page only)
- S9 https://pathfinderkingmaker.wiki.fextralife.com/Walkthrough (act naming only; Chapter 6 content not found)
- S10 https://paizo.com/threads/rzs2roa5 (tabletop AP forum, not the CRPG; weak evidence)

Method note: fetched pages were summarised by a small model, so exact numbers (DCs, HP) may be off. Treat details as approximate. Steam discussion fetches returned only page chrome, so no player bug reports were gathered. Everything below is walkthrough-derived, not observed in-game. Severity is a guess.

## Items

1. **World State toggling by mist** (House at the Edge of Time, S2/S3/S4)
   - Trigger: walking into mist with the Magic Lantern unequipped.
   - What happens: it teleports you and flips between two versions of the House ("World State 0/1"). Each version has different encounters, loot, mirrors and companion locations. Direction walked in basement mist rooms picks the destination.
   - Risk: a hidden global flag toggles on a teleport. If the joined copy skips or double-fires it, the two copies sit in different versions with different unit sets and objects. The snapshot must carry the parity counter.
   - Severity: HIGH. Confidence: medium (walkthrough-derived, mechanism inferred).

2. **Magic Lantern equip state gates routing** (House, S2/S3)
   - Trigger: Evindra gives the Lantern on arrival. Equipped, mist can be dispelled. The well goes to Underground (equipped) or First Level (not).
   - Risk: an item-equip state on one copy decides teleport targets. A desync in equipment or inventory sends the two copies to different areas.
   - Severity: HIGH. Confidence: medium.

3. **Forced solo entry to the House** (S2)
   - Trigger: after the Jabberwock fight, enter the portal. "You arrive alone." Nyrissa tempts Linzi in a scripted scene, then Evindra appears (even if killed earlier) and gives the Lantern.
   - Risk: the party is stripped to the protagonist, and a cutscene plus a spawned NPC fire. Co-op needs an explicit decision for the second player's character (host-only, or follows the party). Resurrecting a dead NPC is another source of snapshot mismatch.
   - Severity: HIGH. Confidence: medium-high.

4. **Companion rescue rolls, one per companion, driven by quest flags** (S2)
   - Trigger: separate encounters per companion, and outcomes depend on earlier loyalty quests.
   - Valerie: loyal means one Wild Hunt Scout fight, otherwise lost.
   - Harrim: dies by his own choice if his quests were not done.
   - Nok-Nok: Nyrissa kills him if quests were not done.
   - Jubilost: a fight with two Ghostly Guards if loyalty failed.
   - Tristian vs Jaethal: a forced fight whose outcome depends on romance, alignment and Jaethal's daughter. Either may die.
   - Octavia and Regongar: tested in cells, and one or both may die.
   - Amiri and Ekundayo: outcomes depend on quests. Ekundayo has a troll dialogue choice.
   - Risk: permanent companion death or loss is decided from quest flags. Both copies must agree on the quest state or they diverge on who is in the roster. The joined copy must not run its own outcome.
   - Severity: HIGH. Confidence: medium-high.

5. **Forced companion-vs-companion fight** (Tristian/Jaethal, S2)
   - What happens: Nyrissa forces them to fight. The winner is decided by flags, and the combat result kills or spares one of them.
   - Risk: these are NPC-vs-NPC AI fights where randomness matters. The joined copy skipping its AI may leave the "dead" companion alive, or the reverse.
   - Severity: HIGH. Confidence: medium (it is unclear whether the fight is real combat or scripted).

6. **Illustrated Book episode as chapter transition** (Against All Odds to Sound of a Thousand Screams, S6)
   - Trigger: passing through the portal triggers an Illustrated Book Episode. Choosing "...stepped into the portal!" completes Against All Odds and starts Sound of a Thousand Screams.
   - Risk: a modal choice UI and a quest-state transition. The two copies must see the same choice and apply the same result. Both players need the UI, or only one should answer.
   - Severity: MED. Confidence: medium.

7. **Horned Hunter scripted encounter plus Lesser Jabberwocks** (S6)
   - Trigger: advance to the portal. The Hunter threatens you over the Briar. Dialogue can be exhausted, and a Neutral Good option fails.
   - What happens: he retreats through the portal and leaves two Lesser Jabberwocks (Burble confusion, Fast Healing 15, DR 15/-).
   - Risk: a scripted retreat, portal use and spawn. Burble confusion is a random mind effect. Confusion's random actions must be host-resolved, and the confused characters on the joined copy must not act on their own.
   - Severity: MED-HIGH. Confidence: medium.

8. **Unique summoners and boss fights with scripted behavior** (S3/S5, S4)
   - Wild Hunt Monarch: summons scouts. His minions will not die until he does, which looks like a script-linked life state.
   - Nyrissa: summons Treants then Dweomerbeasts and Quickadon, uses teleport, casts Shield, Seamantle and two Heals around 2/3 health, a limited number of times.
   - Nyrissa also uses Rays of Annihilation, Phantasmal Slaughter, Irresistible Charm and Finger of Death.
   - Knurly Witch: Aura of Madness triggers before her spells.
   - Wriggling Man: Fast Healing 20, immune to single-target effects.
   - Vilderavn.
   - Risk: summons, clones and AI-phase changes. Summon spawn IDs must be the same on both copies. The joined copy skipping AI must not spawn its own summons.
   - Severity: HIGH. Confidence: medium-high.

9. **Nyrissa finale: dialogue-branch endings** (S5)
   - Triggers and outcomes:
     - A romance option to heal her makes her yield without combat.
     - Defeating her by any means, including Baleful Polymorph, brings the Lantern King.
     - [Offer Nyrissa an alliance] plus refusal, or attacking the Horned Hunter afterward, angers the Lantern King.
     - [Let Nyrissa go] or [Finish Nyrissa] ends the game in a recap.
     - Taking the Hunter's portal ends the game, or starts Chapter 7 if the Lantern King was angered.
   - Risk: the final branches decide game end vs Chapter 7. Only one player may be picking dialogue lines. A recap or credits scene on one copy only is a hard desync. Romance-gated options depend on the protagonist's romance flags, which are per-character.
   - Severity: HIGH. Confidence: medium-high.

10. **Mercenary hires from Anoriel Eight-Eyes** (S2/S5)
    - What happens: if companions were lost, Anoriel offers free replacement hires. Recruiting is suggested before the fight.
    - Risk: a forced party composition change and new NPC allies. The party roster must be mirrored.
    - Severity: MED-HIGH. Confidence: medium.

11. **Mirror Memories: an ordered, mistake-resets puzzle chain** (S4)
    - Trigger: three mirrors must be used in order across floors and World States, and a mistake restarts the sequence.
    - First mirror: first floor, southern end.
    - Second mirror: second-floor banquet hall.
    - Final mirror: basement pantry, with traps.
    - The odd mirror near the throne appears only in World State 1 and acts as a state indicator.
    - Risk: stateful sequence logic combined with World State and per-player interaction. Whichever copy interacts first must be the authoritative one. A divergence on whether the sequence reset corrupts the quest state.
    - Severity: HIGH. Confidence: medium.

12. **Three keys to the "Apology" shrine door** (S4)
    - Trigger: needed to open the locked door to Nyrissa on the second floor.
    - The Knurly Witch gives the pantry key. Using Pludok-like or Wriggling Man dialogue branches changes the route.
    - The Wriggling Man's dialogue offers a deal to kill the Witch.
    - If the Witch gave you the key, she teleports in after you disarm the traps and loot, and forces a fight. Avoid looting until then.
    - The third key is looted from the Vilderavn in the First World tree chamber, which was empty on an earlier visit.
    - Risk: delayed or conditional scripted spawns and teleports. Which loot action starts the Witch ambush depends on timing and order. Locked-door state and item possession must sync.
    - Severity: HIGH. Confidence: medium.

13. **Shard of Mirror skip** (S4)
    - What happens: looting the shattered mirror gives a shard, and a dialogue option then skips the Wriggling Man fight.
    - Risk: an item gates a dialogue option, and the loot-container state must sync.
    - Severity: MED. Confidence: medium.

14. **Wild Energies area debuff** (S3)
    - Trigger: killing a Medusa may cause "Wild Energies" (50% spell failure in the area).
    - Risk: a random or conditional area buff that must be applied on both copies. If only one copy has it, spell failure differs.
    - Severity: MED. Confidence: low-medium.

15. **Pludok waterclock** (S3)
    - What happens: smashing a waterclock (Strength 17) frees a mephit. A Diplomacy 40 dialogue option exists, or force kills him. The XP is about 20,000.
    - Risk: a dialogue check against the speaker's skill. Skill checks and rolls should be host-decided. Force or an object smash is an interaction on a scene object.
    - Severity: LOW-MED. Confidence: medium.

16. **Book and bookshelf puzzle** (S3)
    - What happens: six books (500 gold each), a decoy book, and three labeled shelves with upper and lower slots. The correct placement opens a secret door.
    - Risk: inventory items placed into world containers, and secret-door state. Item moves must replicate.
    - Severity: MED. Confidence: medium.

17. **Troll fight with barrier** (Ekundayo's Troll's Lair, S2)
    - What happens: a Misbegotten Troll (20th-level Cleric, 400 HP) needs a death effect. The mist behind you forms a barrier during the fight. A dialogue choice decides the fight or an ally kill.
    - Risk: a scripted barrier appears and disappears. Death-effect saving throws are RNG on the host.
    - Severity: MED. Confidence: medium.

18. **Linzi death sequence** (S2)
    - What happens: Nyrissa punishes Linzi in the throne room. You fight the Horned Hunter and then a trio of Wild Hunt Scouts. Linzi dies. An Illustrated Book episode follows.
    - Risk: a forced NPC death on cue. A scripted cutscene mid-combat is likely a combat-gating script.
    - Severity: HIGH. Confidence: medium (inferred ordering).

19. **Second dungeon: Ghostly Guards with a Perception gate** (Against All Odds, S6)
    - What happens: Perception check in the 60s to spot the Ghostly Guards. They use Frightful Moan (fear). Ankou use Prismatic Spray. Primal Spider Matriarchs trigger when a warrior goes northwest.
    - Risk: checks that reveal hidden objects use a per-character Perception roll. The spot result must come from the host. Prismatic Spray is a random multi-effect (random colour and effect).
    - Severity: MED. Confidence: medium.

20. **Kingdom downtime and Bloom events** (S1)
    - What happens: after returning, up to about six months of downtime pass. Bald Hilltop attacks occur meanwhile (An Ancient Curse, Part Seven). Linzi reports Nyrissa's full assault and a resumed Bloom. Thousand Voices on Pitax's western border is the suggested site. Delaying gives kingdom penalties from "Chaos of the First World" and "Lure of the First World."
    - Risk: kingdom days are host-run here, but event cards pop up on both copies and are decided by the host. This is the one real timed element in the chapter. Months of skipped days in one sequence could run the host's event queue for a long stretch.
    - Severity: HIGH. Confidence: medium (page wording only).

21. **Kingdom event timing: "Chaos / Lure of the First World"** (S1)
    - Risk: a penalty that fires on delay. If the host's kingdom days advance but the joined copy's displayed state is stale, penalty UI or resource totals differ.
    - Severity: MED. Confidence: low-medium.

22. **The First Crown quest: scripted reassembly** (S1)
    - What happens: three fragments (Treants, Faldrox's tower, Crag Linnorm). When all three are found, the crown reassembles in a scripted cutscene and its ghost starts pestering you.
    - Risk: a cutscene triggered by an inventory count. It fires on whichever copy sees the third fragment, and both must play or skip it together.
    - Severity: MED-HIGH. Confidence: medium.

23. **Ghost in the Crown choice** (S1)
    - What happens: options are give the crown to Shyka or Salim (5,000 gold), keep it (it can summon Ghostly Guards), or free the ghost (Will 25 check to preserve its sanity, plus aid against Nyrissa's minions).
    - Risk: a dialogue skill check and a summon-granting item. The summoned Ghostly Guards are NPC allies that need an identity mapping.
    - Severity: MED. Confidence: medium.

24. **Avoidable fights via Bluff** (S1)
    - What happens: Treants (Bluff 40, or 35 after a dialogue choice), Faldrox plus Elder Purple Worms (Bluff 45 or 40). A successful check skips the fight. Faldrox is a 13th-level Bard.
    - Risk: a skill check made by a particular character. Both copies must agree who was the speaker and what the roll was, since the result decides whether a whole encounter exists.
    - Severity: MED. Confidence: medium.

25. **Crag Linnorm boss and Salim** (S1/S6)
    - What happens: about 300 HP, DR 15/Cold Iron, fire immune. Salim is fighting it as an NPC ally, and the Ghostly Guards fight starts "where Salim fights the Crag Linnorm."
    - Risk: an NPC-ally-versus-boss fight on its own timeline, where AI decisions drive the outcome. Salim's state (alive, dead, position) must come from the host.
    - Severity: MED-HIGH. Confidence: medium.

26. **Secrets of Suramgamin trials** (S7)
    - Four trials by fey sages, with a Kamala the Phoenix temptation and a Satyr lullaby (Will 30).
    - Visaka the Unicorn: survive a fight against a Mandragora, Manticore and Hydra without killing them, which needs party AI off. The guide says to move others away.
    - Puja the Wolf: return to the Castle of Knives without resting. Failure only changes the referral.
    - Vidya the Lion: three random questions about the order.
    - Risk: a no-rest condition (rest is interrupted or forbidden, and the rest flag must sync). Random questions (RNG, host picks). A fight that must not kill the enemies breaks with AI that is turned on or has desynced.
    - Severity: HIGH (the no-rest and random questions). Confidence: medium.

27. **Skullcrusher stone puzzle** (S7)
    - What happens: press four wall stones in the correct order (the second stone clicks first) to reveal a mace.
    - Risk: order-dependent object interaction state. A double press from two players could desync.
    - Severity: MED. Confidence: medium.

28. **Optional Lethoriel Illustrated Book episode** (S1)
    - What happens: Bluff 35, Will 20, Perception 35 checks for extra XP.
    - Risk: the same modal check and episode-choice issues as item 6.
    - Severity: LOW-MED. Confidence: medium.

29. **Rest-state and hard-save dependence** (S6)
    - What happens: the guide says to rest, hard save, and make a backup save before the portal. It also notes companion quests "can expire if neglected," with no timer stated.
    - Risk: an unverified expiry claim. If real, a time-based quest expiry runs off the host's clock only. Verification needed.
    - Severity: MED (unverified). Confidence: low.

30. **Random loot and summons from chests and containers** (S3)
    - What happens: various chests, secret doors (Perception 40), and traps (Perception or Trickery 36).
    - Risk: Perception or Trickery checks on secret doors, and trap triggers that fire on one copy only.
    - Severity: LOW-MED. Confidence: medium.

## Unverified or unknown
- Exact location of the Gray Garrison and Tuskdale content, which the brief put in this chapter. Not found in any Chapter 6 page.
- Whether the Illustrated Book episodes block both copies' UI, which is a code question.
- Whether the "companion quests can expire" claim is true, and any actual timer in the House (S2 lists none, S10 says the dead revive every 24 hours in the tabletop game).
- Exact game-flag names. The walkthroughs describe observed behaviour only.
- Player bug reports: the Steam discussion fetches returned only page chrome, so none were gathered.
