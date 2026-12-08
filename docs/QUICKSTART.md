# Playtester quick-start

One page for friends testing a pre-release. The full four-player guide is `docs/PLAYTEST.md`; the whole player guide is
`PLAYING.md`. Online, the same files are in the repository next to the release.

## 1. Install (everyone, the same release)

1. Open the **Releases** page of the repository and take the newest pre-release. **Everyone takes the very same zip.**
   The host refuses a player whose build differs, even with the same version number.
2. Pick one:
   - **Windows zip** (`KingmakerCoop-<version>-Windows.zip`): quit the game, unzip, double-click
     **Install Kingmaker Co-op.bat**. It installs Unity Mod Manager and the mod.
   - **Mod-only zip** (`-ModOnly.zip`): only if you already run Unity Mod Manager. Unzip it into the game's `Mods`
     folder (next to `Kingmaker.exe`).
3. You need Pathfinder: Kingmaker **2.1.7b** from Steam and no other mods.
4. Start the game from Steam, press **Ctrl+F10** (laptop: **Fn+Ctrl+F10**). The co-op window opens.
5. If the window does not open after a game update or "Verify integrity of game files", run the installer again.
6. If `Mods/KingmakerCoop/autotest/enable.txt` exists, delete it.

## 2. Host and join (Steam)

- **Host:** load a calm save (no fight, conversation or cutscene). In the co-op window press **Host through Steam
  (friends only)** and send the **join code** (like `K7Q-2M9X`) to your friends. Not on your Steam friends list? Tick
  "make it a public lobby" first, then press **Let in** for each player.
- **Joiner:** type the code into **Join code**, press **Join by code**, and wait for the host's save to load. Don't click
  anything meanwhile. With four players, join one at a time.

## 3. Check before playing

Once everyone is in, everyone presses **Check before playing**. **Ready** means go. **Fix: ...** means press **Show
details**, fix what is marked `!!` (usually a different zip, difficulty or DLC), and check again. "Slow connection" is
not a blocker.

## 4. While playing

- The host's game is the truth. You give orders only to your own characters (the host hands them out in the Party list).
- Don't load your own save or press F9 while joined.
- Don't both shop, loot the same chest or click the same door at the same moment.
- Pause is shared (Space).

## 5. If something breaks

1. Press **Mark this moment in the log** and write down the marker name, your seat and what happened.
2. Press **Report a problem**. Every copy sends its logs to the host's computer, into
   `Mods/KingmakerCoop/logs/reports/report-<time>-<why>/`.
3. Out of step (yellow or red light)? Press **Sync to Host**, then press again within 8 seconds to confirm.
4. Dropped? Wait: the game reconnects by itself. Don't restart it.
5. Stuck on a loading screen for over 4 minutes: press **Leave** and join again with the code.
6. At the end, or after a crash: everyone presses **Save my logs** (a zip in `Mods/KingmakerCoop/logs/`; no saves in it,
   names replaced by a code). If the game crashed, send the folders in your own `logs/reports/` too. Send all zips to
   whoever asked you to test, with your seat number and the marker names.

## Known limits

- **No Mac zip** in the current pre-release. Windows only for now.
- Four real players have not been run in the game yet; expect rough edges and report them.
- Not seen does not mean broken. Every problem you write down gets fixed.
