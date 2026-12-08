# Review 2026-12-08: game hooks merged on 2026-12-07 (PRs ~#578 to #637)

Scope: the game-facing code that changed on main between `2a6007f` and `55bb420` (50 merges): `src/Main.cs` (new
`Install*Hooks` groups and patch methods) and the non-bot `src/Game/GameBridge.*.cs` parts (Zonesync, Scenestep,
Clickhost, Itemtrig, Poolsync, Partywipe, Savebuff, Levelcheck, Npccheck, Romancecheck, Buffstacks, Framecost, the
GameBridge.cs core). The `GameBridge.Bot*.cs` files and scenarios were reviewed separately (bot/scenario review), as
was the game-free sync core. Everything below was checked against the 2.1.7b libraries in the project's `gamelibs/`
(Assembly-CSharp read with Mono.Cecil). **Nothing here was run in the game.**

## Mechanical checks (all passed)

| Check | How | Result |
|---|---|---|
| main builds against the real game | `tools/build-mcs.sh` with gamelibs | compiled, 1 warning (unreachable code, Gearowner, old) |
| no feature-only game type at class level | `tools/coretypes` (run by the build) | `coretypes: ok` |
| every hooked method and lookup exists | `tools/hook-inventory` against the same dlls | 220 of 220 hooks, 47 of 47 rule hooks, 71 of 71 lookups; 0 not same |
| every patch method's parameters bind | one-off Cecil script (not committed): each `Hooks.*` prefix/postfix of all 220 hooks against its target: names (`__instance`, `__result`, `__state`, `___field`, `__N`, or a real parameter name), types, `__instance` on static targets, prefix/postfix return types | 312 patch methods, 0 problems (`__0` in the two cloud-save prefixes is Harmony 1.2's index form, supported by 0Harmony12's MethodPatcher) |
| blueprint GUIDs named in `src/` | against `blueprint-names.tsv` | 9 of 9 found (plus the all-zero placeholder in Itemuse) |
| blueprint names named in game code | literals that look like blueprint names | none: the new game code names blueprints by GUID or by the bot's arguments only |
| type names compared as strings | `Clickhost` LootKinds/OwnPathKinds vs subclasses of `InteractionComponent` | `LootComponent`, `StandardChest`, `RestInteraction` all exist |

## Findings, ranked

### Fixed in this pull request

1. **Zones: a destroyed unit stayed in a zone's inside set on a joined copy for good** (GameBridge.Zonesync.cs,
   switch `zonehost`, on by default). IL: `ScriptZone.HandleUnitDestroyed` (also reached from `HandleUnitDeath`) calls
   `RemoveUnit` while the zone is active; the joined copy's prefix skips it. When the host's matching event cannot run
   (the unit is gone from `State.Units`, or only this copy ever had it), the drift check is the only repair, but it
   looked the unit up with `FindUnit`, which only searches `State.Units`, got null and skipped it. The stale entry made
   `ContainsUnit` true and kept a dead object reachable until the area unloads, silently (no line, no counter).
   Fix: a member the host does not have is found in the set itself (`ZoneMember`). Severity: medium-low.
2. **Romance check: unguarded and costly in the state check** (GameBridge.Romancecheck.cs, switch `romancecheck`).
   `RomanceDigestKeys` is called from `GetDigest` without a try/catch (its neighbours Npccheck and the others guard
   themselves), so any exception in a report-only key would have failed the whole state check. And every 5 s it ran
   `ResourcesLibrary.GetBlueprints<BlueprintRomanceCounter>()`, which (IL) walks every blueprint in the library on the
   main thread. Fix: guarded with a once-only log line; the counters are listed once (they cannot change while the game
   runs). Severity: low (robustness, a periodic frame spike).

