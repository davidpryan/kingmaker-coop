# First session checklist (both players)

Read this once before you start. It is the short version. `docs/HOSTING.md` has the troubleshooting detail and
`PLAYING.md` has everything else. Two computers have played together only once so far, so expect things to go wrong.
Write down what happens. That is useful to us.

## 1. Versions must match

- **Game:** Pathfinder: Kingmaker **2.1.7b**, from Steam (Mac or Windows). If Steam has updated the game, run the
  installer again. The host refuses a different game release.
- **Mod:** Kingmaker Co-op **0.9.5**. Both of you use the **same zip**, not a copy from a chat.
- **Unity Mod Manager (UMM):** version **0.14.1**, the one the mod was built with.
- **Other mods:** leave them out for this session. Do not add cheat or tweak mods on a joined copy.

## 2. Install

- **Windows:** unzip the whole `KingmakerCoop-0.9.5-Windows.zip` folder, then double-click
  `Install Kingmaker Co-op.bat`. If Windows says it protected your PC, choose More info, then Run anyway.
  If the game is under Program Files, run the installer as administrator.
- **Mac:** unzip, then double-click `Install Kingmaker Co-op.command` (see `PLAYING.md` for the security prompts).
- Copy your saves folder somewhere safe first.
- Start the game from Steam, then press **Ctrl+F10** to open the co-op window.

## 3. Switches

Almost everything is **on by default**. Leave the switches alone unless someone asks you to change one. The
switches are under **Features** in the co-op window, and each copy keeps its own `switches.txt`.

- **Safe mode** turns every newer part off (the core still works). **All on** turns them back on. Use these
  when something misbehaves, and do it on **both** computers.
- Two diagnostics are **off** by default: *State hash (report only)* and *Heap probe per load*. Leave them off
  for play. Turn them on only if the owner asks.
- *Sync to Host* is the `syncbutton` switch (on). Switching it off gives the older one-press button.
- *Session recording* saves what is sent between the two games. It is useful when reporting a problem; leave it on.

## 4. Things to avoid for now

These are the places where the two games are most likely to disagree (`docs/risks/game-data-scan.md`).
Cutscenes, script zones, summons and kingdom events all run on each game, so a mismatch there is the likeliest kind of problem.

- **Do not load your own save while joined** (F9 included). The mod blocks it. Ask the host for a fresh save.
- Friend: do not drop items, hire mercenaries, dismiss companions or rebuild a character. Ask the host.
- Do not both shop, loot the same chest or click the same door at the same moment. One vendor at a time.
- Leave the kingdom to the host. Campaign events, random rolls in scripts and story travel are decided by the host.
- Do not host again from an older save of your own after someone else has hosted.
- Dungeons (DLC) and trap-heavy areas: go slowly and note anything odd.
- Not yet seen in the game: a vendor window opened from a conversation, and joining through a Steam overlay invite.

## 5. Sync to Host

If the light stays red, the friend presses **Sync to Host**, then presses it again within 8 seconds to confirm. It
copies the host's current state first and loads the host's save only if that is not enough. Use it at a quiet
moment (no fight, conversation or cutscene). The log writes "Sync to Host pressed by the player". Wait about 30
seconds before pressing again.

## 6. Saving habits

- The **host's save is the one that counts.** Save at quiet moments on the host, and keep a few older saves.
- The host's game keeps a recent co-op save about every 10 minutes while someone is joined.
- To pass hosting to the other player, use **End session and hand over the save** at a quiet moment, not Stop hosting.
- The mod's own handoff saves are kept out of Steam Cloud (`cloudskip`), so they exist only on the computer that
  made them. Copy any you want to keep.

## 7. Logs and reporting a desync

1. When something looks wrong, press **Mark this moment in the log** and write down the marker name (such as
   "Marker 2-3"). One press writes the same marker into both logs.
2. Both of you press **Save my logs**. It makes a zip in `Mods/KingmakerCoop/logs/` with the game log, the UMM log,
   the mod's logs and recent session recordings. It contains no saves, and player names are replaced by a code.
3. Send **both zips** to the owner, with the marker names and a few lines: what you did, and what each screen showed.
   On Windows the `Mods` folder sits next to `Kingmaker.exe`.

At the end of the session, send the same two zips and answer three questions each: what worked, what broke, what
was most annoying.
