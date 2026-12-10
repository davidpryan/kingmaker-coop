# savemodel: the game's own code on a save, with no game running

Plan item D of `docs/fast-verification.md`. Loads saves with the game's own types and save reader under plain Mono
(cloud or PC), then runs the mod's own state-hash code (`src/Game/GameBridge.StateHash.cs`) on them.

    tools/savemodel/run.sh /mnt/project-files/gamelibs digest <host save> <joined save>   compare two copies (~10 s)
    tools/savemodel/run.sh /mnt/project-files/gamelibs digest <save>                      the same save twice: in step?
    tools/savemodel/run.sh /mnt/project-files/gamelibs check [<folder of .zks>]           every save, twice (42 fixtures: ~2.5 min)
    tools/savemodel/run.sh /mnt/project-files/gamelibs load <save> ...                    load and write back (SM_AREAS=1: area files too)

A save is a `.zks`, an unzipped one, or a **state dump**: at the end of every scenario that failed, every copy's bot
runs `state-dump <run>-<scenario>` and writes `Mods/KingmakerCoop/logs/state/<run>-<scenario>-<role>-<pid>/`
(player, party, the loaded area and its loaded scenes, `area.txt`, and on a joined copy `aliases.txt`). A joined copy
cannot make a save, so this is how its state reaches the cloud: copy both folders from the PC and run `digest` on them.
`digest` prints, per section (player, party, area) and tier (quick, deep), what differs, and for each differing deep
item the JSON paths with the host's and the joined copy's values. Exit 0 in step, 1 when something differs.
`SM_DUMP=<folder>` writes each item's normalized and raw JSON; `SM_LINES=<n>` difference lines per item.

The fixtures live in the project files (`/mnt/project-files/fixtures/`, copied from the PC's `local/fixtures/built`),
never in git. `tools/cloud-check.sh` runs `check` on them whenever the state check changed.

How (all in a scratch folder, `/tmp/kc-savemodel`; nothing from the game is ever committed):
- `Prep.cs` (Mono.Cecil) rewrites copies of the game's dlls: every native method of every non-system dll (9,918, mostly
  UnityEngine) returns an empty value, `Application.*Path` return a folder, `Scene.GetIsLoadedInternal` returns true,
  `Game`'s static constructor does nothing and `Game.Instance` is a settable field, `ResourcesLibrary.TryGetBlueprint`
  calls a settable hook that also gets the type the save reader expects.
- `Load.cs`: the hook makes an empty blueprint of the type named in `blueprint-names.tsv` (or the expected type), with its
  guid and a non-zero native pointer so Unity's `== null` is false.
- `Digest.cs`: builds a stand-in `Game` from the save as the game's loader would (party in `CrossSceneState`, the party
  inventory as `Player.PostLoad` sets it, the current area with its scene files through `SetDeserializedSceneState`),
  then calls the mod's `ShItems`, `ShQuick` and `ShCanonical` by reflection on the built `bin/mcs/KingmakerCoop.dll`.

Limits: the game's post-load step does not run (facts and buffs are not activated, so modifiers they add are absent)
and blueprints are empty (so quick sums that read blueprint content, such as the party inventory's, are "not readable
here"). Two saves loaded here compare fairly with each other; a sum made here is not a sum made in a running game.
