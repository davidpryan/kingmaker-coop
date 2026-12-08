# Kingdom projects, advisors and artisans from the wiki (read 2026-12-08, [web], nothing ran in the game)

For the kingdom-tests thread. Pages: `Kingdom_projects` (100,000 characters, about 214 rows parsed; the parse is rough, so costs and
days below are as read, not checked in the game), `Advisors`, `Artisans`, `Kingdom_buffs` (a stub).

## Advisors (ten slots; five open at the start of the barony)

| Stat | Role | Ability that adds to it | Unlocked by | Candidates |
|---|---|---|---|---|
| Community | Regent | Charisma | start | Valerie, Octavia, Lander Lebeda |
| Loyalty | Councilor | Wisdom | start | Tristian, Shandra Mervey, Tsanna |
| Military | General | Strength | start | Amiri, Regongar, Kassil Aldori |
| Economy | Treasurer | Intelligence | start | Jubilost, Kanerah, Bartholomew Delgado, Maegar Varn |
| Divine | High Priest | Wisdom | start | Harrim, Jhod Kavken, Tsanna |
| Relations | Grand Diplomat | Charisma | Community III and a 60-day stat event | Valerie, Linzi, Bartholomew Delgado |
| Stability | Warden | Constitution | Military III and a 60 stat event | Regongar, Ekundayo, Kesten Garess |
| Arcane | Magister | Intelligence | Divine III and a 60 stat event | Octavia, Storyteller, Vordakai |
| Culture | Curator | Charisma | Loyalty III and a 60 stat event | Linzi, Jaethal, Storyteller |
| Espionage | Minister | Dexterity | Relations III and a 60 stat event | Jaethal, Jubilost, Ekundayo |

The advisor's own ability score adds to the stat, so an item or level-up on the advisor changes a kingdom number. The first five
slots ask for a replacement after Season of Bloom, when stats reach the next rank (the rank-up project need not be done).
Mercenaries can serve with a penalty. Advisors have alignments and opinions; some quit after arguments (see `kingdom-advisor-quit`).

## Projects (no expiry; most cost BP and days)

Groups on the page: ten advisor lists (about 5 to 10 projects each), Unsorted, Regions (Claim, Upgrade, Unrest prevention, Unrest
prevention with DC), Quest-related (start of the barony, Troll Trouble, Season of Bloom, Varnhold Vanishing, Twice-Born Warlord, War of
the River Kings, optional quests, Oleg's Trading Post, Kingdom Alliances), Research into the Nature of Curses, Advisor Training,
Scouting discoveries, Companion Level Training, Unused, Bugs. Examples worth a test (cost BP / days, advisor):

- Region claims: Outskirts 150/14, Dire Narlmarches 200/14 (High Priest), North Narlmarches 225/14, Kamelands 275/14, Dunsward 300/14,
  Glenebon 325/14 (General), Tors of Levenies 350/14 (Magister), Silverstep 375/14, South Narlmarches 400/14. Claimed regions
  halve random encounters and upgraded ones remove them (Random_encounters page).
- Long or costly: Restoration of the Road of Shields 1000/90 (Treasurer), Alliance with Linxia 1000/45, Minting Coin 500/45,
  Trade Agreement with Pitax 500/30, Trade Agreement with Galt 400/30, Repopulate Varnhold 300/90, Strategic Partnership with
  Brevoy 300/30, Independence 300/30, Enhanced Trade with New Stetven 650/30.
- Recovery projects after each crisis (60 days each): Recovery From the Troll Rampage 100, From the Pestilence 100, From the
  Barbarian Invasion 100, From the War with Pitax 100.
- Research into the Nature of Curses: 16 projects, 50 to 500 BP and 45 to 120 days, one per curse source (Armag, Bald Hilltop, Briar
  500/120, Candlemere, Davik Nettle, Ivar, Jenna Tannersen, the Defaced Sisters, the First Crown, the Everblooming Flower 200/90,
  the Hanvaki Family, the Scythe Tree, Tartuk, Tristian 300/90, Village on the Marches, Vordakai). They feed the curse-resolution
  events of An Ancient Curse.
- Advisor training (12 projects, 100 BP/20 days) and companion level training raise an advisor's stat; scouting projects (50 to
  100 BP/15 days) reveal places such as Arbor Rock, Hodag Lair, Old Mesa: location discovery is state the map check compares.
- Exclusive choices: Pillage the Temple of the Elk (10 BP/14 days) against Rebuild the Temple of the Elk (100/60, High Priest);
  Ezvanki's Offer (0 BP/7 days) and Agreement with Ioseph Sellemius (0 BP/7 days, sets "Unfair Prices").
- Known bug on the page: a project's buff does not show in the buff list but works (2.1.7b).

## Artisans

Nine artisans (Alchemist, Armorsmith, Enforcer, Exotic Smith, Jewelcrafter, Leatherworker, Shady Dealer, Tailor, and one more
the page lists after Tailor). Each: an errand unlocks the workshop, gift benchmarks (rewards at gift totals), tier unlock actions,
and one masterpiece item after a special quest. Output is random in the sense the page calls "item randomness"; `kingdom-artisan`
exists as a scenario. Not parsed further: the tier tables are long and the gift values are not needed for a sync test.

## Rows this feeds (see `walkthrough-fifth-pass.md`)

R22 and R23 below; R8, R9, R19.
