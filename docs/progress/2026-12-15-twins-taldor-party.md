## 2026-12-15 — twins-taldor-leave: a twin in the party first, a named way out of TaldorTower, owners given back after the backup

PC fixture job 2026-12-15-build-fixtures2 (main 96349634), twins-taldor-leave FAILED (40/3/14):
1. `H twins-link -> fail: linked, but neither twin is in the party ... (to make room Tristian went to the reserve; Kalikke:
   made as the recruit-companion cheat does, then the game's Recruit action; ...) twins active Kalikke party none`.
2. `H goto-area home -> skip: no trip was made from here` (the fixture wildcards-taldor is a NEW GAME preset save already in
   TaldorTower), which skipped the whole second half; the earlier PASS-SKIPS runs were hollow for the same reason.
3. `always H assign Amiri H -> fail: no party member 'Amiri'`: the answer had sent the companions away, and the assign lines
   ran before the backup brought them back.

Causes (scenario/bot faults, not sync bugs). 1: the game's Recruit (IL 2.1.7b: more than 6 in PartyCharacters after the
recruit puts the newcomers in the reserve and opens the party screen) left Kalikke out of the party although twins-link
had sent one member away; why one was not enough on the preset's party is a [guess] (the run did not print the party
count). twins-link now sends as many members to the reserve as needed (`Dualowner.MembersToReserve`, tested), prints the
party count after the recruit, and brings Kalikke from the reserve into the party when the recruit left her there. The
scenario then checks `retry 60 H|C* party-has Kalikke|Kanerah` before it relies on a twin (rule 2: make what you need).
2: the return leaves by name (`H goto-area OlegsTradingPost_Enter`, then `retry 120 C* expect-with-host`); that any area exit
runs TaldorTower's DeactivateTrigger is a [guess]. 3: the `always` assigns come after the backup load.
Check: scenariolint rule `home-without-trip` (`goto-area home` with no trip before it in the scenario and no `H need trip`).
Game members: Player.PartyCharacters/RemoteCompanions/AddCompanion/RemoveCompanion (already used, verified), Recruit's cap
of 6 (IL, read 2026-12-15). Not run in the game. Rerun on the PC: twins-taldor-leave (3 copies, fixture wildcards-taldor);
also twins-switch and twins-switch-4 (twins-link changed). Bring back the twins-link answer line and the party-print lines.
