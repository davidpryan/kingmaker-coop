# 2026-12-14: attack-wait and reports after the PC rerun of PR 992

Job 2026-12-14-rerun-combat-992 (main 9350667, two pairs at 73-80 fps): ray-wait passed; reports and attack-wait failed.
Read from the copies' logs (local only).

## attack-wait: two late host results (Vyleen, the joined player's character)

- The joined copy's AI gave Vyleen an attack order at the second kobold the moment it entered that copy's area
  (22:07:52.931). The host ran the order at 53.094; the host's copy of the kobold entered the host's area only at 53.130
  (the game adds a spawned unit on its next unpaused tick). [IL 2.1.7b] UnitAttack.OnStart interrupts the command when
  TryStartNextAttack fails. The host cancels Vyleen's own AI orders (she belongs to the joined player), so she stood still
  for 12 s. The joined copy's Vyleen swung; her swing waited 5 s, rolled its own (late #0), and from then on her
  occurrences were one behind the host's (late #1 at 22:08:16).
- Fix: thread "orderwait" (src/Orderwait.cs, src/Game/GameBridge.Orderwait.cs). An order from another player whose
  target exists on this copy but is not in its area yet waits until the target is in, up to 3 s; a newer order for the
  same unit replaces it. On every copy that runs another player's order, so any number of players.
- Test: OrderwaitTest (rule, the rerun's timing, the queue, wiring; the wiring checks failed before the Execute change).

## reports: Harrim's DestructionDomainBaseResource (host 2, here 3)

- Harrim is the host's character. His Destructive Smite toggle spends a use on the copy that runs it (the host); a
  joined copy only copies the toggle's buff ("Copied buff from host: DestructionDomainBaseBuff"). castfix sets only the
  joined player's own characters, and factdata sent resources only for units outside the party.
- Fix: factdata now sends every party member's resources from the host (`Factdata.HostSendsPartyResources`), and a
  joined copy takes them for the characters it does not own (`ClientTakesPartyResources`). The bot's factdata lines are
  unchanged (they do not ask for party resources).
- Test: FactdataTest Rerun1214.

## What ran

- Whole suite: 10166 ok, 0 failed. Real build (tools/build-mcs.sh on the game libraries): coretypes ok.
  tools/cloud-check.sh: ok (suite shards 0 FAIL, preflight ok, replay corpus 8 recordings 0 changed; fixture audit left out
  as before).

Not shown in the game yet: needs a PC rerun of reports and attack-wait.
