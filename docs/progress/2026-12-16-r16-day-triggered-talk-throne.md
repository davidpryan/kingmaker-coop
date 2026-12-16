# 2026-12-16 r16: day-triggered-talk redesigned around a throne-room visit (TEST-FAULT, redesign)

The old scenario passed a kingdom day on the chunk's early save and waited for a conversation the day never queued (hollow in
hollow68, an honest FAIL since). Lead's call: test the talk that comes with a throne-room visit instead.

New flow (fixture ch3-capital: grown barony, stone capital): `H kingdom-event start StabilityRankUpto2` (NeedToVisitTheThroneRoom
true, an advisor's audience, dialog Stability_Rank2; kingdom dump), both copies' `throne-state` must list it as waiting, the party
goes to the throne room (`goto-area CapitalThroneRoom_Stone_Enter|CapitalThroneRoom_Stone_Throne|Capital_Enter`, names from the
scene tour and blueprint-names.tsv; datacheck finds them), `retry 90 H dialog-state open`, same cue on the joined copy, the
joined player answers until it closes, then the event list and the state check must agree. The always lines go home and load
the backup. scenariolint known.txt: the dialog-order entry moved with the line (the opener is the visit).

Verified: NeedToVisitTheThroneRoom and the raven screens' test (IL 2.1.7b, as GameBridge.Botthrone.cs); the event's fields and its
EventAISolution dialog (kingdom dump); the throne room's enter points (scene tour). GUESSED: that the visit opens the talk by itself.
No game code was found that starts an event's dialog on arrival (only Kingdom.AI.HeadlessDialog runs such a dialog, for the AI);
if nothing opens, the scenario FAILs at `dialog-state open`, and that is the answer to bring back, not a set-up fault.
Not run in the game. PC rerun: day-triggered-talk. Bring back: `throne-state|dialog-state|kingdom-event|goto-area|fixture-dialog-close`
lines of both copies.
