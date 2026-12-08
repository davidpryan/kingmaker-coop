# 2026-12-08 listteleport: climb and jump teleports no longer load the host's save

Scene scan row 2 (docs/risks/scene-scan.md, Medium-High). 62 skill-check objects in 19 areas teleport the party,
mostly on a failed climb or jump, and their lists hold 47 `TeleportParty` and 37 `DamageParty`; many can be tried again.
The host-lists channel put `TeleportParty` in `Hostlist.SaveTypes`, so every host run of such a list made each joined
copy load the host's save at the next quiet moment.

What changed (switch `listteleport`, on by default, joined copy):
- `src/Hostlist.cs`: `FollowedTypes` (`TeleportParty`) do not need a save when the switch is on. A same-area teleport ends
  in `Game.Teleport`, which the "parts" part already follows on every copy (`parts.enter`). A teleport to another area
  is story travel, which "scripttravel" and the arrival save follow. Damage comes with the HP corrections. A list that
  also spawns, plays a cutscene or does anything else in `SaveTypes` still asks for the save.
- `src/Game/GameBridge.Hostlist.cs`: the joined copy decides with its own switch and logs "teleport followed";
  `hostlists` shows `teleports-followed`.
- Bot words `climb-go`, `climb-fake fail|pass|off` (the game's own `InteractionSkillCheck.m_FakeResult`), `climb-use`,
  `climb-state` (`src/Game/GameBridge.Climb.cs`); scenario `tests/scenarios/climb-fail-p2.txt`.

Not changed: a teleport moves the whole party, the other player's characters too. That is the game's own rule for
single-player, and the scene scan listed it only as a consequence.

Ran: `tools/build-mcs.sh` (`coretypes: ok`), whole suite (see the PR). Never run in the game.
