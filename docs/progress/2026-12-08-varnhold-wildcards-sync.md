## 2026-12-08 — Varnhold's Lot and Wildcards: sync scenarios, and the twins keep their player (switch "dualowner")

Started from `risks-late/dlc-varnhold-wildcards.md` and `risks-late/gap-dlc.md` (project files), with the blueprint dump
and the 2.1.7b IL read in the cloud. Up to four players throughout; no scenario assumes a single "player 2".

**Gap found and fixed: the Wildcards twins' switch handed the body to the host.** Kalikke and Kanerah are two units of the
game. The switch (`SwitchTo_Kanerah_Ability` and back, the active sister falling, a conversation turning to the other) ends in
`UnitPartDualCompanion.SwitchOut()`, which calls `Player.ReplaceCompanion`; the sister who comes in has her own unit id that
no player owned, so she became the host's character and the player who played Kalikke lost the body at the first switch.
New switch `dualowner` (host side, on by default as every opt-in): a postfix on `SwitchOut` makes the host give the sister
who came in to the player whose sister went out (also a player who left: the host plays her until they are back, and she
is theirs again when they rejoin). Files: `src/Dualowner.cs` (rule, `Session.DualSwitched`), `src/Game/GameBridge.Dualowner.cs`
(hook and bot words `twins-state`, `twins-link`, `twins-follow`), hook in `src/Main.cs`, `tests/DualownerTest.cs` (a host and
three joined players; mutation twin `dualowner_never_follows` caught).

**Scenarios (all never run in the game):**

- Wildcards: `twins-switch` (2 copies), `n-twins-switch` (3 copies, the body is C2's), `twins-taldor-leave` (3 copies:
  the quest sends the party away in `Kalikke_TT_enter_dialog` and attaches it again when the party leaves TaldorTower;
  each player's characters must be theirs again; the answer index is a guess to correct from the first run).
- Varnhold's Lot: `dlc2-hire-4` (4 copies: each joined player makes their own DLC character at the campaign's level,
  "mercask"), `dlc2-centaur-check` (Intimidate DC 25 in `CentaursvsSettlers_DLC2_end_dialog` is the host's), `dlc2-bulette-flag`
  (A7: `CentaurSavedFromBulette` from the book event decides the NomenTribe fight on every copy), `dlc2-lostlarn-traps`
  (A14/A15: trap and panel flags, zones, the portal travel), `dlc2-ending-tavern` (`DLC2_Ending` carried into the main game:
  the general in the capital tavern is the same on every copy).
- Fixture recipes: `build-/check-varnhold-lostlarn` (preset `LostlarnKeep_Level1_Enter_Preset`) and
  `build-/check-wildcards-taldor` (preset `TaldorTower_Enter_Preset`). Table rows in `docs/fixtures/BUILDING.md`; IL and data
  facts in `NOTES.md`.

**Tests:** whole suite `tools/test-quiet.sh`: 7820 ok, 0 failed; again after merging main: 7863 ok, 0 failed. `tools/build-mcs.sh` against the
2.1.7b libraries in the cloud: built, `coretypes: ok`; `hooks/hooks-2.1.7b.txt` regenerated (one new hook line).

**For the PC (game run, needs the DLCs on every copy):** build `build-varnhold-lostlarn` and `build-wildcards-taldor` alone
on the host first; then `scenarios: twins-switch, dlc2-centaur-check, dlc2-bulette-flag, dlc2-lostlarn-traps,
dlc2-ending-tavern` on a pair, `n-twins-switch, twins-taldor-leave` on a table of 3, `dlc2-hire-4` on a table of 4.

**Not covered yet:** the twins' switch when the active sister falls (same hook; no scenario), the Disk of the Eclipse
choice (`ArtifactGain_TT_dialog`), the Varnhold's Lot opening choice (no flag found), Kineticist burn.
