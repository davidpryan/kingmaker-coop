# Pathfinder: Kingmaker co-op — working notes

Kept in the format asked for by https://github.com/cranebeaker/coop-anything (AGENTS.md): observations, things derived
from them, guesses and unknowns are separate lists, and only checks that actually ran are reported.

## Game identity

Read from the owner's macOS Steam install (a copy made for testing) on 2026-11-27:

- Store: Steam. OS: macOS (Apple silicon Mac; the game executable is x86_64, so it runs under Rosetta).
- Engine: Unity 2018.4.10f1 (build a0470569e97b), Mono, .NET 4.x base libraries.
- `StreamingAssets/Version.info`: `2021-May-25 14:14 a7e887a561dd745cb5910fc4001cbe397f0f77b8`.
- SHA-256 of `Kingmaker.app/Contents/MacOS/Kingmaker`: `31d79cf2826fe9665e84621774d67f34159cf9b9ac76b91ea355a44a59a91953`.
- SHA-256 of `Assembly-CSharp.dll`: `422b000acb46dc2ea2a6d9ee8ea5c8b0483ca5ca4cb2c5030c63411e018cd825`;
  of `Assembly-CSharp-firstpass.dll`: `515ba11d240bc9df69bca198d74e76e2c808943f75c96639f7fb832ef2508618`.
- Game code lives at `Kingmaker.app/Contents/Resources/Data/Managed`.
- Game version as read by Unity Mod Manager at start-up: `2.1.7b`. Steam build id: **unknown**.
- Steam library in the game: Steamworks.NET 11.0.0 (SDK 1.41) inside `Assembly-CSharp-firstpass.dll`; a `SteamManager`
  class exists in `Assembly-CSharp.dll`; `steam_api.bundle` and `CSteamworks.bundle` are in the app's Plugins.
- Everything in these notes applies to this build. A Windows build may differ.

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

- **2026-11-27: the whole mod compiles against the real game libraries** of the build above, with zero errors on the
  first attempt, using `tools/build-mcs.sh` (Mono `mcs`, the game's own `mscorlib`/`System`, the game's
  `Assembly-CSharp*.dll` and `UnityEngine*.dll`, and `0Harmony12.dll` from newman55/unity-mod-manager @ `3d14bf0`,
  SHA-256 `aa1cd48317254985d8b700cc74953477d1b40c3022ce9aa4c95ed2b8327e1292`). Unity Mod Manager itself was represented
  by a signatures-only stand-in (`tools/UnityModManagerRef.cs`) whose members were read from that repository's source.
- Reflection over the real `Assembly-CSharp.dll`: `UnitCommands.Run(UnitCommand)` is public and only forwards to a
  non-public `Run(UnitCommand, bool, bool)`, which is also called from `RemoveFinishedAndUpdateQueue` and
  `TryUseCustomHandler`; `RuleDealDamage.OnTrigger(RulebookEventContext)` is public virtual; `Player.GainMoney(long)`,
  `SpendMoney(long)` and `GainPartyExperience(int)` exist; `BlueprintRoot.CoinItem` and `SystemMechanics.GoldCoin` exist.

- **2026-11-27: the mod loads in the running game** (macOS test copy, 2.1.7b): Unity Mod Manager's log shows it
  loading with 3 of 3 hooks installed and no errors, and the owner saw the same in the mod window.

