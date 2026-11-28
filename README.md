# Kingmaker Co-op — shared party

A Unity Mod Manager mod for **Pathfinder: Kingmaker** (Steam; Windows and macOS) that lets several people play one
campaign together, each controlling the party members the host hands them.

**Status: compiles against the real game, never run in it.** The whole mod builds with zero errors against the macOS
Steam build recorded in `NOTES.md`. The networking, session rules and Steam lobby logic are tested on their own
(77 checks, see "Tests"). Nothing has been loaded into the game yet, so how the game reacts is still unproven.
`NOTES.md` lists what is confirmed, what is guessed and what is unknown.

## How it works

- Every player owns the game and runs it. One player hosts; the host's game is the one that counts.
- **Joining through Steam:** the host presses "Host through Steam", then invites friends from the Steam overlay, from the
  friend list in the mod window, or by sending the lobby number. Friends accept the invite, use "Join Game" on the host,
  or type the lobby number. Traffic goes through Steam's relay: no addresses, no port forwarding.
  The lobby is friends-only and the host only talks to lobby members. Direct IP (port 7777) is there as a fallback.
- **The host's save is sent automatically** when someone joins, and again after the party travels, rests or levels up.
  Clients load it automatically. Both can be switched off; there is also a manual send button for the host and an
  "ask the host for a fresh save" button for clients.
- The host assigns each party member to a player. Only the owner can give that character orders; move, attack, ability
  and door/lever/chest orders are replayed on every machine.
- The host runs every enemy and NPC, and decides damage, healing, deaths, revivals, buffs and conditions. Clients skip
  their own results and take the host's corrections four times a second.
- **Inventory, gold and experience are shared live.** Clients mirror the host's party inventory every second. When a
  client picks something up, the host takes the same thing out of its own copy of the loot, so nothing is duplicated;
  if the host cannot find it, the pickup is undone after four seconds.
- **Equipment follows the owner:** what you put on your characters is mirrored on everyone else's copy.
- Summons are paired between machines. Pausing is shared.
- The game keeps running when its window loses focus while you are in a session, so alt-tabbing does not stall the others.
- When someone joins, the host compares game version and installed mods and shows a warning to both sides if they differ.

## What it still does not do

- **Dialogue is host-only.** The host talks; the others see the result after the next save handoff.
- **Vendors are host-only.** A client's purchase or sale is undone by the inventory sync.
- **Each handoff is a loading screen for the clients**, and it waits for a quiet moment (not in combat, not in dialogue).
- Items are matched by type and count. A client's copy of an item with charges or custom enchantments may differ until
  the next save handoff.
- The combat log on a client can show a hit the host counted as a miss. Hit points, deaths and conditions are the host's.
- Spells are re-created from the spellbook on the receiving side; metamagic versions and ability variants may not be found.
- If the host leaves, the session ends (no host migration).
- Direct-IP traffic is not encrypted and has no password. A received save is loaded by your game like any other save.
  Only join hosts you trust, and only host for people you trust.

## Play with as few surprises as possible

Other co-op mods for single-player games report the same few causes for most of their trouble:

- Everyone should be on the **same game version** and the **same build of this mod**.
- **Other mods:** either the same set on every machine, or none. Mods that change combat rules or issue their own unit
  orders are the likeliest to clash.
- Do not load your own saves while joined; ask the host for a fresh one instead.
- Do not use a single-save mode (Last Azlanti).

## Build (Windows or macOS)

1. Install the game and install **Unity Mod Manager** into it.
2. Install the .NET SDK.
3. In this folder: `dotnet build -c Release`
   - Game somewhere else: add `-p:KingmakerDir="/path/to/Pathfinder Kingmaker"`.
   - If the build says the game files were not found: find `Assembly-CSharp.dll` inside the game folder and add
     `-p:Managed="/that/folder"`. On macOS it is in `Kingmaker.app/Contents/Resources/Data/Managed`.
   - If the build cannot find the `Steamworks` namespace: add `-p:NoSteam=true` (direct IP still works).
   - No .NET SDK? `tools/build-mcs.sh "<Managed folder>" "<path to 0Harmony12.dll>" "<path to UnityModManager.dll>"` builds with Mono's `mcs`.
