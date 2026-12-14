# 2026-12-14: reports and attack-wait after the PC rerun of 2026-12-13

The rerun (job 2026-12-11-combat-reports-attackwait with 2026-12-13-verify-combat-raywait, main 367697eb, windowed copies at
a normal frame rate, bad-link lag for attack-wait) still failed both scenarios; ray-wait passed. Read from the copies' logs
and recordings (local only).

## attack-wait: one late host result (Dog)

- The host's Dog (owned by the host) got a new order at host 96.45 s, walked from the kobold that had just died to the
  300 hp one, and swung at 101.59 s (5.1 s). This copy got the same order at client 94.88 s and its Dog was at the target
  first: the swing timed out ("no host dice for Dog's swing ... after 4.2 s"), rolled its own (20=4, miss), and the host's
  hit (20=11) came at 100.30 s and was dropped as late (lateDiffers 1).
- Fix (src/Attackwait.cs): a swing of a character this player does not own waits `OthersSeconds` (10 s) instead of
  3 s grown with the link. Its owner's copy decides when it lands; if that copy gives up the swing, its next order replaces
  the command here and nothing is rolled. This player's own characters keep the 4 s wait (grown with the link, up to 5 s).
  Rays and touch spells use the same limit.
- Test: AttackwaitTest Q20261213 replays the timing: with the run's 4.2 s the swing timed out, with the new wait it is
  released by the host's result 6 s after it asked.

## reports: two state hash differences, both per-copy fields

- Party: Amiri's Fatigued (after her rage) differed only in `m_Context.m_SharedValues[2]` and its parent context's (host 10,
  here 12); `m_EndTime` was the same. Slot 2 is AbilitySharedValue.Duration (3 is DurationSecond), read by
  ContextActionApplyBuff only when it puts the buff on. Each copy worked it out from its own rage; the end time is the
  host's. New rule `BlankAt("m_SharedValues", 2, 3)` (a new rule kind: array items at these indexes read as null); the
  other slots stay compared.
- Area: three map objects differed only in `WasHighlightedOnReveal` and `m_IsRevealed` (host true, here false). IL: set by
  FogOfWarController.Tick and the reveal highlight, each copy's own fog of war. Dropped (m_IsRevealed only in
  MapObjectEntityData; units' did not differ).
- Test: StateHashTest RunR1213.

## What ran

- The new checks failed first (5 FAIL in StateHashTest and AttackwaitTest), then passed.
- Whole suite: 10093 ok, 0 failed. tools/cloud-check.sh: ok (suite shards 0 FAIL, preflight ok, replay corpus 8 recordings 0 changed, savemodel 42 saves ok; fixture audit left out as before). Real build (tools/build-mcs.sh on the game libraries): coretypes ok.

Not shown in the game yet: needs a PC rerun of reports and attack-wait.
