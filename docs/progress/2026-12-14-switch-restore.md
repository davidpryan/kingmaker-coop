## 2026-12-14 — The bot's switch restore turned every switch off after the "switches" scenario

Nightly 2026-12-13, chunk q70d844631015: "switches" passed, then time-weather-leg failed ("C weather expect-host" with
"switch off", 1 write of the host's weather in 18 messages) and toggles failed ("H toggle-is ... FightDefensively on":
the client's toggle never reached the host). Both scenarios came right after "switches" in the chunk.

Cause (test bot, not the mod's sync): `TestBot.RememberSwitches` read `FeatureSwitches.Format()` and skipped every line
starting with "#". Since switches.txt schema 1 a switch at its default is written as "#~ name=value", so at "feature safe
on" nothing was remembered; at the following "feature all on" every switch was off and written as a plain line, so they
were remembered then, as off, and `RestoreSwitches` put them all back off at the next scenario's begin, on both copies.
"all on" also never turns the opt-ins on, so even without the restore they would have stayed off.

Fix: the memory is `src/Switchmemory.cs` (`SwitchMemory`, game-free): it takes every switch's own value from
`FeatureSwitches.All` + `OptIn`, whatever the file text. `tests/SwitchmemoryTest.cs` replays the switches scenario's
safe/all-on/put-back on the real `FeatureSwitches`: 6 of its 12 checks fail with the old reading, all pass now.
`tools/fullsuite/onepair.ps1` and `tablerun.ps1` also delete a left-over `switches.txt.before` when they copy the master
switches file (a before-file written by the old code holds every switch off and is put back at the next start).

Check added (every mistake becomes a check): `SwitchmemoryTest` in the suite.
Rerun on the PC: `switches,time-weather-leg,toggles` in that order on one pair (the order that failed).
Not run in the game.
