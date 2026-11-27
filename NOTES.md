# Pathfinder: Kingmaker co-op — working notes

Kept in the format asked for by https://github.com/cranebeaker/coop-anything (AGENTS.md): observations, things derived
from them, guesses and unknowns are separate lists, and only checks that actually ran are reported.

## Game identity

- Store: Steam (owner's copy). Engine: Unity, Mono. Mod loader: Unity Mod Manager.
- Game version / build id: **unknown** (no access to an install).
- SHA-256 of the main executable: **unknown**.
- OS targets asked for: Windows and macOS.

## Prior work (what was searched)

- Web searches for a co-op or multiplayer mod for Pathfinder: Kingmaker and for Wrath of the Righteous: none found; forum
  answers point to screen sharing (Parsec). Sources: Steam discussions 640820 and 1184370, Nexus mod lists.
- coop-anything `DIRECTORY.md` and `games/`: no entry for either Pathfinder game (checked a clone on 2026-11-27).
- Not searched: forks and non-default branches on GitHub, Discord servers, archive.org. "Nothing exists" is therefore
  not established. The repository's issue and pull-request search could not be run from this session.

## Checks that ran

- 64 session checks over localhost TCP and 13 over a fake Steam (`tests/`), all passing: join, version/mod warnings,
  ownership, order relay, host-run enemies, pause, corrections, save transfer and automatic handoff, inventory/loot/gold,
  equipment, resync requests, restart under the same Steam account, lobby failures, disconnects.
- Type-check of the whole mod against `tests/GameApiStubs.cs` (stand-ins written by hand) and against current
  Steamworks.NET source. This proves the code is consistent with its own assumptions, nothing more.

## Checks that did not run

- No build against the game. No run in the game. No real Steam session. No macOS run. No two-player test.

## Observed (seen in other mods' source for this game)

- From TurnBased (hsinyuhcan/KingmakerTurnBasedMod) and Call of the Wild (Holic75/KingmakerRebalance): `Game.Instance.IsPaused`,
  `CurrentMode`, `GameModeType.Default/Pause`, `State.Units`, `Player.ControllableCharacters`, `CurrentlyLoadedArea`,
  `unit.UniqueId`, `CharacterName`, `IsInGame`, `Position` (set by the game's own teleports together with
  `CombatState.PreventAttacksOfOpporunityNextFrame`), `Orientation`, `HPLeft`, `Commands.Run(cmd)`, `cmd.Target.Point`,
  `cmd.TargetUnit`, `cmd.ApproachRadius`, `new UnitAttack(unit)`, `new UnitUseAbility(ability, target)`, `UnitUseAbility.Spell`,
  `new TargetWrapper(unit)` / `(point, orientation)`, `new AbilityData(blueprint, spellbook)`, `GetKnownSpells(level)`,
  `Descriptor.Spellbooks`, `Descriptor.State.IsDead`, `AssetGuid`, `Buffs.Enumerable`, `Buffs.AddBuff(blueprint, unit, duration)`,
  `buff.Remove()`, `buff.EndTime`, `TimeController.GameTime`, `ResourcesLibrary.TryGetBlueprint<T>(guid)`,
  `OnTrigger(RulebookEventContext)` on `RuleDealDamage` / `RuleHealDamage`, `Descriptor.Resurrect(hp, restore)`,
  `Body.AllSlots`, `slot.MaybeItem`, `slot.RemoveItem()`, `slot.InsertItem(item)`, `item.HoldingSlot`, Harmony 1.2 (`Harmony12`),
  `AccessTools.Method`, `harmony.Patch(original, prefix:)`, project target .NET 4.6.
- From howardreith/KingmakerSkipCinematic and KingmakerGunslingerAndOtherTabletopRules: `new UnitInteractWithObject(InteractionComponent)`,
  `LootComponent.Loot.Items` / `.Remove(blueprint, n)`, `Player.Inventory.Items`, `Inventory.Add(blueprint, n)` / `Remove(.., n)`,
  `item.Blueprint`, `item.Count`, `Player.Money`, `Player.GainMoney(n)`, `Player.MainCharacter.Value`, `Player.IsInCombat`,
  `Descriptor.Progression.Experience` / `.CharacterLevel`, `unit.Descriptor.Inventory.Items`, `CombatState.IsInCombat`,
  `SaveManager.CreateNewSave(name)`, `Game.SaveGame(save, callback)`, `SaveManager.CommitInProgress`, `SaveManager.LoadZipSave(path)`,
  `Game.LoadGame(save)`, `SaveManager.SavePath`, `LoadingProcess.Instance.IsLoadingInProcess`.

## Derived

- Party orders can be owned per player and replayed because every order passes through one call (`Commands.Run`).
- Hit points can be host-decided by skipping `OnTrigger` on the two damage/healing rules on clients and writing `Damage`.
- Units created after load need pairing, because their ids are generated per machine.
- A save taken in combat or dialogue may not load to the same state everywhere, so handoffs wait for a quiet moment.

## Guesses (not seen anywhere; first things to check when the build fails)

- `new UnitMoveTo(Vector3, float)` (seen in a Wrath mod, not a Kingmaker one).
- `UnitCommands` is in `Kingmaker.UnitLogic.Commands`; `Run` takes one `UnitCommand`; AI and scripted orders all pass through it.
- `unit.Damage` is readable and settable on the unit; `unit.IsInCombat`, `unit.IsPlayerFaction`, `unit.Blueprint.AssetGuid` exist.
- `Descriptor.Abilities.Enumerable`, `Ability.Data`, `AbilityData.Spellbook`, `cmd.Target.Unit`.
- `Player.GainPartyExperience(int)` exists and `GainMoney` accepts a negative amount.
- Coins in loot are items whose blueprint name contains "GoldCoin", "Money" or is "Gold" (see `LooksLikeCoins`).
- `UnityModManager.modEntries`, `ModEntry.Active`, `Info.Version`, `modEntry.OnUpdate`.
- macOS game files are at `Kingmaker.app/Contents/Resources/Data/Managed`.
- The game ships Steamworks.NET (namespace `Steamworks`) inside `Assembly-CSharp-firstpass.dll` and starts Steam itself.
- The game's Steamworks.NET has `SteamUtils.IsAPICallCompleted` / `GetAPICallResult`, `InviteUserToLobby`,
  `GameRichPresenceJoinRequested_t` (all present in current Steamworks.NET).
- The save folder is `Application.persistentDataPath/Saved Games` and saves are `.zks` files.

## Unknown

- Whether Steam allows lobbies and peer-to-peer sessions under this game's app id.
- Whether the Steam overlay opens on macOS for this game.
- Whether Windows and macOS builds of the game are the same version and load each other's saves.
- Whether a save reused through one `SaveInfo` overwrites cleanly each time.
- Whether skipping damage rules on clients has side effects (on-damage triggers, concentration checks).
- Where Unity Mod Manager puts the `Mods` folder on macOS.

## Techniques taken from coop-anything's playbook

- Wait for the game's own Steam start-up with retries instead of one check at load (`Main.TrySteam`).
- Poll for lobby results, lobby members and session accepts instead of relying on callbacks (`SteamBackend`, `P2PTransport`).
- Keep-alives, a silence timeout long enough for loading screens, and dropping peers that leave the lobby.
- Tag every packet with a per-run number so a restarted game under the same Steam account is a new connection.
- Split large messages and retry refused sends.
- Invite without the overlay: friend list, `InviteUserToLobby`, lobby number, "Join Game" rich presence, `+connect_lobby`.
- Test the transport against a fake Steam behind a small interface.
- "Loaded" is taken from the game's loader (`LoadingProcess`), not from objects existing.
- Resync by save only from a quiet moment.
- Name parameter types in `AccessTools.Method`; count installed hooks and say so loudly when none took.
- Parse numbers with the invariant culture.

Not adopted: having the host reload the save it sends (the playbook's safest form of save-based resync). Here the host
keeps playing and corrections cover the difference; if joins start out of step, this is the first thing to try.

## Not done from AGENTS.md

- No fork, claim issue, directory entry or pull request: those publish under the owner's account and need their say-so.
- No isolated test install and no in-game bot: there is no game install in this workspace.
