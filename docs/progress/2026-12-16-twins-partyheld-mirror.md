## 2026-12-16 — twins-taldor-leave: a member in play HERE and not on the host is story.party's too (Partyheld, mirror case)

PC job 2026-12-16-rerun-round11 (main 3ed859bc), twins-taldor-leave (table of 3) step 53 `expect-instep 120`: PR 1078's roster
mark worked as meant ("put back on the lost list as on the host ... Kalikke", then "story corrected in place: story.levels,
story.party, story.roster" on both joined copies at 21:22:57.12 PC time), but 8 ms earlier the same check's three-in-a-row
count started a units resend for Kalikke's party.* keys (`host=(none) here=False|5|15000|...`), and that resend was logged as
the mend ("RESYNCED: 1 automatic resend ... party.Kalikke_Companion.dead, ...level, ...xp, ...pos, ...damage, ...door").
Label: **SYNC-BUG (in the catch-up's bookkeeping)**; the copies were never apart after the story repair.

Why Partyheld (PR 1081) did not hold: it looked one way only. It covers party keys of members the host has in play and this
copy has not (dlc2-hire-4). Here the keys were here-only: Kalikke in play on the joined copies and lost on the host. Lostmark
does not leave keys one-sided after its mark (the next check was in step); it is the window before the mark.

Fix (`src/Partyheld.cs`): `ExtraHere` (members with party.<who>.dead here and not on the host) is covered like `MissingHere`
while story.party differs, with the same 60 s bound; "here:" entries of units.oneSided count against it as "host:" entries
count against the missing ones. The held line now reads "party member(s) in play on the host or here only".

Tests: `tests/PartyheldTest.cs` + HereOnlyRule (6 checks) + the mirror flow (host and three joined, repaired and never
repaired); before the fix 5 FAIL (keys not covered, 1 resend per joined copy), after 0. Twins `partyheld_never` and the new
`partyheld_no_mirror` both caught. Replay corpus: 8 recordings, 1 changed by "handling Hello took 53 ms" timing lines only.
Whole suite: `test-quiet: 10595 ok, 0 failed, exit 0, 284 s`. Not run in the game.

Check added: none of the scenario kind (a sync-side bookkeeping gap, not a set-up fault).

PC rerun: twins-taldor-leave. Bring back (all copies): `left to the story repair|put back on the lost list|story corrected in place|DESYNC|RESYNCED|State check: .*Kalikke`.
