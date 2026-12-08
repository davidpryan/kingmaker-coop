## 2026-12-08 — deaths reach sleeping creatures on a joined copy (switch sleepdeath)

The PC run of `book-chain-checks` (PR 677) ended 46/1: "units.dead: host=4 here=0". The logs (both copies' diff
reports) show the deaths were sent: after the host's save of ArmagsTomb_Level2 (the book event's failed check teleports
the party there), the joined copy logged "Killed Barbarian Archer / Barbarian / Cleric of Gorum / Barbarian to match the
host (dead there for good, alive here)" every 5 s, and the four stayed alive. Not a counting difference (PR 655's
summon filter does not touch `units.dead`), and both copies' `onlyHost`/`onlyHere` were 0: the same four units, dead on
one copy only.

Cause, from the 2.1.7b IL: `UnitLifeController` ticks only `Game.State.AwakeUnits` (`TickSleeping` false), and
`SleepingUnitsController` puts a unit in the fog of war, out of combat and without orders to sleep. The joined copy's
`GameHelper.KillUnit` (ForceKill) on such a unit is never settled until the party walks near.

Fix: new client switch `sleepdeath` (on). In the snapshot's dead branch (`GameBridge.cs`), a unit asleep here is woken
for 2 s (`AwakeTimer`) so the game's own tick runs the death, and a non-party unit is set dead at once, as `pausedeath`
does while paused. Rule in `src/Pausedeath.cs` (`WakeToDie`, five-argument `DeadNow`), tests in `PausedeathTest`, two
mutation twins. Bot: `kill-enemy <member> hard asleep` kills the nearest sleeping enemy. Scenario `sleep-death`.

Not run in the game: whether the woken unit's tick runs `OnUnitDeath` (corpse, loot) as for a paused one, and whether a
unit spawned 60 m away falls asleep (the scenario's guess). Next: rerun `book-chain-checks` with this PR and PR 677, and
`sleep-death`.

Tests: whole suite (see the PR), `tools/build-mcs.sh` against the 2.1.7b libraries: compiled, `coretypes: ok`.

PC run (main + PR 677 + this PR, same day): `book-chain-checks` 47/0, the units.dead difference gone; the joined copy
logged "set dead at once: it is asleep here" for the four vandals. `sleep-death` 4/1: the spawned enemy did fall asleep
(30 m away), but the host's own `cleanup` then waited 15 s on a sleeping enemy whose ForceKill its game never applied.
The bot's cleanup and `kill-enemy` now wake a sleeping unit they kill too (same `AwakeTimer` step). Rerun on the PC
(head 3aef59a): `sleep-death` 5/0, the host's cleanup "killed 0", no "deaths not applied".
