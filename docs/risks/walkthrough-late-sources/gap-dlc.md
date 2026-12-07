# DLC gap fill: Varnhold's Lot, Beneath the Stolen Lands, Wildcards (web only, 2026-12-07)

Read after dlc-varnhold-wildcards.md and dlc-beneath-stolen-lands.md; this adds only new facts.
Page content treated as data. Confidence = confidence that the fact is true; Severity = for 2-player host-authoritative sync.
Reached: notesread.com, ludo.guide, GOG forum, SteamDB patch notes, gamebanshee, gameplay.tips.
Refused or failed: GameFAQs (PC and PS4 walkthroughs), Neoseeker, Fandom, Steam discussion threads (only content-warning interstitial), Fextralife (earlier). No Reddit or YouTube-transcript hits surfaced. Owlcat forum not reached.

## A. Varnhold's Lot (quest level)
Source for A1-A12 unless noted: https://notesread.com/walkthrough-pathfinder-kingmaker-varnholds-lot/ (single walkthrough, covers opening to the tomb; the endings section is missing from it). Confidence Medium for all (one author, partial). Names in it are spelled oddly ("Warnhold", "Villas Gundersen"); treat spellings as unreliable.

| # | Name | Trigger / location | What happens | Why risky | Sev |
|---|---|---|---|---|---|
| A1 | Opening faction choice | Jamandi Aldori's throne room at DLC start | Pick a side or stay neutral in the Varn vs Lorentus dispute | One-shot dialogue choice that sets story keys; must be made once by the host | Med |
| A2 | Recruit vs create party | Tavern, Quartermaster Kjordi | Hire 3 offered recruits instead of creating characters | Party composition decision; ties to existing item 1/2 | Med |
| A3 | Dangerous Path | Journey to the City of Empty Eye Sockets, with Varn; camp at night | Two traps to disarm, six goblins in a cave, chest with trophies | Trap/disarm rolls and a camp (rest) event; roll outcomes must be host-only | Med |
| A4 | Centaur tombs negotiation | City of Empty Eye Sockets | Promise not to disturb tombs and centaurs leave, or fight | Skill-check dialogue; branches fight vs no fight | Med |
| A5 | Cyclops grave | Same area | Intimidate the centaurs or fight; the author failed the check and fought | Roll-gated branch: a guest rolling its own check could take the other branch | High |
| A6 | Willas Gunderson scientist | Return to the town after two zombie cyclops | Examine a bracelet, then Intimidate him; later an Intelligence check in the tavern | Chained skill checks and a flag from an item examination | Med |
| A7 | Young centaur text quest | Town | A text-only quest that gives items and affects the storyline; the young centaur's word later avoids a fight with centaur leader Aekor Silverfire | Delayed consequence: a flag set early changes a later fight. Snapshots must carry the flag | High |
| A8 | Sweelid's tavern / peasant problems | Town | Investigate inscriptions and a barn, answer residents' problems individually; a poison option for the cows makes peasants turn on the troublemaker | Many independent small choices; hostile-NPC outcome from one option | Med |
| A9 | "Special dish" werewolf quest | Roadside tavern | Find evidence (cart, dog, cave, hearth chest, attic), then fight revealed werewolves | Evidence collection is containers/interactions; the reveal is scripted | Med |
| A10 | Stary Komel cult | Village with risen cyclops | Knowledge check reveals a cult; choose how to handle it; fight remaining cultists and zombie cyclops | Check plus choice plus fight | Med |
| A11 | Tomb of the Night Horror | Tomb after Aekor | Text quest in a sarcophagus (choose "Wake up"); activate a barrier activator using portals; defeat the Night Horror horse; free the ghost Marsida Vittari; slugs, mimics, owls, Purple Owl, satyrs | Portal-puzzle state, a ghost rescue flag, mimic reveals (a roll or trigger) | High |
| A12 | Final area | End of the tomb | Defeat the flying skull or the Marquess of Incineration, then talk to the Hunter and pick an outcome (the page marks it "End of the game") | Ending choice drives the carry-over to the main game; outcomes not documented here | High |
| A13 | Assignments list | Side quests | "Take a closer look at Villas Gundersen" (Intelligence check); "Talk to Sepal" (choose a side, author warns against the last option); "Imprisoned Sorceress": find the Stone of the Invisible Paths in the south, fight gargoyles and elementals, kill Vittari and her lights | Side quests with sides and item pickups. A quest item (Stone) must exist on both copies | Med |

