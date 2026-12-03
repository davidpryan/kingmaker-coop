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

- The fake-game suite (`tests/`, the AGENTS.md command): 4963 checks, 0 failed at 0.9.2 (2026-12-02), over localhost
  TCP and a fake Steam, plus the sync fuzzer, the decision-channel fuzz case and the mutation twins (`tools/mutants`).
  It started on 2026-11-27 with 64 session checks and 13 over a fake Steam.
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

- Two computers have joined over Steam only once (2026-11-29 evening, with a join code); nothing since then has run on two
  computers, over Steam, or on Windows. Everything else in the game ran as two copies on one Mac over 127.0.0.1.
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
- Unknown then: everything merged after 3d70259. Since seen on 2026-12-02: prone, mirror, stealth and confusion
  with their host switches, save parts (see that date below); damage numbers on player 2 (#317) not yet.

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
- Guessed then: everything merged in batches 8 to 10. Since seen on 2026-12-02: spell preparation applied on the
  host, castfix, death's door, one-sided units, map encounter follow, enternow. Still not seen: game over, map key,
  camp ambush units, map travel shown, held item use.
- Unknown: whether real summons hang on a paused joined copy the way the bot's spawn did; whether `onesided` and
  `mapcheck` give false alarms in real play; whether weather written on the joined copy eases cleanly.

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

## Learned on 2026-11-30 night (agents; offline tests, not in the game)

- Observed (a test against UMM 0.33.3's own files, run here): its `0Harmony12.dll` is a wrapper over Harmony 2.0.1
  (it does not load without `0Harmony.dll`). When one prefix returns false the original is skipped, but every other
  prefix and every postfix still run. Earlier notes that say "Harmony 1.2" describe the API the mod compiles against,
  not this behaviour.
- Observed (IL): `Game.SaveGame` runs through `LoadingProcess`, so the mod's `InGame` is false for the length of a
  save (about 4 s seen in an earlier game run); this caused #42 and #23.
- Observed (Mono 6.8, offline): a missing type in a class-level field or an mcs lambda cache field makes the whole
  class fail to load; guessed that Unity 2018.4's Mono behaves the same.

## Observed in the game on 2026-12-02 (0.8.5 to 0.9.0; two test copies on one Mac, driven by the bot)

Runs: morning pass 10:50–15:00 (first batch on 0.8.5 by mistake, then 0.8.7); 16:12–16:20 on 0.8.8; 17:10 on 0.8.9
(#450: 236 passed, 22 failed, 9 skipped); 19:00 run `check90` on 0.9.0 (#495: 201 passed, 1 failed).

Test set-up:
- A copy that is open when a newer DLL is copied in keeps running the old one; the bot's reload on a changed DLL did
  not happen (0.8.5 ran with 0.8.7 on disk, #427). Since #441 the result file's first line names both builds: seen on 0.8.9.
- Two copies started the plain way share one Unity `Player.log`, and each launch wipes it. Started with the test
  folder's `Start test copy.command`, each copy writes its own Unity log (`-logFile`); used from 12:35.

Seen working:
- 0.8.7: spawn-onesided (a fresh save repaired a one-sided unit, #298), spawn-dialog, gear-owner, deaths-door,
  spawn-fight (one step aside), castfix, spellcast-converted, autopause-name, precheck-autopause, cutscene, book-event,
  menu-pause, save-game-quick, save-game-auto, save-load-cross, client-save-hold, save-rescue, kingdom-view, kingdom-screen.
- 0.8.7, opt-in switches on: spellprep 29/29 and spellprep-metamagic 21/21 (`spellprepfix`), prone (`pronehost`),
  mirror (`mirrorhost`), stealth (`stealthhost`), story-box (`storybox`).
- 0.8.7: map-encounter: a real random encounter on the world map; both copies entered it.
- 0.8.7: save-parts: 78% of a save is unchanged (name, CRC, size) between hand-offs (#25 step 1).
- 0.8.7: kingdom-day ran in part: no advisor could be appointed from the early save, 30 steps skipped.
- 0.8.8: script-teleport 11/11 (cbb1b24), camp-ask answers player 2 (e85673d), loot-chest, loot-differs, stash-put,
  toggles, who-paused, host-windows, join-handoff-rejoin, pause-load, fight (one timing step aside).
- 0.8.8: crowd-40, crowd-aoe, crowd-100: 82/82, in step with every unit present, 213–241 B/unit (budget 320); 45.6 KB/s
  of snapshots per player at 158 units.
- 0.8.9, fixes confirmed: confusion 27/27 (#428, #438), script-roll 15/15 with every pick the host's (#429, #442),
  party-change 30/30 with no whole save after a refused pick (#425, #439: `ReInitPartyCharacters` on the joined copy
  puts the host's party back), spawn-fight 30/30 with `cleanup` and `kill-enemy ... if-any` (#427, #441).
- 0.8.9: clock-jump: one jump of +857 s, then 0.5 s from the host (#426, #440); the copy had started 16.7 s ahead.
- 0.9.0, #435 confirmed (#455): in crowds of 46–158 units player 2's mod time is 1.0–1.7 ms per frame (was 45–70 ms),
  worst frame 447 ms (was 6932 ms).
- 0.9.0: levelup-owner 34/34, experience equal on both copies (#432, #456); decide-epoch 6/6 (#454); confusion 29/29;
  script-roll 15/15; party-change 30/30; party-ask 38/39 with `partyask` (the failure is a script index, #495).

Problems seen (each has its issue):
- #424 (0.8.5/0.8.7): player 2's copy crashed twice while loading the host's save, on a 16 GB Mac at 14.4 GB used and
  11 GB swap (each copy about 4 GB): 11:12 SIGSEGV in Mono's collector (`GC_mark_some`) on a thread-pool worker, the
  crash report written about an hour later; 12:17 the connection closed 4 s into a load, no report.
- #424: one load took 927 s under that memory pressure; after memory was freed loads took 40–65 s and no crash followed.
- #425 (0.8.7): a refused party-screen confirm stayed on the joined copy (story.party, story.levels) and cost a whole save.
- #426 (0.8.7): after the 927 s load the joined copy's clock stayed 976–1053 s behind while the state check said in
  step (46 values); the host had played on after "still loading after 240 s".
- #428 (0.8.7): the host cancelled a confused player-2 character's AI `UnitAttack` as another player's order; the
  host's confusion state stayed "none".
- #429 (0.8.7): scripted picks shifted: received 40, used 32, own 8, three own rolls in one frame; client[1..] == host[5..].
- #432 (0.8.8): after a level-up a player-2 companion had 21000 experience there and 15000 on the host.
- #435 (0.8.8): player 2's mod time 45–70 ms per frame at 46–158 units (host 5.4–23 ms, mostly snapshot building);
  worst frame 6932 ms in `session.messages` during play; the collector ran in 2 frames for 3033 ms; 94% of incoming
  bytes were snapshots.
- 0.8.7: the camp ask threw a NullReferenceException on the host when the fire was placed while paused (e85673d).
- 0.8.7: a `TeleportParty` built without an `AfterTeleport` list leaves the host in the loading screen (bot, cbb1b24).
- 0.8.7: pit counts ended equal (3 and 3), but on the way the joined copy had 5 in the pit, one a kobold the host lacked.
- #450 (0.8.9): pit: player 2's copy put a character in the pit that the host did not; received 3, used 2, held past
  the 3 s wait 3, own Reflex rolls 3: the host's results came after the wait.
- #450 (0.8.9): a kill made while paused (bot cleanup) never reached the joined copy: units.dead 15/14, inCombat 0/1,
  combatDamage 0/68; the state check did not repair units.dead.
- #450 (0.8.9): an auto-pause from player 2's copy still stopped everyone, with its damage checks left to the host.
- #450 (0.8.9): the game's name for Oleg is not "Oleg"; no trap lies within 40 m at Oleg's.
- #495 (0.9.0): the bot's `log-seen` matched its own failure line.

## Read from the game's code on 2026-12-01 and 2026-12-02 (2.1.7b IL, reflection, member lists; not run)

Lines marked "fits" agree with a game observation above; the rest has not been seen.

Death, AI and orders:
- `GameHelper.KillUnit` only sets `UnitState.ForceKill`; `UnitLifeController.TickOnUnit` makes the death on the next
  unpaused tick and clears it; `SetLifeState(Dead)` calls `OnUnitDeath` even when already Dead (#489). Fits #450.
- `ContextActionKillTarget.RunAction()` only sets `MarkedForDeath` (returns early with no target or when
  `GameHelper.IsAttackingGreenNPC`) (#467).
- `UnitConfusionController` is registered for `GameModeType.Default` only: confusion rounds never tick while paused
  (#438). Fits #428's "state none".
- `AiBrainController.ForceTick` ticks every fighting unit's brain, party members too, without checking
  `IsDirectlyControllable`; `UnitPartConfusion.RetainControl` keeps `PreventDirectControl` in each forced round (#438).
- `UnitCommand.CreatedByPlayer` is set by `ClickGroundHandler.RunCommand`, `ClickUnitHandler.OnClick` and
  `ClickMapObjectHandler.TryInteract`, not by ability or action-bar clicks; `AiAction` by `AiBrainController.SelectAction`;
  `Cutscene` in the order's constructor (#436, #449).
- Follow-up orders (charge attack with `IsCharge` and `IgnoreCooldown`, sticky touch, Fast Bombs, eldritch archer) are
  queued by `UnitCommands.AddToQueueFirst`; when the queue is busy `AddToQueueOrRun` only queues them and
  `RemoveFinishedAndUpdateQueue` starts them later (#443, #492).
- `CommandMoveUnit.IsFinished` is `!unit.Commands.Contains(cmd)`: a cutscene move the mod cancelled counts as done and the
  scene goes on; background cutscenes (`Cutscene.IsBackground`) tick outside Cutscene mode (#444).
- A summon is directly controllable when its spell says so (`RuleSummonUnit.IsDirectlyControllable` ->
  `UnitPartSummonedMonster.Init`) (#445).
- `WalkSpeedType`: Slow 0, Normal 1, Charge 2, Stealth 3 (#474).

Rolls:
- Every die of an attack (miss chance, concealment and its reroll, the d20, confirmation, fortification) comes from
  private static `RulebookEvent.Dice.D`; the attack d20 is not a `RuleRollD20` pre-roll, so `m_PreRolledResult` cannot
  set it; `RuleAttackRoll.Result` has a non-public setter (#497).
- Both `BuffCollection.AddBuff` overloads go through private `TriggerRuleApplyBuff(BlueprintBuff, MechanicsContext,
  TimeSpan?)` (#497).
- `ContextActionConditionalSaved` runs its `Succeed` or `Failed` list by each copy's own save;
  `WeaponDebuffOnAttack.OnEventDidTrigger` rolls a save and adds its buff without such a branch (#481).
- `InspectUnitsManager.TryMakeKnowledgeCheck(UnitEntityData)` (public, not virtual) is called by
  `InspectUnitsController.Tick` and `DescriptionBuilder.UnitInspect`; `UnitInfo.SetCheck` keeps the highest value and
  unlocks parts; `UnitPartInspectedBuffs.MakeCheck` is a separate roll per copy (#463).
- `Kingmaker.ElementsSystem.Element` has no reference to its owning blueprint (#460).

Party, levels, experience, spells, camp:
- `Player.GainPartyExperience` shares 6 × the gain among the active party; `AdvanceExperienceTo` / `GainExperience` top
  up one character, scaled by the experience rate (#456). Fits #432.
- `LevelUpController.Commit()` disposes the preview unit, stops `LevelUpPreviewThread`, may call `DropLevelPlans` and
  `SetupNewCharacher`, and invokes `m_OnSuccess`; `CharacterBuildController.Commit()` reopens the window for the same
  level while `CanLevelUp` is still true. Skipping `Commit` is not safe (#430).
- `CharacterBuildController.HandleLevelUpStart(UnitDescriptor, JToken, Action, CharBuildMode)` returns at once when
  `LevelUpController.CanLevelUp` is false (in combat, dead, level 20, too little experience), else `Start` then
  `Show(true)`; `Commit` raises it again for a second level in a row (#480).
- `GroupManager.SetGroup` only calls `Player.ReInitPartyCharacters(list)` and `SetFakeGroup()`; `GroupManager.Go` then
  closes the screen and runs `m_GoAction` (`ChangePartyOnMap` on the world map) (#439, #458).
- `EntityCreationController.RecruitNPC` takes the single `ExCompanions` unit of the blueprint and keeps its id; with none
  it calls `ChangeUnitBlueprint`, which writes `Guid.NewGuid()`; two lost units of one blueprint throw (#484).
- Pets and animal companions made at a level-up get a new random id on each copy (#484).
- `Spellbook.Spend` lowers the slot at the level `GetSpellLevel(AbilityData)` records for the spell (one level per
  blueprint, plus metamagic), not the level of the `GetKnownSpells(L)` list, and spends nothing when the casting stat
  is below 10 + level (#459, #465).
- `Player.Camping` (`CampingState`): `Hunters`, `Cookers`, `Builders`, `Special` (`UniRx.ReactiveCollection<UnitReference>`
  fields), `Guards` (one list per watch), `UseSpells`, `HasHealers` (#461).
- `UnitDescriptor.UISettings`: `UnitUISettings.Slots` (`MechanicActionBarSlot[]`), `ShowHelm`, `ShowBackpack`,
  `SetDirty()`; `Player.CurrentFormationIndex`, `FormationSetCount` (#464).
- `Player.Party` is a `List<UnitEntityData>` with a public getter (#478).

Modes, settings, clock, saves:
- `AutoPauseController`: every auto-pause goes through private static `Pause(bool, UnitEntityData)`; focus loss enters
  through public `OnApplicationFocusChanged(bool)` (#489).
- `IngameMenuController.OnTBMToggle` (HUD button and key) has no combat or turn check; setting `EnableTurnBasedMode`
  (`SettingsEntityBool.CurrentValue`) runs `CombatController.Enable()` / `Disable()` at once and writes the settings file (#479).
- `Player.GameTime` is a public field (#440). `UnitCombatState.LeaveCombat()`, `Player.UpdateIsInCombat()`,
  `UnitDescriptor.ResurrectAndFullRestore()` are public (#441).
- `SteamSavesReplicator` uploads every save the game writes, from any folder, to Steam Cloud, deletes the oldest cloud
  files when the quota is short, and `PullUpdates` downloads into the real save folder (#351).
- `UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong`, `GetTotalReservedMemoryLong`, `GetMonoHeapSizeLong`,
  `GetMonoUsedSizeLong` and `SystemInfo.systemMemorySize` exist (#491).
- Unity Mod Manager 0.33.3's download carries `winhttp_x64.dll` / `winhttp_x86.dll`, and its installer writes
  `doorstop_config.ini` (`[General]`, `enabled = true`, `target_assembly`) (#485; files read, nothing run on Windows).

## Guessed after 2026-12-02 (each names the PR whose game run settles it)

- The pit's 30 s hold at the edge (`ReadyToEvade`) is harmless (#486).
- `DialogController.CurrentCue` is the same on both copies when a conversation check rolls (#468).
- Both copies draw the same dice for the same attack when their state matches, and the host's result usually arrives
  before the joined copy replays the enemy's swing (#497).
- Holding a life tick while a death mark is set has no other effect; callers of `AddBuff` cope with a null buff (#497).
- Which spells use `ContextActionKillTarget` and `ContextActionConditionalSaved`, the blueprint names `PhantasmalKiller`
  and `Sleep`, and that Sleep's burst takes friends (#467, #481).
- Skipping a save-decided buff change on the joined copy has no other effect (#481).
- Adding a `UnitInfo` without raising `IKnowledgeHandler` leaves no stale inspect window (#463).
- The action bar shows a new slot order after `SetDirty()` without a reselect, and the game's own slot additions after
  a load run before the 2 s put-back (#464).
- The host's `CurrentSpeedMps` is the right speed for the joined copy's local move, and `OverrideSpeed` does not make
  feet slide (#474–#476).
- `UnitCommand.IsStarted` turns true in or right after the frame of the click (#490).
- One `SpawnUnit` with its view costs about 115 ms in the game (#455, from the worst frames).
- DotNetZip writes unchanged save entries byte for byte the same from save to save (#488; the SHA-256 check makes a
  wrong guess safe).
- A party screen the story opens continues its script with the old party until the host's `.done` arrives (#458).
- A recruit made in place appears at the main character as after the game's own recruit (#484).
- Both copies agree when the rules take a character's control away (a buff on one copy only would split them) (#477).
- The party AI fights for every idle party member, so the host can fight for an away player (#378, #498).
- The player's summon spells set `IsDirectlyControllable`, and summons are not in `ControllableCharacters` (#445, #500).
- The camp jobs are final when the camp leaves the `Manage` phase (#461).
- `RequestLobbyList` with the `hostid` and `mod` filters returns the host's public lobby to a non-friend (#496).
- On Windows: `target_assembly` takes a full path, Steam app 640820 and the folder `Pathfinder Kingmaker`, a 64-bit
  `Kingmaker.exe` (#485).

## Guesses still open (behaviour, not names)

- A vendor's stock is the same on two copies after the same save, so a client's purchase is found in the host's stock.
- A conversation's own actions (items, experience, fights, opening a vendor) are safe to run on every copy.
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

## Unknown

- Why macOS stamped two quit-time crash reports of older game processes 22:48:51 on 2026-11-27, when no copy was being closed.
- Which story flag a client sets by opening a container that the host does not set.
- Why loading one save crashed the test copy on 2026-11-27 with the mod idle, and why that save then disappeared from its slot.
- Whether Steam allows lobbies and peer-to-peer sessions under this game's app id.
- Whether the Steam overlay opens on macOS for this game.
- Whether Windows and macOS builds of the game are the same version and load each other's saves.
- Whether a save reused through one `SaveInfo` overwrites cleanly each time.
- Whether skipping damage rules on clients has side effects (on-damage triggers, concentration checks).
- Whether a copy started outside Steam stays a separate game or hands over to the Steam install.
- Whether the game's own load ran the collection that crashed player 2's copy, and whether the mod adds to it (#424).
- Whether the `Profiler` memory figures are real in a release player or 0 (#491).
- Whether scripted element names are unique in the shipped blueprints (#460; `H script-names` counts them in a run).
- Why the host's pit results reached the joined copy after its 3 s wait (#450).
- How often decision counts drift between copies, and so the drift threshold (#433; counted only, rule off).
- Whether a non-friend can read the host's Steam presence in a shared lobby (#327).
- The share of orders that classify as `[unknown]` in real play (#449).
- Whether relayed enemy orders (`session.messages.orders`) cost much in big fights (#455, #501).
- Whether the "Steam Cloud saving is off" line (#355) appears on the test copies.
- Anything on Windows: the installer, and a Mac and a Windows copy in one session (#485, #494).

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
- The in-game test bot and two isolated test copies (copies of the owner's install, made by the owner) exist; the
  owner's real install and saves are never used.
