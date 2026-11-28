# Progress

Newest entry first. What is verified and what is not is kept in `NOTES.md`.

## 2026-11-27 — first build against the real game

Done:
1. **Game identity recorded** in `NOTES.md` from the owner's macOS Steam install (Unity 2018.4.10f1, Version.info of
   2021-May-25, hashes). Steam build id still unknown.
2. **Test copy exists** (made by the owner, outside the real install). Unity Mod Manager is **not** installed in it yet:
   its GitHub repository has no releases to download, and it could not be built from source in this workspace.
3. **First build: zero compiler errors** against the real game libraries with `tools/build-mcs.sh`. Tests still pass
   (77 checks). Two changes came out of reading the real game code:
   - the order hook now targets the inner `Run(cmd, fromQueue, doNotClearQueue)`, which also starts queued orders;
   - coins are recognised by the game's own coin blueprints instead of by name.

Caveat: the build used a signatures-only stand-in for `UnityModManager.dll`. Rebuild against the real one once it is installed.

Next steps, in order:
1. Owner downloads Unity Mod Manager (the author's official download) and installs it into the test copy, selecting
   `Kingmaker.app`. Record its version and hash in `NOTES.md`.
2. Rebuild against the real `UnityModManager.dll`; put `KingmakerCoop.dll` and `Info.json` in the test copy's `Mods/KingmakerCoop`.
3. Load the mod alone: the window should say hooks 3/3. Check the log for the Steam start-up line.
4. One machine, two copies (direct IP on 127.0.0.1) before any two-PC or Steam test.
5. First real Steam test: does the game's app id allow a lobby?
6. Then vendors, then dialogue.

## 2026-11-27 — first import

**State:** all code written, nothing built against the game, nothing run in the game.

Done so far:
- Shared-party co-op design: host's game is the one that counts; each party member has one owner.
- Order relay (move, attack, ability, doors/levers/chests), host-run enemies and NPCs.
- Host-decided damage, healing, deaths, revivals, buffs and conditions, with corrections four times a second.
- Summon pairing between machines; shared pause.
- Live shared inventory, gold and experience; client loot requests; equipment mirroring.
- Save transfer, automatic on join and after travel, rest and level-up; client resync request.
- Steam lobby transport (friends-only lobby, invites without the overlay, lobby number, relay) and direct-IP fallback.
- Join-time warning when game version or installed mods differ; game keeps running when unfocused.
- Builds on Windows and macOS from one project file (macOS path is a guess, overridable).
- `AGENTS.md` and `CLAUDE.md` point agents at this log, the notes and the coop-anything playbook.
- Tests: 77 checks of session rules and the Steam lobby transport against a fake game and a fake Steam.

Not done:
- Dialogue and vendors are host-only. Plan: forward a client's trade to the host; mirror the host's dialogue with the
  host's answers and dice, then a story-state fingerprint to decide whether a save handoff is needed.
- No host migration. Turn-based combat mods untested.

Next steps as planned at the time (superseded by the entry above):
1. Record the game's identity in `NOTES.md` (Steam build id, version, SHA-256 of the main executable, OS).
2. Copy the install into a test folder; install Unity Mod Manager there; never work in the real install or its saves.
3. First build: `dotnet build -c Release`. Fix every name the compiler rejects, moving each one in `NOTES.md` from
   "Guesses" to "Observed".
4. Load the mod alone: the window should say hooks 3/3.
5. One machine, two copies (direct IP on 127.0.0.1) before any two-PC or Steam test.
6. First real Steam test: does the game's app id allow a lobby?
7. Then vendors, then dialogue.

A Wrath of the Righteous port of the same code exists but is not stored in this repository.
