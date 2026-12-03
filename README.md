# Kingmaker Co-op — shared party

A Unity Mod Manager mod for **Pathfinder: Kingmaker** (Steam; Windows and macOS) that lets several people play one
campaign together, each controlling the party members the host hands them.

**Status (2026-11-30, version 0.8.0): played in the game, mostly with two copies on one Mac; two computers seen once.** The mod
builds against the macOS Steam build recorded in `NOTES.md`. Most of what is listed below was seen with its test bot
(and by the owner) running two copies of the game on one Mac, joined over 127.0.0.1. On 2026-11-29 the owner also
played one session on two Macs (0.5.0, joined through Steam). It connected and played (joining, the save handoff,
orders both ways); stairs between floors and chests showed problems. Later builds have changes for those, not yet
tried on two computers. The owner also reports that two computers joined with the Steam join code. Nothing that
0.7.0 and 0.8.0 added has run in the game yet. What has been
seen, and what is built but not yet seen, is listed below and dated in `PROGRESS.md`. The networking, session rules
and test bot are also tested on their own with a fake game (see "Tests"; the current count is in `PROGRESS.md`).
`NOTES.md` lists what is confirmed, what is guessed and what is unknown.

## How it works

- Every player owns the game and runs it. One player hosts; the host's game is the one that counts.
- **Joining through Steam:** the host presses "Host through Steam". The mod window then shows a join code such as
  `K7Q-2M9X` to send to friends; the host can also invite them from the Steam overlay or from the friend list in
  the mod window. Friends type the code and press "Join by code", accept the invite, or use "Join Game" on the host.
  Traffic goes through Steam's relay: no addresses, no port forwarding.
  The lobby is friends-only unless the host ticks "anyone with the join code may join" before hosting, and the host
  only talks to lobby members. Direct IP (port 7777) is there as a fallback.
- **The host's save is sent automatically** when someone joins (unless they are already in the host's area), when
  the party travels, and when a client's story state differs from the host's (the client asks for it by itself).
  Clients load it automatically. Both can be switched off; there is also a manual send button for the host and an
  "ask the host for a fresh save" button for clients.
- The host assigns each party member to a player. Only the owner can give that character orders; move, attack, ability
  and door/lever/chest orders are replayed on every machine.
- The host runs every enemy and NPC, and decides damage, healing, deaths (including dead for good), revivals, buffs and
  conditions. Clients skip their own results and take the host's corrections four times a second.
- **Inventory, gold and experience are shared live.** Clients mirror the host's party inventory every second, and
  the host's experience exactly. When a client picks something up, the host takes the same thing out of its own copy
  of the loot, so nothing is duplicated; if the host cannot find it, the pickup is undone after four seconds.
- **Equipment follows the owner:** what you put on your characters is mirrored on everyone else's copy.
- **Conversations run on every copy, line by line.** The host's game leads; each answer is picked on every copy, so
  the conversation's own results (story outcomes, characters leaving, someone turning hostile) happen everywhere.
  A client's click on an answer goes to the host and comes back to everyone. Skill checks inside a conversation are
  rolled by the host; everyone gets the host's result.
- **Vendor deals** made by any player are made on the host too.
- **Story flags** are copied from the host as they change, without a save.
- **Rests** on the host are applied on every copy.
- **A client's own level-up** (through the level-up window) is sent to the host as a plan and applied there.
- **A client's click on an area exit** is sent to the host, which leads the party there.
- **Joining during a fight:** the host cannot save in combat, so after ten seconds a newcomer gets the newest
  existing save instead, and is brought into step from there.