### Lostlarn Keep portal puzzle (GOG forum thread, https://www.gog.com/forum/pathfinder_kingmaker/varnholds_lot; 8 posts, players, Confidence Medium)
| # | Name | What happens | Why risky | Sev |
|---|---|---|---|---|
| A14 | Rooms-and-portals puzzle | Panels activate to open new areas; many portals start "not opened"; players report that going back through the portal "often sends you to a new place". Rooms named: First World room, two-pad study, long hallway, three-pad room, entrance to Ankou's prison, Iron Golem room | Per-player teleports and party position: the joined copy must follow the host's teleport target, not choose its own. Activation state of panels must be in snapshots | High |
| A15 | Stuck-state after the winged demon | Player stuck on the first level; the way down requires activating a "thing" in the portal room with the Nightmare horse | Soft-lock if a panel activation is missed on one copy | High |
| A16 | Lower level hint: vine-covered wall and flower patch | Follow the underground river to the NE corner; inspect the vine wall; at the flower patch Cephal comments and you can interact; advice: save first | Scripted interactable plus companion-triggered dialogue | Med |
| A17 | Upper Reaches backtracking | Hellhounds, a nightmare, another panel, dweomercats, elder earth elemental | Many fights with extra spawns on backtrack: respawn behavior unknown | Med |
| A18 | No bugs reported in the thread | The thread was puzzle confusion only | Absence of bug reports is not evidence of stability | Info |

### Patch-note facts for Varnhold's Lot (SteamDB)
| # | Name | What | Source | Conf |
|---|---|---|---|---|
| A19 | DLC 2 main character could be hostile | Update 2.0.x notes: "After you completed the DLC 2 campaign with a certain ending, in your tavern you could have met the DLC 2 main character who could have been hostile" (the same entry also appears in the 2.0.7/2.0.8 era page). Adds to existing item 10: the carry-over NPC depends on the DLC ending and appears in the main-game tavern | https://steamdb.info/patchnotes/4587705 ; https://steamdb.info/patchnotes/15823223 (second URL's text matches the same lines) | Medium (text truncated by the fetcher) |

## B. Beneath the Stolen Lands
New facts only. Seed source in code/save is NOT found anywhere on the web; must be checked in game.

| # | Name | Trigger / location | What happens | Why risky | Sev | Conf | Source |
|---|---|---|---|---|---|---|---|
| B1 | Seed is fixed per save | Starting several new runs from the same save | The guide states that starting multiple runs from the same save gives identical dungeons, rooms and treasure; "each run is seeded" | Strong hint that the seed derives from save state, not wall clock: then two copies loaded from the same save could generate identically IF the seed is applied at generation. Still unproven for two live sessions, and which save field holds it is unknown | Crit (to verify) | Medium | https://gameplay.tips/guides/10299-pathfinder-kingmaker.html |
| B2 | Boon preview trick | Start of a run | Boon choices depend on the previous run and are fixed by the seed; a throwaway "dummy" character can be used to check boons before building the real party | Confirms the boon offer is a deterministic function of seed plus previous run; both copies must hold the same prior-run record or the offer differs | High | Medium | same |
| B3 | Party size | Start of a run | Gold for 3 more members; a 4th is often affordable by selling starting scrolls and potions; no hard cap stated | Roster built at the dragon; purchases and hires are host actions | High | Medium | same |
| B4 | Hub rules | Hub | Always the same hub; hub always returns you to the deepest level reached; leaving the hub the other way, or dying, ends the run | Run-end condition must be decided once by the host | High | Medium | same |
| B5 | Three meta-progression axes | Across runs | Depth reached improves boons; minibosses killed expand the human merchant's shop; plot relics are carried to the round table and all are needed to finish the DLC | Persisted state (depth, killed minibosses, relics) must be identical on both copies; storage location (save or profile) still unknown | High | Medium | same |
| B6 | Endless-dungeon chest respawn bug | Endless dungeon | Fix note: "Fixed the chest respawn in the endless dungeon" | Chests respawn: loot containers are re-rolled and repopulated, a host-authority point | High | High | https://steamdb.info/patchnotes/4587705 ; https://gamebanshee.com/3ukdh |
| B7 | Secret rooms without chests | Endless dungeon | Fix: "Some secret rooms in the endless dungeon contained no chests" | Shows room/chest assignment had a bug; chest generation is a separate step from room layout | Med | High | same |
| B8 | Walk-through-walls in Tenebrous Depths I | First plot-dungeon level, near doors | Fix: "characters could walk through the walls near the doors in Tenebrous Depths I (first level of the plot dungeon)" | Confirms there is a fixed "plot dungeon" distinct from the endless one; collision/navmesh anomalies near doors | Low | High | same |
| B9 | Giant spiders +5 AC | First levels of Tenebrous Depths | Fix: giant spiders had 5 AC more than intended | Enemy stats are overridden per level in data; host stats must be copied, not recomputed | Med | High | https://steamdb.info/patchnotes/3904764 |
| B10 | Black-map / lighting failure after patch 2.1.7 | Tenebrous Depths, entrance, first floor, "Edge of Madness" | Map renders black; log shows shader errors and "Failed to load light scene" for the DungeonStartHub_Light_Day bundle; false "immune due to difficulty settings" messages; workaround: revert to an earlier game version (needs ~5 GB download; auto-update must be unchecked) | Version mismatch between the two copies may break the DLC; fixing needs a downgrade. Main-game saves loaded fine | Med | Medium (one report, May 2021, cause unconfirmed) | https://gog.com/forum/pathfinder_kingmaker/new_patch_issues_black_map_on_tenebrous_depths |
| B11 | Named area "The Edge of Madness" | Deeper area | Named in the GOG report; contents unknown | Unknown area; list it as untested | Low | Low | same |

