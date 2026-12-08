# Playtest guide: the first four-player session

For the people who play the first real session with four players: one host and three joined players, each on their
own computer. It builds on `FIRST-SESSION.md` (the two-player evening) and `PLAYING.md` (the full guide). Read this
once before the evening, and keep it open during the session.

**Short version:** `docs/QUICKSTART.md`.

**Status, read first.** Updated 2026-12-08 from `main` at `aa68802`.

- Four players are designed (`docs/design/N-PLAYER.md`) and partly built. The fake-game suite runs a host and three
  joined copies, and the fuzzer runs up to four copies. Nothing with four real players has run in the game.
- On `main`: automatic host backups and "Restore last backup for everyone" (PR 660), automatic rejoin after a short
  drop (PR 668), the sync status panel (PR 669), "Sync to Host", and the auto solo backup for a player who loses the
  host (#550). Check the build's version in `Mods/KingmakerCoop/Info.json` and the Features list before you start.
- Marked **[open PR 700]**: the speaker rule for conversations and the stand-in for away players. It is not on `main`
  yet. It is in your build only if the build was made after it merged.
- Not seen does not mean broken. Every problem you write down is one we can fix.

Plan three hours, with voice chat open between all four. Treat the first half hour as a rehearsal.

## 0. Before the evening

- **Same game:** Pathfinder: Kingmaker 2.1.7b on all four computers.
- **Same mod build:** the same zip on all four, from the same GitHub release. At join the host compares the mod version
  and the build (an 8-character fingerprint of the mod's dll, shown in **Check before playing** and on the release
  page). A joiner with another version or build is refused with both builds named. Do not build your own copy for the
  evening; download the release.
- **Same DLC and difficulty.** **Check before playing** compares them. No other mods on any computer (or the very same
  ones on all four).
- **Cheat or tweak mods:** none for this session.
- **Saves:** everyone copies their saves folder somewhere safe.
- **Seats:** agree who is host (the one whose game counts; a calm computer, a stable connection, the person with the
  most spare patience). The others are seats 2, 3 and 4 in the order they join. Use the seat number in every note.
- **Test bot off:** delete `Mods/KingmakerCoop/autotest/enable.txt` on each computer if it exists.
- **Connection:** the host should be on a wired connection if possible. Note the host's Wi-Fi name if you are not.

## 1. Install (all four)

0. Download the zip for your system from the repository's **Releases** page (the newest one; everyone takes the same
   release): `KingmakerCoop-<version>-Windows.zip` or `-Mac.zip`. The zips hold the mod and Unity Mod Manager's own
   files, no game files. `SHA256SUMS.txt` on the release page lets you check the download. (`-ModOnly.zip` is for someone
   who already runs Unity Mod Manager: unzip it into the game's `Mods` folder.)
1. Quit the game.
2. Mac: unzip `KingmakerCoop-<version>-Mac.zip` and double-click **Install Kingmaker Co-op.command**. If macOS blocks
   it, use System Settings > Privacy & Security > **Open Anyway**. If it says Terminal was prevented from modifying
   apps, allow Terminal under App Management and run it again.
   Windows: run the installer from the same zip. The `Mods` folder sits next to `Kingmaker.exe`.
3. Start the game from Steam as usual.
4. Press **Ctrl+F10** (on a laptop: **Fn+Ctrl+F10**). The co-op mod window opens.

After a Steam update of the game, or "Verify integrity of game files", run the installer again. The game starts without
mods until you do.

**Updating the mod in the middle of a campaign** (a bug was found and fixed between two evenings). Saves made with an
older version of the mod load in a newer one: the save file is the game's own, and the mod writes nothing into it.
1. The host saves (a manual save is never removed by the mod), and everyone quits the game.
2. Everyone installs the same new release (section 1, step 0 onwards). The installer replaces only the mod's dll and
   `Info.json`: switches, who controls whom and the list of the mod's own saves stay. The old dll is kept beside it as
   `KingmakerCoop.dll.previous`.
3. The host loads the save and hosts; the others join as usual and get the host's save. Their own copies' state does not
   matter, so a save made while someone was out of step is fine as long as the host's game was right.
Everyone must run the same build to play together (the join check names who must update). Switches you set yourself
stay as you set them; the ones you never touched follow the new version's defaults (from 0.9.6 on; a 0.9.5
`switches.txt` is moved over on the first start and kept as `switches.txt.bak`). The host's log says which version made
the loaded save ("Co-op: loaded save ...").

