## 2026-12-08 — Read-only bot words and scenarios: throne room, ambush waves, siding choice

Three COVERAGE rows had no scenario and no way to read the real state. Added three read-only bot words, each in its own
partial, and one scenario per row. Nothing ran in the game; the fake-game suites `Bot` and `Partybot` pass (164 checks,
partial run, not the run before a commit). The real build (`tools/build-mcs.sh` against the game's dlls) compiled and ended
`coretypes: ok`.

- `throne-state [parts]` (`src/Game/GameBridge.Botthrone.cs`, scenario `throne-witnessed.txt`): kingdom day,
  `LastRavenVisitDay`, active unfinished events that are not planned and whose blueprint has `NeedToVisitTheThroneRoom`
  (what the raven screens test), pending and planned counts, flags holding Throne/Coronation/Witness.
- `ambush-state [mark]` (`src/Game/GameBridge.Botambush.cs`, scenario `ambush-wave.txt`): script zones (active, once-only,
  occupied by the game's own inside set), living hostile units, how many stand inside a zone, and the units new since a mark.
- `siding-state [parts]` (`src/Game/GameBridge.Botsiding.cs`, scenario `siding-choice.txt`): flags holding Side/JaethalQ3/Enneo
  (`PlayerChoseJaethalSide`, `PlayerChoseEnneoSide` exist in the blueprint list), each party member's faction and
  hostile-to-player state, living Enneo units.
- Dispatch: three one-line additions after the `botrisk` line in `GameBridge.cs`.

Guessed, not read: the game has no "witnessed" member (none in the IL), so `throne-state` prints what the game does keep;
which dialogue sets the two PlayerChose*Side flags is unread; `ambush-wave` stands a bot spawn in for a zone's own spawn
action, so it does not show that a real zone's wave reaches player 2. Still not covered: player 2 standing in the throne
room alone (needs a chapter 3-4 save). Open PRs checked: none touches these rows or file names. The full suite was not run.
