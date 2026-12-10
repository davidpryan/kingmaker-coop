# State hash: comparing the game's own save data between copies (research, 2026-11-29)

Question: can Kingmaker's own save serializer be used in memory to hash the whole game state, section by section,
cheaply and the same way on the host and on a client, so that desyncs outside the hand-picked state-check keys
(`story.*`, `info.*`, ...) become visible?

Short answer: **yes for detection, no for repair.** The serializer can be called on any live object without a file
or UI. The hard parts are (a) values that legitimately differ between in-step copies, (b) cost per frame, and
(c) both copies sampling at the same moment. A report-only prototype is in `src/StateHash.cs` (game-free) and
`src/Game/GameBridge.StateHash.cs`, behind the opt-in switch "State hash (report only)" (`statehash`, off by default).
None of this has run in the game.

Legend: **observed** = read in the game's IL or metadata (Kingmaker 2.1.7b, Assembly-CSharp, with the tools in the
helper context), or checked by the compiler against the real assemblies. **guessed** = inferred, not seen.

## 1. How a save is serialized

- Observed: `SaveManager.SaveRoutine` (coroutine) checks `IsSaveAllowed`, makes the screenshot, then on the main
  thread calls `LoadedAreaState.TurnOff()`, `LoadedAreaState.PreSave()`, `Player.CrossSceneState.TurnOff()`,
  `Player.TurnOff()`, `Player.PreSave()`, `AreaDataStash.EncodeAreaFog`, `SaveCreateDTO.Build`, and starts
  `SerializeAndSaveThread` with `ThreadedGameLoader.RunSafelyInEditor` = `Task.Run` (a worker thread). It waits for
  the task while showing the loading screen, then calls `TurnOn()` on everything.
- Observed: `SerializeAndSaveThread` runs, each on its own `Task.Run`:
  - player.json: `Player.CrossSceneState = null; JsonSerializer.Create(DefaultJsonSettings.DefaultSettings)
    .Serialize(new JsonTextWriter(new StreamWriter(AreaDataStash.Path("player",""))), Game.Instance.Player)`, then
    restores `CrossSceneState`;
  - party.json: the same serializer on `Player.CrossSceneState` (a `SceneEntitiesState`);
  - the loaded area: `AreaDataStash.StashAreaState(LoadedAreaState, false)` -> `SaveJsonForArea(guid, "", state)` and
    one `SaveJsonForArea(guid, sceneName, sceneState)` per loaded additional scene; other visited areas are already
    stashed files (`SaveStashedArea` copies them);
  - statistic.json (`GameStatistic.Serialize`), history, header.json (`JsonConvert.SerializeObject(saveInfo)`).
- Observed: `DefaultJsonSettings.DefaultSettings` = `OptInContractResolver` (only `[JsonProperty]` members),
  `TypeNameHandling.Auto` (4), `PreserveReferencesHandling.Objects` (1), `DefaultValueHandling.Include` (0),
  `ReferenceLoopHandling.Serialize` (2), converters = every `JsonConverter` type found by reflection plus
  `StringEnumConverter` and `VersionConverter`. A custom reference resolver (`StrictReferenceResolver`) is only used in
  the Unity editor; in the player Newtonsoft's default resolver numbers objects "1", "2", ... per serializer.
  Newtonsoft is version 8.0.0.0 (observed).
- Observed: the mod already uses this exact call (`GameBridge.cs`, level plans). `JsonSerializer.Serialize(TextWriter,
  object)` into a `StringWriter` needs no file and no UI. The prototype does exactly that (compiled against the real
  assemblies).
- Observed: no method in Assembly-CSharp carries `[OnSerializing]`, `[OnSerialized]` or `[OnDeserialized]`, and
  there is no `ShouldSerialize*` method (reflection scan of all types). Guessed: `[JsonProperty]` getters are side
  effect free (not checked one by one).
- Observed: `PreSave` is not side-effect free. `Fact.PreSave` rebuilds `m_ComponentsData` from component fields;
  `UnitBody.PreSave` calls `FixAdditionalLimbs()` (changes the body); `UnitEntityData.PreSave` saves the ragdoll;
  `AreaEffectEntityData.PreSave` copies the view's position; `Player.PreSave` copies the camera position. `TurnOff`
  turns facts off (`KingdomState.TurnFactsOff`, `QuestBook.TurnOff`). So **the prototype calls neither**; it
  serializes the live objects as they are and drops what only PreSave keeps up to date (see 3).
