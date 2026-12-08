# Reading what is placed in game levels (`scene-dump`, `scene-tour`)

The blueprint dump (`bp-dump`, `docs/bpdump.md`) writes the game's blueprints. What designers **placed in a level** is
not there: script zones and their shapes, unit spawners and their spawn actions, map objects with their interaction
parts (doors, chests, skill checks, dialog starters, restrictions with conditions), perception checks, flag triggers,
area transitions, Unity events wired to scripts, and the hand-written map scripts (`Kingmaker.Designers.TempMapCode`,
and 14 classes with no namespace such as `BanditAmbush`, `WolfTrigger`, `TrollhoundVsWolves`). These sit in the area's
scene files. Reading those offline needs the Unity 2018.4 type trees, which the files do not carry, so the test bot
reads the scenes the game has loaded, with bp-dump's walker.

Code: `src/Scenedump.cs` (filter words, the default set of kept components, the tour's order and resume file;
game-free, tested in `tests/ScenedumpTest.cs`) and `src/Game/GameBridge.Scenedump.cs` (the scene walk and the tour).
It builds against the 2.1.7b libraries with `coretypes: ok`; it has **not run in the game yet**.

## Bot words

```
scenes-print                     the loaded area and its loaded scene names
scene-dump <file> [type T|U] [name N] [has X] [all] [max n] [depth n]
scene-tour <file> [area A|B] [skip A|B] [dungeons] [restart] [type ..] [name ..] [has ..] [all] [max n] [depth n]
```

- `scene-dump` reads the area the party is in and **appends** to `<mod folder>/bpdump/<file>`.
- `scene-tour` (host, run under `retry`) loads every area in turn with `Game.LoadArea` through its first enter point by
  name, without autosave, waits 4 s after arrival, dumps, and goes on. Progress is written to `<file>.tour.tsv`
  (guid, name, status, lines, scenes), so a crash or a stop loses at most one area: run the same step again and it
  continues. Before each load the tour writes the area as `loading`; if the game hangs on that load (the developer
  areas `Area 52` and `Area512` never finish loading: `LoadGameException`, seen on the PC 2026-12-08) or closes, the
  bot's run fails after its 300 s loading hold, and the next start notes that area as failed and goes on, so a watcher
  that restarts the copy is all it takes. Developer test areas (`Scenedump.IsTestArea`: names with `Test`, `Area 52`,
  `Area512`, `_ToRemove`) are left off unless `area` names them. `area A|B` and `skip A|B` narrow the list by blueprint name; `dungeons` adds the 104 Beneath the Stolen
  Lands levels (left out: they are built from a seed at run time); `restart` deletes both files first.
- Filter words: `type` (class or base class name, or part of the class name) replaces the default set; `all` keeps every
  MonoBehaviour (large: renderers, sound, effects); `name` is part of the object's path in its scene; `has` is part of the
  written line; `max` (default 20000 lines per area), `depth` (default 12).
- **Default set** (no `type`, no `all`): every class under `Kingmaker.*` except drawing, sound, menus and tooling
  (`Kingmaker.UI`, `Kingmaker.Visual`, ... listed in `Scenedump.SkippedNamespaces`), anything derived from
  `EntityViewBase`, `MapObjectComponent`, `InteractionComponent`, `InteractionRestriction`, `GameBehaviourBase` or
  `SpawnerInteraction`, and the map scripts with no namespace. Unit movement agents and camera parts are left out.

## Output: one JSON object per component

```
{"area":"CapitalSquare","scene":"CapitalSquare_Mechanics","path":"Triggers/Zone_01","active":true,"enabled":true,
 "pos":[12.5,0,-3.25],"uid":"<EntityViewBase.UniqueId>","type":"ScriptZone","bases":["MapObjectView",..],
 "ns":"Kingmaker.View.MapObjects.SriptZones","fields":{ ... }}
```

- `uid` is the `UniqueId` of the entity view on the same object: the id the blueprints' `EntityReference`s name, so a
  blueprint trigger (`ScriptZoneTrigger`, `ActivateTrigger` in `areas.jsonl`) can be joined to the zone it watches.
- Inside `fields`: another object in a scene is `{"$obj":"<path>","$scene":..,"$type":..}`; a blueprint named from a
  scene is `{"$type":"BlueprintReference","guid":..}` (look it up in `blueprint-names.tsv`); action and condition holders
  (`ActionsHolder`, `ConditionsHolder`) are inline with their elements; Unity events show their persistent calls
  (`m_PersistentCalls.m_Calls`: target object, method name). The rest is as bp-dump writes it (`$ref`, `$asset`, `$text`,
  `$cut`, `$cycle`); `{"$missing":..}` is a destroyed object.
- What is read is the scene **as loaded in this save**: values a script changed before the dump show changed, and
  objects of scenes that load only under a condition (`AdditionalDynamicEntry`, blueprint scan S1) are there only if the
  condition held. `scenes` in the `.tour.tsv` says which scenes were loaded.

## Run steps on the Windows PC

Use a **test copy** under `D:\kingmaker-coop\local\` and a **throwaway save** (the tour walks the party through every
area and runs their area-load scripts). Build from this branch and install into the copy as for bp-dump.

1. `Mods\KingmakerCoop\autotest\enable.txt` exists (empty).
2. Start **one** copy and load the throwaway save (any area out of combat; the early save is fine).
3. One area first, to check the output: `autotest\run.txt` = `scenarios: scene-here`. Look at
   `Mods\KingmakerCoop\bpdump\scene-here.jsonl` (a few hundred lines expected).
4. The tour: `autotest\run.txt` = `scenarios: scene-tour`. Expect hours. If the game crashes or is stopped, start it
   again, load the same save and write the same run.txt: it continues from `bpdump\scene-tour.tour.tsv`.
5. Upload to the project files: `scene-tour.jsonl` gzipped (`scene-tour.jsonl.gz`) and `scene-tour.tour.tsv`.
   Dumps go to the project folder, never into a commit (AGENTS.md: no game files in commits).

Unknown until a first run: whether loading an area straight from another one with `Game.LoadArea` works for every area
(some may need a world-map entrance or story state and end elsewhere: the `.tour.tsv` then says `ended in ...`), how long
the tour takes, and whether memory grows over hundreds of loads (the resume file is there for that).
