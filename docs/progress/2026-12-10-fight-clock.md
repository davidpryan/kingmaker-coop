# 2026-12-10 Fight clock: a joined copy's clock follows the host's into a fight after a rest or journey

Verify round 1 (PC `local\triage2`, a build with #928 and #929) failed camp-watch, rest-encounter, rng-gens and
ch1-thylacine-fork the same way: `story.hours` host 14-20 h, joined copy about 12.1 h, during the fight that starts
right after the host's rest (camp attack) or map journey (world-map encounter). #929's ambush announcement itself
worked (camp-check passed on both copies).

Cause (logs and IL): `RestController.TryRollRandomEncounter` advances the host's clock by `TimePassedBeforeEncounter`
(1-7 h) itself before the attack [IL 2.1.7b]; a journey moves it too. The joined copy neither rested nor travelled.
The save that carries the time cannot be made in a fight, the state check's `RepairHours` refuses outside ordinary
play and in a fight ("not in ordinary play on both copies (host Pause, here Pause)"), and ClockJump covers at most an
hour. So the clocks stayed hours apart for the whole fight (thylacine: still after clear-enemies).

Fix (switch `fightclock`, client): `camp.units` and `map.encounter` carry the host's game time (`ticks`); the joined
copy sets its clock forward to it once it is in the fight's area (`src/Fightclock.cs`, `GameBridge.Fightclock.cs`):
forward only, more than a minute and at most 72 h, not in turn-based combat, not across a kingdom day this copy has
not had. `Game.AdvanceGameTime`, as RepairHours. camp-stats and encounter-stats show the counts. An older host sends
no time: nothing changes.

Ran: `tools/test-quiet.sh` (whole suite, 9590 ok, 0 failed) and the real build `tools/build-mcs.sh` with the game libraries (`coretypes:
ok`). Not yet run in the game: reruns camp-watch, rest-encounter, rng-gens, ch1-thylacine-fork. Look for "this copy's
game clock set forward" in the joined copy's log and the `expect-instep` steps in the fight passing.
