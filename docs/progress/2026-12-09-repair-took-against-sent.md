# 2026-12-09: a correction in place is judged against what the host sent

Thread "Kingdom system tests". PC run of kingdom-long on main 40daf6a (pair): 15 of 17 passed; steps 163 and 170
failed with only `kecon` differing on the joined copy, and no correction attempted after step 150.

Cause: the joined copy judged each correction against the host's latest summary. While the host passed kingdom days,
that summary had already moved on, so every correction looked failed, the two tries ran out, and once automatic
reloads had stopped (three reloads) nothing corrected the kingdom any more.

Fix (src/Session.cs): the host's repair answer carries its own value of each key at the time the detail was taken
("was.<key>"). A correction equal to that value took: the key gets its tries back, and when all took the 30 s give-up
starts again. The next difference is a new one and is corrected again in place.

The 4-copy failures of the same morning (kingdom-table "print off", host activity '') were the PC's copies c and d
running with every switch off (fixed on the PC); not a mod bug.

Ran: new Loopback check (failed before the fix: 14 asks, 1 load); real build coretypes ok; whole suite, count in the
commit. Not yet run in the game.
