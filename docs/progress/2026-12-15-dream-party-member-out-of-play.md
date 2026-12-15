## 2026-12-15 — ch5-dream-party: "no party member 'Amiri'" on C2 after the restore; the failure now says which list holds her

PC rerun 2026-12-15 (job rerun-round5, main 37390a8d, q94663c491007, table of 3): after PR 1041 the restore part ran for the
first time with the right member. Every step up to the last order passed: both `expect-same party 3` (Player.PartyCharacters
and the reserve, on every copy), `expect-instep 45`, `owner-is {cut} C2`, `expect-same party: 1`. Then `C2 move {cut.name} 2 0`
-> "fail: no party member 'Amiri'". Triage called it fixture-missing-member; that is wrong: the pick found Amiri on the host.

Read from the code and the 2.1.7b IL (not from a log; the chunk's .out is all that came back): the bot's member actions look
only in Player.ControllableCharacters (GameBridge.BotUnit), and the game puts a party member there only when it is in the game
and not detached (Player.AddCharacterToLists). `Player.ReInitPartyCharacters` (the joined copy's way to take the host's party,
ApplyHostParty) calls `RemoveCompanionInternal(unit, stayInGame: newList.Contains(unit))`, so the cut set Amiri's IsInGame false
on C2, and `AddCompanion` on the restore does not set it back. Only the story screen's finish does (`PartyselAfterDone` ->
`BringPartyIntoPlay`, when the host's players.party.done carries finish=1). [guess] that this finish did not run on C2 or did
not take; the run cannot say which.

- `no party member 'X'` from a member action now says when X is in this copy's party list but out of play (IsInGame false,
  detached) or in the reserve (game-free `src/Memberwhy.cs`, `tests/MemberwhyTest.cs` 7 checks; game part
  `GameBridge.BotMemberWhy`). `TestBot.DeadEnd` no longer calls that "not in the save".
- Triage: label `member-out-of-play` (class unclear, before fixture-missing-member), selftest line added.
- No scenario change and no sync change yet: the candidate fix (players.party.done carries the host's in-play list and a
  joined copy brings those members into play whatever the finish flag says) waits for the rerun's evidence.

Ran: MemberwhyTest, triage selftest 0 wrong; real build (build-mcs, coretypes); whole suite (line in the PR). Not run in the game.
PC rerun: ch5-dream-party (table of 3). Bring back C2's FAIL line (now with the reason) and C2's log lines with "the host's
party" ("is on this copy now", "from a story party screen is on this copy", "not all of it in play") around the two party changes.
