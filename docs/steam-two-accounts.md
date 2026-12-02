# Real Steam on one Mac: two macOS users, two Steam accounts, app 480

Written 2026-12-01 for 0.8.6, from the 2.1.7b libraries and the mod's code. **Nothing in this page has run.** Each
point says whether it was read in the code (**verified in code**), is a reasoned guess (**guessed**), or can only be
settled by trying it (**needs a run**). Verified in code means "the code says so", not "it works".

Why this setup: Steam P2P between two copies signed in to the same Steam account does not work, so a real Steam test
needs two accounts. A second, free Steam account does not own Kingmaker, so both copies run as Steam's free sample
app **Spacewar (app id 480)** through `steam_appid.txt`. Steam runs one client per macOS user, so the second account
lives in a second macOS user.

Part A is what changes when the game runs as 480. Part B is the owner's step-by-step guide. Part C is what this test
covers and what it cannot.

---

## Part A: what changes when Kingmaker runs as app 480

### A1. Start-up

- `SteamManager.Awake` calls `SteamAPI.RestartAppIfNecessary(AppId_t.Invalid)`, that is app id **0**, quits the
  game if that returns true, then calls `SteamAPI.Init()`; on success it raises `StoreManager.RaiseOnSignIn`.
  **Verified in code** (IL of `SteamManager.Awake`).
- Valve's documentation says `RestartAppIfNecessary` returns false whenever a `steam_appid.txt` is present, and that
  `SteamAPI_Init` reads the app id from `steam_appid.txt` **in the current working directory**. So with a file
  holding `480`, the game is not restarted through Steam and signs in as Spacewar. **Guessed** from Valve's
  documentation; **needs a run**.
- Where the file must be on macOS: the earlier test copy signed in after a `steam_appid.txt` (640820) was put
  **beside the app**, that is in the folder that holds `Kingmaker.app` (NOTES.md, 2026-11-27; PROGRESS.md
  2026-11-26 and 11-27). The exact folder was not written down, but that is the place the notes name. The test copy
  is started like a normal app (Unity Mod Manager's Assembly method, NOTES.md). The friend's installer bundle starts
  the game through a starter that first changes to the `Kingmaker.app` folder itself
  (`tools/mac-installer/Kingmaker-starter`), so for a copy installed with that bundle a second copy of the file
  inside `Kingmaker.app/` may be needed. **Guessed**; the trial below checks it.
- Which store the game thinks it is: `StoreManager.DetectStore` picks GOG, Epic or Discord only when their marker
  files are present, otherwise Steam. The app id does not change that. **Verified in code.**
- Steam must be running and signed in for the macOS user who starts the copy; otherwise `SteamAPI.Init` fails and
  the mod says "Steam invites unavailable" after 180 s (direct connection still works). **Verified in code** (mod
  side, `Main.TrySteam`); Steam's side **guessed**.

### A2. DLC

- The game asks Steam about DLC in exactly one place: `AddPremiumReward.IsDlcEnabled`, which for the Steam store calls
  `SteamApps.BIsDlcInstalled(steamDlcId)`. Every DLC check goes through it: `DlcRoot.DlcData.Enabled` (cached), premium
  rewards (`AddPremiumReward.MaybeAdd`), portraits (`BlueprintPortrait.PlayerHasAccess`). There is no other Steam
  ownership call in the game's managed code (searched every call to `SteamApps`, `SteamUser`, `SteamUserStats`,
  `SteamRemoteStorage`, `SteamFriends`, `SteamUtils`, `SteamUGC` in all game assemblies). The Season Pass is not
  checked as such; only each DLC's own id is. **Verified in code.**
- The game's DLC kinds are `Tieflings`, `Varnhold`, `Endless` (Beneath the Stolen Lands), `Arcane`, plus the
  blood option (`BloodOnCharacterDLC`, Bloody Mess) and the premium rewards. Which Steam DLC id belongs to each is
  blueprint data and was not read here. **Verified in code** (the `DlcType` enum).
