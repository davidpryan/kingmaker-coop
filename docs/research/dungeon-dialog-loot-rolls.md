# Dungeon, dialogue and loot rolls: who rolls, and does the joined copy's own roll show?

Game 2.1.7b. Tags: [IL] read in Assembly-CSharp with Cecil, [code] read in this repository, [data] from
`docs/generated/features.md`, [guess] not confirmed. Nothing here was seen running in the game. Builds on
`docs/research/rng.md` (sources table, rows for DungeonRandom, CueSelection, AddLoot).

## 1. Beneath the Stolen Lands dungeon: COVERED (if `scripttravel` works), small cosmetic gap

- [IL] `DungeonGenerator.Stage` reseeds `DungeonRandom` from `BlueprintDungeonRoot.OverrideSeed` or
  `PlayerDungeonState.Seed` and then draws only from `DungeonRandom.MakeGenerator/Seed/Next` (rooms, armies, enemies,
  loot lists, theme buff, locked chests, quest item, final boss portal). No `UnityEngine.Random` in it. Same seed, same
  stage, on any copy.
- [IL] `PlayerDungeonState.get_Seed`: if `m_Seed == 0` it sets `m_Seed = Guid.NewGuid().GetHashCode()`. So the seed is
  per-install until first read, then it lives on the player state (saved field, [guess] that it is serialised). A copy
  that reads the seed before it has the host's state would invent its own.
- [IL] `DungeonStageInitializer.HandleAreaLoaded` calls `Initialize(area)` + `PlayerDungeonState.EnterStage` only when
  `PlayerDungeonState.StageArea != Game.CurrentlyLoadedArea`; `EnterStage` stores the area. The only caller of
  `Stage` is `Initialize`; `NextStage` is only called by `ActionGoDeeperIntoDungeon`.
- [IL] `Initialize` / `InitializeLoot` / `SetupSecretDoors` / `SpawnShrine` still use unseeded
  `UnityEngine.Random.Range` (`RandomizeSkillCheckDC`, which chest gets enemy loot), `LinqExtensions.Shuffle` (trap
  locators, loot locators, secret-door rooms) and `LinqExtensions.Random` (shrine, enemy loot holder). These choose
  trap/chest placement and skill DCs inside the generated layout.
- [code] Both dungeon entry actions (`ActionEnterToDungeon.RunAction`, `ActionGoDeeperIntoDungeon.RunAction`) are
  hooked with `ScripttravelPrefix` (Main.cs ~1421): a joined copy does not load the stage itself; it waits for the
  host's save. [data] `scripttravel` is on by default, "never run in the game yet".
