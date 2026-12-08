# Reading blueprint contents from the game (`bp-dump`)

Some risk rows (docs/risks) cannot be settled from blueprint **names**: the DLC enable days, which units and scenes sit
in an area, the chapter 7 curse's d20 auto-miss blueprint, the flags a story point sets. The names are in
`blueprint-names.tsv` (guid, class, name; 74k rows). This tool writes the **contents**: fields, components, references.

## Why it runs in the game

Kingmaker 2.1.7b keeps blueprints as Unity ScriptableObjects in asset bundles and resources (`Kingmaker_Data`, Unity
2018.4.10f1). Decoding them outside the game needs the type trees of that Unity version; the files carry none
(`tools/game-data-scan/unityscan.py` reads only the object tables, which is why it gives counts and not fields). A
standalone decoder would have to rebuild every game class's layout from `Assembly-CSharp.dll`. The game's own loader
(`ResourcesLibrary.GetBlueprints<T>()` / `TryGetBlueprint<T>(guid)`, already used by the other bot parts) does that
work, so the test bot walks each blueprint with reflection and writes JSON. Code: `src/Bpdump.cs` (filter words, JSON
pieces, game-free, tested in `tests/BpdumpTest.cs`) and `src/Game/GameBridge.Bpdump.cs` (the walker). It compiles
against the real 2.1.7b dlls (`tools/build-mcs.sh`, coretypes ok); it has **not run in the game yet**.

## Bot words

```
bp-types [file]                                   one line per blueprint class: name, count   (default types.tsv)
bp-dump <file> [guid A|B] [type T|U] [name N] [has X] [max n] [depth n]
```

Files go to `<mod folder>/bpdump/<file>` (the mod folder is `Mods/KingmakerCoop` of the copy; the name is cut to
letters, digits and `- _ .`). The answer names the path and how many blueprints were written. Filters (all must hold,
alternatives with `|`):

- `guid` 32 hex digits, dashes and case ignored. Alone, it asks the loader for those guids and nothing else (fast).
- `type` equals the class name or a base class name (case ignored), or is part of the class name:
  `type Area` finds every class whose name contains Area; `type BlueprintArea` that class and its subclasses.
- `name` part of the blueprint's name (case ignored).
- `has` the dumped text contains X: `has <guid>` finds every blueprint that refers to a guid (what sets this flag, which
  area holds this unit). With no other filter it reads and writes out all 74k blueprints in one frame: minutes of
  frozen game. Narrow with `type` first.
- `max` stop after n blueprints (default 500). `depth` how deep a blueprint's own parts nest (default 14).

## Output: one JSON object per line

```
{"guid":"..","type":"BlueprintArea","bases":["BlueprintAreaPart",".."],"name":"..",
 "components":[{"$type":"..", ...}], "fields":{ ... }}
```

- a part of the blueprint (component, action, condition, command) is inline: `{"$type":"AddFeature","$name":"..",...}`;
- a reference to another blueprint: `{"$ref":"<guid>","$type":"BlueprintBuff","$name":"<name>"}`; follow it with
  `bp-dump out.jsonl guid <guid>` or look the guid up in blueprint-names.tsv;
- a Unity asset (sprite, prefab, scene object): `{"$asset":"<name>","$type":".."}`; a localized string:
  `{"$text":"<text in the game's language>","$key":".."}`;
- `{"$cycle":..}` a part met again on its own path; `{"$cut":..}` and `"truncated":true` mean the depth or the size limit
  (40,000 values per blueprint, 400 list entries) was hit: raise `depth`.
- Reads every public instance field and every `[SerializeField]` field, base classes included. Anything the game computes
  on load and does not serialize is not there.

## Exact run steps on the Windows PC (no admin rights)

Use a **test copy** under `D:\kingmaker-coop\local\` (never the real install; AGENTS.md). The mod must be built from this
branch and installed in the copy (the thread that sets up game testing does this: `tools/build-mcs.sh` then copy
`KingmakerCoop.dll` into `Mods\KingmakerCoop`, or use the installer on the test copy).

1. In the copy's `Mods\KingmakerCoop\autotest\` make an empty `enable.txt`.
2. Start the copy (or two copies, if the scenario runner needs a client; see below) and wait for the main menu.
3. Write `autotest\run.txt` containing `scenarios: bp-dump` (or `tools/gamerun.sh start "scenarios: bp-dump" --autotest <dir>`
   on a machine with bash). It must be written less than 30 minutes before the copy sees it.
4. Wait for `autotest\result-<id>.txt`; every step must say `ok:`. Output is in `Mods\KingmakerCoop\bpdump\`:
   `types.tsv`, `flags.jsonl`, `dlc.jsonl`, `areas.jsonl`, `curse.jsonl`.
5. Not enough? Change the words in a copy of `tests/scenarios/bp-dump.txt` (class names are in `types.tsv`) or add steps, e.g.
   `H bp-dump story.jsonl type Dlc|Cutscene|Quest name Beneath max 200`. One-off: `autotest\run.txt` takes any scenario
   in the built-in list, so add the scenario to `tests/scenarios/` and rebuild.
6. Trim before uploading to the project files: `grep` the lines you need (`grep -i '"name":"[^"]*Dlc' dlc.jsonl`) or, with
   Python, keep `guid`, `type`, `name` and the one field asked. Upload `*.jsonl` of the four questions, not all of them
   (areas and flags are the large ones). **No game text beyond what the question needs is to go into a commit**
   (AGENTS.md: no game files in commits); the project folder is the place for dumps.

Unknown until a first run: whether the scenario runner accepts only `H` steps with a single copy (if it waits for a client,
start two copies as in docs/SETUP.md), and the real class names (`Dlc`, `Area`, `UnlockableFlag` are guesses from the
names list; `types.tsv` settles them).
