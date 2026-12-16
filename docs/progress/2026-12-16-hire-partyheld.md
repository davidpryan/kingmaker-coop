## 2026-12-16 — dlc2-hire-4: a member missing from play here is story.party's, not a units resend (src/Partyheld.cs)

PC job 2026-12-16-rerun-round10b (main b891e99f), dlc2-hire-4 (table of 4, host kc-test-d) step 49: third run in a row with
`RESYNCED: 1 automatic resend (units, xp, eq for units.oneSided, party.CustomCompanion~741c2f18.*)` on C1-C3. Label: **SYNC-BUG**
(the resend path counts a story.party difference as a units drift); the reason the save leaves the hire out is still open.

What the full logs show (joined copy a; b and c the same):
- Each hand-over save ("Saving for the others: the test bot added Dlc2c<n> to the party", 19:26:27, 19:26:51, 19:27:14 PC time)
  was loaded 4 s later on every joined copy ("SHA-256 is the host's"). So Savedue's hold had nothing to hold: no save was due
  long enough, which is why no "a save for this copy is due" line came (PR 1067 is not wrong, it does not apply here).
- **The hire was in the save, but not in play after loading it**: story.roster agreed (the unit exists), yet after each load
  `story.levels host=17/18 here=15`, story.party differed, units.oneSided `host only: CustomCompanion` x2 then x3, and the hire's
  party.* keys were host-only. The in-place party repair (RepairParty, BringPartyIntoPlay) made at 19:26:24 was undone by the
  next load. Why the host's save loads with the hired character out of play (IsInGame false, or detached) is **unknown**:
  [IL] m_IsInGame is a [JsonProperty] of EntityDataBase, so the plain field travels; something on load changes it.
- At 19:27:42 the story repair put them in play and, at the same check, the third check in a row started the units resend;
  the session logged "DESYNC recovered ... after the host resent units".

Fix (class, not instance): while story.party differs, the party.<who>.* keys of members the host has in play and this copy has
not, and units.oneSided when it counts only host units and no more than those members, do not start an automatic resend, for
at most `Partyheld.MaxHoldSeconds` (60 s); one log line per hold. The here-side half of this rule already stood in
GameBridge.Onesided.cs ("who is in the party is story.party's"). Keys are still counted, reported and seen by expect-instep.

Tests: `tests/PartyheldTest.cs` (rule; host + three joined on the hub): without the fix 1 resend on each joined copy, as in
the run; with it 0, in step after the story repair; a repair that never comes still gets the resend after the hold. Twin
`partyheld_never` caught. Replay corpus 8 recordings, 0 changed. Real build + coretypes ok. Whole suite: in the PR.
Not run in the game.

Open (needs the game): why a load of the host's save leaves a hired character that is in PartyCharacters out of play.
PC rerun: dlc2-hire-4 (table of 4). Bring back the four copies' state dumps at the end (logs/state/) and these lines:
`left to the story repair|DESYNC|story corrected in place|brought into play|not corrected in place|State check: .*CustomCompanion|Saving for the others|host's save loaded`.
Adding a bot step `C* party-inplay Dlc2c1` (IsInGame, IsDetached, lists) after the first load would settle it; not added here.