4. Copy `bin/Release/net46/KingmakerCoop.dll` and `Info.json` into a `KingmakerCoop` folder inside the game's `Mods` folder.
   On macOS the `Mods` folder sits next to `Kingmaker.app`, not inside it.

The same DLL works on Windows and macOS, and Windows and macOS players can play together.

### macOS notes

- The mod window opens with Ctrl+F10 (Fn+Ctrl+F10 on a laptop keyboard).
- The Steam overlay often does not open in games on macOS. Use the friend list or the lobby number in the mod window.
- When hosting by direct IP, macOS asks once whether the game may accept incoming connections.

## Play

1. The host loads their save, opens the mod window, presses **Host through Steam** and invites friends.
2. Friends accept. The host's save arrives and loads by itself.
3. The host clicks the name next to each party member to hand it to the next player.

## Finding out what went wrong

- Each running copy of the game writes its own log in `Mods/KingmakerCoop/logs/`. It records every order for a party
  member and what became of it, a summary line every five seconds, and a "State check" line whenever a client's state
  differs from the host's (hit points, equipment, inventory, gold, unit counts).
- In the mod window, **Mark this moment in the log** writes a numbered marker, to tie what you did to what the log says.
- After replacing the DLL, press **Reload** on the mod's row in the mod manager instead of restarting the game, then
  host or join again.

## Tests

`tests/LoopbackTest.cs` and `tests/P2PTest.cs` run a host and two clients with a fake game: over localhost TCP, and over
a fake Steam that copies the rules the mod relies on (held packets until accepted, refused sends, size limits).

    mcs -out:test.exe src/Net/Protocol.cs src/Net/Transport.cs src/Net/P2PTransport.cs src/Session.cs src/TestBot.cs tests/LoopbackTest.cs tests/P2PTest.cs tests/BotTest.cs && mono test.exe

`tests/GameApiStubs.cs` lists every game API the mod assumes, in one place.

## Working on this mod

`PROGRESS.md` has the current state and next steps, `NOTES.md` separates what is known from what is guessed, and
`AGENTS.md` tells AI agents how to work here, including the shared playbook at
https://github.com/cranebeaker/coop-anything that this project follows.

## Automatic test runs (two copies on one computer)

The mod contains a test bot. It does nothing unless `Mods/KingmakerCoop/autotest/enable.txt` exists. With it:

- each running copy reloads the mod by itself when `KingmakerCoop.dll` changes on disk;
- a run starts when `autotest/run.txt` has a new id on its first line. The remaining lines are the script; with none,
  a built-in script is used. The first copy to claim the run hosts (at the main menu it first loads the newest
  save whose file name contains `Coop_sync`); the other joins `127.0.0.1`.
- the result is written to `autotest/result-<id>.txt`, and every step to each copy's log with the prefix `BOT`.

Script lines: `H <action>` (host does it), `C <action>` (client does it), `wait <seconds>`,
`expect-instep <seconds>` (the client must report its state equal to the host's within that time).
Actions: `move <unit> <dx> <dz>`, `attack <unit>`, `cast <unit>`, `hurt <unit> <n>`, `loot-body <unit>`,
`loot-chest <unit>`, `take-all`, `unequip <unit>`, `reequip`, `pause`, `unpause`, `talk <unit> [now]`, `answer <n>`,
`answer seek check|trade|fight`, `dialog-state`, `end-dialog`, `where`, `units`, `people`, `buy`, `sell`,
`stock <unit>`, `find-dialog check|trade|fight [name]`; host only: `start-dialog <name> [speaker]`, `assign <unit> C|H`, `handoff`, `rest [hours]`,
`travel <unit> [now]`, `goto-area <enter point>`, `kill-enemy <unit>`, `down <unit> [dead|final]`, `revive <unit>`,
`level-up <unit>`; client only: `rejoin <seconds>`.
`<unit>` is a party member's name or number (0 = first).

Delete `enable.txt` before playing for real.

## A save folder of its own for a test copy

Put a file `savefolder.txt` in `Mods/KingmakerCoop` containing a folder name (relative to the game's folder, or an
absolute path). That copy then keeps its saves there and leaves the real saves alone. If the folder is empty, the
newest co-op save is copied into it once.
