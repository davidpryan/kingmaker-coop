## 2026-12-08 — scenarios for chapter 6 of the web guides (the House at the Edge of Time, the First World; game chapter 7)

Eight new scenarios for the rows of `risks-late/ch6.md` (the walkthrough's "Sound of a Thousand Screams", which the game
numbers chapter 7; the game's chapter 6, the Cursed King, is another thread's). Each needs a fixture save and is SKIPPED
without it; none has run in the game:

- `ch6-house-phase` (items 1, 2): the House's two world states are the story flag `Phase`; `FogTransition` TOGGLES it,
  reloads the area's mechanics scene (`<Area>01_Mechanics` / `02_Mechanics`, thread `scenesets`) and teleports the party.
  One flip, back, two flips 3 s apart, and Phase set on the host with each copy reloading by itself; Phase, the scene list
  (`scenes-print expect-host`) and the step must agree on every copy.
- `ch6-house-mirrors` (items 11, 13): `MirrorOrder` 0 -> 1 -> 2 through the three mirror conversations, a wrong mirror and
  the null mirror resetting it to 0.
- `ch6-house-keys` (item 12): the Knurly Witch's and the Wriggling Man's conversations (keys, `KnurlyWitchState`,
  `WrigglingManState`, `CellarVisited`, the door, the fight they start) and the four key items given to the host's party.
- `ch6-house-companions` (items 3, 4, 5, 10): the trials' last conversations (Harrim back, Amiri lost with the fixture's
  flags, Jubilost by his quest flag) and Anoriel's hired replacements; party, roster and `TOF_Cleared_*` /
  `CompanionDiedInTOF` on every copy.
- `ch6-nyrissa-final` (items 9, 18): `NyrissaFinal_HATEOT_dialog` and `LanternKing_HATEOT_dialog` with the host's answers;
  the branch flags, `Chapter6_Finale`, quests and chapter on every copy. One branch per run (answer 0); the header says how
  to take the others.
- `ch6-house-bosses` (items 7, 8, 14): Wild Hunt Monarch and scouts, Vilderavn, Knurly Witch, Wriggling Man, Medusa
  (Wild Energies) and a lesser Jabberwock (confusion) spawned by blueprint name; ids, states, buffs and confusion agree.
- `ch6-firstworld-trials` (items 22-26): `Dialogue_Vidya`'s three random cue picks must be the host's, Kamala's skill
  checks the host's, `SuramgaminTestsPassed` and the crown flags equal.
- `ch6-downtime-kingdom` (items 20, 21): 180 kingdom days in two chunks after starting the First World events; day,
  unrest, stats and events equal. Stand-in place: no fixture sits in the capital with a kingdom at that point.

Game data behind them (blueprint dump read in the cloud, not run): `docs/research/house-at-the-edge-of-time.md`.
"Chaos/Lure of the First World" (item 21) are not kingdom-event names in the game's list; the no-rest Suramgamin trial
(item 26) was not found in the data. No sync code changed: reading `scenesets` and `repair`, a joined copy that
toggles Phase after the host's repaired value reached it would end on the other world state, but repair only follows a
state check difference, which comes after the copy's own (host-paced) cutscene step, and `scenesets` loads the host's
scene list either way; `ch6-house-phase` round 3 is there to show whether that holds in the game.
Tests: `Bot` and `Wiring` suites while writing; whole suite before the commit (count in the commit message).
