# 2026-12-14: attack-wait after the round-2 PC rerun: an attack that moves to another target

Job 2026-12-14-rerun-round2 (main 002dd67a, with PRs 992 and 1010): reports PASS, ray-wait PASS, attack-wait FAIL (2 host
results late, both Vyleen's, the joined player's character). Read from the joined copy's log and both recordings (local).

- The joined copy's AI sent Vyleen's attack at the first (18 hp) kobold. When that kobold died on the joined copy, her
  command went on at the second kobold: [IL 2.1.7b] UnitAttack.UpdateTarget takes another enemy from the group's memory
  when the target is dead (or out of reach in a full attack) and stays in the same command, so OnLocalRun never sees a new
  order and nothing was sent. On the host her command had ended; the host does not run her own AI (she belongs to the
  joined player), so she stood still. The joined copy's swing at the second kobold waited 5 s, rolled its own, and the next
  order (sent only after that) made the host swing 2 s later: late #0, and #1 the same way 11 s later.
- The first rerun's Dog (2026-12-13) was the same: its swing at the 300 hp kobold was held from before the host's order
  for it arrived, because the joined copy's Dog had moved its attack there by itself.
- Fix (src/Attackwait.cs `SendRetarget`, src/Game/GameBridge.Attackwait.cs `AttackRetargetCheck`): the UnitCommand.Tick
  hook notes each attack's target when it first sees the command; when the target changes, the copy that decides the
  attacker's orders (its player's character, or the host for the units the host decides) sends the new target as an
  Attack order through Session.OnLocalCommand, once per change. The other copies run it as any order from another player.
- Test: AttackwaitTest Round2Retarget (rule cases; the wiring checks failed before the game change).

Not shown in the game yet: needs a PC rerun of attack-wait.

## What ran

- Whole suite in one process: 10206 ok, 0 failed. Real build (tools/build-mcs.sh on the game libraries): coretypes ok.
  tools/cloud-check.sh: preflight ok, replay corpus 8 recordings 0 changed; its 4-shard suite run had 3 ZonesyncTest
  failures (the loopback Flow) that plain main has the same way in 4 shards and that pass alone: not this change, reported.