## 2. Host and join (one player at a time)

**Host:**
1. Load a calm save: a town or a cleared area, no fight, no conversation, no cutscene.
2. Mod window: press **Host through Steam (friends only)**. A **join code** such as `K7Q-2M9X` appears. Read it out
   or send it to each player.
3. If a player is not on your Steam friend list, tick "make it a public lobby" before pressing Host. Then each new
   player waits for your **Let in** or **Refuse** (120 s; no answer counts as refused). Friends only is simpler for
   a first session.

**Each joining player (seats 2 to 4):**
1. Type the code into **Join code**, press **Join by code**.
2. Wait. The window goes through "contacting the host", "Receiving the host's save", "Loading the host's save". Do not
   click anything meanwhile.

**Join one at a time.** Let each player finish loading and reach the light before the next one joins. The host's
save goes to each joiner in turn, and it is easier to see which one is stuck.

## 3. Check before playing (all four)

Press **Check before playing** once everyone has joined. **Ready** means go. If it says **Fix: ...**, press **Show
details**, fix what is marked `!!` (usually a different zip, difficulty or mod) and check again. "Slow connection" is
not a blocker: write the number down.

## 4. Seats, party and gear

- At first the host controls everyone. In the mod window's Party list the host clicks the button next to a character
  until it shows the seat's name. That player's list says "(you)" next to it.
- You give orders only to your own characters, and change only your own characters' gear. Gear put on someone else's
  character is taken off again with a line saying why.
- Travel, camping, rests and the kingdom are the host's. A joined player can click an area exit; the host's game
  leads the party there.
- Plan who owns which characters before the first fight, so nobody waits for a character that is not theirs.
- A player who leaves has their characters go back to the host. They get them back when they rejoin.
- Do not hire mercenaries, drop items on the ground, dismiss companions or rebuild a character without telling the
  host first. Three joined players make these more likely to collide.

## 5. The sync status panel

Under the sync light in the top-left corner, one row per player:

- **Link:** connected, reconnecting, or disconnected.
- **Sync:** in sync, drifting (with the number of differences), loading, or catching up.
- **Ping:** the time a message takes there and back. Under 250 ms is good.

A player who dropped stays listed as disconnected for two minutes. A joined player whose game stays out of step is told
to press **Sync to Host**. The host sees every player's row. On a joined copy the other players' rows may not show
(not yet seen in the game), so ask the host about them.

The light still says why it is yellow or red:
- **Green, "in step":** the games agree.
- **Yellow:** loading, catching up, or waiting for the host's save. A few seconds is normal.
- **Red:** "no word from the host", "the host is in another area", or differences that stay.

Lines on screen start with "Co-op:" and go into the combat log.

## 6. Sync to Host

If your game is out of step, press **Mark this moment in the log**, then **Sync to Host** in the mod window. It asks you
to press again within 8 seconds to confirm. It first catches up from the host's live state without a loading screen,
and loads the host's save only if that is not enough. Wait 30 seconds before pressing it again. Do not load your own
save (F9 included): the mod stops it and asks the host for a fresh save.

## 7. Automatic rejoin after a short drop

- A connection lost without a goodbye starts a **20-second hold**. Your game pauses as soon as it safely can, orders
  are held, and it reconnects by itself.
- Back within the hold: the host's pause state takes over and the game rejoins without a reload. No save is loaded.
- Host: if a player drops during a fight, the host's game pauses for up to 20 s ("Paused: *name* lost the
  connection"). It unpauses when everyone is back, or when a player unpauses.
- After the hold runs out, the old path starts: the player plays alone and reconnects every 10 s for up to 15 minutes.
  Do not restart the game while it tries. **Stop trying to reconnect** ends it.
