# Playing Kingmaker Co-op with friends

A short guide for the people playing. For the first evening with a friend and the usual problems, read
`docs/HOSTING.md`. How the mod is built and tested is in `README.md` and `PROGRESS.md`.

## What it is

Several players share one party in one campaign of Pathfinder: Kingmaker. Everyone owns the game and runs it on
their own computer (Mac or Windows; the two are meant to be able to play together, not yet tried). One player is
the **host**. The host's game is the truth: when the copies disagree, everyone else's copy is corrected to match
the host's.

Most of what is below has been tried with two copies of the game on one Mac. One session on two Macs, joined with a
Steam join code, has been played (2026-11-29, an older build). See "Known limits".

## What each player needs

**On a Mac, the easy way:** unzip `KingmakerCoop-<version>-Mac.zip`, quit the game, and double-click
`Install Kingmaker Co-op.command`. It installs Unity Mod Manager and the mod into the Steam copy of the game; see
`READ ME FIRST.txt` in that folder (including what to do if macOS blocks it). Then skip to "Hosting and joining".
After a Steam update of the game or a Steam "Verify integrity of game files", the game starts without mods
(the Ctrl+F10 window does not open): run `Install Kingmaker Co-op.command` again.

Otherwise, by hand:

- The same game version: **2.1.7b**.
- **Unity Mod Manager 0.33.3**, installed into the game.
- The mod: a folder `KingmakerCoop` (holding `KingmakerCoop.dll` and `Info.json`) inside the game's `Mods` folder,
  so `<game folder>/Mods/KingmakerCoop`.
  - Mac: the `Mods` folder sits next to `Kingmaker.app`, not inside it.
  - Windows: the `Mods` folder sits next to `Kingmaker.exe`.
- The same build of the mod as the host, and either the same other mods as the host or none.
- Cheat or tweak mods (Bag of Tricks and the like): use them on the host's copy only. On the joined player's copy
  their changes are undone at the next reload of the host's save.
- **Before playing, delete `Mods/KingmakerCoop/autotest/enable.txt` if it exists.** It switches on the test bot.

The mod window opens with Ctrl+F10 (on a Mac laptop keyboard: Fn+Ctrl+F10).

## Hosting and joining

The host loads their save first. Everyone else only joins: the host's save is sent to them and loads by itself.

**Through Steam with a join code** (recommended: no addresses, no port forwarding):
1. Host: open the mod window and press **Host through Steam (friends only)**. The window shows a **join code** such
   as `K7Q-2M9X`, with a Copy button. Send it to your friend. If your friend is not on your Steam friends list, tick
   "When I host through Steam, make it a public lobby ..." before pressing Host; the button then reads **Host
   through Steam (public lobby)**. A public lobby can be found by any Steam lobby search, not only with the code,
   so the mod asks you before letting each new player in: their name appears in the mod window (and once on
   screen: "*name* asks to join ...") with **Let in** and **Refuse**. Nobody answered in 2 minutes counts as
   refused; a refused player is told so and does not keep trying. A player the host already let in, or one the
   host's game remembers from this campaign, is not asked about again. Friends-only lobbies and direct joins are
   not asked about.
2. Friend: type the code into **Join code** and press **Join by code**. Accepting a Steam invite, or "Join Game"
   on the host in the Steam friends list, works too. In a public lobby the window says "The host is asked to let
   you in; waiting for their answer (up to 120 s)..." until the host answers.

**Direct** (by address):
1. Host: press **Host a game** (port 7777). The mod window then shows the address to give your friend:
   - **Same home network:** the local address shown there (usually `192.168.x.x:7777`). Nothing else is needed.
   - **Over the internet:** your public address (search "what is my IP"), and your router must forward port
     7777 to your computer. Steam with a join code is much easier.
   - On a Mac, allow Kingmaker in System Settings > Network > Firewall (or answer "Allow" when asked).
     On Windows, allow Kingmaker through Windows Defender Firewall for private networks.
2. Friend: type the address into "Direct: address" (`192.168.1.20` or `192.168.1.20:7777`) and press **Join**.
3. The host's window counts the connections that reached it. If it stays at 0, nothing got through: the address,
   the firewall or the router is the problem, not the game.

If joining fails, the friend's mod window now keeps the reason ("Last attempt: ...") with advice underneath:
- *Connection refused*: nothing is hosting at that address and port (host not started, wrong address, port not
  forwarded).
- *No answer / timed out*: a firewall is dropping it, or a guest Wi-Fi keeps computers apart.
- *Host refused*: different mod or game versions.

Direct traffic is not encrypted and has no password. Only play with people you trust.

## Who controls which character

At first the host controls every party member. In the mod window the host clicks the name next to a party member
to hand it to the next player. You can only give orders to your own characters. When a player leaves, their
characters go back to the host. The same goes for equipment: only a character's own player can change what it
wears. An item you put on someone else's character is taken off again within a second (a line on screen says
so); it is back in the shared inventory, where its player can put it on.