- Under app 480, `BIsDlcInstalled` is asked about DLC of another app (640820). It most likely answers **false for
  every DLC on both accounts**, including DLC the owner owns. **Guessed; needs a run.** The mod's log line
  `Co-op: DLC enabled here: ...` shows the answer and why for each DLC: under 480 the owner's copy may say a DLC is
  "owned by this Steam account but not installed" and suggest ticking it in Steam. Under 480 that advice is wrong
  and should be ignored. (The mod also calls `SteamApps.BIsSubscribedApp`.)
- What "all DLC off" does (from the game's code; **verified in code**, effect in the game **needs a run**):
  - Both copies have the same DLC (none), so the mod's DLC comparison between the two copies finds no difference.
  - A save of a **DLC campaign** (Varnhold's Lot, Beneath the Stolen Lands; `SaveInfo.CampaignDLC`) cannot be used:
    the game's Load menu refuses it and the mod refuses to load it on player 2 (`DlcsaveMayLoad`). Use a
    main-campaign save.
  - A **main-campaign save that lists DLC** marked as required in saves (`SaveInfo.DLC`, `DlcRoot.ListForSaves`)
    is greyed out in the game's own Load menu: `SaveSlot.OnButtonSaveLoad` only logs "DLC required" and does
    nothing. The mod's own loads (the bot's `load-latest`, the save handoff) do not go through that button and load
    it, and the mod logs one line on player 2. Characters, items and story already in the save stay as they are:
    the item swap for DLC items (`ItemDlcRestriction`, `ChangeTo`) is only applied when an item is **created**
    (`ItemsEntityFactory.CreateEntity`), not when a save is loaded.
  - While the copy runs as 480: DLC races, classes, portraits and spells are hidden in character creation and
    level-up; DLC camp roles (`CampingSpecialAbility`) and DLC kingdom buildings (`DLCRestriction`) are not offered;
    story conditions `IsDLCEnabled` take their "no DLC" branch; new DLC items are made as their stand-ins; premium
    rewards are not given; blood on characters (Bloody Mess) is off.
  - A save **made** as 480 lists no DLC (`PrepareSave` writes `ListForSaves`), so it still loads in the owner's real
    game later. Do not play on with a test save in the real game anyway: anything the "no DLC" branches decided
    stays decided in that save.
- Advice for the trial: use the usual early main-campaign test save, and treat DLC-related results from a 480 run
  as not meaningful. **No problem for the test itself was found**, so no DLC issue was filed.

### A3. Achievements

`SteamAchievementsManager.OnEnable` keys its stats on `SteamUtils.GetAppID()`, so under 480 it asks for **Spacewar's**
stats. Kingmaker's achievement names do not exist there, so `GetAchievement` fails (the game logs a warning per
achievement) and `SetAchievement` does nothing. Nothing is unlocked or changed on the owner's Kingmaker
achievements. **Verified in code** that it uses the running app id; what Steam answers is **guessed**.

### A4. Steam Cloud, saves and settings

- The game has its **own Steam Cloud copy of saves**: `SteamSavesReplicator` (runs in release builds on the Steam
  store). After every save it uploads the `.zks` file and a list called `steam-saves-release.json` with
  `SteamRemoteStorage.FileWrite`; when deleting a save it deletes the cloud copy; when the save list is refreshed it
  downloads newer saves from the cloud into `persistentDataPath/Saved Games`. Before an upload,
  `EnsureCloudSpace` checks the quota and, if less than the save's size plus 1 MB is free, **deletes the oldest
  cloud files** (every file except `.json` ones) until there is room. It keeps a local copy of the list in
  `persistentDataPath/steam-saves-release.json`. **Verified in code.** Whether the shipped 2.1.7b is a release
  build (`GameVersion.Mode`, no setter found) is **guessed**.
- Under 480 all of that goes to **Spacewar's** cloud storage of each account, not Kingmaker's. So the owner's real
  Kingmaker cloud saves are not touched by a 480 copy. **Guessed** (Steam keys remote storage on the app id).
  Spacewar's quota is unknown: if it is small, every co-op save fails to upload ("failed to upload to cloud" in the
  game's log) after `EnsureCloudSpace` has deleted whatever else is in the account's Spacewar cloud. That only matters
  if the owner keeps files of other Spacewar-based mods in Steam Cloud. **Needs a run.**
