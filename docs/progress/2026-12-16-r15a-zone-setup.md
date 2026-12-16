## 2026-12-16 — zone-edge, zone-fight: a pick that named the handed-over member; a walk back that never left the zone

PC job 2026-12-16-hollow-rerun (main 02433f0c), chunk qccc940c51003, fixture varnhold-lot-road. Both ran their walk steps for
the first time (hollow before: no quiet zone in the default save).

1. zone-fight step 17 `H attack 2 -> fail: Linzi does not belong to this player`. **TEST-FAULT.** `H pick hosts 2|1|any owned H`
   ran before `H assign {mine} C`; mine was Linzi, and '2' was Linzi too, still the host's at the pick. Fix: pick hosts after
   the hand-over. Check: scenariolint `pick-before-handover` ('pick b ... owned H' between 'pick a' and 'assign {a} C..',
   unless a is the main character and b 'not-main'); it flags zone-fight on main and nothing else.
2. zone-edge step 14 and zone-fight step 25: `retry 30 H zone-inside 2 no -> Linzi is in fd2ff601-... here (stands inside it)`
   on host and joined copy after `C zone-walk {mine} back`; the walk in and `zone-inside yes` had passed on both.
   **TEST-FAULT, not settled.** The picked zone is 'FOW (1)', a ScriptZoneCylinder of radius 10 (scene tour,
   scene-tour.jsonl.gz); whether Linzi's start point was inside it, or the walk back never ran, is not in the chunk output.
   The bot now refuses the set-up that cannot work, with its cause (src/Zonewalk.cs, tests/ZonewalkTest.cs): zone-pick passes
   over a zone a party member stands in; zone-walk fails when the member already stands inside; zone-walk back fails when its
   start point is inside the zone; zone-inside adds how far the member stands from the walk's start and whether that point is
   inside. Game members: ScriptZone.ContainsPosition, Player.Party, UnitEntityData.Position (used already in this repository;
   built against the 2.1.7b dlls with tools/build-mcs.sh, coretypes ok). Nothing here has run in the game.

PC rerun: zone-edge, zone-fight. Bring back if zone-inside ... no still fails: that step's whole answer (the new note says the
distance from the walk's start and whether that point is in the zone).
