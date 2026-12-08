# Community saves as fixtures: what exists (2026-12-07)

Question: can the test bot use saves shared by other players to reach later chapters instead of playing there?
Short answer: **barely.** Almost nothing is shared at chapter starts, and what exists is cheated, finale-only,
or forbids redistribution. Nothing was downloaded or opened; every row comes from the listing page's own text [web].
Details marked [guess] are unverified. Existing project position (`docs/research/chapter-coverage.md` section 1):
community saves are not the primary route; this page confirms it.

## Candidates found

| # | Save | Point in the game | Game version / DLC | Needs other mods? | Sharing terms | Link | Verdict |
|---|------|-------------------|--------------------|-------------------|---------------|------|---------|
| 1 | Save Perfecto, "Varnhold lot import" (Donkuato / DVD) | Chapter 2, the import point of the Varnhold's Lot DLC story | 2.0.7; page does not name the DLC but the "lot import" use implies it [guess] | Optional portrait mod; "other mods may conflict" | No re-upload, no modification without permission, no conversion | [Nexus 154](https://www.nexusmods.com/pathfinderkingmaker/mods/154) | Not usable as `ch2-kingdom`: it is an import for a new DLC start, comments say it shows under Import, not Load; companions level 9, cheat stats |
| 2 | Save Perfecto, "after the Stag Lord" (same author) | Just after the Stag Lord, all companions so far | Not stated | Not stated | Not stated on the mirror; the author's Nexus terms (row 1) probably apply [guess] | [Gamepressure mirror](https://www.gamepressure.com/download/pathfinder-kingmaker-save-perfecto-mod/z01382b) | Closest to the `ch2-kingdom` need (chapter 2 start, before the kingdom exists). Cheated gear and a paladin hero; the kingdom is not founded yet at that point, so scenarios needing a founded kingdom still need the owner's own save |
| 3 | "Game completed after Pitax" (Slava2525) | Chapter 6 completed | 2.0.8, "Explorer Edition" | Not stated | VGTimes: republishing only with a link back; author terms not stated | [VGTimes 19760](https://vgtimes.com/games/pathfinder-kingmaker/files/19760-save-file-game-completed-after-pitax.html) | Only late-game candidate. It is the end, not a chapter start; useful for end-state checks, not for story progress |
| 4 | "Save File [Epic License]" (NurudinNr) | Main game complete, before the finale | Not stated | Not stated | Not stated | [VGTimes 67305](https://vgtimes.com/games/pathfinder-kingmaker/files/67305-save-file-epic-license.html) | Finale only; 40 MB, unknown origin. Low value |
| 5 | Cheated prologue save (aasimar, "level 230") | Beginning of the prologue | Not stated | Optional portraits | No upload elsewhere; may modify with credit | [Nexus 30](https://www.nexusmods.com/pathfinderkingmaker/mods/30) | Chapter 1 only and absurdly cheated; would hide combat and sync bugs. Skip |
| 6 | "9 classes, five at level 20, four at level 10" (Jeemteem) | Beginning of the game | Not stated | None | None stated; also mirrored on sites that ship an installer .exe | [VGTimes 9074](https://vgtimes.com/games/pathfinder-kingmaker/files/9074-savegame-9-classes-5-at-level-20-and-4-at-level-10.html) | Skip. The mirror at gamedl.download wraps an .exe; do not run it |
| 7 | "Pathfinder-Kingmaker" almost-finished save | "Almost finished" | Not stated | Not stated | Inactive Dropbox link; original no longer reachable | [savegame.info](https://savegame.info/pathfinder-kingmaker/) | Dead. Skip |

Not found: any save at the start of **chapters 3, 4 or 5**, any save named "Coop fixture ch2-kingdom", and any save
at **Oleg's Trading Post** (chapter 1). Nexus mod 76 turned out to be a save editor, not a save. Steam discussion
pages could not be read (the fetch returned only page chrome), so shared saves in Steam threads are unchecked.
Nexus pages for several candidates could not be fetched at all (a client error), so terms for row 2 are not confirmed.

## Recommended set

1. **Do not depend on community saves.** For Oleg's Trading Post keep the repository's existing early test save.
   For `ch2-kingdom` and later chapters, the owner's own fixtures (`H fixture-save <tag>` during a normal playthrough)
   remain the only route whose story state is the game's own.
2. If one community save is worth trying on a throwaway test copy: **row 2** for a chapter-2 smoke test (load,
   chapter check, two copies in step), accepting that its kingdom does not exist yet and gear is cheated.
3. **Row 3** if a late-game end-state check is wanted (the late mythic scenario in the coverage plan needs a late
   fixture); treat any result as unverified because the save is from patch 2.0.8 and cheat status is unknown.
4. Rows 4 to 7: no.

Rules for any download (the owner's Mac is not touched by this research): fetch only into a fresh empty directory,
never run anything inside the archive (rows 6 and 7 mirrors ship executables), keep the file in `local/` or a test
copy's save folder; `*.zks` is git-ignored and must never be committed or redistributed, which the author terms of
rows 1, 2 and 5 forbid anyway.

## How the bot would load one

The mechanism is `src/Fixture.cs` and `src/Game/GameBridge.BotFixture.cs` (nothing there has run in the game):

1. Unpack the `.zks` (extract it from any `.rar`/`.zip` first; a comment on row 1 says loading only worked after that).
2. Put it in the **host test copy's** save folder (never the real install) under a name that contains the fixture's
   save name with spaces as underscores, for example `Coop_fixture_ch2-smoke.zks`. `Fixture.Newest` matches on that
   part of the file name; the save's internal name is not read [from the code].
3. Give the scenario the header `# fixture: ch2-smoke chapter 2`. It expands to `H fixture-load ch2-smoke`, a 45 s
   wait, `expect-instep 90` and `retry 60 H fixture-chapter 2`. A copy without the file SKIPs with a reason.
4. Only the host loads; the other copy follows with the host's next co-op save. Both copies need the same DLC set
   as the save, otherwise the load or the chapter check fails [guess].
5. If a save only shows under the game's **Import** list (row 1), `fixture-load` will not reach it: `LoadSave(path)`
   loads a normal save [guess]. That is another reason to avoid row 1.

Open questions for the owner: which of the two DLCs the test copies own, and whether you want row 2 or 3 tried on a
throwaway copy at all. No code or scenarios changed in this round.
