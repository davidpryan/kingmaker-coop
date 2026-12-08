# 2026-12-08: playtest release packaging and build check at join

**Done.** (1) Join now compares the mod's build fingerprint (first 8 hex digits of the dll's SHA-256, the one
Check before playing already shows) as well as the version: same version, another build is refused with both builds
named, and listed among the joiner's changes. It travels in the Hello's join facts (key `bd`), so the protocol number
is unchanged; an older build that sends none is not refused for it; the host's "let other versions in" switch skips it.
Files: `src/Joincheck.cs`, `src/Session.cs` (`LocalBuildSource`, `BuildRefusal`), `src/Net/Protocol.cs`
(`BuildRefusalText`), `src/Main.cs`, `tests/JoincheckTest.cs` (`BuildCheck`). (2) `tools/release.sh` makes the release
zips and checks for game files; `docs/PLAYTEST.md` has install steps and "Making a release".

**Seen:** the build in a cloud container from `/mnt/project-files/gamelibs` compiled, `coretypes: ok`, and the same
commit gave the same dll hash twice. The mod-only zip was made and contains only the dll, Info.json and two guides.

**Not seen / still open:** the Windows and Mac zips were not made here (needs Unity Mod Manager's installer download;
run `tools/release.sh` on the PC with `--installer`). Nothing was published. The refusal was not seen in the game with
two real builds; only the fake-game suite ran.