## What is kept in step while you play

- Orders to party members (move, attack, spells and abilities, doors, levers, chests, looting).
- Combat: the host decides hits, damage, deaths (including dead for good), revivals and conditions; the others take
  the host's results. Experience is the host's, exactly.
- Loot, the party inventory, gold and experience.
- What each player puts on their own characters.
- Conversations, line by line: everyone sees the same lines and answers, and the conversation's results happen on
  every copy: story outcomes, characters leaving, someone turning hostile and a fight starting.
- Skill checks inside conversations: the host rolls, everyone gets the host's result.
- Story flags: a change on the host reaches the others within a few seconds, without a loading screen.
- Vendor deals: a deal made by any player is made on the host too.
- The shared stash and containers: what any player puts in is put in on the host too.
- Rests.
- Level-ups: a level-up you make on your own character, in the level-up window, is sent to the host and made there.
- Area exits: when you click an exit, the host's game leads the party there. If the host's game asks something
  first (for example the window about loot left in the area), the host answers it.
- Pausing.

## Joining in the middle of a fight

You can join while the host is in a fight (seen once in a test). The host's game cannot save during a fight, so
after about ten seconds you get the host's newest existing save instead, and the mod brings you into step from there.

## When the others load a save

A loading screen for the other players happens when:
- the party travels to another area (also to the world map: the host's game saves there too);
- someone joins (unless they are already in the host's area);
- a level-up made on the host, or a story change a conversation could not carry, leaves someone's game different
  from the host's. Their game then asks the host for a save by itself.

Many story differences (flags, quests, a small clock difference, the chapter) are now corrected without a loading
screen; a save is loaded only when that is not possible.

If your game seems out of step, press "Out of step? Ask the host for a fresh save". It first copies the host's
current state (everyone's position, hit points, buffs and sides, the party's belongings, story flags, map objects)
without a loading screen, and loads the host's save only if that was not enough. Loading your own save while
you are joined (F9 included) is blocked: the mod asks the host for a fresh save instead.

A small light in the top-left corner shows how the session is doing: green when your game matches the host's,
yellow while loading, correcting or after a passing difference, red when something keeps differing or the host
cannot be heard. It can be switched off in the mod window. When something keeps differing, both games write a
`diff-<time>.txt` file into the mod's `logs` folder; "Save my logs" takes these along. The host also keeps a
recent co-op save ready (every 10 minutes in quiet moments while someone is joined), so a fresh save can often be
sent at once.

## If someone leaves or the connection drops

- The host leaving says goodbye: the others are told, get every character back under their own control and can
  save. **Rejoin** reconnects when the host is back.
- A dropped connection is noticed within about 30 seconds. Your game then tries to reconnect by itself: every
  10 seconds for 3 minutes, then every 30 seconds for up to 15 minutes in all. Do not restart the game while it
  tries; **Stop trying to reconnect** ends it. (The 15 minutes are built, not yet seen in the game.)
- If the host's own connection to Steam drops for a moment (Wi-Fi off, router restart), Steam takes the host out
  of its lobby. The host's game then opens a new lobby by itself (its window says "Hosting through Steam in a new
  lobby ... players reconnect by themselves") and shows a **new join code**. The others' automatic reconnect
  should find it; if it does not, press **Stop trying to reconnect** and join with the new code. (Built in 0.8.5,
  not yet seen on two computers. Whether a player who is not the host's Steam friend finds the new lobby is not
  known yet: issue #327.)
- If the host's game sits at the main menu for 10 minutes, your game stops waiting and you play on alone
  (built, not yet seen in the game).
- When a player comes back, they get their characters back. Not after the host stopped hosting or restarted the
  game: then the host hands the characters out again.

## Backups, and going back to one

The host's game keeps its own backup saves, named **Coop auto backup ...** in the game's load list (switch "autobackup",
on by default; built, not yet run in the game). One is made at the first quiet moment (no fight, conversation, cutscene or
load) after a new chapter begins, after the party enters a boss area, two days before a kingdom day on which a story
deadline ends the game, and every 10 minutes otherwise. The newest 3 of the 10-minute ones and 6 of the others are kept;
the backup that was newest when a conversation or cutscene began is kept as well (the game does not save inside one), so
a story choice can be taken back. Boss areas are a guessed list; more can be added, one name part per line, in
`autobackup-areas.txt` in the mod's folder.

If a session goes wrong, the host presses **Restore last backup for everyone** in the mod window (and confirms). The host's
game loads the newest backup and the usual save handoff then gives that state to every connected player, who each load
it. Progress since the backup is gone for everyone.

## Taking turns at hosting

Two of you can take turns: one evening one hosts, next time the other. Built (issue #396), not yet seen in
the game; it is behind the switch **Taking turns at hosting** (Features), on by default since 2026-12-06 (untick it to
turn it off on your copy).

1. **Ending (the host):** press **End session and hand over the save** instead of **Stop hosting**, at a quiet moment
   (no fight, conversation or cutscene). The host's game saves once more and sends that save, with who controls
   whom, to everyone joined; the session ends when each has it. If the game will not save just then, the newest
   save there is goes instead, and the log says so.
2. **What player 2 gets:** the save is kept in your normal saves folder as `Coop handed over <date> <time>.zks`. It is
   yours: the next save you receive does not replace it and the mod never removes it. (`Coop sync from host.zks` is
   only the last received save and is replaced every time.) Who controls whom is stored in the mod's folder. The
   mod window says where the save went.
3. **Next time (player 2 hosts):** Load Game, load that save, then Host. When the old host joins, they get back the
   characters they controlled; you keep yours. Players are recognised by their Steam account (without Steam, by
   the name you join with: keep using the same one).
4. **The other way back:** when the new host ends with the hand-over in turn, the first host gets a kept save the
   same way. Do not host from your own older saves after someone else has hosted: load the newest one handed to you.

With the switch off on your copy, a hand-over still arrives, but only as `Coop sync from host.zks`; load it before
you join anyone again if you want to host from it.

## Reporting problems

Press **Save my logs** in the mod window. It makes a zip in `Mods/KingmakerCoop/logs/` (game log, mod manager log
and this mod's logs; no saves). Send that file with the time and a few words on what happened. In the text logs and
in the zip, player names are replaced by a short code (the same code on every computer) and your home folder's
name is taken out.

In a session, **Report a problem** does this for everyone at once: every copy makes a small zip of its logs and a
summary of its game state (at most 8 MB), the joined players' copies send theirs to the host in the background, and
all of them land in one folder on the host's computer: `Mods/KingmakerCoop/logs/reports/report-<time>-<why>/`, with
`host.zip`, `player<number>.zip` and a `README.txt` that says which copies arrived. The host's copy also makes such a
report by itself (feature switch **Automatic playtest reports**, on by default) when the state check finds the copies
out of step, when a player's connection is lost, when the game throws a burst of errors, or when a copy's game ended
without closing last time (a crash: that copy asks once it has joined again). Automatic reports are spaced (ten minutes
apart for the same reason, eight a session at most) and the newest 30 folders are kept. To put the folder elsewhere,
write the full path of a folder into `Mods/KingmakerCoop/report-folder.txt` (one line) on the host's computer.

When something odd happens, press **Mark this moment in the log** and note the marker's name (such as "Marker
2-3"). In a session one press writes the same marker into every player's log, so the logs of two computers can
be lined up later.

The mod also records each session (what was sent and received) into `Mods/KingmakerCoop/logs/recordings/`, up to
50 MB a session; the five newest are kept, and the newest ones, up to 20 MB together, go into the Save my logs zip.
You can switch this off with **Session recording** in the mod window's Features section.

## Known limits

- **Tried only a little:** two different computers. One session on two Macs, joined with a Steam join code, has
  been played (2026-11-29, version 0.5.0); newer versions, 0.8.5 included, have not been tried on two computers yet. Steam invites
  from the overlay or the friend list, and a Mac player with a Windows player, have not been tried.
- Not yet seen: a vendor window opened by a conversation.
- Travel on the world map is the host's. A client's exit click is passed on, but the host moves the party.
- Someone a conversation turned hostile may not count as an enemy for a player who joined after it happened.
- If the host leaves, the session ends (the others can rejoin when the host hosts again).
- Shop one at a time. A vendor's goods are the host's list: the host sends it when a vendor is opened and after
  each deal (built, not yet seen in the game with a real vendor).
- Built, not yet seen in the game:
  - custom portraits (sent to the others by their picture);
  - toggles such as Power Attack or Rage that player 2 switches on their own character are switched on the host
    too (Features: "Toggle abilities reach the host");
  - orders and pick-ups that arrive while the host's game writes a save are carried out after the save, instead
    of being lost (Features, on the host's computer: "Hold orders while the host saves");
  - a line on screen says who paused or unpaused (Features: "Say who paused");
  - the light and a line on screen tell you when another player's game stands in a full-screen window (the
    inventory, for example) or the Esc menu, or its window is not in front (Features: "Show the other copies'
    windows"). While the **host** is in such a window or the Esc menu, the other players' games pause too, with
    a line saying why ("Paused: the host is in the inventory ..."), and unpause when the host closes it; press
    Space to play on meanwhile (Features: "Pause with the host's menus", seen with two copies on one Mac);
  - what 0.8.5 added for two computers: the public lobby's Let in / Refuse, the new lobby after the host's
    connection drops, markers written in every player's log, names taken out of the logs, and save transfer
    times in the logs. None of it has run on two computers yet.
- If the game's own option to pause when its window loses focus applies, switching to another program pauses the
  game for everyone.
- On non-host players' copies: traps go off on the host only (you get the damage, not the visual effect); locks,
  traps, perception and identification are rolled by the host.
