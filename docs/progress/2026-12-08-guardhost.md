# 2026-12-08 guardhost: level guards spot the party on the host only

Scene scan row 4 (docs/risks/scene-scan.md, Medium). A level guard (`UnitGuardSettings`: 14 in 4 areas) runs its
`OnDetect` list from `UnitGuardController.TickOnUnit` on every copy, using that copy's own view (perception, stealth).
The lists start a conversation (Irovetti tent and gate guards), a fight (AxiomiteLair boss, Lostlarn iron golem) or a
summon and a fight (Tsanna). A joined copy could spot a sneaking character that the host did not, and start the fight
on its side only.

What changed (switch `guardhost`, on by default, joined copy):
- `src/Guardhost.cs` (game-free) and `src/Game/GameBridge.Guardhost.cs`: a prefix on `UnitGuardController.TickOnUnit`
  skips a guard's tick on a joined copy (2.1.7b IL in the file's notes). On the host, a postfix sees the guard's
  `DetectedUnits` grow and sends `OnDetect`'s action types on the host-lists channel, so joined copies ask for the
  host's save for a summon or a cutscene. A conversation already starts through the host, and a fight follows the
  host's units.
- Bot words `guard-state`, `guard-near`; scenario `tests/scenarios/guard-detect.txt`.

Open: `DetectedUnits` on a joined copy stays as the save left it. After a host hand-over, the new host's guards may spot
someone again whom the old host had already spotted.

Ran: `tools/build-mcs.sh` (`coretypes: ok`), whole suite (see the PR). Never run in the game.
