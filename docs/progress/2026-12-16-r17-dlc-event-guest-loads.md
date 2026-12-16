# 2026-12-16 r17: dlc-event-guest's "kingdom-loads at-most 1" counted its own catch-ups (TEST-FAULT)

PC job 2026-12-16-r16-rerun (main 22f9f782), q10b0a9281001, step 293 [dlc-event-guest:95]: `C kingdom-loads at-most 1 -> 5 since
the mark; saves loaded 17, kingdom holds 0`. PR 1111's day-50 start held: the host reached kingdom day 255 and both copies'
kingdom-stats read day 255; every step before passed (92/1/0).

Cause: the mark stood before the event start and five runs of days, all outside the kingdom screens (no kingdom-enter). There
kingdomhold holds nothing (it holds only while the host is in the screens, Session "the host in the kingdom screens"), and a new
day's events and finished list are not copied in place (KingdomPatch: plain values and stats are; events, regions only with the
host's save). So each change brings the host's save once, by design. The joined copy's log shows one load per run of days
(loading started at 10:21:57 and 10:22:26 for the first two runs of 50, 10:23:07 and 10:23:51 for the next two; PC time), not
repeated loads of one state. Not a sync bug.

Fix: a mark before each change and `at-most 1` after its expect-instep (event start, 50, 50, 50, 50, 5); a second load for one
change (a reload loop) still fails. Header's Passing line says so.
Check: scenariolint kingdom-visit-loads now also counts changes outside the kingdom screens (a run of changer steps with no other
step between counts once); three selftest cases; it flags main's dlc-event-guest ("6 changes") and nothing else on main.
Tests: whole suite (see the PR); preflight --changed with the game's dlls 0 findings; datacheck clean. Not run in the game.
PC rerun: dlc-event-guest. Bring back: `kingdom-loads|kingdom-days|kingdom-stats|loading started|GameOver|host's save` of both copies.
