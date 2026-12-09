## 2026-12-09 — The casting player's copy lost its pair with the host's dog; joined copies link summons themselves

PC on main 40daf6a (PRs 874/879), tables of 3 and 4 (109/7 and 134/7, same failures). [run]
- soak-fight step 24 (C1, the copy whose player cast Summon Monster I): "linked here no, owner 0 (summoner's 1)". C2 made
  the host's dog under the host's id (e0518fef) and was fine. C1 logged "the host's summon DogSummoned got its own id here
  (fe174ee9, host e0518fef); an alias is still needed", and later, many times, "Order Move for unknown unit e0518fef": the
  pair was gone, so HostId(dog) was the local id, which the host's table does not know. The same on C1 for the bot's
  FirstKobold. Why that copy's prefix did not give the view the host's id is still unknown (switch "summonids" off there,
  or the unit's view made later than the rule); the new diagnostics answer it on the next run.
- n-summon steps 91-96: both casts were "ordered" at kobolds spawned 12 m away; no dog appeared on any copy.

Changes:
- `PairSummons` keeps a pair that `OnHostSummon` made in the last 30 s even when the unit is in neither the area's units
  nor the creation queue yet (logged once: "kept the pair of the host's summon ...").
- `SummonlinkTick` runs on joined copies too: each copy links summons and pets in its own table from the game, so the
  owner it answers does not depend on the host's table or on the pair.
- Bot `summon-side` appends the host id against the id here, the living summons of the member, the host's table version
  and link, whether the pair is kept, and whether the unit is in the area or waiting to enter. soak-fight runs `C* ids-stats`.
- n-summon casts "at self" out of combat, one caster after the other, with no enemies.
- Ran: the whole suite (see the commit). Real build with the 2.1.7b dlls + coretypes ok. Not run in the game.