- Saves are also made on the world map, while the party stands still.
- Summons are paired between machines. Pausing is shared.
- The game keeps running in the background while you are in a session. If the game's own option to pause when its
  window loses focus applies (see the game's Options), alt-tabbing still pauses the game, and that pause reaches
  everyone; the others are told who paused (built, not yet seen in the game).
- When someone joins, the host compares the game version, installed mods and DLC. A different game release is
  refused, with the reason shown to the joiner. Different mods or DLC only give a warning on both sides.

### Seen in the game, and not yet

Seen with two copies on one Mac (runs listed in `PROGRESS.md`): joining and the save handoff; orders, ownership and
pause; a whole fight, including the client's attacks and abilities and attacks of opportunity; looting bodies and
chests as a client; equipment changes; leaving and rejoining; story conversations followed answer by answer to their
end, with their story outcome on both copies (the Thorn River Camp parley); skill checks inside conversations; a
conversation that starts a fight (with its speaker set by the bot); vendor deals (client buy and sell, host buy);
story flags copied live; a rest copied; a host level-up (the client then loaded the host's save); a client level-up
applied on the host; an enemy killed and a party member killed for good and revived; a client's area-exit click
taking the party to the world map, and a save made there; joining during a fight; experience matching exactly.

Built, not yet seen: a regenerating enemy killed on the host; conversations started with their speaker found in the
area by the mod; the fix for a client's gold flickering back after a vendor deal (tested against the fake game only);
a vendor window opened by a conversation.

Seen once on two computers (two Macs, 0.5.0, joined through Steam, 2026-11-29): joining, the save handoff, orders
both ways. Stairs between floors ran only on the host, and chests could be looted twice by the second computer
(changed since, not yet seen on two computers). Two computers joining with the Steam join code (owner's report). Seen
with two copies on one Mac (bot runs, 2026-11-29): a non-host player putting items into the shared stash and into a
container.

Built, not yet seen in the game: custom portraits shared by content; what 0.7.0 added (whole-state check, session
recording, soak mode); what 0.8.0 added: a client's toggles (Power Attack, Rage and the like) reach the host; orders
and pick-ups that arrive while the host saves are held and carried out after the save; a line on screen says who
paused; the light and a line tell the others when a copy's game stands in a full-screen window or the Esc menu, or
is not in focus (report only); the client tries to reconnect for up to 15 minutes and gives up on a host that stays
at the main menu for 10. See `PROGRESS.md`.

Never tried: Steam invites from the overlay or the friend list, more than one session on two computers, the current
build on two computers, a Mac player with a Windows player.

## What it still does not do

- **The world map is the host's.** A client's exit click is passed on and the host moves the party; travel on the
  world map itself is done by the host.
- **Each handoff is a loading screen for the clients**, and it waits for a quiet moment (not in combat, not in dialogue).
- Items are matched by type and count. A client's copy of an item with charges or custom enchantments may differ until
  the next save handoff.
- The combat log on a client can show a hit the host counted as a miss. Hit points, deaths and conditions are the host's.
- Spells are re-created from the spellbook on the receiving side; metamagic versions and ability variants may not be found.
- Someone a conversation turned hostile may not count as an enemy on a client that joined after it happened (the
  game records that as a relation, and only factions are copied). Seen once; not fixed.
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

The same DLL is meant for Windows and macOS, and Windows and macOS players are meant to be able to play together.
Neither has been tried: it has only run on macOS.

### macOS notes

- The mod window opens with Ctrl+F10 (Fn+Ctrl+F10 on a laptop keyboard).
- The Steam overlay often does not open in games on macOS. Use the join code or the friend list in the mod window.
- When hosting by direct IP, macOS asks once whether the game may accept incoming connections.

## Play

1. The host loads their save, opens the mod window, presses **Host through Steam** and sends friends the join code
   (or invites them).
2. Friends type the code and press **Join by code** (or accept the invite). The host's save arrives and loads by itself.
3. The host clicks the name next to each party member to hand it to the next player.

## Finding out what went wrong

- Each running copy of the game writes its own log in `Mods/KingmakerCoop/logs/`. It records every order for a party
  member and what became of it, a summary line every five seconds, and a "State check" line whenever a client's state
  differs from the host's (hit points, equipment, inventory, gold, unit counts).
- In the mod window, **Mark this moment in the log** writes a marker, to tie what you did to what the log says. In a session
  it lands in every player's log under one name (`MARKER 2-3`: player 2's third marker) with both computers' clock
  readings, so the two logs can be lined up. Each log file starts with its UTC time and time zone.
- After replacing the DLL, press **Reload** on the mod's row in the mod manager instead of restarting the game, then
  host or join again.

## Tests

`tests/LoopbackTest.cs` and `tests/P2PTest.cs` run a host and two clients with a fake game: over localhost TCP, and over
a fake Steam that copies the rules the mod relies on (held packets until accepted, refused sends, size limits).

    mcs -out:test.exe src/Net/Protocol.cs src/Net/Transport.cs src/Net/P2PTransport.cs src/Session.cs src/TestBot.cs src/Hookcheck.cs src/Rng.cs src/StateHash.cs src/Blackbox.cs src/Soak.cs src/Flagsig.cs src/Framecost.cs src/Activity.cs src/PartyMemory.cs src/Localrefuse.cs src/Spelltag.cs src/Castprint.cs src/Clog.cs src/Autosample.cs src/Itemuse.cs src/Gearowner.cs src/Fieldtrip.cs src/Dlgcross.cs src/Logfile.cs src/PortraitHash.cs src/Lootbook.cs src/Botpick.cs src/Spawnwatch.cs src/Castfix.cs src/Onesided.cs src/Abil.cs src/Campnote.cs src/Maptravel.cs src/Campwire.cs src/Encounterwire.cs src/Door.cs src/Weather.cs src/Mapkey.cs src/Unitlist.cs src/Confuse.cs src/Confusewire.cs src/Pitwire.cs src/Mirrorwire.cs src/Roundsave.cs src/Kingdomsteps.cs src/Scenepick.cs tests/LoopbackTest.cs tests/P2PTest.cs tests/BotTest.cs tests/HookcheckTest.cs tests/RngTest.cs tests/StateHashTest.cs tests/BlackboxTest.cs tests/SoakTest.cs tests/WiringTest.cs tests/SizecheckTest.cs tests/LifeTest.cs tests/FlagsigTest.cs tests/FramecostTest.cs tests/ActivityTest.cs tests/PartyMemoryTest.cs tests/WhopausedTest.cs tests/LocalrefuseTest.cs tests/SpelltagTest.cs tests/CastprintTest.cs tests/ClogTest.cs tests/AutosampleTest.cs tests/ItemuseTest.cs tests/GearownerTest.cs tests/FieldtripTest.cs tests/DlgcrossTest.cs tests/LogfileTest.cs tests/PortraitHashTest.cs tests/LootbookTest.cs tests/BotpickTest.cs tests/SpawnwatchTest.cs tests/CastfixTest.cs tests/OnesidedTest.cs tests/AbilTest.cs tests/CampnoteTest.cs tests/MaptravelTest.cs tests/CampwireTest.cs tests/EncounterwireTest.cs tests/DoorTest.cs tests/WeatherTest.cs tests/MapkeyTest.cs tests/UnitlistTest.cs tests/StealthTest.cs tests/ConfuseTest.cs tests/ConfusewireTest.cs tests/PitwireTest.cs tests/MirrorwireTest.cs tests/RoundsaveTest.cs tests/KingdomstepsTest.cs tests/FuzzTest.cs tests/ScenepickTest.cs && mono test.exe

The tests use fixed localhost ports (478xx and 4795x), and the bot tests host on port 7777 as the test bot does, so
without more only one copy of the tests can run at a time. Several copies can run at once if each sets its own
`COOP_TEST_PORT_OFFSET` (for example 1000, 2000, ... up to 15000): it shifts every TCP port the tests use.

`tests/FuzzTest.cs` is a seeded sync fuzzer: a host and one or two players on fake games and a lossy in-memory
network, random schedules, rule checks and shrunk reproductions. How to run long fuzzes: `docs/fuzz.md`.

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
  save whose file name contains `Coop_sync`); the other joins `127.0.0.1`. The copy that hosted last time
  (`autotest/host.txt`) gets eight seconds' head start, so the same copy stays host from run to run. A new id in
  `run.txt` while a run is still going ends that run (its result says "stopped early") and starts the new one.
- the result is written to `autotest/result-<id>.txt`, and every step to each copy's log with the prefix `BOT`.
  Its first line names both copies' mod version and protocol. A run is refused (one `run refused: ...` line) when a
  copy runs an older DLL than the one on disk (the mod did not reload: restart that copy) or the copies run different
  builds.

Script lines: `H <action>` (host does it), `C <action>` (client does it), `wait <seconds>`,
`expect-instep <seconds>` (the client must report its state equal to the host's within that time).
`<unit>` is a party member's name or number (0 = first). An action on a party member is refused unless that member
belongs to the player doing it (`stock` excepted). Each action answers `ok: ...` or `fail: ...`.

Host only (refused on a client):
- `assign <unit> C|H`: give the party member to the client, or back to the host.
- `handoff`: send the host's save now.
- `rest [hours]`: the game's scripted rest for the whole party, then move the clock on by that many hours.
- `goto-area <enter point>`: load the area of that enter point straight away (no walking).
- `go-near <name> [metres]`: put the party a few metres (default 6) from someone in the area.
- `leave-zone`: answer "Leave" in the trophies window after an exit was asked for.
- `start-dialog <name> [speaker]`: start that conversation, with that speaker or the one found in the area.
- `travel <unit> [place] now` (the `now` form only): use the nearest exit at once, without walking or the relay.
- `cleanup [fight]`: kill what the bot spawned and enemies still fighting, end the fight, clear the death's door
  marks the bot made and give every party member back to its owner at the run's start (`fight`: only the kills and
  the end of the fight). Scenarios that spawn, down or assign end with `always H cleanup`.

Client only:
- `rejoin <seconds>`: leave the session, wait, and join again.

Either:
- `move <unit> <dx> <dz>`: order a walk by that offset.
- `attack <unit>`: attack the nearest living enemy.
- `cast <unit>`: use the first ready ability that targets an enemy or the caster.
- `hurt <unit> [n]`: add n damage (default 3).
- `loot-body <unit>`, `loot-chest <unit>`: open the nearest body or container that holds something; then `take-all`.
- `take-all`: take everything from what was last opened.
- `unequip <unit>`, `reequip`: take one item off, put it back.
- `pause`, `unpause`.
- `talk <unit> [now]`: walk up to the nearest person with a conversation; `now` starts it without walking.
- `answer [n|last|check|seek check|trade|fight]`: pick an answer: by number, the last, one leading to a skill check,
  or the one nearest a skill check, a vendor or a fight.
- `dialog-state`: which conversation and line this copy is at, and the conversation counters.
- `end-dialog`: close the open conversation.
- `find-dialog check|trade|fight [name] [any]`: list conversations the game would start now that lead to a skill
  check, a vendor or a fight.
- `buy`, `sell`: one deal with the nearest vendor (or a party member given goods by `stock`).
- `stock <unit>`: give that party member three of a cheap item to sell (run it on every copy).
- `travel <unit> [place]`: walk the party to the nearest exit (or one leading to that place), as a click does; on a
  client the click goes to the host.
- `kill-enemy <unit> [hard] [if-any]`: kill the living enemy nearest that member; `if-any` passes when none is left.
- `down <unit> [out|dead|final]`: knock out, kill, or kill for good.
- `revive <unit>`: bring a downed or dead member back.
- `level-up <unit> [xp|window]`: give enough experience and add one level without the window; `xp` only gives the
  experience; `window` confirms the way the level-up window does (and so is relayed from a client). On a client
  without enough experience it fails: give it first with `H level-up <unit> xp`.
- `set-flag <flag> [value]`, `get-flag <flag>`: set or read a story flag on this copy only.
- `where`: area, game mode, usable exits, world map position, game time.
- `people`: who nearby offers a conversation or goods. `units`: everyone nearby, with state.
- `to-menu`: go back to the main menu (on the host only as `to-menu force`).

`kill-enemy`, `down` and `revive` are meant for the host: on a client the host's corrections decide the outcome.

Delete `enable.txt` before playing for real.

## A save folder of its own for a test copy

Put a file `savefolder.txt` in `Mods/KingmakerCoop` containing a folder name (relative to the game's folder, or an
absolute path). That copy then keeps its saves there and leaves the real saves alone. If the folder is empty, the
newest co-op save is copied into it once.
