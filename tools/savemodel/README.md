# savemodel: the game's own code on a save, with no game running

Plan item D of `docs/fast-verification.md`. Loads a save with the game's own types and save reader under plain Mono
(cloud or PC), then runs the mod's own state-hash code (`src/Game/GameBridge.StateHash.cs`) on it.

    tools/savemodel/run.sh /mnt/project-files/gamelibs load   <save.zks|unzipped folder> ...
    tools/savemodel/run.sh /mnt/project-files/gamelibs digest <save A> [<save B>]

`load` reads player.json, party.json (and with `SM_AREAS=1` every area file) and writes each back with the game's
serializer, comparing after the mod's normalizer (`SM_DIFF=<n>` lines of difference). `digest` gives the statehash
quick sums and deep hashes per item of the player and party sections, for one save twice (determinism) or for two saves
(as host and joined copy compare them in a game). `SM_DUMP=<folder>` writes each item's normalized JSON.

How (all in a scratch folder, `/tmp/kc-savemodel`; nothing from the game is ever committed):
- `Prep.cs` (Mono.Cecil) rewrites copies of the game's dlls: every native method of every non-system dll (9,918, mostly
  UnityEngine) returns an empty value, `Application.*Path` return a folder, `Game`'s static constructor does nothing and
  `Game.Instance` is a settable field, `ResourcesLibrary.TryGetBlueprint(string)` calls a settable hook that also gets the
  type the save reader expects.
- `Load.cs`: the hook makes an empty blueprint of the type named in `blueprint-names.tsv` (or the expected type), with its
  guid and a non-zero native pointer so Unity's `== null` is false.
- `Digest.cs`: sets a stand-in `Game` whose `Player` is the loaded one (party in `CrossSceneState`), then calls the mod's
  `ShItems`, `ShQuick` and `ShCanonical` by reflection on the built `bin/mcs/KingmakerCoop.dll`.

Limits (see `docs/research/savemodel.md`): the game's post-load step does not run (facts and buffs are not activated, so
modifiers they add are absent), and blueprints are empty. So two saves loaded here compare fairly with each other, but a
sum made here does not equal a sum made in a running game. The area section is loaded but not yet hashed.