- Verdict: a joined copy that takes the host's save arrives with `StageArea` = the stage, so `Initialize` does not run
  there and no second roll happens ([guess], follows from the IL condition plus the save carrying the area state). The
  unseeded part never meets a second copy. Gap only if the copy loads the stage itself (`scripttravel` off, or the
  host's save is not applied before `HandleAreaLoaded`).
- Fix if wanted (host-authoritative, small): count `DungeonStageInitializer.Initialize` calls on a client
  (report-only prefix) and, if non-zero while `scripttravel` is on, log it. A swap is not needed. Do not seed
  `UnityEngine.Random` from `m_Seed` (see rng.md).

## 2. Dialogue random cues and speakers: GAP in design, covered by detection; no fix needed for picks

- [IL] `CueSelection.Select` filters `CanShow()` cues; Strategy `First` takes the first, `Random` takes
  `UnityEngine.Random.Range(0, count)`. Callers: `DialogController.PlayBasicCue / SelectNextCue / AddAnswers /
  StartScheduledDialogImmediately`, `BlueprintAnswer.CanShow` and `SkillChecks`, `GlobalMapRules.PreviewLocationEntryType`.
  `CharacterSelection.SelectUnit` (type `Random` draws from the controllable characters; Companion, Player, Manual,
  Keep, Clear are deterministic or player driven); callers `DialogController.SelectAnswer`,
  `BlueprintAnswer.SkillChecksDC`.
- [code] The mod does not send the cue. The joined copy starts the same dialogue itself (`dialog.start`, applied with
  `ApplyingRemote`) and its own `DialogController` runs `CueSelection.Select` with its own `UnityEngine.Random`.
  `dialog.answer` carries `answer` and `cue` (GUID of the cue the host was at, GameBridge.cs ~1794); the client waits
  until its `CurrentCue` has that GUID and the answer is in its list, else `OutOfStep` ("this copy never reached that
  point"): it ends the conversation and the state check fetches the host's save. So the client does NOT follow the
  host's pick: it picks its own and is checked afterwards.
- [guess] A Random cue group whose members differ in text only is harmless; where members lead to different answers or
  `OnShow`/`OnStop` actions, half the time the client lands on another cue and the conversation is dropped.
  The host's own `dialog.check` mirrored results apply to skill checks only.
- [IL] Barks and banters: `PartyBantersController.GetItemWithBestPriority`, `BlueprintBarkBanter.SelectResponse /
  CreatePlayer`, `UnitAsksComponent.Bark.Schedule / SelectAnimationBark` draw `UnityEngine.Random` locally. [code] No
  mod rule mirrors them (no grep hit in src for banter). They are text/sound only; [guess] state changes only through a
  banter's `BarkBanterPlayed` condition, which is local to each copy.
- Fix (host-authoritative, small, optional): in a prefix on `CueSelection.Select` (only inside a mirrored dialogue),
  host sends `dialog.cue` with the chosen cue GUID for any list with Strategy Random and more than one showable cue;
  the client's prefix returns the cue with that GUID (wait for the message like `dialog.answer` steps do). Same for
  `CharacterSelection.SelectUnit` type Random (send the unit id). This removes the out-of-step class; mark a new
  message and a switch (`both`).

## 3. Loot rolled on the joined copy: COVERED for what is taken; the copy's own roll CAN become visible for up to 1 s

- [IL]/[code] `AddLoot.OnEntityCreated` -> `BlueprintUnitLoot.GenerateItems` -> `LootRandomItem` runs on every copy
  that creates the unit (unseeded). The mod deliberately does not block it ("a body without items would not be lootable
  at all", Loot.cs ~79). Container loot is fixed tables (no dice) except the dungeon generator.
  `UnitEntityData.DropLootToGround` (random drop positions) is blocked on a client under `lootlists` and the host's bag
  is copied under the host's id (Lootwin.cs ~263).
- [code] `lootwait` (client, default on, per features.md): a loot window is held until `loot.contents` from the host
  arrives, at most `LootWaitSeconds` = 1 s. The client then matches its containers to the host's blueprint counts and
  opens the window. `lootlists`: on arrival in an area the client sends `loot.ask all=1` after 3 s (again after 20 s)
  and the host sends `loot.all`; matching makes bodies equal before anyone opens them.
- Visibility: [code] on timeout (host slow, `loot.late` answer arrives after the window opened) the window opens with
  THIS copy's own roll, and the late answer is applied once the window is closed; with `lootwait` off it is always
  the own roll. Also visible for up to ~3 s after arrival (before `loot.all`) to anything that reads inventories (tooltips,
  the stash list). It never reaches the party inventory by itself: [code] takes are decided by the host (TakeLoot),
  so what a player actually receives is the host's roll. Remaining visible symptom is a wrong list in a window opened
  inside the 1 s timeout, and "found 0 in the host's loot" on a take ([data] loot stats counters, per rng.md).
- Fix options: (a) already in rng.md: keyed swap around `AddLoot.OnEntityCreated` on both copies, key = host unit id +
  blueprint (report mode exists: `rnggen`); (b) cheaper and fully host-authoritative: on a client, prefix
  `AddLoot.OnEntityCreated` returns false for units the host spawned (id known from `summonids`/`ids`) and the body
  stays empty until `loot.all`/`loot.contents` fills it; a body with an empty list is lootable only through the host's
  window anyway. Risk: units whose host id is not yet known; keep the current behaviour for those. Measure first with the
  `rng` report switch: how often a body the client rolled differs from the host's list.
