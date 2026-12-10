## 2026-12-10 — attack-wait (verify round 1, H4): the comparison pairs attacks of opportunity apart; the swing wait follows the host's real lateness

PC run q930005 (logs: project files `rerun886/triage2/logs/q930005-*`), scenario attack-wait, turn-based off:
`attack-log expect-agree 5` failed with "4 of 40 differ" and `attack-wait expect 0` with "5 host results came after
this copy rolled its own", timedOut 4.

What the logs show:
- **The 4 "differ" were a fault in the check, not in the game.** `attack-state` on the joined copy: replayed 40,
  outcomeDiffers 0. Every result taken from the host's dice came out as the host's result for that occurrence. The
  comparison (`AttackCompare`) put the host's attacks of opportunity and its swings of the same attacker and target in
  one queue, while the decision channel keeps them apart (`#aoo`). Two bursts of attacks of opportunity came in this
  fight (23:58:31 and 23:58:37), the two copies ran them in a different order from the swings, and 2 host attacks
  were never made on the joined copy ("unpaired host 2", "waiting 2"), so the later pairs were shifted.
  Fixed: the host's combat-log attack line marks an attack of opportunity (`Stat` "aoo", older copies ignore it) and
  the comparison pairs on the decision channel's own key.
- **The late swings were real.** Dog's first swing at 19.38 got the host's dice at 22.19 (2.8 s later). The joined
  player's own Vyleen swung at 23.99, 32.36 and 40.42, and the host's dice came 3.6, 3.1 and 3.1 s later. The wait
  was 1.5 s. It should have grown from the measured delay, but that is the 90th percentile of *all* results, and 40 of
  47 were already there (counted 0), so it stayed at 1.5 s. All four timed out and rolled their own dice, which
  differed from the host's.
  Fixed (`AttackWait.LimitFor`): the base wait is 3 s, or 4 s for a character this copy's player owns. That player's
  order reaches the host first, and only then does the host's character start it. The wait also grows with
  `HostLag.WaitForLate`, the 90th percentile over the results that were *not* there when asked, up to 5 s.
  `Harrim>edee3909#0` (22.42) rolled its own without being held at all. Its command type is not in the log, so it is
  left open; the PC rerun will show whether it happens again.
- Seen in passing, not changed: on the host, Vyleen (owned by the joined player) swung about 2 s after each of the
  joined player's orders 2, 3 and 4 arrived, and never for order 1, which was sent while paused before the second
  kobold existed on the host. The joined copy swung under order 1. That may leave the copy one swing ahead for that
  pair (review M5, "left open"). The longer wait keeps every swing on the host's dice either way. Pairing swings by
  order instead of by count would settle it, but that is a design change.

Tests: failing first. `AttackwaitTest.Q930005` replays the run's swing timeline (44 results: early, held, Dog and the
three Vyleen swings) through `AttackWait.Hold` and the store. With the run's rule it reproduces the failure (timedOut 4,
late 4); with the new rule, timedOut 0, late 0, used 44. Also `HostlagTest.Late` and the q930005 case in
`AttackrollTest.Compare`. `tools/test.sh` (whole suite) and `tools/build-mcs.sh` against the game's libraries
(coretypes ok) ran before the commit. Not run in the game yet. **PC rerun: attack-wait** (and, because the wait
changed, attack-agree, ray-wait and area-moving-target).
