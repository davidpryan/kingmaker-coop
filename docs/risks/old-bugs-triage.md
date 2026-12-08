# Old game bugs, triaged for co-op (2026-12-08)

Every fixed or listed game bug that the risk documents name, sorted by what it means for the mod. Sources, all already in
this repository (no new reading, no web): `docs/risks/walkthrough-early.md` item 16, its second-pass "Community-bug item",
items 18 to 20, the "Addenda to existing items" and "Changelog facts that bear on 2.1.7b"; `docs/risks/wiki-systems.md`
row 13 and section E (the wiki's *Bugs* list). Those sources are marked [web, read, unverified] or [wiki] there; nothing
here is more certain than they are, and **nothing here has run in the game**.

Classes:
- **a** - could come back, or behave differently, in co-op because one copy runs it alone or loads a save the other did not.
  Needs a scenario.
- **b** - already covered by a switch or scenario on main (named; "partial" says what is not).
- **c** - irrelevant to co-op (one line why).

"Fixed in" is the patch the source names; every patch but 2.1.7 is older than 2.1.7b, so a "fixed" bug is a fragile spot,
not a live bug. Rows owned by another uncovered COVERAGE row are marked "other row" and left to it.

## Triage

| # | Bug (fixed in) | Source | Class | Covered by / why |
|---|---|---|---|---|
| B1 | Magic Fang, Greater Magic Fang "fade if you change druid form or save the game"; feral mutagen effect lost on load | wiki E | a | new `reload-buffs` (Magic Fang through the host's reload and two loads on the joined copy); polymorph side: `polymorph` |
| B2 | Unbreakable Heart's suppression "is lost on load" | wiki E | a | new `reload-buffs` |
| B3 | Modifiers applied several times after loading an autosave (2.0.2/2.0.4); "some effects may not clear" | early 19, changelog 2.0.x | a | new `reload-buffs` (count must stay 1 after two loads); negative levels: `reload-state` |
| B4 | Aura effects tied to a point disappeared after restart (2.1.5c) | changelog 2.1.5c | a | new `reload-buffs` (Obscuring Mist area through the reload); area effects in fights: `combat-check` |
| B5 | Combat Expertise turned on again after every save for some characters | wiki E | a | new `reload-toggle`; toggle sharing itself: `toggles` |
| B6 | Ekundayo's pet uncontrollable after he left (2.0.5) | changelog 2.0.x | a | new `pet-rejoin`; pet ownership and growth: `pet-owner` |
| B7 | Marksman's Headset needs a save or a toggle to work | wiki E | a | partial: `item-enchant`, `wearer` compare item effects; no scenario saves with the item worn (probably `MarksmansHatItem` in blueprint-names.tsv, a name match only [guess]: add it to `reload-buffs` once a `give` of it is known to work) |
| B8 | Akiros's dialogue after the Stag Lord wall failed if the formation spread the party (1.0.8) | early 16 second pass | b | `formation` (switch `ownlayout`) |
| B9 | Linzi and Tartuccio not added to the controlled-characters list after joining (2.1.7) | early 18, changelog 2.1.7 | b | `party-change`, `repair-party`, `repair-roster` (`partyundo`, `repairparty`, `repairroster`); companion-gated areas: other row (early 18) |
| B10 | Linzi vanishing from the party (1.0.11); Linzi's ring and death teleport | early 16 | b | `repair-roster`, `story-guest-leaves`; the death teleport is a script on the host (`scripttravel`) |
| B11 | Party roster not saved correctly when entering and leaving the Capital (1.0.13b); all companions vanish on loading during A Feast of Feasts (1.1.1c); Jubilost's quest cut the party to the main character (1.3.0m I) | early 18, 19 | b | partial: `repair-roster`, `forced-party-two`; a Capital round trip needs a Ch2 fixture (other row: early 18) |
| B12 | Harrim stayed in the party but lost dialogue after being sent away (2.0.7); Tristian spoke when not in the party (1.3.0m III) | early 18, changelog 2.0.x | b | `party-ask-out`, `repair-party`; conversations are the host's (`dlgdecide`, `dialog-story-state`) |
| B13 | Nok-Nok added too early (2.0.8); Great Mother quest unfinishable without him (2.1.2); Nok-Nok's dialogue in Unrest in the Streets needs him "in the party" | early 18, wiki E | b | partial: party gates are other row (early 18, `gate-area-needs-companion` suggested there) |
| B14 | Turn-based: lost turns after a surprise round, enemies not using all actions (2.1.7); full attack delayed initiative, wrong flat-footed (2.1.5c); pre-battle commands advantage (2.1.5d) | early 20 | b | `tb-surprise`, `turns`, `host-turns` (`turns`, `tbhost`) |
| B15 | Compound-shape area effect could freeze a turn-based fight (2.1.7) | early 20 | c | a freeze of the game's own fight loop happens on the host's copy as on a single-player game; the mod adds no area shapes |
| B16 | Respec fixes for Kanerah, Kalikke, Jaethal (2.0.1 to 2.0.3) | changelog 2.0.x | b | `respec` (`levelcheck`) |
| B17 | Raise Dead gives no negative levels (or stops after level 1) | wiki E | b | `raise-after-death` (`deathdoor`); negative levels through a load: `reload-state` |
| B18 | Rest took no time and did not cure Death's Door at the Capital Gates camp (1.1h) | early addendum 5 | b | `deaths-door`, `deadline-rest` |
| B19 | Rest with a charged healing touch hung the game (2.0.5); Ring of Circumstances after rest (2.0.6/2.0.7); Studied Target after rest (2.1.4); curse deaths at the Capital Gates camp (2.1.5c); pets petrified after rest (1.1.1c); hub rest 7 h not 8 | early addendum 5 | a | other row ("Addendum early item 5", its own package) |
| B20 | Resting at the capital kicked players to the main menu (1.0.7) and froze with throne-room events active (1.0.11) | early 16 second pass | b | partial: camp is the host's (`camp-ask`, `camp-jobs`, `campnote`); a Capital rest needs a Ch2+ fixture with the throne room |
| B21 | Jaethal's undead summon made too many skeletons | early 16 | b | `summon-owner`, `combat-check` (`summonids`, `summonowner`: summons come from the host by id) |
| B22 | Captured companion left prone or invisible at the Technic League camp | early 16 | b | partial: `prone` (prone from the host); visibility is not compared by any scenario, and the spot needs a Ch1 save there |
| B23 | Kergan dialogue after a cutscene at Thorn River Ford; Kalannah's final dialogue ended early (2.0.x); Jamandi's dialogue errors at Flintrock (2.1.7) | early 16, changelog | b | host-led dialogue and cutscenes: `cutscene`, `cutscene-steps`, `dialog-story-state`, `link-cut-dialog` |
| B24 | Vesket's +8 size bonus in Lost Child (one guide) | early 16 | c | a blueprint value, the same on both copies; the fight's results are the host's |
| B25 | Nok-Nok blocking departure from Oleg's (1.0.8) | early 16 second pass | b | leaving an area follows the host (`scripttravel`, `map-travel`) |
| B26 | Edrist Hanvaki's reward could be claimed more than once (2.1.7) | changelog 2.1.7 | b | `dialog-reward` (`rewardhost`: a reward counted twice is the mod's case too) |
| B27 | Deal with the Devil events at the capital square could fail to start (2.1.7) | changelog 2.1.7 | b | events and their start are the host's (`kingdom`, `kingdomhold`, `kingdom-chain`) |
| B28 | XP given wrongly at the House at the Edge of Time; Troll's Lair entrance sometimes missing (2.1.7, fandom) | changelog 2.1.7 | c | the host's game decides XP and the area's contents; the joined copy takes the host's save |
| B29 | Excess saves in Last Azlanti mode (2.1.7); quicksave/autosave count set to 1 (2.1.1) | early 19, changelog | b | `skipautosave`, `save-game-auto`, `save-game-quick`, `diskroom` |
| B30 | Failed save could corrupt the previous one (2.1.2); exit during a save write could corrupt it (1.0.13b) | early 19 | b | `save-rescue`, `save-stress`, `diskroom` |
| B31 | Item enchantment parameters (save DCs) not saved (1.1.6) | early 19 | b | `item-enchant`, `buffparams` |
| B32 | Loading in kingdom management could break it (1.1.3); Throne Room saves displayed the throne wrongly (1.3.2) | early 19 | b | partial: `kingdom-screen`, `kingdom-view` (`hostwindows`); the throne display is cosmetic (c) |
| B33 | Kingdom destroyed during an area transition crashed to the main menu (2.0.2); a destroyed kingdom could not view the last event (2.1.5c) | early addendum 14 | b | `kingdom-gameover` (`hostgameover`); a collapse during a transition is not staged |
| B34 | Flamewarden gives an instant Game Over for the main character | wiki E | b | `hostgameover`, `party-wipe` |
| B35 | Mercenary advisors failed to resolve events (2.0.4, 2.0.6); many mercenaries froze automatic kingdom calculation (2.1.3); no Crisis Points from old saves (2.0.5) | early addendum 4 | b | `kingdom-roll`, `kingdom-auto`, `mercenary-ask` (`kingdomhold`, `kingdom`) |
| B36 | Stuck kingdom events (Amiri Wants to Talk, a councilor leaving as an event fires, Letter from Jamandi, Economy rank-up, Tsanna doubling a rank-up project) (2.1.0h); projects stuck "failed" (1.2.4); Treasurer Requests Your Attention 6 gives two results; rank-up events with wrong or no bonus; buildings that cannot be built | early addendum 4, wiki E | b | the kingdom is the host's (`kingdomhold`, `kingdom-advisor-quit`, `kingdom-projects`); the joined copy must not "repair" toward a state the host does not have, and `repair` copies the host's, so it does not |
| B37 | Second Breath, Honor and Duty unfinishable or not updating; On the Edge always fails an objective; Seed of Sorrow stuck (1.1.1c); Troll Trouble stuck if Hargulka and Tartuk died together (1.1.1c); Chase My Shadow left Jaethal unkillable (1.2.6); Twice-Born Warlord stuck (1.2.3) | wiki E, changelog 1.1 to 1.3 | b | quests and flags are the host's, copied in full (`repair-*`, `quest-deadline`, `questclock`); deaths are the host's (`hostlists`) |
| B38 | Disintegrate despawns a corpse so its loot is unreachable | wiki E | b | `loot-differs`, `lootwin` (`lootlists`: loot is the host's) |
| B39 | Alchemist cognatogen: companions take ability damage moving between capital locations | wiki E | a | not coverable with today's words: needs a Capital fixture and a long project; `statdamage` already makes ability damage the host's |
| B40 | Hemlock Island and Rushlight rewards scale with difficulty; Unfair-mode check did not match the log (2.1.5c); Castle of Knives Mobility checks once (2.1.5c) | wiki E, changelog 2.1.5c | b | `precheck` (difficulty options compared, `DifficultyRules` in `src/Session.cs`); checks are the host's (`dlgdecide`, `scriptrolls`) |
| B41 | Lockpicking and trapwork rule change, Diplomacy and DC changes across patches (1.2 to Enhanced Edition) | early addendum 2 | b | the join check refuses a different game version (`GameVersion` in the hello) |
| B42 | Owlbear cage trapped players (2.0.7); the fort's fence jump could not repeat (1.1.1c); Goblin Ambush and Technic League Hideout traps (1.1.1c); the Hideout trapping the party after "Cruel Justice" failed (1.1.1c) | early addendum 6, changelog 1.1 | b | `traps`, `field-traps*`, `p2-lever` (`traps`, `clickhost`: a one-use object clicked by player 2 runs on the host) |
| B43 | DLC content unavailable until a game was loaded (1.1.4); Tiefling portraits without the DLC (1.1.5); premium and DLC items not appearing (2.1.7b); Wildcards installed after the prologue skips a Kanerah/Kalikke talk | early addendum 10, 18 | b | `dlcitems`, `dlc-missing-guest`, `dlc-import`, `portraits` |
| B44 | Kingdom events after the 20th shown wrongly (1.1h); negative BP raises unrest only next day (1.1h); story timer shown at two months (2.0.0); Arrest Morhalan more time (1.1h); Valerie's start event 10 days (1.0.10) | early addendum 3 | b | `ch2-kingdom-day`, `quest-deadline`, `deadline-ladder` (`questclock`, `kingdomhold`) |
| B45 | Kassil Aldori vanished from the Throne Room when Kesten died (1.1h); coronation skipped on leaving the Throne Room now starts itself (1.3.2); two region upgrades did not count (1.2) | changelog 1.1 to 1.3 | b | `kingdom-coronation`, `kingdom` (the throne room and region state are the host's) |
| B46 | Characters stuck on the Capital Inn second floor (2.1.5c) | changelog 2.1.5c | c | a navigation-mesh fault: the same on both copies, and positions follow the owner |
| B47 | Boggards' idle animation start randomised (2.0.6) | changelog 2.0.x | c | cosmetic, not compared |
| B48 | Duplicated or missing portraits (early 19) | early 19 | c | cosmetic, per copy (`portraits` already compares the party's) |
| B49 | Companions not in the roster at Oleg's after a Guardian of the Bloom night visit (1.1.1c); Stag Fort bandits now leave when you do | early 18 | b | `repair-roster`, `spawn-*` (units of a script are the host's) |
| B50 | Tuskgutter's Lair opens only with Amiri (1.2); locations needing certain companions could be entered without them (2.1.1) | early 18 | a | other row (early 18, suggested `gate-area-needs-companion`; needs a fixture) |

## New scenarios (class a, coverable with words on main)

| Scenario | Rows | What it compares |
|---|---|---|
| `tests/scenarios/reload-buffs.txt` | B1-B4 | Magic Fang and Unbreakable Heart counts and the area list, before, after the host's own reload (`backup-load`) and after a second handoff |
| `tests/scenarios/reload-toggle.txt` | B5 | Combat Expertise stays off on both copies after save, host reload and handoff |
| `tests/scenarios/pet-rejoin.txt` | B6 | Ekundayo's pet (blueprint, id) on both copies before he leaves and after he comes back |

Left: B7 (needs a known-good item give), B39 (Capital fixture), B19 and B50 (other rows). Game run line for these:
`scenarios: reload-buffs, reload-toggle, pet-rejoin` (pet-rejoin changes the party; it goes back with `H backup-load petrejoin`).