- Observed (`fw`): `Fact.m_ComponentsData` is written only by `PreSave` and `Dispose` and read by `PostLoad`. Between
  saves it holds whatever the last save on that copy put there, so it must be dropped.

## 2. Sections

Observed `[JsonProperty]` members (attribute dump):

- `Player` (player.json): ExCompanions, PartyCharacters, DetachedPartyCharacters, RemoteCompanions (UnitReference
  lists), Money, SelectedFormation, Stalker, Encumbrance, RespecsUsed, GameTime, RealTime, StartDate, StartPreset,
  CrossSceneState (nulled for player.json), m_QuestBook, m_UnlockableFlags, m_Dialog, m_GlobalMap, m_Camping,
  CompanionStories, m_AreaAmbienceData, VisitedAreasData, SavedInArea ("CurrentArea"), m_CameraPos,
  ImportedCampaignSaves, m_CurrentFormationIndex, SkillChecks, premium rewards, DungeonState, ExperienceRatePercent,
  m_MainCharacter, UISettings, CustomFormations, Difficulty, Chapter, Kingdom, SharedStash, REManager,
  SharedVendorTables, Achievements, InspectUnitsManager, UpgradeActions, AppliedPlayerUpgraders, Weather.
- party.json = `Player.CrossSceneState`: `SceneEntitiesState` {SceneName, m_EntityData (the party's entities),
  HasEntityData, BitexSave, m_NeedEnchantmentsFix}.
- `<area guid>.json` = `AreaPersistentState` {m_Area, m_MainState, SummonPoolsManager, ServiceCaster, Encounter};
  `<area guid>_<scene>.json` = each additional `SceneEntitiesState`.
- Entities: `EntityDataBase` {UniqueId, ShouldBeDestroyed, ShouldFadeOutViewAndDestroy, FreeformData, m_IsInGame,
  m_IsRevealed}; `UnitEntityData` adds Descriptor (stats, buffs, inventory, spellbooks, progression, parts, ...),
  Position, orientation, LastMoveTime, TimeToNextRoundTick, CachedPerceptionRoll, m_SavedRagdoll, ...
- `UnitReference` is a struct serialized as `{"m_UniqueId": ...}` (no `$id`); blueprints go through
  `BlueprintConverter` (a guid string); `Vector3` through `Vector3Converter` (`{"x","y","z"}`); dictionaries through
  `DictionaryConverter` (a list of `{"Key","Value"}`).

Any of these objects can be serialized on its own with the same call (observed: it is how the game writes each file).
The prototype uses three sections, each a list of items hashed separately:

| section | items (key) | source |
|---|---|---|
| player | quests, flags, kingdom, globalmap, stash, inventory, camping, companions, encounters, vendortables | `Player.QuestBook`, `.UnlockableFlags`, `.Kingdom`, `.GlobalMap`, `.SharedStash`, `.Inventory`, `.Camping`, `.CompanionStories`, `.REManager`, `.SharedVendorTables` |
| party | one per entity (unit id, the host's id on a client) | `Player.CrossSceneState.AllEntityData` (party.json's content) |
| area | one per entity | `LoadedAreaState.GetAllSceneStates()` where `IsSceneLoaded`, `.AllEntityData` |

A sub-object serialized alone serializes in full what it references that would otherwise be a `$ref` into another
file. **Corrected 2026-12-10 (observed with tools/savemodel on real saves):** that mattered. Every party unit's
descriptor points at the shared party inventory, whose items point at their wielders, so each unit's JSON held the whole
party (about 525 KB each) and one unit's change made 6 of 7 deep hashes differ. Since then each item is written with a
reference resolver (`ShRefs`) that writes the section's other entities, their descriptors and the party inventory as
`{"$ref":"ext:<kind>:<id>"}`; the normalizer keeps the kind and maps the id to the host's. Party JSON on the Sycamore
fixture: 3.2 MB to 0.6 MB; player inventory 530 KB to 110 KB. Player state on `Player` itself (gold, chapter, party
members) is the player item `core`; it was not compared before.

## 3. What differs between two copies that are in step, and the normalizer

`StateHashRules.Default()` (src/StateHash.cs):

| what | rule | basis |
|---|---|---|
| `$id` counters ("1", "2", ...) | dropped | observed (default resolver); one extra object early shifts every later number |
| `{"$ref": n}` and objects at two or more places | (see "Placement of shared objects" below) replaced by `"#ref:<target UniqueId / m_UniqueId>"`, else `"#ref:bp:<Blueprint>"`, else the type | observed format; the label is a choice |
| `$type` | assembly parts removed | cosmetic (same on both) |
| `m_ComponentsData` | dropped | observed: PreSave-only data |
| `Position`, `PreviousPosition`, `LastMoveTime`, `DesiredOrientation`, `m_Orientation`, `TimeToNextRoundTick`, `m_SavedRagdoll`, `CachedPerceptionRoll` | dropped | observed members; the mod corrects positions itself (snapshots) |
| `UISettings`, `m_CameraPos`, `RealTime`, `LastPerceptionRollRank` | dropped | observed members; guessed per-copy |
| `m_InventorySlotIndex`; `Time` inside `ItemEntity*` objects | dropped | guessed: the mod copies inventories by content; items it makes on a client get the client's game time |
| numbers with a fraction | rounded to 2 decimals | float noise (guessed size) |
| TimeSpan strings (game times: buff end times, tick times) | rounded to 6 s | the client follows the host's clock eased (0.5 s seen), and buffs copied by snapshot start a little later |
| `{"Key","Value"}` lists | sorted by Key | observed DictionaryConverter format; insertion order differs |
| `m_Facts`, `m_Items`, `m_EntityData`, `PerceptionRolledLocations`, `PersistentModifierList` | sorted (sets) | observed members; order = order added on that copy (the mod adds the host's buffs later) |
| client's own unit ids | mapped to the host's (alias table `_aliasToHost`), also in references | GameBridge.Ids.cs: summons already share the host's id; older units and the client's own spawns still use aliases |
| object key order | canonical (sorted) writer | reordering gives the same hash (tested) |

Left in on purpose (they should be equal; a first run will tell): `GameTime` is not in any section (story.hours
covers it); `IsBrainActive`, `m_AiEnabled`, weather, `InspectUnitsManager`, `SharedVendorTables`, `REManager`. Not
handled, known limitations:
- **Placement of shared objects** (handled since issue #7). With `PreserveReferencesHandling.Objects` an object is
  written in full where it is met first and as a `$ref` after that; two copies that meet it in another order put its
  content at another place. Rule `HoistShared` (on in `Default()`): the normalizer counts, for every `$id`, the kept
  places that point at it (full or `$ref`, members the rules drop do not count, each object walked once), which
  depends only on who points at whom. An object at two or more places is written as its label at each and its
  content once under `"#shared"` at the root (objects with the same label: a sorted list); an object at one place is
  written there in full, also when that place is a `$ref` and the full copy sat in a dropped member. References back
  to the root or to an object being written around them stay labels (cycles). A list root is wrapped as
  `{"#root": ..., "#shared": ...}`. Differences inside a shared object show as `#shared.<label>.<path>`.
- **Units spawned independently.** Units a spawner makes on each copy after the save was loaded get a fresh
  `Guid.NewGuid()` id on each (see GameBridge.Ids.cs). They are reported as "only on the host" / "only here" unless an
  alias exists.
- Fog of war is bytes, not JSON (`SavedFogOfWarMask`, observed), and is not compared.

## 4. Cost

- Size, guessed from a seen number: the prologue's co-op save was 607 KB zipped (PROGRESS.md); JSON compresses
  roughly 8-12x, so about 5-7 MB of JSON in all, later in the game several times that. A party unit is typically tens
  to a few hundred KB (every fact, buff, spell slot and item).
- Normalizer + hash (game-free half), measured here under desktop Mono (not Unity's): about 110 ms per MB of JSON
  (`tests/StateHashTest.cs` "Cost", 2 MB synthetic in about 220 ms). Newtonsoft serialization in Unity 2018's Mono:
  not measured; guessed similar or slower (reflection-based, old Mono). So a whole save is on the order of a second of
  CPU: far too much for one frame, fine spread over a few seconds.
- Off the main thread: **not safe** (guessed, strongly). The game itself only serializes on a worker thread after
  `TurnOff` while the loading screen holds the game; doing it while the game runs would race with the game changing
  the same lists ("collection was modified" or torn state). The prototype runs on the main thread.
- Spread over frames: yes, per item. Newtonsoft cannot pause in the middle of an object, so the unit of work is one
  item: the prototype serializes items until 4 ms of the frame are spent (at least one per frame). One big party unit
  can still cost a hitch of tens of ms (guessed); the prototype logs the longest item and the totals per round, so
  the first in-game run gives real numbers. Interval: one section every 60 s in turn (player, party, area), or all
  three at once on request.
- Same moment on both copies: the host announces a round, both serialize the same items in the same order. The
  client starts a round trip later and may run at another frame rate (a game in the background), so values that
  move can differ by the skew. Rounds only start when nothing moves much (no combat, conversation, cutscene, loading)
  and stop when that changes; and every differing item is re-checked: the client asks for the host's current text and
  serializes its own again at that moment. "Agrees now" means it was moving; only what still differs is reported with
  its paths.
- **Game run C (2026-12-07), measured in the game:** an area round was 185-186 items, 8.7-9.3 MB of JSON, serialize
  5.3-5.7 s plus normalize 4.7-4.9 s spread over ~150 frames, longest item 1.2-1.5 s; `bridge.statehash` averaged 4-17
  ms/frame. The fake-game benchmark (`tests/StatetierTest.cs`) puts the normalize-and-hash of a round of that size at
  ~570 MB allocated. Since then rounds have two tiers (`src/Statetier.cs`, `docs/design/efficiency.md` stage 2): quick
  rounds read a few fields per item with no JSON (about 0.1 ms and 21 KB for 186 items in the benchmark) and send only
  differing items through the recheck above; every 4th round of a section, and forced rounds, are the deep JSON round
  described here, without items whose JSON was over 1.5 M characters last time unless forced.

## 5. Repair

Partial load is **not practical**; the existing full Resync (load the host's save) stays the repair.

- Observed: loading builds a new `Player` from player.json and party.json and new `AreaPersistentState`s
  (`ThreadedGameLoader.DoLoad` -> `CreateStateData`), then the whole game is started on them: `Player.PostLoad`,
  `EntityDataBase.PostLoad`, `Fact.PostLoad` (reads `m_ComponentsData`, `m_DidPostLoad`), `KingdomState.PostLoad` /
  `TurnFactsOn`, `TurnOn`, views spawned for entities.
- Deserializing one section into a running game would make new objects that the rest of the game does not know: other
  objects, UI, controllers and event subscriptions hold the old ones; facts would have to be turned off and on, units
  need their views; `$ref`s across files would not resolve. Guessed (not tried), but every part of it is visible in
  the load path above.
- What does work today: field-level repairs of plain values (GameBridge.Repair.cs: chapter, hours, flags, quests,
  kingdom). The state hash can point at new candidates for such repairs; a section whose difference matters and has
  no field repair still needs Resync.

## Prototype

- `src/StateHash.cs` (no game types): JSON reader/writer, `StateHashRules` (+ `Default()`), `StateHash.Normalize /
  NormalizeText / Hash` (FNV-1a 64), `Diff / DiffText` (lines `path: host=X here=Y`, arrays matched by UniqueId,
  m_UniqueId, Key or Blueprint), per-item sums (`FormatSums`, `ParseSums`, `Compare`, `SectionHash`), `Chunk` and
  `StateHashChunks` (texts in parts).
- `src/Game/GameBridge.StateHash.cs`: the rounds described above, topics `statehash.begin`, `.sums` (bulk),
  `.want`, `.json` (bulk, 200 000 characters per part, to the asking player), `.cancel`, `.request`. The client logs
  one line per round, one per rechecked item, and writes `logs/statehash-*.txt` with up to 200 differing paths per
  item (at most 30 files per run). Report only: nothing is changed in the game.
- Switch: `statehash`, "State hash (report only)", **off by default** (FeatureSwitches gained opt-in switches:
  `DefaultOn = false`; not counted as "switched off", left alone by "All on", switched off by safe mode). Both
  copies need it on.
- Bot actions: `statehash-now` (host: all sections now; client: asks the host), `statehash-state`,
  `statehash-expect-same [section...]` (client).

In-game check (not run):

    H feature statehash on
    C feature statehash on
    wait 3
    C statehash-now
    wait 30
    H statehash-state
    C statehash-state
    C statehash-expect-same player
    C statehash-expect-same party
    C statehash-expect-same area

Expected on the first run: the player section in step or close to it; party and area show which rules are missing
(the reason for the run). Read the client's log lines "Co-op: state hash round ..." and logs/statehash-*.txt, and the
host's cost line ("hashed on the host: N items, KB, ms, longest item"). If one item costs more than ~30 ms, split
units further (e.g. Descriptor parts) before turning this on by default.