- **2026-11-27: two real copies joined over 127.0.0.1**; the joiner loaded the host's save from the main menu and the
  host reassigned a character (owner's report). Sync of orders and state after that point is not yet observed.

## Checks that did not run

- No real Steam session. No test across two computers. No observation yet of orders or state staying in step.
- A compile proves names, types and visibility. It does not prove behaviour: none of the "does the game react the way
  the mod expects" questions below are answered yet.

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

## Observed about Unity Mod Manager (0.33.3, from running its installer in a sandbox)

- For a macOS game the path to give it is the `.app` folder; it finds `Contents/Resources/Data/Managed` itself.
- Assembly method for Kingmaker: patches `UnityEngine.UIModule.dll` (22,016 to 23,040 bytes), keeps
  `UnityEngine.UIModule.dll.original_`, adds `Managed/UnityModManager/` and creates `Kingmaker.app/Mods`.
- Its default method on this layout is DoorstopProxy (started through `run.sh`); Assembly was chosen so the test copy
  starts like a normal app.
- The mod compiles against its `UnityModManager.dll` unchanged.
- 2026-11-27, first start of the test copy (owner's report plus the manager's `Log.txt`): the modified app starts on
  macOS (first launch took several minutes with only a bouncing Dock icon), the manager injects and opens with
  Ctrl+F10, and it looks for mods in the folder **next to** `Kingmaker.app` (`<game dir>/Mods`), not inside the app.

## Derived

- Party orders can be owned per player and replayed because every order passes through one call (`Commands.Run`).
- Hit points can be host-decided by skipping `OnTrigger` on the two damage/healing rules on clients and writing `Damage`.
- Units created after load need pairing, because their ids are generated per machine.
- A save taken in combat or dialogue may not load to the same state everywhere, so handoffs wait for a quiet moment.

## Confirmed by the compiler on 2026-11-27 (previously guesses)

Every game, Unity, Harmony and Steamworks member the mod names exists with a compatible signature and is accessible,
including: `new UnitMoveTo(Vector3, float)`; `UnitCommands` in `Kingmaker.UnitLogic.Commands`; `unit.Damage` (get and set),
`unit.IsInCombat`, `unit.IsPlayerFaction`, `unit.Blueprint.AssetGuid`; `Descriptor.Abilities.Enumerable`, `Ability.Data`,
`AbilityData.Spellbook`, `cmd.Target.Unit`; `Player.GainPartyExperience(int)`; the Steamworks.NET calls used by
`SteamBackend` (`SteamUtils.IsAPICallCompleted` / `GetAPICallResult`, `InviteUserToLobby`,
`GameRichPresenceJoinRequested_t`, lobby and P2P calls); `Application.persistentDataPath`; the macOS game-file path.

## Observed in the game on 2026-11-27 (owner's report, two copies on one Mac)

- Orders given by the owner of a character are replayed on the other copy, in both directions.
- Orders for a character the player does not own are refused.
- Pause is shared.
- The game has 18 order types (listed from `Assembly-CSharp.dll`): `UnitActivateAbility`, `UnitApproachCamp`,
  `UnitAreaTransition`, `UnitAttack`, `UnitAttackOfOpportunity`, `UnitDoNothing`, `UnitFollow`, `UnitGroupCommand`,
  `UnitInteractWithObject`, `UnitInteractWithUnit`, `UnitLootUnit`, `UnitMoveAlongPath`, `UnitMoveContiniously`,
  `UnitMoveTo`, `UnitRunAway`, `UnitSelfHarm`, `UnitSwitchHandEquipmentSet`, `UnitUseAbility`.
  Relayed by the owner: MoveTo, Attack, UseAbility, InteractWithObject, LootUnit, ActivateAbility,
  SwitchHandEquipmentSet. Host-decided and replayed: AttackOfOpportunity, RunAway, SelfHarm, DoNothing.
  Host only, not sent: the rest.

## Observed in the game on 2026-11-27, instrumented run (both copies' logs)

- Host to client: body looting, inventory changes, dropped items, equipment changes, experience and non-party orders
  all arrive and are applied. Automatic save on join, on party change and on level-up, with automatic load, works.
- A fight started by a conversation on the host does not start on the client by itself: nobody is hostile there.
- A manual save through one `SaveInfo` produces a new file each time.
- `Application.version` is "UNKNOWN" for this game.
- `GameModeType.Dialog` and `GameModeType.Cutscene`, `BlueprintFaction`, `UnitDescriptor.SwitchFactions`,
  `UnitEntityData.JoinCombat` / `LeaveCombat`, `SaveManager.DeleteSave(SaveInfo)` exist (compiler).
- Combat is entered through `UnitCombatJoinController.TickUnit`, which looks at the unit group's remembered enemies.

## Observed in the game on 2026-11-27, second instrumented run (build cb3f5b1)

- Unity Mod Manager's Reload button reloads this mod in a running game (`[EnableReloading]` + `OnUnload`).
- A client looting a body works: the host finds the same items in its own copy of the loot and transfers them.
- `Player.Chapter`, `Player.AllCharacters`, `Player.QuestBook.Quests`, `Quest.Objectives`,
  `Player.UnlockableFlags.UnlockedFlags`, `ItemsCollection.Transfer(item, to)`, `ItemsCollection.Remove`,
  `UnitEntityData.IsEnemy`, `ItemSlot.InsertItem` / `RemoveItem`, `LootComponent.Loot`, `MainMenu` exist (compiler).

## Observed in the game on 2026-11-27, test bot runs a to d

- Unity Mod Manager passes game time to `OnUpdate`; it is zero while the game is paused. `Time.unscaledDeltaTime` keeps running.
- `ModEntry.Reload` called by reflection from the mod's own update reloads the mod (both copies, twice).
- Two copies share `Mods/KingmakerCoop/autotest`; exactly one claimed each run.
- `MainMenu.LoadGame` on the newest `*Coop_sync*.zks` works from the main menu. With the window in the background the
  load took up to 160 s; in front, 10 to 40 s.
- Client-side unequip and re-equip (`RemoveItem` / `InsertItem`) reach the host and end in step.
- A client looting a container: the host matched the same object by position ('cupboards', 0.0 m) and handed over the gold.
- A client's attack order runs on the host; the fight that followed was in step at the next check.
- The story fingerprint is equal on two copies after the same save and stayed equal through moves, pauses, equipment
  changes and looting, except once: after a client first opened a container it had one more unlocked flag than the host.
- `JoinCombat` on a client to match the host runs without error.
- The game on this Mac fails on quit in Metal (`_MTLCommandEncoder dealloc` assertion during application terminate); three crash reports with that stack, none with mod frames. The copies under test did not close.

## Observed in the game on 2026-11-27, test bot runs e and f

- The game refuses to save in combat; a co-op save taken just before a fight loads straight into it (auto-paused).
- A fight played on two copies: host-run enemy orders replayed on the client, attacks of opportunity relayed, damage
  left to the host, hit points corrected, kills and experience brought into step within a second of differing.
- A copy already in the host's area joins without a save and is in step two seconds later.
- `UnlockableFlagsManager.Lock/Unlock/SetFlagValue/GetFlagValue` and `BlueprintUnlockableFlag` exist (compiler).

## Observed in the game on 2026-11-27, test bot runs g to l

- Harmony prefixes on the private `DialogController.StartDialog(dialog, initiator, unit, mapObject, customSpeakerName)`,
  on `SelectAnswer(answer, manualUnitSelection)`, `StopDialog()`, `RuleSkillCheck.OnTrigger` (prefix and postfix) and
  `VendorLogic.Deal()` install. Parameter names matter to Harmony; these are the real ones.
- Starting the same dialogue on a client by calling the private `StartDialog` through reflection, then `SelectAnswer`
  with the host's answers, keeps both copies at the same cue. "Continue" is an answer too (`DialogRoot.ContinueAnswer`).
- `IUnitInteraction.Interact(user, target)` from `UnitPartInteractions.SelectClickInteraction` starts a character's
  conversation without walking there.
- The game replaces its `SaveManager` when a save is loaded; a changed `m_SavePath` is lost then.
- `SaveManager`'s list keeps entries from the folder used before `m_SavePath` was changed.
- `steam_appid.txt` next to the executable lets a copy started outside Steam sign in; two copies at once both did.
- `UnitUseAbility` ordered by a client (ChargeAbility) runs on the host; `unit.Damage` written on the host reaches the client.
- A client that leaves and rejoins in the same area is in step again without a save.

## Read from the game's code on 2026-11-28 (reflection and method bodies; not run)

- Rest: `Game.RestController.StartScripted(bool immediate)` applies a rest at once with no camp, rations, encounter
  or clock change; `RestController.ApplyRest(UnitDescriptor unit)` (public static) is the per-character part.
- Travel: a click runs `AreaTransitionGroupCommand` and one `UnitAreaTransition` per member; it starts when all are
  within 6 m of the exit; it ends in `Game.LoadArea(BlueprintAreaEnterPoint, AutoSaveMode)`. The world map is an
  area with mode `GlobalMap`; its state is `Player.GlobalMap`.
- Death is decided by `UnitLifeController.TickOnUnit` each tick (not in Pause mode): `Damage >= HP + Con` is dead;
  regenerating units only fall unconscious; party members are finally dead only by `ForceKill` or the true-death
  setting; outside combat the game stands unconscious units back up. `GameHelper.KillUnit(unit, killer, byCrit)`
  sets `ForceKill`. `UnitDescriptor.ResurrectAndFullRestore()` and `Resurrect(float, bool)` exist.
- Observed 2026-12-08 (PC run, book-chain-checks): after the host's save of ArmagsTomb_Level2, four vandals dead on the
  host stayed alive on the joined copy although its corrections "killed" them every 5 s; units.dead host 4, here 0.
  IL: the life controller ticks only `AwakeUnits`; a unit in the fog of war, out of combat and without orders is
  asleep. Fix (switch `sleepdeath`): wake it (`AwakeTimer`) and set it dead at once. Guessed, not yet run: that the
  game's next awake tick then runs its death as for a paused unit (#450).
- Level-up without the window: `LevelUpController.StartWithoutAssigningStaticInstance(unit, instantCommit, unitJson,
  onSuccess, mode)`, then the calls the game's own `AddClassLevels` makes. Experience alone never levels anyone.

## Observed in the game on 2026-11-28 (runs p, 1128a, 1128b)

- `RestController.StartScripted(true)` heals the party at once; a postfix on `RestController.ApplyRest` fires per character.
- `LevelUpController.StartWithoutAssigningStaticInstance(..., instantCommit: true, ...)` plus the class, skill and
  feature calls levels a character with no window (bard and sorcerer, level 1 to 2, no choices left open).
- `GameHelper.KillUnit` on the host kills an enemy; the client shows it dead through the corrections.
- Save path: `UpdateSaveListAsync` resets `m_SavePath`; `PrepareSave(SaveInfo save)` sets `FolderName` from the usual
  folder. Hooks on those and on `UpdateSaveListTask` keep a copy's saves in another folder.
- `SaveManager.UpdateSaveListIfNeeded(true)` waits on a task; calling it repeatedly during a load froze the game.
- Writing the static read-only `SaveManager.SaveFolderName` by reflection did not change where saves went.
- A Harmony postfix on `SaveManager.get_SavePath` did not change where new saves were written.
- Loading a save takes 2 to 2.5 minutes when the game window is on another Space, about 10 s in front.

## Observed in the game on 2026-11-28 (runs 1128c to 1128r)

- `Game.LoadArea(enterPoint, AutoSaveMode.None)` moves the party to another area; people there depend on story state.
- `RuleSkillCheck.EnsureSuccess` set in a prefix on `OnTrigger` gives the client the host's outcome (two checks).
- `DialogController.Answers` includes the system "continue" and "exit" answers when a cue has none of its own.
- `SelectAnswer` can end the conversation at once (`Dialog` is null afterwards).
- `VendorLogic.BeginTrading / AddForBuy / AddForSell / Deal / EndTraiding` make a deal without the window; a
  client's deal, repeated by the host from `UnitEntityData.VendorInventory`, leaves both in step.
- `CueSelection`, `BlueprintCheck`, `BlueprintCueBase.CanShow()`, `BlueprintAnswer.CanShow()/CanSelect()`,
  `ConditionsChecker.Check(null)` can be walked at run time to find conversations that would start now.
- A conversation started without its speaker runs, but its trade action does nothing.

## Observed in the game on 2026-11-29 evening
- Steam join code: two computers joined with it (owner's report).
- Under UMM 0.33.3 the mod's assembly is loaded from a copy and renamed on reload; Assembly.Location does not give
  the mod folder's dll.
- Unity Mono's DriveInfo on macOS lists volumes that report 0 bytes free.
- A copy in the background answers network messages slowly (low frame rate): ~1.1 s for a test message on one Mac.

## Learned from the game's code on 2026-11-29 (IL read by helpers; not yet seen running)
- Stairs between floors are not a load: `Game.LoadArea` with an enter point of the current area calls
  `Game.Teleport(BlueprintAreaEnterPoint)`, which queues `TeleportParty`, snaps the camera, and matches light/audio
  scenes to the `LocalMapArea` whose `CameraBounds` hold the camera. There is no "current area part" field.
- Chest contents come from fixed loot tables when the map object's data is first made; random filler is only used
  by the dungeon generator. Bodies roll their loot (`AddLoot.OnEntityCreated`) when created.
- `SaveManager.SaveRoutine` replaces the SaveInfo before `PrepareSave`, so the object `CreateNewSave` returned never
  gets a file name.
- `DlcData.Enabled` asks only the detected store; on Steam: `SteamManager.Initialized && BIsDlcInstalled`. Items with
  `ItemDlcRestriction` become a stand-in on a copy without the DLC.
- `SpawnUnit` writes a new Guid into the prefab's UniqueId, then `SpawnEntityWithView` copies the view's id into
  the entity.
- `TimeController.Tick` writes `Player.GameTime` directly (min(deltaTime, timescale/12)) in Default and Cutscene
  modes; turn-based combat sets it in `CombatController.TickTime`.

## Observed in the game on 2026-11-28 afternoon (runs 1128zb1, 1128zb2, build kc59/kc60; two copies on one Mac)

- **The owner's first two-computer attempt (direct, by address) never reached the host.** The host copy logged
  "Hosting on port 7777" three times and no connection at all; the joining computer's log was not available. The
  joining side's window fell back to the offline page within a moment, which only fits a fast failure
  ("connection refused": nothing listening at that address/port, e.g. a public address without forwarding or the
  host not hosting at that moment). Not known: which address was typed, the host's firewall setting, the network.
  Also seen: the test bot on the same Mac kept trying to join 127.0.0.1 for 15 minutes from a stale run file.
- Hooks: 68 of 68 (kc59), then all installed with the leave hooks (kc60).
- Simulated lag (150 ms +/- 50 ms, 5% loss, `autotest/lag.txt`): join, handoff, pause both ways, area change with
  the save sent and loaded (~65 s), state check in step (36 values): 16 of 16 steps passed.
- Map objects: the host sent 21 object states on arrival; the client took them; `objects` listed the same states on
  both. A client's `pick` on a hidden cache was relayed as an order, played on the host, and the client logged
  "unlocked to match the host"; states identical afterwards.
- Leave and rejoin: the host got the client's character back at once ("under your control again"), and on return
  "Client bot is back: este is theirs again", no save sent (same area). Under the lag wrapper the client's goodbye
  did not arrive before its connection closed (the host logged "connection closed"); the wrapper delays it past
  the 300 ms flush. Without lag not seen yet.
- Wider position allowance for a client's own walking character logged once; no snapping seen.
- DLC list read: "Endless, Tieflings, Varnhold" on both copies.

## Observed in the game on 2026-11-30 evening (0.8.4 and later builds; two copies on one Mac)

- A unit announced by the host enters a paused joined copy at once with `Game.EntityCreator.Tick()` (#235 fix,
  `enternow`): spawn-fight passed twice.
- A turn-based fight no longer slows the bot: the 4-minute steps were the bot waiting for a save the game refuses
  in combat (#233); confirmed by spawn-turns passing at normal speed.
- The host's own loading screen took 24–67 s with its window in the background; the bot now holds its steps (#252).
- The trade window a conversation opens leaves both copies in game mode FullScreenUi; raising the full-screen
  event for `Vendor` off ends it (used by hand), and `close-trade` (#304) closes it the game's way (not yet seen).
- The ready save the host keeps can be older than a unit made since (a bot spawn): loading it cannot repair a
  one-sided unit (#284). Guessed from the code, not seen: a freshly made save contains bot-spawned units.
- Player 2's pause while the host is in a full-screen window, weather following the host, ability damage
  following the host: seen working.
- Unknown: everything merged after 3d70259 (opt-in host decisions, damage numbers, save parts, mirror images,
  confusion bot, suite timing).

## Observed in the game on 2026-11-30 afternoon (bot runs on builds of e237e02 and 1296f22; two copies on one Mac)

- A unit spawned by the bot while the game was paused did not stay (#179); spawned unpaused it stayed on both copies
  and a merchant's stock and prices matched (78 items). Read in the code, fits what was seen:
  `EntityCreationController.SpawnUnit` only queues the unit and the queue is worked on a tick of an unpaused mode.
- A unit announced by the host and made on a joined copy that is paused in the same moment showed as "waiting"
  there while the host had it (#235). Not yet seen with the fix (`enternow`, calls `Game.EntityCreator.Tick()`).
- Travel into a fight: `SaveManager.IsSaveAllowed()` refuses in combat, so the host could not make the arrival save
  (#187). With the save taken in the loading screen (`Game.SaveGame` runs through `LoadingProcess`) the client
  received it 2 s after the host arrived and was in step with the fight running.
- A host loading screen took about 2.5 minutes while the host's window was in the background on the shared Mac.
- Turn-based mode: same initiative order on both copies at the start of a fight. Bot steps then took 4 minutes each;
  read from the code (not confirmed in the game): the bot held each step for a save the game refuses in a fight.
- Conversations: same cue on both, the client's answer advanced the host's conversation, and a conversation that
  opens a trade window opened it on both. The joined copy keeps an ended conversation open for 4 s by design.
- `castcheck` and `spellcast` scenarios passed (15 and 8 steps).
- Guessed, not seen: everything merged in batches 8 to 10 (spell preparation applied on the host, castfix, weather,
  ability damage, death's door, game over, one-sided units, map key, camp notices and ambush units, map travel
  shown, map encounter follow, held item use, screen-line queue, enternow).
- Gap 2, party wipe (2026-12-07, code only, not run): a welcomed joined copy's own party-defeated check
  (`GameOverController.Tick`, prefix) is now behind the switch "partywipe" (on by default; off = the game's check runs
  there as before the hook). Rule in `src/Partywipe.cs`: wait for the host while the host plays on, follow the host
  (the "showgameover" screen) once the host is on a game-over screen; a line (at most every 30 s) when every character
  here is down. The revive of a character dead here and alive for the host (`ApplySnapshot`) is decided by
  `Partywipe.ReviveGate` / `ReviveOutcome` (the throw path of the game's Resurrect: state set directly, then give up).
  Guessed: that "all down" is `IsDead` on every `Player.Party` unit; that the host's game-over screen reaches the copy
  through `Session.HostActivity` in a real wipe (scenario `party-wipe` never ran); what the game does on the host
  between the wipe and its screen. Seen: only the earlier all-down revive throw (see the revive comment).
- Read, not run (2026-12-08, chapter 7 thread; blueprint dump and the 2.1.7b assembly): the game's last conversation,
  the Interchapter book `Epilogues`, ends with `GameOver(Won)` in its FinishActions (`GameOverReasonType`: PartyIsDefeated 0,
  EssentialUnitIsDead 2, KingdomIsDestroyed 3, Won 4, QuestFailed 5). Won used to become the activity code
  `gameover-other`, which "showgameover" does not copy, so a joined copy whose own book closed before the host's (its
  GameOver refused by "hostgameover") would never end; it is now `gameover-won` and copied. The Cursed King's
  "fifteen days" are `CursedKing/06_DoomCounter_short` (AutoFailDays 15) and `05_DoomCounter_long` (20), game clock,
  each failing into `GameOver(QuestFailed)`: a hard game over. The curse itself is one aura buff
  (`LanternKingCurseBuffStack1..4`, AddAreaEffect) that hands out the party and enemy effect buffs. The Battle of Words
  (`LKBattle_FinalDungeon_dialog`) detaches the whole party (`PartyMembersDetach`, no exception) for a scene. Unknown:
  what the game's end screen offers after Won (answered 2026-12-10 from the 2.1.7b IL and run 906b q906b019: there is
  none; `Player.GameOver(Won)` calls `Game.ResetToMainMenu(null, null)` and never starts the GameOver mode, so every
  copy goes to the main menu), and whether a joined copy's book closes with the host's. Scenarios `epilogue-end`, `ch7-*` (never run in the game).
- 2026-12-10 (run 906b, IL 2.1.7b), the end of the game:
  - Seen (q906b018, party-wipe): `MarkedForDeath` on every party member out of combat, without the "true death" setting,
    is a death the game undoes at once: each member was back up with 1 hit point and `RecentlyDeadBuff` (the death's door
    mark), so `GameOverController` (game over when no controllable character is conscious and not `Immortality`, IL) never
    fired. IL: `UnitLifeController.OnUnitDeath` sets `IsFinallyDead` for a party member when `ForceKill` is set
    (`GameHelper.KillUnit`), otherwise only with `TrueDeath`. The bot's `party-wipe` now kills with `GameHelper.KillUnit`
    and `party-down` checks it (not yet run in the game).
  - Seen (q906b019, epilogue-end): after `GameOver(Won)` the host was at the main menu ("[menu]", phase HostLoading) and
    its activity was "", so the joined copy stayed in the last scene for 5 minutes and the bot held 300 s. IL:
    `Player.GameOver`: Won -> `Game.ResetToMainMenu`; any other reason sets `GameOverReason` and starts mode GameOver
    (dungeon campaign: a special save first). Fixed (not yet run in the game): a copy that ran GameOver(Won) reports
    "gameover-won" until a game is loaded again (`Showgameover.StoryEnd`), the joined copies follow (showgameover maps
    Won), and the bot runs its steps at the main menu after the story's end. Guessed: that a joined copy at the main menu
    loads the host's next co-op save after the host loads a backup there.
- Unknown: whether real summons hang on a paused joined copy the way the bot's spawn did; whether `onesided` and
  `mapcheck` give false alarms in real play; whether weather written on the joined copy eases cleanly.

## Observed in the game on 2026-12-06 (game run A on 0.9.4; two copies, one Mac, TCP, bot-driven)

- Both copies stayed in step in every scenario (`expect-instep` passed); no failure was a sync bug.
- Both copies identify as one Steam account even over TCP: the host-turns hand-over held one merged
  who-controls-whom line (inferred from `turn-check` counts; the keys themselves are not in the logs).
- The host's party screen refused to confirm with Tartuccio toggled out of a party of three (screen stayed open).
  Why (required companion?) is a guess.
- 17 kobolds marked dead by the bot's cleanup (ForceKill + LifeState Dead) were still not applied 15 s later; motion
  then counted them living on the joined copy. Whether the game was paused meanwhile is not known.
- The party member at index 0 in the test save did not sleep from Sleep at DC 60 (also in r92a); Pit and Mirror Image
  landed in the same run. Elf immunity is a guess.
- Every own move order on the joined copy stayed "never started" (UnitCommand.IsStarted never seen true); one Move
  start was seen in the soak. Not explained.
- Soak 15 min: mod time per frame 3.2 ms (host), 2.5 ms (client); one 1.5 s host frame in `bridge.itemstate` during a
  garbage collection.

## Learned from the game's code on 2026-12-07 (game data scan rows 4 to 14; IL read, not run)

- No unnamed story-travel action loads an area (`TranslocatePlayer`, `CommandTeleportParty`, `GlobalMapTeleportLast`,
  `AreaEntranceChange`, `CommandMoveOnGlobalMap`, `CommandStartSpecialEncounter`, `ShowMultiMap`).
- Dungeon DLC: `PlayerDungeonState.m_Seed` and boons are saved; a stage rolls its contents only on its first load
  (`StageArea != CurrentlyLoadedArea`), so a joined copy that takes the host's save does not roll its own [guess until run].
- `Demoralize.RunAction` rolls its own `RuleSkillCheck` and adds buffs with `UnitHelper.AddBuff`; `ContextActionSkillCheck`
  has Success / Failure lists. `ItemTrigger` handles `IItemsCollectionHandler.HandleItemsAdded/Removed`.
- Details and the switches made from this: `docs/research/data-scan-rows-4-14.md`.

## Learned from the game's code on 2026-11-29 night (round 7 helpers; read, not run)

- Observed in IL: every rules die goes through private static `RulebookEvent.Dice.D(int rolls, DiceType dice)`, one
  `UnityEngine.Random.Range` call per die; Unity's stream is shared with many cosmetic users and nothing in the game
  seeds it (no caller of InitState/set_state/set_seed); it is not in the save.
- Observed: `RuleRollD20.m_PreRolledResult` and `RuleRollDice.Override(int)` exist (a way to inject a known roll).
- Observed: AI think timing uses Time.time plus random noise; hits land on an animation event; `TimeController.Tick`
  uses min(deltaTime, timeScale/12).
- Observed: saves are made by `JsonSerializer.Create(DefaultJsonSettings.DefaultSettings).Serialize` on
  `Game.Instance.Player` (CrossSceneState set to null), on `CrossSceneState` (party.json) and per area; settings use
  `[JsonProperty]` members, TypeNameHandling.Auto and PreserveReferencesHandling.Objects; no serialization callbacks.
- Guessed: serializing a live section outside SaveRoutine (without PreSave/TurnOff) gives the same data both copies
  would save; the first in-game statehash run will show which members need dropping.
- Guessed: Unity's Mono gives the same normalized IL hashes as desktop Mono (if not, the same-build rule logs it as
  the check's own fault and switches nothing off).

## Learned from the game's code on 2026-12-07: script zones (IL read with Mono.Cecil; not run)

- Observed in IL (2.1.7b): every enter and exit of a script zone goes through two private methods of
  `Kingmaker.View.MapObjects.SriptZones.ScriptZone` (namespace spelled so), `AddUnit(UnitEntityData unit)` and
  `RemoveUnit(UnitEntityData unit)`. Each changes `m_Inside` (private `HashSet<UnitEntityData>`), runs the zone
  blueprint's `EnterActions`/`ExitActions` (`BlueprintScriptZone`, under `TriggerConditions`, in a
  `ScriptZoneTriggerData` context), invokes `OnUnitEntered`/`OnUnitExited` (UnityEvent), raises
  `IScriptZoneHandler.OnUnitEnteredScriptZone/OnUnitExitedScriptZone` (`ScriptZoneTrigger` and other listeners), and
  for `m_OnceOnly` sets `IsActive` false.
- Observed: callers are `CheckUnit(unit)` (from `ScriptZoneController.Tick`, for each `AwakeUnits` unit with
  `HasMotionThisTick`, or every unit when the zone's `ActiveChanged`; tests not dead, `m_PlayersOnly` →
  `IsPlayerFaction`, `ContainsPosition(unit.Position)`, not untargetable) and `HandleUnitDestroyed`/`HandleUnitDeath`.
- Observed: `m_Inside` is not saved; `OnAreaDidLoad` fills it from positions without running anything,
  `OnAreaBeginUnloading` clears it. `ContainsUnit(unit)` = `IsActive && m_Inside.Contains(unit)`.
- Confirmed by the compiler (cloud build against the owner's 2.1.7b libraries, 2026-12-07): `ScriptZone.Data` (a
  `MapObjectEntityData`), `IsActive`, `OnceOnly`, `Blueprint`, `ContainsPosition(Vector3)`, `ActionList.HasActions`,
  `MapObjectEntityData.View`. Used by switch `zonehost` (`src/Zonesync.cs`, `GameBridge.Zonesync.cs`).
- Guessed: a scene zone's `MapObjectEntityData.UniqueId` is the same on both copies (it comes from the scene, as for
  the other map objects the mod already pairs by id).

## Learned from the game's code on 2026-12-08: zone on/off state and dialog history (reflection; compiled against, not run)

- Observed (reflection over 2.1.7b Assembly-CSharp): `ScriptZone.ScriptZoneData : MapObjectEntityData` has a public
  field `bool IsActive` and a `View` (`ScriptZone`); `ScriptZone.IsActive` has a public setter. `Player.Dialog` is a
  `Kingmaker.DialogSystem.State.DialogState` (saved as `m_Dialog`) with public fields `HashSet<BlueprintCueBase>
  ShownCues`, `HashSet<BlueprintAnswer> SelectedAnswers`, `HashSet<BlueprintDialog> ShownDialogs`,
  `HashSet<BlueprintAnswersList> ShownAnswerLists`, `Dictionary<BlueprintAnswer, CheckResult> AnswerChecks`.
- Confirmed by the compiler (cloud build against the 2.1.7b libraries, 2026-12-08): all of the above as used by switches
  `zonecheck` and `dialoghist` (`src/Zonecheck.cs`, `src/Dialoghist.cs`); `coretypes: ok`.
- Guessed: `ScriptZoneActivate`/`ScriptZoneDeactivate` go through the `IsActive` setter; the dialog lists only grow
  between save loads and a check result is written once (the cache in `Dialoghist.Cache` relies on the counts).
- Observed in the game (Windows PC, 2026-12-08, one pair, starting mansion): a plain conversation played to its end by
  host and joined player left the same history on both copies (`cues 35`, `answers 11`, `dialogs 5`, equal hashes); a
  zone switched off on the host only showed in the joined copy's `info.zones.off` note and went when switched back.
  Still unknown for barks and for cues skipped by a fast answer.

## Learned from the game's code on 2026-12-08: when a kingdom day can pass, and what it changes (IL read with Mono.Cecil; compiled against, not run)

- Observed (IL, 2.1.7b): `KingdomTimelineManager.CanAdvanceTime()` needs the party's world-map place
  (`GlobalMapState.PartyLocation`, i.e. `PartyPosition.Location`) to equal a claimed region's `Settlement.Location`.
  It is not "any world-map place": the PC's `throne-witnessed` run (12 skips, 2026-12-08) stood in the starting mansion.
  `KingdomStarter.FoundKingdom` claims `KingdomRoot.BlueprintRegionCapital`; `RegionState(BlueprintRegion)` builds the
  prebuilt settlement with `Location = SettlementGlobalmapLocations.FirstOrDefault()`. `GlobalMapTeleport.RunAction`
  off the map sets only `Player.GlobalMap.PartyPosition`.
- Observed (IL): `UpdateTimelineOneDay` removes kingdom buffs whose `EndsOnDay` came, runs `SettlementState.Update` and
  `Artisan.Update` for every region, may start claim and upgrade projects, then BP, unrest mitigation, advisors'
  auto-assign, ignored events failing, `RollRandomEvents` (decks), rank-up events, and trims `FinishedEvents`.
  `KingdomEventHistoryEntry.SolvedInDays` is written only on resolution; `TriggeredOn` only in `KingdomEvent.Start`.
- Derived: a joined copy patched in place (`KingdomPatch`, plain values only) kept expired buffs, old decks, a shorter
  event and timeline history and stale artisans until the host's next save; nothing compared them. Switch
  `kingdomdeep` puts them in `story.kingdom`: buffs that ran out, decks and timeline history are copied in place (a
  plain day loads no save); event history, artisans, alignment, advisors on offer and free buildings ("deep") load the
  host's save for that copy. Guessed: "deep" changes at about the moments an event starts or ends, so few extra loads
  come of it (an artisan's production end day is left out because a help project moves it daily). To check in the game: `kingdom-long`, `kingdom-table` (save loads per block).

## Learned from the game's code on 2026-12-08: when a unit dies of damage (IL read with ikdasm; compiled against, not run)

- `UnitLifeController.TickOnUnit` (2.1.7b): `Damage >= HitPoints + Constitution` is death for anyone. A regenerating unit
  (`UnitState.IsRegenerate`) at `Damage >= HitPoints` is only down. Otherwise `Damage + DamageNonLethal >= HitPoints` is
  down (unconscious) for a unit with `UnitState.AllowDyingCondition` (party members, pets) and death for the rest, unless
  `TryUseFerocity`. `HitPoints` is the stat's modified value; temporary hit points are not in the comparison.
- So a joined copy that copies the host's `Damage` kills a non-party unit whose `HitPoints` are lower on that copy while
  the host's still stands. Seen (2026-12-08 PC runs on main ce3c63d3, drop-hold-fight and the travel-into-fight rerun):
  the bot's `spawn ... hp 2000` raised the base hit points on the host only; joined copies showed `units.dead` +1 and
  `units.inCombat` -1, "no living enemy" for the bot's attack, and the "left the fight on this copy ... put back" line for
  every party member, over and over. Switch "hpgap" (`src/Hpgap.cs`) holds such a unit one hit point short of death
  here; the bot's spawn now sends the raise. Not yet run in the game.

## Learned from the game's code on 2026-12-08: where a spell reaches its target, and spell resistance (IL read with ikdasm; compiled against, not run)

- Every ability effect on a target ends in private static `AbilityExecutionProcess.DoApplyEffect(AbilityExecutionContext
  context, TargetWrapper target, AbilityApplyEffect applyEffect)` (from `ApplyEffect`, `ApplyEffectImmediate`,
  `ScheduleEffect` and the approaching effects in `ProcessRoutine`). It makes `RuleSpellResistanceCheck` only for a target
  unit that is not the caster and an ability without `StickyTouch`, and returns before `applyEffect.Apply` when resisted.
- `RuleSpellResistanceCheck.OnTrigger` draws a d20 whenever the target is neither immune nor `IgnoreSpellResistance`,
  also when it has no spell resistance (the draw then decides nothing). `IsSpellResisted`: false with the initiator's
  `PrimalMagicEssence` or `IgnoreSpellResistance`; true when `TargetIsImmune`; else, when `HasResistanceRoll` (spell
  resistance above 0 and the ability allows it), `SpellResistance > SpellPenetration + Roll`. Immunity and the value both
  come from `UnitPartSpellResistance`; a unit without that part is never resisted.
- Guessed, not seen: a joined player's own spell reaches this check one round trip before the host's (as its swings do,
  2026-12-08 Windows run), so "srhost" alone left those checks to the joined copy. "srwait" holds the call until the
  host's result is there.

## Learned from the game's code on 2026-12-08: party lists, the party screen, negative levels (IL read with Mono.Cecil; compiled against, not run)

- Observed in the game (PC run, PR 738 scenarios, table of 3, run twice): the host listed Nok-Nok twice in the reserve
  after the bot's "dismiss" of a Nok-Nok already in the reserve; "party-screen close" found the screen flag open but no
  GroupManager object; "negl-apply" threw NullReferenceException on a member under the "protect" cheat buff.
- `Player.RemoveCompanionInternal(unit, stayInGame)`: `PartyCharacters.Remove(unit)` then `RemoteCompanions.Add(unit)`
  with no check that the remove happened, so on a reserve member it adds a second entry. `AddCompanion` does
  `RemoteCompanions.Remove` then `PartyCharacters.Add`. The bot now calls RemoveCompanion only for party members.
- `GroupManagerBase.Show(bool)` is `gameObject.SetActive(state)` (and fills or clears the screen); `GroupManager.Close()`
  returns early, still open, while a required companion is left out. A screen whose object goes away without
  `Show(false)` left the mod's flag open for good (guess for the cause: the mechanics reload between the open and the
  close); the flag now checks for the object (`GroupScreenOpen`).
- `UnitPartNegativeLevels.Add` -> `UpdateBuff` -> `UnitHelper.AddBuff(owner, NegativeLevelsBuff, ParentContext, ...)`
  (a null context is fine) -> `BuffCollection.TriggerRuleApplyBuff`, which answers null when buffs are disabled, the
  unit is dead, or `RuleApplyBuff` refuses; UpdateBuff then calls `RelatedBuff.CallComponents` with no null check
  (NullReferenceException). The level's data is added after UpdateBuff, so a throw leaves no level behind. Guess: the
  invulnerability cheat buff (`BlueprintRoot.Cheats.Iddqd`, "protect") is what refused it; not confirmed.
- `Add` with `EnergyDrainType.Permanent` and `SavingThrowType.Unknown` logs "Saving throw type is missing" and uses the
  next value (Fortitude).
- 2026-12-10 (IL, ikdasm of 2.1.7b; not run): `UnitReturnToConsciousController.MakeUnitConscious` (called every tick, out
  of combat, for every unit that is not conscious and not finally dead, so also a dead party member) has
  `while (part && part.Count >= CharacterLevel) { c = part.Count; if (part.RemoveTemporary(false) != c) continue;
  if (part.RemovePermanent(false) != c) continue; LogError(...); break; }` (IL_0110..IL_015d). Both removes return how
  many levels they took (0 or 1), so with only PERMANENT levels >= level the loop never ends: the main thread hangs.
  A unit dies at negative levels >= CharacterLevel (`UnitLifeController.TickOnUnit` IL_001f, the controller registered
  just before this one in `GameModesFactory.Initialize`). Guess, strongly backed: this is the host freeze after
  "negl-apply" on a level-1 Vyleen (2026-12-08/09); a player whose character dies of permanent drain hits it too, when
  the fight ends. The game's own drain (`ContextActionDealDamage.DrainEnergy`) builds `RuleDrainEnergy` with
  `ParentContext` = the action's context and triggers it by `MechanicsContext.TriggerRule`; it ends in the same `Add`.
- 2026-12-10 (IL, ikdasm of 2.1.7b; compiled against, not run): `UnitPartNegativeLevels` keeps its levels in a private
  `List<Data> m_LevelsData`; `Data` is a private nested class with public fields `Type` (`EnergyDrainType`: Temporary 0,
  SaveOrBecamePermanent 1, Permanent 2), `Count`, `EndTime` (TimeSpan?), `RelatedBuff`. The penalties come from
  `UpdateBuff` -> `NegativeLevelComponent.Apply(data.Count)` on the buff it adds; a `NegativeLevelsBuff` added any other
  way has Count 0 and gives no penalty. Observed (PC runs q944-2, q940x002/x003): the corrections copied that buff and the
  joined copy's count stayed 0. Switch "neglsync" now sends the split counts and sets them through the part.
  `NegativeLevelComponent.OnRemoved` -> `OnBuffExpired`, which rolls a saving throw for a SaveOrBecamePermanent level
  (dice on each copy; the host's result follows through neglsync).

## Learned on 2026-11-30 night (agents; offline tests, not in the game)

- Observed (a test against UMM 0.33.3's own files, run here): its `0Harmony12.dll` is a wrapper over Harmony 2.0.1
  (it does not load without `0Harmony.dll`). When one prefix returns false the original is skipped, but every other
  prefix and every postfix still run. Earlier notes that say "Harmony 1.2" describe the API the mod compiles against,
  not this behaviour.
- Observed (IL): `Game.SaveGame` runs through `LoadingProcess`, so the mod's `InGame` is false for the length of a
  save (about 4 s seen in an earlier game run); this caused #42 and #23.
- Observed (Mono 6.8, offline): a missing type in a class-level field or an mcs lambda cache field makes the whole
  class fail to load; guessed that Unity 2018.4's Mono behaves the same.

## Known game quirks that look like a desync (from the community bug lists; not seen here, 2026-12-07)

- GUESSED, from the wiki's bug list (risk "E, known game bugs that matter on save and load"): Magic Fang and Combat
  Expertise effects are not restored right after a save is loaded, so a buff list or an attack bonus that differs between
  a copy that loaded and a copy that did not may be the game's own doing, not the mod's. When `buffs` or `combat-check`
  differ for those two only, count it as a known false alarm first and look for a mod cause second. No run has shown it.

## Learned from the game's code on 2026-12-07 (cutscene internals; IL read with Mono.Cecil, compiled against, not run)

- A cutscene is gates and tracks: `CutscenePlayerData.TrackData.Tick` runs one command at a time; the private
  `StartNextCommand()` moves `CommandIndex` on and starts the next (its `EntryCondition` can remove, finish or skip);
  past the last command the track signals its `EndGate` once. `GateData.Activate()` force-stops the incoming tracks and
  sets each started track's `CommandIndex` to -1. `ActivateGate` then calls `GateData.StopExtraTracksOnStart()` unless
  the gate's `ActivationMode` is `AllTracks`: one track kept (`FirstTrack`, or `RandomTrack` with `Random.Range`), the
  others set to `Commands.Count`. [IL, compiler]
- Random per copy inside cutscenes: `CommandDelay.OnRun` (`Random.Range(Time, MaxTime)` when `Random`, into a private
  nested `Data.Time`), `CommandUnitPlayCutsceneAnimation.OnRun` (`Data.FiniteLoopDuration` when
  `m_FiniteLoopRandomDuration`), the gate pick above. Command data lives in `CutscenePlayerData.m_CommandData`. [IL]
- `CutscenePlayerData` is an entity (`UniqueId`); [guess] the id survives a save, so a joined copy that loaded the
  host's save mid-cutscene has the host's id. Used by "scenestep" to pair cutscenes; not seen in a run.

## Learned from the game's code on 2026-12-07 (map-object clicks, thread "clickhost"; IL read, compiled against, not run)

- Observed (IL, 2.1.7b): every map-object use is `InteractionComponent.Interact(user)`: the component's own `OnInteract`,
  then `EventBus.RaiseEvent<IInteractionHandler>(h => h.OnInteract(user, this))` (or `OnInteractionRestricted` when a
  restriction refuses). Only three types implement `IInteractionHandler`: `GenericInteractionTrigger`,
  `DeviceInteractionTrigger`, `DoorInteractionViewTrigger`; their action lists are the object's story consequences.
- Observed (IL): `Interact` is called from `UnitInteractWithObject.OnAction` (an order), `ClickMapObjectHandler.TryInteract`
  (private static), `InteractiveObjectOvertipController.OnClick`, `EntityOvertipVM.Interact`, `OpenLootContainer.RunAction`
  and `MapObjectProximityController.ProcessUnitProximity`. In the three click paths a `Direct` (0) component is used at
  once with `Interact(user)` and an `Approach` (1) one becomes a `UnitInteractWithObject` order (relayed by the mod).
- Observed (IL): `InteractionComponent` subclasses: BuffingArea, DisableTrapInteractionComponent, HiddenComponent,
  InteractionSkillCheck, LootComponent, RestInteraction, ShowBark, ShowDialog, StandardButton, StandardChest,
  StandardDevice, StandardDoor, AggroButton. `LootComponent.OnInteract` and `StandardChest.OnInteract` open the loot
  window through EventBus (so the host must not run them for player 2).
- Observed (IL): unit interactions (`ActionsOnClick`, `DialogOnClick`, `SpawnerInteraction*`, all `IUnitInteraction`) are
  reached only from `UnitInteractWithUnit.OnAction` (a relayed order) and `UnitsProximityController.TickOnUnit`: not a
  Direct-click path, so the scan's row 3 is only about map objects.
- Compiled against the real 2.1.7b dlls in the cloud on 2026-12-07 (`tools/build-mcs.sh`, coretypes ok, 210 of 210
  hooks match). Which objects in the story are Direct is still unknown (scenario `p2-lever` lists and uses one).

## Learned from the game's code and data on 2026-12-08: chapter codes and start presets (IL and blueprint dump; compiled against, not run)

- `Player.Chapter` is chapter x 10 + part. The game's only writers are nine `SwitchChapter` actions: 12 (`Cue_0038`, to Restov),
  21 `VSKE_TrollTrouble`, 22 `Dialogue_BrevoyEnvoy_Safari`, 31 `Dialogue_EnvoyVarnholdIntro`, 41 `ktc41_Dialogue_EnvoyStart`,
  51 `Dialogue_Linzi_Rushlight` (War of the River Kings: Pitax and Irovetti are chapter 5), 61 `ktc61-BloomInvasion-LinziAndAll`
  (the Cursed King), and the area scripts of `OlegsTradingPost` (11) and `CapitalSquareFW` (71). [data]
- `Game.LoadNewGame(BlueprintAreaPreset, SaveInfo)` starts a game from any of 535 presets: with no `Game.NewGameUnit` it adds
  the preset's `PlayerCharacter` or `BlueprintRoot.DefaultPlayerCharacter`, then the companions, then `preset.SetupState()`
  (flags, objectives started/finished/failed, cues and answers seen, party XP, kingdom founded with `StartDay -= day`,
  `CurrentDay = day`, stats, regions, history, active events, leaders, map position). It sets neither the chapter nor the
  clock. `BlueprintAreaPreset.CharGen` is read only by `MainMenu.StartChargen`, so LoadNewGame itself never opens character
  creation. `Player.StartPreset` (public field, saved) keeps the preset, and its `DlcCampaign` is the campaign (None,
  Varnhold, Endless). [IL] Used by the bot action `fixture-preset` (docs/fixtures/BUILDING.md); never run in the game yet.
- Objective names are not unique across quests (`Objective_0001` and others): look objectives up by quest and name. [data]

## Learned from the game's code on 2026-12-08 (area extra scenes, thread "scenesets"; IL read with ikdasm, compiled against, not run)

- Observed (IL, 2.1.7b): an area part's extra scenes are `BlueprintAreaPart.m_ChangeableDynamics` (private
  `AdditionalDynamicEntry[]`; public fields `Scene`, `AdditionalDataBank`, `Condition`). `AdditionalDynamicEntry.Check()`
  runs `Condition.Check(null)` in a try (an exception answers false) and is the only place the condition is asked.
- Observed (IL): `Check` is called by the part's iterators `GetStaticAndActiveDynamicScenes`, `GetActiveDynamicScenes` and
  `GetActiveSoundBankNames`; those are used by `SceneLoader.LoadAreaCoroutine`, `ReloadAreaMechanicsCoroutine`,
  `MatchAreaStaticAndDynamicScenesCoroutine` (also from `Game.MatchStaticAndDynamicScenes`, called by the grass setting),
  `Game.AreaLoadingComplete` (adds the names to `Player.VisitedAreasData`) and the condition `ChangeableDynamicIsLoaded`
  (which asks again now, not what was loaded). Nothing saves the picked set: every load asks again.
- Observed (IL): `IsDLCEnabled.CheckCondition` (protected override) answers `BlueprintRoot.Instance.DlcSettings.Get(DLC).Enabled`.
  `BlueprintArea.GetParts()` lists an area's parts; `SceneReference.SceneName` is the Unity scene name.
- Compiled against the real 2.1.7b dlls in the cloud on 2026-12-08 (`tools/build-mcs.sh`, coretypes ok). Guess, not seen:
  `SceneManager.GetSceneByName(SceneName).isLoaded` tells which extra scenes a copy really has (scenes-print relies on it).
  Still unknown: whether a copy without a DLC can load that DLC's scenes at all (the switch avoids needing to).

## Learned from the game's code and data on 2026-12-08: the Wildcards twins and Varnhold's Lot (IL read with monodis, blueprint dump; compiled against, not run)

- [IL] Kalikke and Kanerah are two units (`Kalikke_Companion`, `Kanerah_Companion`) linked by `UnitPartDualCompanion`
  (`IsActive`, `PairCompanion`). `SwitchOut()` returns early without a pair, when not active or while a switch plays; else
  it moves the pair to its own place, calls `Player.ReplaceCompanion(this, pair)` when this unit is in `PartyCharacters`,
  and swaps `IsInGame`/`IsActive` (through the switch ability's visual when in the game). Callers: game action
  `SwitchDualCompanion` (abilities `SwitchTo_Kalikke_Ability`/`SwitchTo_Kanerah_Ability`), `ContextActionSwitchDualCompanion`,
  `UnitLifeController.SetLifeState` (the active twin falls) and `DialogController.TurnUnit`. `LinkDualCompanions.DoLink(a, b)`
  is public static; `RecruitInactive` spawns a companion out of the game onto `RemoteCompanions`. Used by switch `dualowner`.
- [data] Wildcards quest area is `TaldorTower` (preset `TaldorTower_Enter_Preset`); companions are sent away in
  `Kalikke_TT_enter_dialog` (flag `KaessyQ1_CompanionsLeave`, `PartyMembersDetachEvaluated`) and come back by the area's
  `DeactivateTrigger` (`PartyMembersAttach`). `TOF_Cleared_Twins` is set in `TwinsTOS_dialog`.
- [data] Varnhold's Lot: quartermaster `Dialogue_DLC2_Quartermaster` runs `CreateCustomCompanion(ForFree, MatchPlayerXpExactly)`;
  `CentaursvsSettlers_DLC2_end_dialog` has Intimidate DC 25 (flag `Centaur2ndAttacked` 1 fight / 2 peace); book event
  `Bulette_DLC2_GMBE` sets `CentaurSavedFromBulette`, read by the `NomenTribe` area trigger; the ending is flag `DLC2_Ending`
  (1-4, `Dialogue_DLC2_LK_Final`), read by `CapitalTavern_Indoor` (the general's spawner with `FightFinish_flag`) and others;
  Lostlarn Keep trap teleports go to fixed locators (not random); trap and panel state are flags
  (`LostlarnKeep_TrapI..VI_disabled`, `Trigger_<colour>_disabled`, `TowerPortalActivated`). No random conditions in the DLC2
  dialogs were found (random actions only in cutscenes).
- Guessed: whether a game started from `LostlarnKeep_Level1_Enter_Preset` counts as the Varnhold campaign (the preset has no
  DlcCampaign field in the dump).

## Measured on 2026-12-08: the game's save files and DotNetZip (cloud Mono with the game's DotNetZip.dll; not in the game)

- Four bot-built saves (ch1 end 0.9 MB, sycamore 1.4 MB, stag fort 1.6 MB, epilogue 2.7 MB): every entry is deflated
  except `header.png` (stored, about 0.5 MB in each). Area, party and player JSON is 85-90% of the uncompressed bytes.
- DotNetZip's own deflate (`Ionic.Zlib.DeflateStream`, level Default; `ParallelDeflateOutputStream` for entries over
  512 KB, its `ParallelDeflateThreshold`) gives every deflated entry of all four saves back byte for byte. Python's zlib
  at level 6 matches only the small entries. So the game writes saves with Ionic's ZipFile at its defaults.
- Packed (entries uncompressed, bzip2 in 1 MB chunks): 83%, 40%, 62% and 56% of the file (`tools/savepack/measure.sh`).
  xz would do better (23-41% for the JSON alone) but the game ships no LZMA.
- `Ionic.BZip2.ParallelBZip2OutputStream` hung in `Close` after many small writes (twice, in the suite); single
  `BZip2OutputStream`s on threads of our own do not.
- Players report late-game saves of 50-130 MB (GOG forum, unverified, older game versions). No such save measured here yet.

## Observed in the game on 2026-12-08 and learned from the IL: joined copies left behind after a time skip (thread "catch up after time skips")

- Observed (PC, PR 712 run, artisan-tier, host and joined copy logs): the arrival save on the world map is made in the
  loading screen, and the save kept ready recorded story.map as "" or "travelling" (not comparable), so a location
  revealed on arrival on the host made the joined copy ask three times and get the same out-of-date save each time
  ("sending the one kept ready ... story unchanged since"), then stop ("Still out of step after 3 reloads"). The host
  then skipped 30 kingdom days (game hours 12 vs 732, kingdom turn 0 vs 4, quests 12 vs 19) and no reload came: the
  stop held until a clean check. Fixed by switches rearm, readyonce, mapcatch (src/Rearm.cs, src/Mapkey.cs); not
  rerun in the game yet.
- IL (2.1.7b, read with monodis): LocationData.IsRevealed is an auto-property with a private setter and
  [JsonProperty] (saved); LocationData.Reveal() returns at once when IsRevealed is true, else sets it, raises
  ILocationHandler.OnLocationRevealed and runs each LocationRevealedTrigger.OnReveal action list (story actions).
  GlobalMapRules.RevealLocation(GlobalMapLocation, bool raiseEvent) returns for LocationType 4, calls Reveal(), then
  draws the location. IsClosed, EdgesOpened, IsExplored, IsSeen are public serialized fields. GlobalMapState.
  GetLocationData(BlueprintLocation) adds an entry when there is none. So a joined copy sets IsRevealed through the
  setter first and then calls RevealLocation only to draw: no reveal actions run twice.
- Not compared after a skip, and left to the host's save: visited-area data and LocationData.IsExplored/IsSeen/LastVisited
  (a skip of more than 3 hours loads the host's save, and rearm keeps that working after a stop). A skip of up to 3 hours
  is moved in place (AdvanceGameTime), so the joined copy's own clock runs those.
- 2026-12-08 (IL, 2.1.7b, Mono.Cecil in the cloud; switch restdrift, src/Restdrift.cs): compared and corrected in place
  since, as story.encounters / story.camp / story.compstories: Player.REManager (RandomEncounterManager: private
  serialized m_LastEncounterInRegionTime Dictionary<RegionId, TimeSpan>, m_SecuenceOfNormalEncountersLength int,
  m_LastCampEncounterTime TimeSpan; written only by OnGlobalMapEncounterStarted / OnCampEncounterStarted with the
  copy's own TimeController.GameTime), Player.Camping (CampingState: public ExtraEncounters, KnownRecipes, PlayedBanters;
  CampsCount and LastCampTime are not serialized; ExtraEncounters are never removed by a rest roll, only by the
  RemoveCampingEncounter action) and Player.CompanionStories (private m_Stories Dictionary<BlueprintUnit,
  List<BlueprintCompanionStory>>; CompanionStoriesManager.Unlock only adds to that list: no event, no action).
- 2026-12-08 (IL): there is no timed vendor restock in 2.1.7b. Shared vendor tables (Player.SharedVendorTables, private
  m_Dictionary) change by deals, the story actions AddItemsToVendor / RemoveItemsFromVendor / ItemAddVendorTable, the
  dungeon's PlayerDungeonState.AddItemsToVendors, and VendorLogic.CleanupStoreItems in BeginTrading (drops sold goods
  older than CleanupStoreItemsFrequency). Shown as info.vendors (report only); a joined copy takes the host's whole list
  each time trading opens (thread "vendor").

## Guesses still open (behaviour, not names)
- 2026-12-06 (#370/#387, guess): that the buffs random picks in spells give are carried by the host's corrections
  often enough for leaving them to the host to help. (Their namespace, `Kingmaker.UnitLogic.Mechanics.Actions`, was
  confirmed the same day from the test copy's 2.1.7b `Assembly-CSharp.dll` metadata.)

- 2026-12-07 (gaps 4, 9, checked on main): a conversation's own actions (gold, items, XP, rest, vendor) running on
  every copy stays a GUESS; docs/research/scripted-actions.md lists the rows as "runs here too". Items and gold are
  handled by switch `rewardhost` (#538, not run in the game). `tests/scenarios/dialog-pay.txt` is written to look at gold
  and experience on both copies after a real conversation; never run in the game. No behaviour was changed.
- 2026-12-07 (gap 9): after Repair writes quest/objective state in place the journal is redrawn by switch `journalrefresh`
  (#547, `GameBridge.Journalrefresh.cs`); not run in the game. Unknown: enchantments added at run time are not copied
  (GameBridge.Itemstate.cs; reported only as info.items.enchants), so two copies can differ in them; unknown whether
  that is ever seen. The buy-back `SellTime` is not copied; [IL 2.1.7b, checked 2026-12-14] only
  `VendorLogic.CleanupStoreItems` reads it (and the item split copies it), so a joined copy lists the host's sold goods
  like any other good, at the same price, and the host's goods list decides when they go (src/Buybackpick.cs). Unknown: companion influence/approval is only reported (info.companions.influence, #548), not
  copied; whether copies drift is not known until a game run.
- 2026-12-07 (gap 11): the state digest is a flat list of keys, each compared on its own. `Digestbuckets` now groups
  differences by the key's first part ("story 3, party 1") in the state-check line; no wire change, protocol unchanged.
- 2026-12-07 (gap 7): installers warn when the game's Assembly-CSharp.dll hash is not in tools/tested-builds.txt.
  That file is empty on purpose: the owner fills it from a tested install. The Windows installer path has not run on Windows.
- A vendor's stock is the same on two copies after the same save, so a client's purchase is found in the host's stock.
- A conversation's own actions (experience, fights, opening a vendor) are safe to run on every copy. Items and gold
  were not (2026-12-06, #538, read in the code and reproduced against the fake game only): the joined copy reported
  the reward as a pick-up and the host took the same again from nearby loot. Switch `rewardhost` leaves gains made
  inside an action list out of the pick-up report; not yet run in the game.
- The gold flicker after a client's purchase (run 1128k-q: "gold: host=597 here=622") came from the client applying
  the host's pre-deal inventory: `ApplyInventory` always fills a gold or item shortfall, and the gold grace only keeps
  a surplus. Reproduced against the fake game only; the fix (hold gold and traded items until the host's figures
  match, at most 10 s) has not been run in the game.

- `UnlockableFlagsManager.Unlock` / `SetFlagValue` / `Lock` on a client have no side effects beyond the flag itself.
- A client that loads an older save than the host's state is brought into step by corrections and the state check.

- The story fingerprint (chapter, hours, levels, party, roster, quest states, unlocked flags) is equal on two copies
  that loaded the same save and stays equal while nothing story-related happens. If not, the client would ask for
  saves needlessly; the three-fruitless-loads guard limits the damage.

- Enemy AI and scripted NPC orders all pass through `UnitCommands.Run` (the inner overload is now the one hooked).
- Skipping `RuleDealDamage` / `RuleHealDamage` `OnTrigger` on clients has no side effects beyond "nothing applied".
- A unit dies on its own once `Damage` is written past its hit points.
- Coins lying in loot are stacks of `BlueprintRoot.CoinItem` or `SystemMechanics.GoldCoin`.
- `Player.GainMoney` accepts a negative amount.
- `UnityModManager.modEntries`, `ModEntry.Active`, `Info.Version`, `OnUpdate` behave as their source reads.
- The save folder is `Application.persistentDataPath/Saved Games` and saves are `.zks` files.
- The game starts Steam itself before or shortly after mods load.
- (2026-12-06, "facing", #324 item 5) `UnitEntityData.Orientation` is a heading in degrees (the bot and the motion
  part read it as one), and setting `DesiredOrientation` on a standing unit with no command makes the game turn it
  there on its next unpaused ticks without a move. Neither has run; the "facing" scenario checks the second.

## Unknown

- Why macOS stamped two quit-time crash reports of older game processes 22:48:51 on 2026-11-27, when no copy was being closed.
- Which story flag a client sets by opening a container that the host does not set.
- Why loading one save crashed the test copy on 2026-11-27 with the mod idle, and why that save then disappeared from its slot.
- How to give the test copy a save folder of its own.
- Whether Steam allows lobbies and peer-to-peer sessions under this game's app id.
- Whether the Steam overlay opens on macOS for this game.
- Whether Windows and macOS builds of the game are the same version and load each other's saves.
- Whether a save reused through one `SaveInfo` overwrites cleanly each time.
- Whether skipping damage rules on clients has side effects (on-damage triggers, concentration checks).
- Whether a copy started outside Steam stays a separate game or hands over to the Steam install.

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
- No in-game bot yet. The isolated test install now exists (a copy of the owner's install, made by the owner).

## Read from the 2.1.7b IL on 2026-12-07 (summons and the character lists; not seen in a game run)

Read with Mono.Cecil from `/mnt/project-files/gamelibs` (Assembly-CSharp.dll).
- `RuleSummonUnit.OnTrigger` spawns the unit with `EntityCreator.SpawnUnit(bp, pos, rot, Initiator.HoldingState)`: the summoner's own entity
  state. `Player.UpdateCharacterLists` (run on every read of `ControllableCharacters`/`AllCharacters` after an invalidation) rebuilds both
  lists from `PartyCharacters` plus EVERY `UnitEntityData` in `Player.CrossSceneState.AllEntityData`; `AddCharacterToLists` puts a unit in
  `AllCharacters` always and in `ControllableCharacters` when it is in game, not detached and not an ex-companion. So a summon of a party
  member (whose state is the cross-scene one: `Game.AddUnitToPersistentSate` adds to it) is probably IN both lists, alive or dead. This
  contradicts #445's guess that a summon is not in `ControllableCharacters` (the design's A5 row says the same). GUESSED: that the party
  members' `HoldingState` is the cross-scene state (the adding path is read, the holding of the party was not).
- What removes a dead summon is `EntityDataBase.Destroy()` (picked up by `EntityDestructionController.Tick`, which scans the area's states AND
  the cross-scene state). Callers read: `UnitEntityView.PlayDeathEffect` (started by `HandleDeath` only when the view `IsVisible`),
  `DropLootAndDestroyOnDeactivate.OnFactDeactivate` (a buff component; which buff carries it is blueprint data, not in the DLL),
  `UnitPartSummonedMonster.PostLoad`, `ContextActionUnsummon`, `SummonedUnitsController.DestroyUnitIfCasterUnconsciousOrMissing`.
  So a killed summon that is not visible on a copy (or whose buff does not carry the component) may stay in that copy's lists: UNKNOWN for
  normal play; scenario `summon-death` (PR 607) shows it on the two copies.

- [run] 2026-12-08, Windows run G (`summon-death`): the game keeps a dead summon in `ControllableCharacters` and `AllCharacters` on both copies (`summon-lists`: `ctl8-all8 ... dead`
  before the scenario's own summon, `ctl9-all9` after it and after it died; host and joined copy equal at every step). So a summon IS in `ControllableCharacters` (alive or dead),
  as the IL reading above suggested, and the host/joined difference of run F (the host kept it, the joined copy dropped it) did not show again. Unknown: what made run F differ.

## Read from the 2.1.7b IL on 2026-12-08 (area effect rounds; compiled against, not seen in a game run)

Read with a small reflection dumper (method bodies as IL) from `/mnt/project-files/gamelibs` (Assembly-CSharp.dll).
- An area effect's rounds: `AreaEffectEntityData`'s execution process (`CreateExecutionProcess`, `<CreateExecutionProcess>d__43.MoveNext`)
  subtracts `TimeController.GameDeltaTime` from `m_TimeToNextRound` each tick; at `<= 0` it calls `m_Blueprint.HandleRound(m_Context, this)`
  and sets `m_TimeToNextRound = 6` (not `+= 6`: a frame's overshoot is lost each round). The constructor does not set it, so round 0
  runs on the area's first tick. So a copy's round count of an area is its own clock's, but the k-th round is the k-th on every copy.
- `BlueprintAbilityAreaEffect.HandleRound(MechanicsContext, AreaEffectEntityData)` (public) calls each `AbilityAreaEffectLogic` component's
  `HandleRound`; `AbilityAreaEffectRunAction.OnRound` opens an `AreaEffectContextData(area)` scope and, for each of `UnitsInside`,
  `context.GetDataScope(unit)` (a `MechanicsContext.Data` with `CurrentTarget` = the unit) and runs `Round.Run()` synchronously. So a
  `RandomAction` in `Round` runs once per unit inside per round, and `ElementsContext.GetData<MechanicsContext.Data>().CurrentTarget.Unit`
  names the unit while it runs.
- `WildGazeAreaEffect` (04f6b9af9fa6fac479e655f2331b1716, blueprint dump): 60 ft cylinder; `Round` = if the target is an enemy of the caster,
  a `RandomAction` of two weight-1 branches (one a saving throw, one empty). `AreaEffectEntityData` keeps the unit of an area on a unit in
  the private `m_Target` (TargetWrapper). `new MechanicsContext(caster, owner, blueprint, parent, target)` is public;
  `AreaEffectsController.SpawnAttachedToTarget(context, blueprint, unit, duration)` calls `Spawn(context, blueprint, unit, duration, true)`.
- Used by the area round pairing (src/Arearound.cs, switch "scriptrolls"). GUESSED: that `HandleRound` is the only caller of the `Round`
  lists; that `m_Target` is never replaced after an area is made.
- Who is inside (read with monodis for #745): the execution process calls the private `UpdateUnits()` on every tick before the round
  check. `UpdateUnits` asks every unit of `State.Units` (`State.AwakeUnits` when the blueprint has `IgnoreSleepingUnits`) through
  `UpdateSingleUnit` -> `ShouldUnitBeInside` (in the game; awake if `IgnoreSleepingUnits`; alive or `AffectDead`; unless the shape is 3,
  `Shape.Contains(position, corpulence)` and no line-of-sight obstacle from the view's point; not untargetable) and, for a unit not yet
  inside, `TryOvercomeSpellResistance`. The bounds query in it (`Area.InteractiveObjectGrid.GetInBounds`) is for map objects, not units:
  the older guess that only units in the shape's bounds are asked was wrong.
- `AreaEffectsController` is registered for the game modes Default, Dialog and Rest only (`GameModesFactory.Register`, array
  1, 3, 8), not Pause: while the game is paused no area ticks, so nobody enters or leaves and no round runs. A joined copy's new area,
  held empty by "areafollow" until it is paired with the host's, stays empty through a pause that came before the pairing (the soak's
  `info.areas ... in6` on the host, `in0` on every joined copy, after the host's auto-pause at the fight's start; #745). Not seen
  directly in a run: the soak logs show the pause, the empty cloud and the host's buffs copied (+4), and no area note after the unpause.
## Read from the 2.1.7b IL on 2026-12-08 (group rules for 3-4 players, N-PLAYER P2; reflection on the DLL, not run)

Read with System.Reflection (member lists, and call sites found by scanning method bodies for call tokens) from
`/mnt/project-files/gamelibs/Assembly-CSharp.dll`.
- `DialogController.SelectAnswer` is called only from the dialogue UI (`AnswerVM.OnChooseAnswer`, `DialogueSystemButton.OnClick`,
  `TempOptionUI.OnClick`, `DialogSystemButtonVM.OnChooseAnswer`), the book-event character pick (`BookEventChooseCharacter.Confirm`,
  `BookEventChooseCharacterVM.ConfirmUnit`, `CharacterSelectorVM`) and `Kingmaker.Kingdom.AI.HeadlessDialog.RunDialog` (the kingdom's
  AI). So the mod's answer hook sees players' clicks and the kingdom AI only; "dlgspeaker" acts only inside the conversation the host
  announced, which leaves HeadlessDialog alone. `BlueprintAnswer.DisplayText` (string) exists (used for the suggestion line).
- **No cutscene skip exists for the player.** No member named like skip, stop, fast, speed or escape on `CutscenePlayerData`,
  `CutsceneController`, the UI or input types does it; `CutscenePlayerData.Stop()` and `Paused` are called by scripts and cheats
  (`CheatsCutscenes.StopCutscenes`), not by a key or button. The skippable things are the rest camp's phase skip
  (`RestController.SkipPhase`, `IRestCampUIHandler.HandleSkipPhase`), the kingdom's skip-day and dialogue lines. So design 5.2's
  unanimous cutscene skip has nothing to hook; not built. GUESSED: none of the DLC areas adds a skip (not read: blueprint data).

## Observed on the Windows PC on 2026-12-08 (camp-camouflage, PR 685; two copies)

- Host `leader.Commands.Run(new UnitInteractWithObject(fire))` on a `RestInteraction` threw `NullReferenceException` in
  `UnitInteractWithObject.get_TargetObject` (from `Init`), at once and on every later try (PR 716 run, 2026-12-08), with
  the fire's `MapObjectView.Data` set. Cause (IL): `RestInteraction` is a Direct interaction, and the
  `UnitInteractWithObject(InteractionComponent)` constructor logs "map object doesn't support Approach interaction" and
  returns before setting `Interaction` for anything but `InteractionType` 1 (Approach); `get_TargetObject` then reads
  `null.MapObject`. The same order was in `ApplyCampAsk`, so a joined player's camp request never walked the leader
  (the 2026-12-02 "paused" reading of it was wrong). The game's own path: `InteractionComponent.Interact(user)` (public)
  -> `RestInteraction.OnInteract` -> a `UnitApproachCamp` group order. Both now call `Interact`; not yet run.
- `CampingState` builders differ between copies after the bot's `camp-role` on the host (host "Valerie", client none).
  Expected: camp jobs are set only in the host's camp screen and reach the others with the save at every camp's end
  (`AfterRestStop` -> handoff). Not yet seen agreeing after a camp in a run.

## Read from the 2.1.7b IL on 2026-12-08 (game saves losing the party state; Mono.Cecil, not seen running with the guard)
- Observed on the PC (kingdom-weeks, PR 749 at 44ee01c, host): NullReferenceException in
  `SaveManager.<SaveRoutine>d__46.MoveNext` at IL 0x06c9, rethrown as LoadGameException, then the game went to the main
  menu. 0x06c9 is `Game.Instance.Player.CrossSceneState` (ldfld) right after "Finished wait for threaded save" and
  `Player.TurnOn()`, so the party state (`Player.CrossSceneState`) was null when the save ended.
- Observed in IL: `SerializeAndSaveThread`'s first job (`<>c__DisplayClass48_1.<SerializeAndSaveThread>b__0`, on the save
  thread) sets `Player.CrossSceneState = null`, writes `player.json` into the area stash, and puts the saved reference
  back afterwards, with no finally. Its errors are caught by `SerializeAndSaveThread` and passed to
  `UberDebug.LogException(Exception)` (8 IL bytes calling `LogException(Exception, UnityEngine.Object)`), which writes
  only to the game's own GameLogFull.txt. SaveRoutine's wait loop also ends when the task is done or faulted, so a failure
  in another job (party, area) can end the wait while the first job still holds the party state aside.
- Observed in IL: `KingdomTimelineManager.UpdateTimelineOneDay` calls `Game.SaveGame(GetNextAutoslot())` when the kingdom
  date's day is 1 and the game mode is Kingdom (9): the monthly kingdom autosave. `Game.SaveGame` only queues SaveRoutine
  on the LoadingProcess (it starts on a later frame).
- Observed in IL: `Player.TurnOff()` is called only by SaveRoutine; `Player.TurnOn()` by SaveRoutine and LoadRoutine.
- Unknown: what threw in the PC's save (its GameLogFull.txt is shared by every copy and was overwritten). The guard
  (switch "savekeep") now names the save's first error in the mod's log and puts the party state back.

## Observed on the Windows PC on 2026-12-08 (clock-behind; two copies), cause read from the game's code (monodis)

- The bot's `H buff <member> EntangleBuff 100` buff was there 5 s later on both copies (`buff-left ... 550` passed) and
  gone from both by the steps after the clock test ("has no buff named like 'Entangle'"). Cause (IL and the blueprint
  dump): `EntangleBuff` (f7f63307...) has `AddFactContextActions.NewRound` = `ContextActionBreakFree` (UseCMB and
  UseCMD false) -> `ContextActionRemoveSelf` on success. `UnitHelper.TryBreakFree` with neither flag takes the DC from
  `MechanicsContext.Params.DC`; the bot adds the buff with no caster and no params, so `Params` falls back to
  `AbilityParams.Empty` (DC 0) and the Mobility/Athletics check passes: the buff frees itself at its first round tick.
  A buff the bot adds for its duration must have no such tick: `BlessBuff` (87b8c627..., AddStatBonus and a save bonus,
  nothing per round) is used in clock-behind, buffends and cutscene-buff now (not yet run). fizzle still uses
  EntangleBuff for the Entangled condition: only casts in its first 6 s are concentration checks.

## Observed on the PC run of 2026-12-08 and read in the game's code: fixture file names and the twins in a full party

- [IL] `SaveManager.PrepareSave` names a new manual save's file `"{type}_{number}_{name}.zks"` with every character of the
  name but letters and digits turned into `_` (`Regex.Replace(name, "[^a-zA-Z0-9]", "_")`). So "Coop fixture varnhold-lot"
  is the file `Manual_<n>_Coop_fixture_varnhold_lot.zks`, and `fixture-load` looked for `Coop_fixture_varnhold-lot` and
  skipped every fixture whose tag holds a `-` ("no save named ...", PC run 2026-12-08). `Fixture.FileTag` now reads the
  tag back with `_` as `-` (a tag has no `_` of its own, so this is exact).
- [run] `VarnholdDLC2_Enter_Preset` leaves the party as PregenFighterLevel5 alone: Maegar Varn and Cephal are not party
  members (the preset's companion list did not put them there). The build and check recipes no longer check them.
- [run] Both DLC preset starts open a conversation on arrival; `fixture-save` was refused in game mode Dialog. The
  recipes now run `fixture-dialog-close` first.
- [run] `twins-link` in a party of six: Kalikke went to the reserve, so the switch changed no party member and the
  follow rule (which needs the incoming twin in the party) did nothing. `twins-link` now makes room first.

## Observed on the Windows PC (soak, main 7f64f946, 2026-12-08) and read from the 2.1.7b IL and data on 2026-12-09: real summons are not controllable

- [run] soak-fight on four copies: C1's character cast the game's SummonMonsterISingle; every joined copy made the host's
  DogSummoned with the host's id, and `summon-side` answered "controllable no, summoner seen by the mod no" on the host and C1.
- [IL] `UnitEntityData.IsDirectlyControllable` is false for a unit with `UnitPartSummonedMonster` whose own
  `IsDirectlyControllable` is false (after the faction, dead, panicked, detached, PreventDirectControl and ex-companion
  checks; in the capital only the main character and its pet). `ContextActionSpawnMonster.RunAction` copies its own
  `IsDirectlyControllable` field into `RuleSummonUnit`, and `RuleSummonUnit.OnTrigger` into `UnitPartSummonedMonster.Init`.
- [data] blueprint dump (bpdump-out2/abilities): 192 of the 193 `ContextActionSpawnMonster` actions have
  `IsDirectlyControllable` false (SummonMonsterISingle among them). So in 2.1.7b the game's summons fight on their own;
  only the test bot's `summon-make` (which sets the flag) made a controllable one.
- [IL] `Player.AddCharacterToLists` puts every unit of the cross-scene state into `ControllableCharacters` when it is in
  game, not detached and not an ex-companion: no `IsDirectlyControllable` test. So such a summon is "party" for the order
  hook, and its AI orders classify as game AI with control lost (host-decided with "orderhost").
- Consequence (fixed 2026-12-09, src/Summonlink.cs): the mod linked only controllable summons to their summoner, and never
  pets to their master, so a real summon and an animal companion stayed the host's on every copy. Now both are linked
  (summon rule + the host's sweep every 2 s). Not yet seen in a game run with the fix.

## Observed with the game's own code under plain Mono on 2026-12-10 (tools/savemodel; 42 fixture saves, not in the game)
- Observed: with every native (internal-call / P/Invoke) method of the game's dlls emptied by Mono.Cecil, `Game`'s static
  constructor emptied and `ResourcesLibrary.TryGetBlueprint` answered with empty blueprints of the right type, the game's
  own reader (`DefaultJsonSettings.DefaultSettings`) loads player.json, party.json and every area and scene file of all
  42 fixtures (prologue to epilogue, DLCs); player.json written back is identical after normalization.
- Observed: loading does not activate facts or buffs (post-load step not run), so `ModifiableValue.PersistentModifierList`
  is null instead of `[]` and stat modifiers from facts are missing: stored state is complete, derived state is not.
- Observed (IL): `Player.Inventory` is not saved; `Player.PostLoad` sets it to the main character's `Inventory`, the one
  collection every party descriptor's `m_Inventory` points at.
- Observed: serialized alone, each party unit held the whole party (descriptor -> party inventory -> items -> wielders),
  about 525 KB per unit; fixed in the state check by writing other entities as references (`ShRefs`).
- Observed: `Player.Money`, `Chapter` and the party lists were in no statehash item; now the player item `core`.
- Guessed: `Scene.isLoaded` is true for every scene a save holds of the current area (savemodel assumes it).