3. **clickhost: a key-locked loot container opened by a joined player left the host's lock and key as they were**
   (GameBridge.Clickhost.cs, switch `clickhost`). The joined copy runs the game's `InteractionComponent.Interact`: IL
   shows the private `CheckRestrictions` sets `Data.AlreadyUnlocked` (no restrictions, or any restriction's
   `CheckRestriction(user)` holds), and after the use every restriction's `OnDidInteract` runs;
   `KeyRestriction.OnDidInteract` removes the key from the party's inventory unless `DontRemoveKey`. The host's
   `ClickhostRunTriggers` only raised `IInteractionHandler.OnInteract`, so on the host the container stayed locked and
   the key stayed; the object-state correction then re-locked the joined copy's container ("locked again") and the
   inventory correction gave the key back. Fix (asked for on 2026-12-08): the host now does the same itself
   (`ClickhostUnlockHere`: its own restriction check, `AlreadyUnlocked`, every `OnDidInteract`), without the success
   bark, restriction dialog and loot window, which are the asker's. If the host's own check fails, the restricted
   triggers run instead and a line says so (`still locked here` in `clickhost-stats`). Scenario `key-chest` (bot
   `keychest pick|give|state|open`). Containers locked by a skill check were never affected (they roll: route Local).
   Severity: medium.

### Corrected after a second look

4. ~~partywipe skips scripted game overs on a joined copy~~: wrong. IL: `Player.GameOverReason` is set only inside
   `Player.GameOver`, which also starts the GameOver mode at once; a story's game over calls `Player.GameOver` directly,
   not through `GameOverController.Tick`. Tick's reason test only re-fires a reason that is already set (a save
   loaded in that state). Skipping Tick on a joined copy skips only the party-dead and unit tests, as intended. No fix.

### Not fixed: need a game run (5 is fixed since)

5. **clickhost only covered Direct objects** (now extended). A game run on the PC (2026-12-08) found all 34 chests of
   Old Sycamore are Approach; clickhost fired 0 times, 3 of 10 joined-copy opens ran as plain local uses (story
   triggers not held), and the host ran the relayed walk order as well, so those triggers ran on both copies. Fix:
   `Clickhost.DecideArrival` and a prefix/postfix on `UnitInteractWithObject.OnAction` (IL: it calls
   `Interact(Executor)`). On a joined copy, the arrival of this player's character at a loot container opens it here
   with its story triggers held and not sent (the host's own arrival runs the whole use, triggers included); any other
   walk-up use (and another player's character's) is left to the host's arrival. Scenarios `walkup-chest`,
   `walkup-lever` (bot `walkup pick|go|state`, `clickhost-arrival`). Not run in the game.
6. **zonehost sends every enter and exit of every unit** (monsters included) on the decision channel, and builds the
   once-only log text (with `CharacterName`) before `Once` drops it, on each call. Cheap per event; a crowded fight
   near many zones makes many messages. Measure in a soak run before calling it fine.
7. **partywipe: `EveryoneDownHere()` runs every frame on a joined copy** while waiting for the host (it is an argument
   of `NoticeDue`, evaluated before the 30 s test): one enumerator allocation per frame. Trivial; reorder if touched.

### Checked and found right

- **Scenestep** (cutscene steps): the joined copy's `SceneSkipTrack` sets `SignalSent` and signals the end gate only by
  `StopExtraTracksOnStart`'s own rule; IL of `TrackData.Tick` confirms a finished track returns early on the host, so
  neither copy signals twice. Hold (prefix false) leaves `CommandIndex` unchanged, and `IsFinished` is
  `!(Count > CommandIndex)`, so a held track neither finishes nor signals.
- **Itemtrig**: the prefix's own test matches IL (`item.Blueprint == Item`, first party member whose `Inventory` is the
  collection, run once). Host sends, joined skips; parameter names bind.
- **Poolsync**: host-only postfix; joined registration through the public `SummonPoolsManager.Register`.
- **Savebuff Demoralize** and the skill-check random branch: client-only, depth reset each frame covers a throw.
- **Levelcheck respec**: `Player.RespecCompanion` raises `HandleLevelUpStart` with mode 3 (Respec) for a vacuum unit
  made with the old unit's `UniqueId`, so the owner lookup works.
- **Prefix error handling**: every new patch method catches and returns true (or nothing), so a failure lets the game run.
- **Right copy**: each new prefix tests the session mode before acting (zones, item triggers, pools, cutscene steps,
  clicks, game over, Demoralize, respec).

## Follow-up worth having

The parameter-binding check above (a Cecil pass over `Hooks.*` against each target) found nothing today, but it is the
one class of hook failure that the hook inventory does not catch: a misspelt parameter name makes Harmony throw at
install, `Hook()` logs it, and the feature is quietly off. It could run in `tools/build-mcs.sh` next to coretypes.