- The local list `steam-saves-release.json` is per macOS user and is **shared with the owner's real game** (same
  user, same `persistentDataPath`). A 480 copy adds its co-op saves to that list and raises its version number. The
  real game then sees a local list newer than its cloud list and skips downloading cloud saves until the cloud's
  number is higher. **Verified in code** (`PullUpdatesThreaded`, `GetChangedFiles`); the practical effect is small
  but real. The same happens today with 640820, and there it is worse: the test copy's co-op saves go to the owner's
  **real** Kingmaker cloud. Filed as #351.
- Saves: the game's own folder is `persistentDataPath/Saved Games` (NOTES.md), which is per macOS user, so the second
  user starts with no saves. The mod's `savefolder.txt` gives the test copy its own save folder inside the copy,
  shared by everybody who runs that copy. **Verified in code** (mod) and in the game (NOTES.md).
- Settings (language, graphics, keys) are Unity `PlayerPrefs` (`SettingsProvider.Default` is `PlayerPrefsSettings`):
  per macOS user. The second user starts with the game's defaults. **Verified in code**; where macOS keeps them is
  Unity's usual place (`~/Library/Preferences/`), **guessed**.

### A5. Language

`LocalizationManager.Init` takes the language from the `-locale` command line, else the saved setting, else
`DetectSystemLanguage`, which asks `SteamApps.GetCurrentGameLanguage()` (Spacewar's language under 480) and falls back
to the Mac's system language. **Verified in code.** Only the second user's first start is affected (no saved
setting yet); if the game comes up in another language, change it in the game's options once. **Guessed.**

### A6. Overlay, friends list, rich presence

- Both accounts show as **playing "Spacewar"** in Steam, and Spacewar playtime goes to each profile. **Guessed**
  (the playbook's experience with 480).
- The Steam overlay: unknown for this game on macOS even under 640820 (NOTES.md, Unknown). The mod does not need
  it: its window lists online friends and invites with `InviteUserToLobby`, shows a join code, and sets a "Join
  Game" rich presence. **Verified in code.**
- "Join Game" or accepting an invite **while the game is not running** would make Steam start Spacewar (app 480),
  not Kingmaker. Start the game first, then accept or click Join Game. **Guessed** (playbook,
  `networking-steam-spacewar.md`); **needs a run**.

### A7. The mod's Steam code and the app id

Read in `src/Main.cs` (`SteamGlue`, `TrySteam`), `src/Net/SteamTransport.cs` (`SteamBackend`) and
`src/Net/P2PTransport.cs`. **Verified in code:**

- **Nothing in the mod names an app id.** It never calls `SteamUtils.GetAppID`, never reads `steam_appid.txt`, and
  writes no app id anywhere. It uses whatever Steam session the game opened.
- **No lobby search.** The mod never calls `RequestLobbyList` or adds lobby list filters. A joiner joins one lobby by
  its id: from a join code, an invite (`GameLobbyJoinRequested_t`), "Join Game" (`GameRichPresenceJoinRequested_t`,
  `connect` = `+connect_lobby <id>`), or `+connect_lobby` on the command line. So **Spacewar's many other lobbies
  never show up**, and the two copies find only each other's lobby.
- **Wrong lobby guard.** After joining, the client checks the lobby value `mod` = `KingmakerCoop`; any other lobby
  (for example someone's Spacewar game reached through a mistyped code) gives "that Steam lobby is not a game of this
  mod". The host writes `mod`, `protocol`, `modversion` and `othermods`; the client refuses another version from those
  before contacting the host.
- **Join codes** are made from the lobby id's lower 32 bits (`LobbyCode`, `ParseLobbyCode`); lobby ids do not contain
  the app id, so codes work the same under 480.
- **Reconnects** find the host's new lobby through the host's rich presence `connect` value or
  `GetFriendGamePlayed(...).m_steamIDLobby`; neither checks the app id.
- **A public lobby** (the "anyone with the join code" box) under 480 can be found by **any** Spacewar lobby search in
  the world, not only Kingmaker players. The host is asked before each joiner is let in (#278), so strangers cannot
  get in without a click. Use friends-only lobbies unless a step tests the public one.
- **Both copies must use the same app id.** A Steam lobby belongs to the app that made it; a 640820 copy joining a
  480 lobby most likely fails. **Guessed.** Put the same `steam_appid.txt` (480) beside the app for both users.
- **The player key** each copy sends (who a player is, for rejoin and refusal memory) is the Steam id
  (`SteamBackend.MyKey`). With one account both copies had the same key; with two accounts they differ for the first
  time. **Verified in code.**

### A8. The test bot does not use Steam

The bot hosts and joins over TCP on `127.0.0.1` (`TestBot.RunClient`: `_session.Join("127.0.0.1", Port, ...)`), and
both copies find each other through the shared `autotest` folder. **Verified in code.** So with two accounts the bot
still tests a direct connection; it now carries two different Steam ids (player keys), but no lobby and no Steam
P2P. The Steam path (host through Steam, join by code, approval, refusal, rejoin) is done by hand in this trial until
the bot learns it (#352, which also asks the mod to log the app id). Loopback TCP between two macOS users on one Mac
should work like within one user. **Guessed.**

---

## Part B: the owner's guide (one Mac, two macOS users, two Steam accounts)

Never use the real install or its saves. Everything below uses a **copy of the test copy**. Allow an hour for the
first time. Names in angle brackets are placeholders: `<you>` is your macOS short name, `<p2>` the second user's
short name (for example `cooptest`).

### 1. Make a free second Steam account (you do this; agents never see the password)

1. In a browser, create a new Steam account with an e-mail address you can read. Free; no game needed.
2. Do not buy anything on it. It stays a "limited" account; that is fine for this test. A limited account cannot
   send friend requests itself.
3. Becoming Steam friends is part of the test, not of the setup (see 8). Do it later from your own account.

### 2. Make a second macOS user

1. System Settings > Users & Groups > Add User (unlock with your password).
2. New user: **Standard**, any name (for example "Coop Test", short name `cooptest`), a password you will remember.
3. System Settings > Control Centre (Menu Bar on newer macOS) > **Fast User Switching**: show it in the menu bar.

### 3. Put a test copy where both users can use it

The bot needs both games to run the **same copy** (they meet through its `Mods/KingmakerCoop/autotest` folder), as
today. The second user cannot open folders in your home, so the copy goes to `/Users/Shared`.

1. Quit every copy of the game.
2. In Terminal (as you), copy the whole test copy folder, the one that holds `Kingmaker.app`, `Mods` and the copy's
   save folder:

   ```
   mkdir -p /Users/Shared/KingmakerCoopTest
   ditto "<path to your test copy folder>" /Users/Shared/KingmakerCoopTest
   ```

   (`ditto` keeps permissions and the program's executable bits. Do not use the real install's folder.)
3. Give both users full rights on it, also for files made later (each game writes logs, saves and bot results there):

   ```
   cd /Users/Shared
   sudo chmod -R +a "user:<you> allow list,add_file,search,delete,add_subdirectory,delete_child,readattr,writeattr,readextattr,writeextattr,readsecurity,file_inherit,directory_inherit" KingmakerCoopTest
   sudo chmod -R +a "user:<p2> allow list,add_file,search,delete,add_subdirectory,delete_child,readattr,writeattr,readextattr,writeextattr,readsecurity,file_inherit,directory_inherit" KingmakerCoopTest
   ```

   (Or: Finder > select the folder > Get Info > Sharing & Permissions > add both users with Read & Write > gear
   menu > Apply to enclosed items. The check in 5.4 tells whether it worked.)
4. Open `KingmakerCoopTest/Mods/KingmakerCoop/savefolder.txt` in TextEdit. If it names a folder in your home
   (starts with `/Users/<you>`), change it to a folder name inside the copy, for example `coop-saves`, and copy the
   save you test with into `KingmakerCoopTest/coop-saves`. A name without a leading `/` is read relative to the
   copy's folder.
5. From now on, new builds go into this copy (`KingmakerCoopTest/Mods/KingmakerCoop/`), not the old one.

### 4. steam_appid.txt = 480

1. In Terminal: `printf 480 > /Users/Shared/KingmakerCoopTest/steam_appid.txt`
   This is the folder that holds `Kingmaker.app`, the place where the 640820 file worked before. The copied 640820
   file is replaced. The file holds only `480`, nothing else (TextEdit would add formatting; use the command).
2. Only if the trial shows the copy still signs in as Kingmaker (see 7, check 2), also put one inside the app:
   `printf 480 > /Users/Shared/KingmakerCoopTest/Kingmaker.app/steam_appid.txt`

### 5. First start as the second user

1. Menu bar > fast user switching > the second user; sign in.
2. Open Steam (the Steam app in /Applications works for every user; the first start downloads its own files).
   Sign in with the **second** Steam account, tick **Remember me**, enter the e-mail code if asked. You type the
   password; nobody else.
3. Do not install anything in this user's Steam library; the game is started from the shared folder.
4. Permission check: in Terminal as the second user, `touch /Users/Shared/KingmakerCoopTest/Mods/KingmakerCoop/p2-test.txt`.
   Later, as yourself, `rm` that file. Both must work without an error.
5. Double-click `/Users/Shared/KingmakerCoopTest/Kingmaker.app`. If macOS refuses to open it, right-click > Open
   once. The first start may take several minutes (it did for the first test copy).
6. In the game's options: windowed mode, and the language if it came up in another one. These settings belong to
   this macOS user only.
7. Quit the game. Leave Steam signed in.

### 6. A normal start of both copies

1. As yourself: Steam running (your account). Start `/Users/Shared/KingmakerCoopTest/Kingmaker.app`.
2. Switch to the second user. Steam running (second account). Start the same `Kingmaker.app`.
3. Switch back to yourself. The second user's game keeps running in the background, or not: that is the first
   thing the trial finds out (7, check 4).

### 7. First-trial checklist (each unknown with its fallback)

Write down the answers; they go into `NOTES.md`.

1. **Do both Steam clients run at once?** Steam signed in for both users at the same time.
   Fallback: if the second Steam says it is already running or will not sign in, quit Steam in your user, start the
   second user's Steam, then start yours again. If Steam on macOS allows only one client at a time, this one-Mac
   plan ends here: the test needs a second computer (a friend's, or any second Mac or PC with the second account).
2. **Do both copies run as Spacewar?** In your Steam friends list (after 8.2) the other account shows "Spacewar";
   in each copy's mod window Steam is "signed in"; the mod log has `Steam: signed in as ...` and a
   `Co-op: DLC enabled here:` line.
   Fallback: if a copy still shows as Pathfinder: Kingmaker or Steam does not sign in, add the second file from 4.2,
   restart that copy and check again. If the second account's copy never signs in, write down its mod log's Steam
   line.
3. **Does the second copy start at all under the second user?** (permissions, first start).
   Fallback: the permission check in 5.4; if the game cannot write its folder, redo 3.3 with the Finder way.
4. **Does a Unity game keep running when its macOS user is in the background?** Rendering, `Update`, network.
   With both games in a session (direct connection is enough for this check: "Host a game" on one, join
   127.0.0.1 on the other), switch away from one user for two minutes. Then look in the mod log of the background
   copy for lines during those two minutes, or read the state check of the copy in front (in step / out of step,
   the other player connected or dropped).
   Fallbacks, in order: (a) it already worked for two copies on one desktop (the background window was slower,
   loading took 2-2.5 minutes instead of 10 s, NOTES.md), so a slow but running copy is fine; (b) if it stalls,
   try keeping the background game's window small and windowed, and turn off App Nap for the game in that user:
   in Terminal as the second user, `defaults write "unity.Owlcat Games.Pathfinder Kingmaker" NSAppSleepDisabled -bool YES`
   (undo with `defaults delete "unity.Owlcat Games.Pathfinder Kingmaker" NSAppSleepDisabled`); (c) if a switched-out
   copy stops completely, only short checks are possible (each step done right after switching), and the long ones
   (a soak, slow-link behaviour) need a second computer.
5. **Steam P2P between the accounts.** In your copy: "Host through Steam (public lobby)" (tick the public box) and
   note the join code. In the second user's copy: type the code and join. Your copy asks before letting the
   player in (#278).
   Fallback: if the join fails, write down both mod logs' last Steam lines. If the lobby is found but nothing
   arrives, try again after both accounts are friends (8.2) with a friends-only lobby.
6. **Overlay and "Spacewar" name.** Whether "Invite friends (Steam overlay)" opens anything is a bonus; the mod's
   own friend list and the join code do not need it. Accept invites and click Join Game **only while the second
   copy is already running** (otherwise Steam starts Spacewar).

### 8. Then the real tests (by hand) and the bot

The Steam steps are done by hand for now; the bot keeps using its direct connection.

1. **Not friends yet:** public lobby and join code (#278 approval); refuse once, then let the same account ask
   again under another typed name: it must be refused without asking (#306); cut your network for 30-60 s while
   both are joined and see whether the second account gets back by itself (#327, #293).
2. **Make them friends:** from your account, add the second account (Steam > Friends > Add a Friend, by its friend
   code); accept as the second user.
3. **Friends:** friends-only lobby; invite from the mod's list; accept as the second user; "Join Game" from the
   friends list; your network off 30-60 s again (#293 with rich presence); "Mark this moment" on both (#292).
4. **The bot:** as today, but only on this copy: rename `autotest/enable.off` to `enable.txt` in
   `/Users/Shared/KingmakerCoopTest/Mods/KingmakerCoop/`, start both games (6), then write `autotest/run.txt`. Results
   in `autotest/result-*.txt`. New compared with earlier runs: the two copies have different Steam ids, so
   anything keyed by player (rejoin, refusal memory, character ownership after a rejoin) is tested with two real
   players for the first time.
5. Afterwards: "Save my logs" in both copies; `enable.txt` back to `enable.off`.

### 9. Undo everything

1. Quit both games. In the second user: quit Steam, log out (Apple menu > Log Out).
2. Remove the second macOS user: System Settings > Users & Groups > the user > Delete User > delete the home folder.
   This also removes that user's Steam files, game settings and logs.
3. Remove the shared copy: `rm -rf /Users/Shared/KingmakerCoopTest` (only the test copy; check the path first).
   Your earlier test copy is unchanged; its `steam_appid.txt` still says 640820.
4. The second Steam account can stay unused, or be deleted through Steam Support.
5. If you turned off App Nap for the game (7.4 b), that setting went with the second user.
6. In your own user, the game's local cloud list (`steam-saves-release.json` in the game's Application Support
   folder) will have a higher version number from the test. Nothing to do; see #351.

---

## Part C: what this test covers and what it cannot

**Covers, for the first time** (one account could not):
- Real Steam P2P and Steam's relay or direct route between two Steam accounts.
- Public-lobby approval (#278) and the refusal memory by Steam account (#306).
- Lobby re-creation when the host drops (#293) and whether a non-friend finds the new lobby (#327).
- Rich presence: "Join Game", `+connect_lobby`, invites from the mod's list, the friend lobby lookup used for reconnects.
- Two different player keys (Steam ids) in one session: rejoin by player, ownership kept across a rejoin.
- Steam's send queue during a save handoff on a real Steam connection (#332's code path).

**Still cannot cover:**
- Two computers: two clocks, two screens, two people playing at the same time.
- Real distance and upload speed: two accounts on one Mac most likely talk directly over the Mac itself, so latency
  and upload limits (#295, #288 timings) are not those of a real friend's line. `autotest/lag.txt` can still add
  simulated lag.
- The friend's own install (a Steam-installed game with the installer bundle, the friend's DLC, Windows or another Mac).
- The real app id 640820, which real sessions use: lobbies, rich presence and DLC under 640820 between two
  accounts that both own the game. A 480 result is strong evidence for the mod's Steam code, not proof for 640820.
- DLC differences between players (all DLC is off under 480).
