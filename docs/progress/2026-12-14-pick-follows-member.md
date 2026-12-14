## 2026-12-14 — ch5-dream-party: "{name}" of a pick was a party index; it now follows the picked member

PC rerun round 4 (job 2026-12-14-rerun-round4, main 40acee6f, q31f34fd21004, table of 3): after the restore,
`H owner-is 2 C2 -> fail: Harrim is controlled by Pe01780a4, not C2`, then `C2 move {cut} 2 0 -> fail: Harrim does not belong
to this player`. Round 3 passed the same step when the party had three members.

Cause (scenario/bot fault, not sync): `pick` stores the chosen member's party INDEX as `{name}` (src/TestBot.cs). The party
screen took the member out and back in; the member that comes back stands at the end of the party, so with four or more members
index 2 named another member (Harrim, whose controller was C1 here: Pe01780a4 is the copy that rejoined as C2 in round 2, so the
letters differ between runs). The step asked about the wrong member. Read from the code and the two runs; the reorder itself
(back in = last) is [guess] from the result, not read in the game's IL.

Fix: `{name}` is now the picked member's index in the party as the line runs (unit id kept at the pick; game-free rule
`src/Pickfollow.cs`, `tests/PickfollowTest.cs`); a member out of the party keeps the picked index as before (`{name.name}` finds it
in the reserve). This covers every scenario that uses a pick after a party change: a lint draft found 17 such uses in 10 more
scenarios (party-ask, party-ask-4, quest-party-gate, story-guest-leaves, pet-rejoin, party-notes, jaethal-quest-needs-party,
gate-area-needs-companion, ...), so the bot is fixed instead of each scenario. ch5-dream-party's C2 lines name the member
(`{cut.name}`), which does not depend on C2's own party order.
Check: PickfollowTest (4 cases) and BotTest's pick checks; no lint rule is needed any more (the class is gone in the bot).

Ran: PickfollowTest, BotTest; scenariolint 0; whole suite (see the PR). Not run in the game.
Rerun on the PC: ch5-dream-party (table of 3); also party-ask-4 and quest-party-gate if a table run is due.