- When a player rejoins after playing alone, the host's save replaces what was done alone. The solo play is kept in a
  backup first (`Coop solo backup`, #550). Write down the backup name the window shows.

If the host's own Steam connection drops, Steam may take the host out of its lobby. The host's game then opens a new
lobby and shows a **new join code**. The others should reconnect by themselves. If not, press **Stop trying to
reconnect** and join with the new code.

## 8. Backups and "Restore last backup for everyone"

The host's game keeps its own backups, so a bad moment can be undone:
- It saves `Coop auto backup rolling` at quiet moments: when the chapter number goes up, when the party enters a boss
  area, two days before a kingdom deadline, and every 10 minutes. Newest 3 rolling, plus a few others. Names begin
  "Coop auto backup".
- Before a conversation or cutscene starts, the newest backup is pinned, because the game refuses saves inside one.
  A story choice can then be taken back.
- The chapter backup is of the start of the new chapter. A backup before a choice is the last quiet one and can be up
  to 10 minutes old.

**To restore:** the host presses **Restore last backup for everyone** in the mod window, then presses it again to confirm.
The host loads the newest backup and the usual save handoff sends the host's state to every connected player. Everyone
loses what happened since that backup, so agree first. Only the host can restore.

Do not delete backup files by hand during the session.

## 9. Conversations: the speaker picks, the others suggest [open PR 700]

The rule (owner's decision D1, `docs/design/N-PLAYER.md`, switch `dlgspeaker`, on by default in PR 700):
- The **speaker** is the player who controls the party member who started the conversation. For book events and
  story conversations with no party starter, the host is the speaker.
- Only the speaker's click on a real answer runs. Another player's click shows "X suggests '...'" on every copy, in
  the mod window and on screen. It runs nothing.
- "Continue" and exit work for anyone.
- The speaker, or the host, can hand the conversation to another player with a button in the mod window. A speaker who
  sits in the Esc menu or a window, or drops, hands it on after about 10 seconds (check the number in your build).

Until PR 700 is on `main` and in your build, use the same rule by talking: the speaker clicks, everyone else says
their suggestion out loud. Do not click answers while someone else is choosing. A click that is not accepted shows
"not done on the host - *reason*".

**Cutscene skip:** Kingmaker 2.1.7b has no player-side cutscene skip, so there is nothing to agree on in the mod.

## 9a. Stand-in for an away player [open PR 700]

Switch `standin` (on by default in PR 700; it needs the entity table switch). When a player is away, the player named as
their stand-in gets their characters:
- A player counts as away after about 5 seconds in the Esc menu, a window or the kingdom screens, or when they drop.
- The named stand-in plays the characters through a grant. When the away player is back, control returns to them at
  once.
- Nobody named, or the stand-in is away too: the host plays the characters as before.
- Name a stand-in with the button in the mod window before the session starts, so nobody needs to ask mid-fight.

**Kingdom screen:** the host runs it. Joined copies only look. The host's mod window lists who else is looking. Whether
a joined player may take it over has not been decided.

## 10. Pausing

The pause is shared. Anyone can press Space. A line says who paused and who unpaused. The host's menus (inventory,
spellbook, level-up, vendor, camp, Esc menu) pause everyone's game, so a joined player may need to wait. Press Space to
play on if you need to.

## 11. When something goes wrong

Do these in order.

1. **Mark the moment.** Press **Mark this moment in the log** and note the marker name it shows (such as "Marker 3-2"),
   the seat, and what happened. One press writes the same marker into every computer's log.
2. **Read the panel.** A single drifting seat: that player presses **Sync to Host** (section 6).
3. **Still out of step after that, or a red light that stays:** the group says so out loud, and the host decides
   whether to use **Restore last backup for everyone** (section 8). It loses everything since that backup, so agree first.
4. **A player drops:** see section 7. Do not restart the game during the hold.
5. **A loading screen that will not end:** wait up to 4 minutes. Then the player presses **Leave** and joins again with
   the current code.
6. **Everything is a mess:** every player presses **Save my logs** (section 12). The joined players press **Leave**, the
   host saves, and the group starts again from section 2.

Please do not, yet:
- Load your own save (F9 included) while joined.
- Both shop, loot the same chest, or click the same door at the same moment.
- Turn on the switches under "Diagnostics" in Features. They are not ready for play.

## 12. What to send back

Problem reports collect themselves: when the copies get out of step, a player drops, a game crashed last time, or anyone
presses **Report a problem**, the host's computer gets a folder `Mods/KingmakerCoop/logs/reports/report-<time>-<why>/`
with every copy's logs and state (see PLAYING.md, "Reporting problems"). On the owner's PC, put
`D:\kingmaker-coop\local\playtest-reports` into the host copy's `Mods/KingmakerCoop/report-folder.txt` so that the cloud can
read the reports there. Press **Report a problem** at the moment something breaks; the notes below are still wanted. When the
host's game crashes and does not come back within 45 s, each player's copy keeps a report of its own in its own
`logs/reports/` (the window says so): those folders have to be sent by hand.

On **each** of the four computers, at the end (and after any mess):
1. Press **Save my logs**. It says "Logs: ..." with a zip name in `Mods/KingmakerCoop/logs/`. Player names are replaced by
   a code and your home folder's name is removed. The zip has no saves.
2. If something kept differing, both games wrote `diff-<time>.txt` files into the same `logs` folder. "Save my logs"
   takes them too. Check that they are there.
3. Send all four zips to the owner, with a note per seat:
   - your seat number and which characters you owned;
   - every marker name, with the time and what the characters were doing;
   - what the panel and the light showed at the time, and the ping;
   - any backup name you saw, and whether you restored one.
4. Each player answers three short questions: what worked, what broke, what was most annoying.

## 13. The evening at a glance

| When | What | Who |
|---|---|---|
| Before | Same zip, same game, same DLC, no mods, saves copied, seats agreed | all |
| Install | Installer, Ctrl+F10, delete `autotest/enable.txt` | all |
| Start | Host loads a calm save, presses Host; joiners join one at a time | host, then each joiner |
| Check | Check before playing: Ready on all four | all |
| Play | Seats set in the Party list; conversations by the speaker rule; mark moments | all |
| If it breaks | Report a problem, then sections 7 to 11, in order | the player who sees it |
| End | Save my logs on all four; send zips and notes | all |

## Known limits for this session

- Four players have not been run in the game. Most of the four-player code is written and tested only with fake copies.
- The speaker rule and the stand-in (PR 700) may not be in your build; check the status at the top.
- Most runs so far were on Macs. If a Windows player's installer fails, write down the message and install the zip by
  hand (`PLAYING.md`, section "What each player needs").
- The 15-minute reconnect and the rule that a host stuck in the main menu for 10 minutes lets the others play on are
  built but not yet seen in the game.

## Making a release (owner or a cloud session; not the players)

`tools/release.sh <out folder> --managed <Managed> --harmony <0Harmony12.dll> --umm-dll <UnityModManager.dll> --installer <UMM installer folder>`
builds the dll from the committed tree (it refuses uncommitted changes), makes the Windows, Mac and mod-only zips,
checks that no game file or save is inside, and writes `SHA256SUMS.txt` and `RELEASE-NOTES.md` (version, build
fingerprint, commit, install steps). The Mac zip also needs `libdoorstop.dylib`, which is not in the manager's Windows download: pass `--doorstop <file>` (from the manager's Mac download, or from the macOS zip of a 4.x release at github.com/NeighTools/UnityDoorstop/releases; the cloud cannot fetch it, and no hash is pinned yet: record the one you used in the progress entry). Without it the Mac zip is skipped with a warning and the rest finishes. Without `--installer` only the mod-only zip is made (Unity Mod Manager's
installer download is not in the repository). In a cloud container the game's Managed folder is `/mnt/project-files/gamelibs`.
The build is reproducible: the same commit gives the same fingerprint.

Publishing is the owner's call: create a release on the repository with the notes as its text and the zips plus
`SHA256SUMS.txt` as its files, for example
`gh release create v<version> <out>/*.zip <out>/SHA256SUMS.txt --notes-file <out>/RELEASE-NOTES.md --title "Kingmaker Co-op <version> (build <hash>)"`.
The fingerprint in the notes must be the one **Check before playing** shows on a copy installed from that zip.
