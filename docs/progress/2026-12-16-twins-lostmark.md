## 2026-12-16 — twins-taldor-leave: a companion in the host's party AND on its lost list; its save cannot carry that (src/Lostmark.cs)

PC job 2026-12-16-rerun-round10b (main b891e99f), twins-taldor-leave (table of 3) step 53 `expect-instep 120`: third run with
Kalikke (level 5) in play on both joined copies and not on the host. Label: **SYNC-BUG** (the last resort cannot mend it).

What the full logs show (host kc-test-c, joined a/b):
- The earlier reading "joined copies never loaded one" was wrong: each joined copy loaded the host's arrival save (19:17:26) and
  all three resync saves (19:17:56, 19:18:24, 19:18:50 PC time), each "SHA-256 is the host's", and after each load the next check
  still had `story.levels host=9 here=14`, story.party and story.roster different, Kalikke's party.* keys here only.
- The host's own `party-print` after the failure lists Kalikke in its party (PartyCharacters) on every copy, yet the host's
  story.party (ControllableCharacters) leaves her out and its story.roster differs too: on the host she is in PartyCharacters
  and on the lost list (ExCompanions). [inferred from the keys: roster tokens mark ExCompanions; Controllable leaves out lost ones]
- [IL, 2.1.7b] Player.AddCharacterToLists keeps a lost unit out of ControllableCharacters; Player.PostLoad rebuilds ExCompanions
  `.Except(PartyCharacters).Except(DetachedPartyCharacters).Except(RemoteCompanions)`. So any load of the host's save takes the
  mark off and puts her in play: the save, the mod's last resort, can never make the copies equal.
- How the host's exit trigger (Unrecruit Kalikke/Kanerah, PartyMembersAttach, RecruitInactive, LinkDualCompanions, with the
  companions detached by the KaessyQ1_CompanionsLeave cutscene) leaves her in both lists is [guess] (Unrecruit on a detached
  member, then the attach); not needed for the fix.

Fix: the roster repair (Storyfix.PlanRoster) no longer refuses a companion the host has in its party and lost while this copy
has it in the party and not lost; it marks it (`RosterPlan.Mark`, rule in `src/Lostmark.cs`) and GameBridge.Repair.cs
RepairRoster adds it to ExCompanions and calls Player.InvalidateCharacterLists (both IL-verified), behind the existing
`repairroster` switch. The party and levels repairs then find nothing left. A host lost companion out of its party is
still refused (its save carries that).

Tests: `tests/LostmarkTest.cs` (rule, plan, and a host + three joined flow on a fake game whose load applies Player.PostLoad's
rule): without the fix it gives exactly the run's picture (`story.levels host=9 here=14`, 9 loads on 3 copies, never in step);
with it in step, 0 loads. Twin `lostmark_never` caught. Storyfix, StoryfixFlow pass. Replay corpus 8 recordings, 0 changed.
Real build + coretypes ok. Whole suite: in the PR. Not run in the game.

Check added: none of the scenario kind (not a set-up fault). Lesson class: "a state the game's PostLoad changes cannot travel by
save" (class 16/17 family): when a host-save loop repeats with the same keys, compare the host's live lists with what PostLoad keeps.

PC rerun: twins-taldor-leave (fixture wildcards-taldor, table of 3). Bring back (host and joined logs):
`put back on the lost list|story.roster not corrected|story.party not corrected|story corrected in place|save ask|State check: .*Kalikke|party-print|twins-state`.
