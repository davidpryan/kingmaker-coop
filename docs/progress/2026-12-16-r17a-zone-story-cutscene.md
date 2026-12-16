# 2026-12-16 r17a: zone-edge, zone-fight: the fixture stands at an armed story cutscene (SETUP-ERROR)

PC job 2026-12-16-r16-rerun (main 22f9f782), chunk q10b0a9281001, fixture varnhold-lot-road (Gunderson_RoadDunsward).
- zone-edge step 433: after `C zone-walk {mine} back`, Linzi still stood inside 'FOW (1)' (fd2ff601...), 14.4 m from her start,
  "doing UnitAttack", game paused.
- zone-fight step 472: `C zone-walk {mine}` refused: Linzi already stood inside the same zone, although zone-pick had passed over
  zones the party stood in and Linzi was held (`C hold`).

Why the r16 fix (unpause, hold) did not hold: neither was the cause. The area is the start of a scripted encounter:
- The once-only, players-only zone 'Gunderson_StartCutscene' (12b796aa..., blueprint Dlc2_GundersonStartCutscene) is still active in
  the fixture save (ScriptZoneData IsActive true), about 9 m from the party, between it and both quiet zones (scene tour + the fixture's
  party.json, read in the cloud). In zone-edge the walk in began at 10:38:18 and the host logged "Valerie - UnitMoveTo [script,
  cutscene]" at 10:38:20; in zone-fight the same line came at 10:39:59 (Linzi held; the host's character went for the spawned enemies).
- Its cutscene DLC2_GundersonSEStart (blueprint dump) has CommandMoveParty to the 'Player' .. 'Player (7)' locators; every PartyMove
  locator lies 2-6 m from FOW (1)'s centre (radius 10), and the cutscene uses 'FOW'/'FOW (1)' as fog-of-war revealers. The area's
  SummonPoolTrigger (Dlc2_GundersonCyclope) and DLC2_GundersonSEAfterFight are the fight that follows ("doing UnitAttack", the
  auto-pause, and zone-fight's last "a conversation or cutscene is open on the host").

Fix: both scenarios switch the start zone off on every copy before zone-pick (`H/C zone-active 12b796aa off`, existing bot word;
ScriptZone.IsActive setter, the same the game's ScriptZoneActivate action calls [IL]; ScriptZonesController.Tick skips an inactive zone
[IL]) and on again in `always`. Check: zone-pick passes over, and zone-walk / zone-walk back refuse, a way that crosses an active story
zone (once only or with a blueprint), sampled every 0.5 m with ScriptZone.ContainsPosition, naming the zone and the zone-active lines
(src/Zonewalk.cs IsStory/PathPoints/CrossWhy, tests/ZonewalkTest.cs). Triage label `zone-walk-story` (setup).

Verified: members ScriptZone.IsActive {get;set}, OnceOnly, Blueprint, ContainsPosition (reflection + IL of the 2.1.7b dll); built with
tools/build-mcs.sh, coretypes ok. Guessed: that with the start zone off nothing else starts the encounter during the walks (the
skeletons/zombies stand 30-40 m east); the straight-line sample is a guard, the path finder may take another way. Not run in the game.
PC rerun: zone-edge zone-fight. Bring back: `zone-(pick|walk|inside|active)|crosses the story zone|UnitMoveTo \[script, cutscene\]`.
