## 2026-12-08 — `build-party`: a party for a test copy that only has the main character

New scenario `tests/scenarios/build-party.txt`: recruits Valerie, Amiri, Linzi, Harrim and Ekun with the existing `recruit` action (the game's own Recruit action, no clicks), closes the
party screen, prints the party, and writes the fixture `party` (`# fixture: party` loads it). Each recruit also makes the host session write a "Coop sync" save (`Session.RequestHandoff`),
which the host loads. `PartybotTest` skips `build-*` scenarios (they keep the party on purpose: an undo would write a newer sync save without the companions).
Which companions can be recruited this early is a guess; a name the game cannot make answers skip or fail and the next line goes on. Not run in the game.
