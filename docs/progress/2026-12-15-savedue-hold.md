## 2026-12-15 — dlc2-hire-4: no automatic resend for what a due hand-over save carries (src/Savedue.cs)

PC nightly 2026-12-15 (job nightly2, main 96349634, qd00376551026, table of 4): `expect-instep 120` after the three
`H party-add Dlc2c<n>` passed on C1, C2 and C3 ("in step, 80 values") but each had `RESYNCED: 1 automatic resend (units, xp, eq
for units.oneSided, party.CustomCompanion~6bb755d6.dead/level/xp/pos/damage)`. The same one hired character on all three.

Reading (from the code, not from a log; the run's logs were not brought back): each `party-add` asks for a save for everyone
(GameBridge.BotParty `RequestHandoff`). That save waits for MinHandoffGapSeconds (20 s) after the hire's own save and for
every copy to finish loading that one. The host keeps sending state checks every 5 s meanwhile, so the new party member
showed on the host only in three checks in a row (AutoCatchUpChecks) and each joined copy asked for a resend of what the
save on its way carries. Class 18 of docs/sync-lessons.md (a deliberate, temporary difference counted as drift). Label:
SYNC-BUG on the state-check side (the save carries the change; the check misread the wait), **guessed** until a log shows the
DESYNC line before the host's "Saving for the others: the test bot added Dlc2c..." line.

- Host: while a hand-over save is settling or being written, its state check carries the report-only key `info.save.due`
  ("all" or the players it is for). Copy of the summary only then; the sampled summary is untouched.
- Joined copy: no automatic resend while the key names it, at most `Savedue.MaxHoldSeconds` (45 s) from the first such check;
  a save refused for longer (a fight) gets the resend as before. One log line per hold.
- SavedueTest (host and three joined): fails without the change (1 resend on each copy), passes with it; the bound is checked.
  Twin `savedue_never_holds` caught.

Ran: Savedue, Tablehold, Resyncparts suites; mutation twin; replay corpus 8 recordings 0 changed; whole suite (line in the PR).
Not run in the game.
PC rerun: dlc2-hire-4 (table of 4). Bring back each joined copy's "DESYNC" and "a save for this copy is due" lines with their
times and the host's "Saving for the others" lines around the party-adds.
