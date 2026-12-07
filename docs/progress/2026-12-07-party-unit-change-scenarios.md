## 2026-12-07 — scenarios for the party and unit change risks (risk list), not run in the game

Seven new scenarios in `tests/scenarios/`, from `docs/risks/`: `story-guest-leaves` (a recruited guest handed to player 2, removed mid-fight),
`forced-party-two` (party cut to two with the party screen, fight, restore), `faction-swap` (a player 2 character switched to the enemy faction by
script and back), `companion-away` (a hold on PreventDirectControl, order refused, released), `energy-drain` (negative level on the host, `negl` equal on
both), `polymorph` (Beast Shape I by name part; body, size, strength, hp compared before, during, after) and `pet-owner` (animal companion follows its
owner's player and the owner's level-up). New bot actions in their own file `src/Game/GameBridge.Botchange.cs`: `faction-set`, `control-hold`, `negl-apply`,
`negl-clear`, `pet-print`, `polymorph-print`. **The game part was written without the game's dlls: not compiled, not run.** Guesses (marked in the file's
header): `CountableFlag.Retain/Release`, `UnitDescriptor.State.Size`, `Stats.Strength.ModifiedValue`, `Progression.CharacterLevel`, `Ensure<T>()`, and a
parameterless `Add`/`Remove` on `UnitPartNegativeLevels` (reflection, answers "skip:"). The polymorph spell name part may match several blueprints
(first run says which). Second part (same day), built against the 2.1.7b libraries (compiled, `coretypes: ok`; not run in the game): `formation`, `dlc-missing-guest`,
`respec`, `advisor-row`, `reload-state` scenarios and the actions `formation-set/print`, `dlc-off/on/print` (forces DlcData's cached m_Enabled to "no"),
`respec-check`. Read in the IL (Cecil): `UnitPartNegativeLevels.Add(EnergyDrainType, int, MechanicsContext, TimeSpan?, SavingThrowType)` and `RemoveAll()`
(negl-apply/clear use them); **Kingmaker 2.1.7b has no mount system** (no Rider/Mount/Saddle type), so the mount scenario was dropped, animal companions are
`pet-owner`; **finding for respec**: Levelcheck's `BeforeLevelUpWindow` returns true for every mode but LevelUp, so a joined player's respec window for the
host's character is not checked (`respec-check` shows it; fixing it is a design decision, not done). Summons are another thread's.
Tests: whole suite 5985 ok, 0 failed (offset 3000, cloud). Game part compiled against the libraries, `coretypes: ok`.
