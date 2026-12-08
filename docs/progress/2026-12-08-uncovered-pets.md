## 2026-12-08 — Uncovered risks: animal companions grow with their owner, carry weight, petrified into rest (fix + scenario pet-growth)

Rows of docs/risks/COVERAGE.md: "Addendum to 9/F: pets revive on rest, carry weight, upgrades", "Addendum wiki 9/F (pet
revives on every rest)" and "Addendum early item 5 (camp, rest; healing touch hang)". Revive-on-rest and the charged healing
touch rest are left to the open rest-resources scenario (#633); this covers the rest of those rows.

- Found by reading the code and the 2.1.7b IL (not in the game): an animal companion is in Player.ControllableCharacters
  (Player.AddCharacterToLists adds a pet whose master is in the party), so story.levels and the host's per-unit levels
  carry the pet's level. The host keeps level-up plans only for characters levelled in the window, never for a pet, so when
  a joined copy missed the owner's level-up, Storyfix.PlanLevels refused the whole in-place repair ("the host has no record
  of the level-up of <pet id>") and the joined copy fell back to the host's whole save.
- Fix: PlanLevels takes `isPet`; a pet below the host's level is not planned (it grows with its master's replay), a pet
  above it or missing here is still refused, and LevelsLeft still names a pet that did not grow. GameBridge.Repair passes
  the ids of the pets in play. Why the pet grows: AddPet.OnFactActivate -> TryUpdatePet -> TryLevelUpPet levels the pet
  by the difference to its rank-table level (so never twice) and adds the upgrade feature; ApplyLevelPlan's
  TurnOff/TurnOn re-activates the owner's facts as LevelUpController.Commit does (IL read, not run).
- Bot words (src/Game/GameBridge.Botpet.cs, test bot only): `pet-stats <owner>` (petsig: level, size, Str/Dex/Con,
  carrying capacity and encumbrance; petcond; partycarry) and `pet-buff <owner> <buff> [off]` (host).
- Scenario tests/scenarios/pet-growth.txt: Ekundayo levels on the host twice (sent, then missed and replayed in place),
  pet lines compared after each; then PetrifiedBuff on the wolf, an immediate rest, conditions compared.
- Tests: StoryfixTest gains the pet cases. Whole suite and real build: see the commit message.
- Never run in the game (written 2026-12-08). Game run line: `scenarios: pet-growth` (a save where Ekundayo can join).
