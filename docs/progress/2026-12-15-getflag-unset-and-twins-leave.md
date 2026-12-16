## 2026-12-15 — expect-same = reads get-flag's "not set"; twins-taldor-leave's party difference is a suspected sync bug (host log needed)

PC fixture job 2026-12-15-build-fixtures3 (main 3627e180), twins-taldor-leave (table of 3; the second half ran for the first
time: earlier runs were PASS-SKIPS or failed at twins-link). Four FAIL lines, two causes.

### 1. `expect-same =` after `get-flag` of a flag that is not set (TEST-FAULT, fixed here)
Step 56 `expect-same = -> host '(no '=')', C1 '(no '=')'` (and C2). The area's exit trigger runs `LockFlag
KaessyQ1_CompanionsLeave` (areas dump, TaldorTower `DeactivateTrigger`), so every copy answered "story flag ... not set here",
which has no '='. The copies agreed; the comparison could not read them. The same pattern stands in 23 places in 14 scenarios
(hour-of-rage-late(-4), dlc2-*, ch7-prize-choice, ...): each fails the same way whenever its flag is not set on both copies.
- Fix: `src/Flagunset.cs` (game-free) owns get-flag's answer (the text is unchanged word for word) and lets `expect-same =`
  read "not set" as `(not set)`: two unset copies agree, set vs unset differ. `expect-min = n` is unchanged (an unset flag is
  still below any minimum, which hour-of-rage-late's `expect-min = 0 H` relies on). `tests/FlagunsetTest.cs`, 13 checks.
  The game part only calls `Flagunset.Answer` (members already used there: `UnlockableFlagsManager.IsUnlocked`,
  `GetFlagValue`). Check: the test itself; triage already labels the old line `expect-same-no-word`.

### 2. Kalikke stays in the party on both joined copies after the host's exit trigger (SUSPECTED SYNC BUG, not fixed)
Step 53 `expect-instep 120` after `goto-area home`: `story.levels host=9 here=14; story.party/roster differ;
party.Kalikke_Companion.* host=(none) here=...` on C1 and C2. What the joined copies' logs show (the host's log was not
brought back: the 3-table's host is not one of kc-test-a/b/c, and no host "twins-link" line is in bring-back.txt):
- Before the travel all copies agreed (`expect-same party` and `expect-instep 90` passed; joined party "Magus" only).
- After it the joined copies have `party Amiri,Harrim,Kalikke,Linzi,Magus,Valerie`, Kanerah gone from their reserve, and
  `story.party` = 81c934d3, exactly the host's value right after twins-link (with Kalikke). The host has 5 levels less
  (Kalikke is level 5) and no Kalikke in play.
- The trigger (areas dump): if `KaessyQ1_CompanionsLeave` is unlocked: LockFlag, `Unrecruit` Kalikke, `Unrecruit` Kanerah,
  `PartyMembersAttach`, then (04_GetTheDisk not completed) `RecruitInactive` Kalikke and Kanerah and `LinkDualCompanions`.
  The host ends with Kalikke out of play (RecruitInactive puts her on the remote list). The joined copies did attach the party
  and lost Kanerah from the reserve, so their trigger ran too [inferred]; Kalikke ended in play there. Unknown why: candidates
  are the order of Unrecruit/Attach on a detached unit, the twins' `UnitPartDualCompanion` swapping `IsInGame` back, or the
  mod's `scriptunits` hook on `RecruitInactive`. None is shown.
- The in-place story repair refused (`story.party ... in play here only: Kalikke`: it never removes a companion, by design,
  Storyfix) and three save asks (15:07:44, 15:08:09, 15:08:35 PC time) brought no save: no load is seen (the next checks
  still say "1 still settling", not ~100 as after a load). So the last resort did not run within 120 s. Unknown why: the host's
  log is needed (Resync cooldown, a cutscene or busy host refusing to save, or the ready save reused).
- No mod fix: the brief's rule is a failing fake-game test first, and the mechanism is not known yet.

Bring back from a rerun of twins-taldor-leave (job `bring_back` patterns, and the HOST copy's log too):
`twins|Kalikke|Kanerah|Unrecruit|RecruitInactive|scriptunits|asked for a fresh save|asked again|Resync|save for|handoff|kept ready|loaded|story.party|party-print|cutscene`,
plus the state dumps (`logs/state/`) and `diff-*.txt` of all three copies at the failure.

Ran: FlagunsetTest + BotTest; full preflight (gamelibs, real build) on twins-taldor-leave 0 findings; whole suite (see the commit).
PC: rerun twins-taldor-leave (fixture wildcards-taldor, table of 3) with the bring-back above; the 13 other scenarios with
`expect-same =` after get-flag need no rerun for this alone.