Not found, despite searches: floor modifiers/curses (only boons are documented), difficulty options specific to the DLC, patch notes naming Beneath the Stolen Lands as such, any thread about the seed's storage. The earlier file's "gameplay.tips" guide remains the only mechanics source.

## C. Wildcards (Kaessi/Kanerah, Sorrowflow, Disk of the Eclipse)
Source: https://www.ludo.guide/guide/pathfinder-kingmaker/companion-quests/kaessi/sorrowflow (mirror of the gamerguides text). Most already in the earlier file, new details below.

| # | Name | Trigger / location | What happens | Why risky | Sev | Conf |
|---|---|---|---|---|---|---|
| C1 | Trigger timing | Kaessi approaches at the end of Chapter 1 or early Chapter 2, depending on whether Wildcards is installed; she has news of Sorrowflow; go to Tuskdale and agree to find the Disk of the Eclipse | The trigger is time-bound to chapter progress, and presence depends on ownership | The guest without the DLC never sees the approach; one copy shows the quest, the other does not | High | Medium |
| C2 | Long route | Travel to Sorrowflow from the capital via the Shrike and Crooked Rivers | A long map trip with random travel events (general game rule, not sourced here) | Random encounters on the global map belong to the host | Med | Low |
| C3 | Companion dismissal at entrance | Speak to Kalikke at the entrance; send the other companions away; ask about the plan (+90 XP) | Forced party reduction (matches earlier item 13) | The dismissed companions' controller (the guest's characters?) must be restored after | High | High |
| C4 | Ferocious Slurks then fire-elemental trap | After entry | Put out fires with Kalikke's Water Blast to recruit three Medium Water Elementals | Temporary allies spawned by script | Med | High |
| C5 | Dialogue checks | Early dialogue | Arcana 20, Religion 19 give XP options | Rolls vs fixed DCs; per-copy roll risk | Low | High |
| C6 | Cliff and rubble checks | Cave behind waterfall | Athletics 12 with rope, 18 without; Athletics 24 for rubble; guide advises saving first | Failure effects (fatigue) are buffs. Same as earlier item 14 | Med | High |
| C7 | Cave centipedes | Two chambers | Giant and Tremendous Centipedes plus Giant Spitting Centipedes | Poison on bites is a roll-based status effect | Med | High |
| C8 | Two gargoyles | Outside the cave | Damage Reduction 10/magic | Unique DR values; stats from host | Low | High |
| C9 | Treant fight options | Ruined tower | Fight, sneak past, summon the elementals, or retreat to level Kanerah; the treant starts at half HP if the elementals join while Kanerah talks; DR 5/cold iron, regeneration, powerful blow | Stealth versus combat branch decided by who triggers; HP start depends on ordering | High | Medium |
| C10 | Kalikke becomes Kanerah mid-quest | Tower | A scripted personality switch in the party | Matches earlier item 12; scripted rather than random here | High | High |
| C11 | Disk of the Eclipse choice | Disk | Give to Kaessi (she stays, keeps dual personalities) or keep it (she leaves for good); Chaotic Good dialogue option shifts alignment; a confirmation to keep her may appear | Irreversible; alignment change affects everyone's checks | High | High |
| C12 | Loot | Chests and corpse near the Disk | Wand of Fireball (possibly from a chest), Bracers of Armor +1, Amulet of Natural Armor +1 | Loot generated or fixed? Unknown. Needs host-owned container contents | Med | Medium |
| C13 | Separate level-ups | After recruitment | Kalikke and Kanerah have separate stats and levels, levelled independently | Two stat blocks in one unit; snapshots must keep both | High | High |

## Priority checks in the game
1. Where does Tenebrous Depths store its seed (save vs profile file) and is it applied at generation; compare two loads of one save.
2. Does a copy without a DLC crash or skip when the host enters a DLC area.
3. Hostile-ending NPC (A19) and chest respawn (B6): both are state resets with fixes in 2.0.x; make sure the mod does not regress them.
