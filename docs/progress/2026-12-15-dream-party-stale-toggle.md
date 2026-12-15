## 2026-12-15 — ch5-dream-party: the restore toggled the wrong member out (stale "{cut}" index); a member out of the party is its name now

PC rerun 2026-12-15 (job rerun-round6, main 24a69391, qda69da901002; nightly q3f531f0b1028 the same): `H owner-is 2 C2 -> fail:
Harrim is controlled by Pef486276, not C2` and `C2 move {cut.name} -> no party member 'Amiri' (Amiri is in this copy's reserve)`.
Pef486276 is a player id (C1's or the host's; Harrim was not C2's), not a stale id from an earlier session.

Cause (bot and scenario, not a sync bug): the joined copies' logs show the host's party after the cut "Vyleen, Valerie, Linzi,
Harrim, Ekundayo" (Amiri out) and after the "restore" "Vyleen, Valerie, Harrim, Ekundayo": the restore took Linzi out instead of
bringing Amiri back. `{cut}` follows the picked member only while it is in the party (PR for round 4, src/Pickfollow.cs); out
of it, it fell back to the picked index 2, which was Linzi by then. So the restore's `H party-screen toggle {cut}` toggled Linzi.
Every check after it agreed on every copy (expect-same passed) because the host itself had the wrong party. The earlier guess
(2026-12-15-dream-party-member-out-of-play: IsInGame false after ReInitPartyCharacters) is not needed to explain the run.

- `Pickfollow.Index`: a picked member out of the party stands for its name (`party-screen toggle` finds it in the reserve; a
  party-only action fails naming it). A name with a space keeps the old index. PickfollowTest +5 checks.
- `party-screen toggle <member> [in|out]`: the toggle fails at once when it would go the other way (`Pickfollow.ToggleWay`).
  ch5-dream-party and forced-party-two (same pattern) say `out` on the cut and `in` on the restore.
- Checks: scenariolint `toggle-way` (an H toggle of the same member again without in/out; 2 selftest cases; flagged
  forced-party-two:43, fixed); triage label `member-in-reserve` (setup) for "in this copy's reserve" and a wrong-way toggle.

Game members: Player.PartyCharacters (UnitReference.UniqueId), as elsewhere in GameBridge.BotParty.cs (compiled in the real build).
Guessed: nothing new.
Ran: PickfollowTest; scenariolint 560 files 0 findings, selftest 0 wrong; triage selftest 0 wrong; real build (build-mcs,
coretypes ok); whole suite (line in the PR). Not run in the game.
PC rerun: ch5-dream-party (table of 3), forced-party-two. Bring back both `party-screen toggle` lines and the `owner-is {cut} C2` line.
