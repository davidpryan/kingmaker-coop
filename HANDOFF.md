# Hand-off for the next round (written 2026-12-02 night, at 0.9.2)

Read `AGENTS.md` first (it is the rule book), then the top entries of `PROGRESS.md`, then this file. `NOTES.md` holds
what was seen in the game, what was read from the game's code, and what is still a guess. `docs/agent-briefing.md`
holds the working rules for helper agents (researchers, finders, solvers).

## Where things stand

- **Version 0.9.2** on `main` (`b051343`). Merged tree: full suite 4963 ok, 0 failed; `tools/build-mcs.sh` ends
  `coretypes: ok`; stub build compiles; hook inventory 185/185 hooks, 47/47 rule hooks, 56/56 lookups.
- 2026-12-02 was one long day: a game pass on 0.8.7, then about 60 merged pull requests (#431–#501) in four batches
  (0.8.9, 0.9.0, 0.9.1, 0.9.2), with game runs on 0.8.8, 0.8.9 and 0.9.0 in between. Nothing merged into 0.9.1 or
  0.9.2 has run in the game.
- Open pull requests not merged: #466 (state check: report-only area effects, buff ends, casters, stealth), #502
  (opt-in `areahost`, spell resistance per unit from the host), #503 (opt-in `buffends`).

## What the mod does now (short)

Players share one Kingmaker campaign (the host and up to eight others; only two have ever played at once); the host's
game is the reference. Each player owns characters
and gives their orders; the host's game runs enemies, rolls the results that matter and corrects the others. In
outline:

- **Joining and saves:** Steam lobby (friends or public with the host's approval), join code or direct address;
  every difference player 2 must fix is listed at a refused join (#494). The host hands its save to joining and
  out-of-step copies (optionally only the changed parts, `savedelta`), makes the save for others in the loading
  screen of an area change, holds orders while it saves, and loading limits follow measured loads (`loadscale`).
- **Orders:** the owner's copy runs and sends a click; the host's game runs enemies' and NPCs' orders and relays them.
  Each order is classified by origin (player, game AI, script, reaction; `orderorigin`, log only). Opt-in
  `orderhost` gives the host the game's orders for characters the rules took over, script and cutscene orders, and
  runs follow-ups where their parent ran; `owneraway` (on) lets the host's party AI fight for a player who is in a
  window; `summonowner` (opt-in) gives a summon to its summoner's player.
- **State:** snapshots four times a second (opt-in `snapdelta` sends only changes), position glides, a state check
  with in-place story repair (flags, quests, chapter, hours, kingdom; opt-in party, roster, levels) and the host's
  save as the last resort. Experience per character, clock, weather, death's door, monster knowledge, turn-based
  setting and auto-pause follow the host.
- **Host decisions:** one ordered decision channel (`host.decide`, epochs sent with saves) carries scripted rolls,
  conversation checks (opt-in `dlgdecide`), pit saves and attack dice (opt-in `attackhost`); other host results
  travel as state (prone, stealth, confusion rounds, mirror images, buffs, deaths).
- **Player 2's own actions as requests:** party screen (`partyundo` on, `partyask` opt-in), level-up checked before
  the window opens (`levelcheck`), item use, copy, camp, exit, world map, skill-check objects and answers tracked
  with the host's `req.ack` (`requestwait`).
- **Player 2's feedback:** refusals on screen, the host's combat log and damage numbers, camp jobs, party notices,
  who paused, the host's menus pause player 2.
- **Measuring:** frame cost, click-to-start delay, memory around every load, whole-save asks counted by cause,
  recordings, the state hash (opt-in).
- **Installers:** a Mac bundle (`tools/mac-installer`) and a Windows bundle (`tools/windows-installer`, never run on
  Windows); `docs/SETUP.md` is the one-page set-up for both players.

## Switches

Generated from `FeatureSwitches` in `src/Session.cs` at 0.9.2: `F(...)` is on by default, `O(...)` is opt-in. Each
copy keeps its own `switches.txt`. Switches marked "both copies" are compared at join and in "Check before
playing" (`FeatureSwitches.BothCopies`): on one copy only they do not work.

**On by default (79).** Client: glide, refusals, clock, pausedeath, autopausehost, clockjump, catchup, lootwait,
lootlists, lootrefresh, itemstate, stash, traps, floors, turns, vendorstock, dlcitems, repair, kingdom, autonomy,
summonids, ownsavehold, menupause, clogquiet, rescue, enternow, travelfollow, onesided, statdamage, mappawn,
campunits, encounterfollow, deathdoor, weather, mapcheck, hostgameover, killhost, partyundo, spawnpace, partyxp,
saveasks, tbhost, requestwait, levelcheck. Host: readysave, pauseload, vendorprice, savehold, partymemory,
travelsave. Both: settle, quietsample, loadscale, portraits, kingdomhold, orderorigin, owneraway, toggles, stophold,
framecost, hostwindows, whopaused, copyitem, castcheck, clog, spellcast, spellprep, itemanswers, wearer, gearowner,
diskroom, dlgcross, campnote, partynote, maptravel, buffparams, inspecthost, msgbudget, recording.

Default-on and never run in the game: pausedeath, autopausehost, loadscale, owneraway, inspecthost, killhost,
partynote, tbhost, requestwait, levelcheck (all from 0.9.1/0.9.2). `orderorigin`, `spawnpace`, `msgbudget`, `partyxp`,
`saveasks`, `partyundo`, `clockjump` ran on 0.8.9 or 0.9.0.

**Opt-in (35):**

| switch | side | in the game |
|---|---|---|
| `statehash` | both | not run |
| `castfix` | client | castfix passed 0.8.7; the level fix (#465) not run |
| `spellprepfix` | both copies | spellprep 29/29, spellprep-metamagic 21/21 (0.8.7) |
| `pronehost` | both copies | prone passed (0.8.7) |
| `stealthhost` | both copies | stealth passed (0.8.7) |
| `confusionhost` | both copies | confusion 27/27 (0.8.9), 29/29 (0.9.0) |
| `pithost` | both copies | failed on 0.8.9 (#450); reworked on the decision channel (#486), not run |
| `hostlists` | both | not run |
| `scriptrolls` | both | script-roll 15/15 (0.8.9, 0.9.0, old pairing); on the decision channel (#460) not run |
| `mirrorhost` | both copies | mirror passed (0.8.7) |
| `attackhost` | both copies | not run |
| `visiblehold` | client | not run |
| `scriptunits` | both | not run |
| `scripttravel` | client | not run |
| `healthtrig` | client | not run |
| `roundsavehost` | client | not run |
| `savebuffhost` | client | not run |
| `questclock` | client | not run |
| `storybox` | both | story-box passed (0.8.7) |
| `holdslow` | both | not run |
| `skipautosave` | client | not run |
| `partyask` | both copies | party-ask 38/39 (0.9.0; the failure was the script); steps 3b/4 not run |
| `ownlayout` | client | not run |
| `dlgdecide` | both | not run |
| `repairparty`, `repairlevels`, `repairroster` | client | not run |
| `savedelta` | both | not run |
| `clickfeel` | client | not run |
| `loadquiet` | both | not run |
| `motion` | both copies | not run |
| `orderhost` | both copies | not run |
| `summonowner` | both copies | not run |
| `snapdelta` | both | not run |
| `rng` | both | not run |

Known mismatch: the `pithost` description in `src/Session.cs` still says the joined copy waits "up to 3 s"; since
#486 it waits up to 30 s (`Pitwire.WaitSeconds`). Fix the text in the next code round.

## What has run in the game, and what has not

All game runs are two test copies on one Mac, driven by the bot. Details by date and scenario are in `NOTES.md`.

- **Seen working:** join, save hand-off, rejoin, pause, orders, toggles, loot, stash, spawned fights (real-time and
  turn-based), merchants, conversations, travel (also into a fight), field trips with traps, ability damage, weather,
  menus pausing player 2, casting checks; on 2026-12-02 also spell preparation applied on the host, castfix, prone,
  mirror, stealth, story boxes, cutscenes, book events, the game's quicksave and autosave, the rescue save, kingdom
  view and screen, a world-map random encounter, the one-sided unit repair, save parts (78% unchanged), crowds of up
  to 158 units, party-change and confusion fixes, scripted rolls, clock jump, per-character experience, the
  decision epoch, and player 2's mod time at 1.0–1.7 ms per frame in crowds.
- **Still failing at the last run (0.8.9), fixed since but not run:** pit (#450 item 1, #486), a kill made while
  paused (#489), auto-pauses from player 2's copy (#489).
- **Never run:** everything new in 0.9.1 and 0.9.2 (see the switch tables), anything on two computers since the
  2026-11-29 Steam session (lobby approval #278, lobby re-creation #293 and #496, slow-link hold-back #295, log
  markers #292, save timing #288), anything on Windows, the Steam two-account test, world-map travel and hops,
  camp ambush, kingdom days with advisors, party wipe, a long soak with the frame-cost meter.
- **Not seen does not mean broken, and fake-game tests passing does not mean working.** Say which one applies.

## Open owner decisions

1. **Which opt-ins become default-on.** #430 step 5 asks this for `partyask`, `spellprepfix` and `storybox`; the
   last two passed in the game on 0.8.7. `pronehost`, `stealthhost`, `mirrorhost` and `confusionhost` have also
   passed. Each needs the same setting on every copy.
2. **Auto-pause trade-off (#489, already default-on):** a joined player's own auto-pause options no longer pause
   anybody except on focus loss; only the host's options pause everyone. Keep or change.
3. **Turn-based setting (#479):** "Check before playing" still lists a turn-based difference as something to fix;
   with `tbhost` it could be information only. Also: if player 2's game exits while joined, the host's setting
   stays in their settings file.
4. **Decision channel (#433):** steps 6–8 (trigger.fired, confusion, epoch headers on encounters and camp units) are
   not started; the drift rule stays off and counted only until a game run gives numbers.
5. **Motion follow-up (#455 comment, #452):** make `FeedbackSnapshotAge()` return the real age and keep following
   a unit's velocity until the next snapshot (opt-in). Not built.
6. **#26 step 3** (positions over an unreliable channel), **#74** (`tests/installer-test.sh` in the test command),
   and research written up but not built: #310 (story-opened party screen), #312 (mercenaries), #314 (book events,
   chapter screens), #374 (DLC import), #396 (taking turns at hosting), #307 (bot cutscene actions).

## How a coordinator runs a round

The coordinator starts helpers, merges, runs the game tests and writes `PROGRESS.md`; helpers never touch the
owner's computer, the test copies or the game.

1. **Start helpers.** Each gets a name, a test port offset (1000 to 15000, distinct), its own clone in a work
   folder named after it, a deadline (about 90 minutes) and the round's common rules (one common file for
   all helpers: the repository is public, game code only in `src/Game/` and `src/Main.cs`, builds and suite
   before a pull request, claim the issue, one pull request per issue, never write "works"). A machine with few
   cores runs three or four suites at once before timing checks flake.
2. **Designs first for big changes.** On 2026-12-02 three designs (`docs/design/`) were written, approved by the
   owner, then built as stacked pull requests, one per step (`build/<design>-<step>-<slug>`); merge them in the
   order the tracking issue gives (#430, #433, #436, #452).
3. **Review each pull request:** privacy (no names, user names, home paths, cloud folders, save names, machine
   names), what was verified and what is guessed, the game-run lines.
4. **Merge in batches** on a local branch (`merge-b<N>`), one `git merge` per pull request branch, then repair, then
   build and test the merged tree. Keep both sides of every conflict, and then check the places that broke on
   2026-12-02:
   - **Method and block endings:** a keep-both merge dropped two method endings in `src/Main.cs` (0.9.1) and earlier
     a `return false;` in a Harmony prefix. Read each conflict region whole.
   - **Doubled dictionary entries:** `HookOwners` and `FileDefaults` in `src/Hookcheck.cs` got the same key twice
     (0.9.1); a doubled key throws when the class loads. Also look for doubled scenario lines and switch entries.
   - **One `BothCopies` list:** several pull requests each added names to `FeatureSwitches.BothCopies`; keep one list
     with all of them (eleven at 0.9.2) and update the count check in `tests/LoopbackTest.cs` (`bothsw`). Opt-in
     `O(...)` lines stand together at the end of the switch list.
   - **Shared conditions:** where two pull requests change the same condition, combine them (the roundsave gate reads
     `RoundsaveHost || KillHost || SaveBuffHost`; one `FeedbackSmooth` rule covers own units #472 and host-run
     units #452; click-feel and local-refuse read the new `hostDecides`).
   - **The AGENTS.md test command and the LoopbackTest run line** are a union of every pull request's files; a
     merge lost `tools/windows-installer/WinInstall.cs` once (0.9.2).
   - **Generated files are never merged by hand:** `hooks/hooks-2.1.7b.txt` and `tools/hook-inventory/inventory.txt`
     come from `tools/hook-inventory/run.sh <Managed folder> 2.1.7b`. A merge once emptied `hooks-2.1.7b.txt`
     (repaired by regenerating). Take either side, then regenerate and commit.
   - **Line check:** for each merged branch, every line `git diff <merge-base> <branch>` adds must still be in the
     merged tree (a short script does it in seconds).
5. **Check the merged tree:** `tools/build-mcs.sh <Managed> <0Harmony12.dll> <UnityModManager.dll>` (ends
   `coretypes: ok`), the stub build (`mcs -langversion:6 -d:COOP_STUBS -target:library -r:<Steamworks.NET.dll> ...
   tests/GameApiStubs.cs`), the full suite (AGENTS.md command) with a `COOP_TEST_PORT_OFFSET`, the hook inventory.
6. **Then** push, bump `Info.json`'s `Version`, write the dated `PROGRESS.md` entry (merged, repairs, tests that
   ran), move facts in `NOTES.md`, and label issues `needs-game-test` with the run line from the pull request.

## Test copies, launcher and bot

- **Test copies:** two copies of the owner's install in a test folder on the owner's Mac (never the real install or
  its saves). Each has Unity Mod Manager (Assembly method; mods in `Mods/` next to `Kingmaker.app`), the mod in
  `Mods/KingmakerCoop`, `steam_appid.txt` so it starts outside Steam, and its own save folder (`savefolder.txt`).
  Since #355 a test copy switches the game's Steam Cloud upload off: look for "Steam Cloud saving is off" in its log.
- **Installing a build:** copy `bin/mcs/KingmakerCoop.dll` and `Info.json` into both copies' `Mods/KingmakerCoop`.
  A copy that is already open may keep the old DLL: the bot asks for one reload per new DLL and waits 30 s, and a
  run is refused (`run refused: ...`) when a copy's DLL changed after it loaded it or the two builds differ (#441).
  Check the first line of the result file: it names both copies' versions. Restart a copy if in doubt.
- **Launcher `Start test copy.command`:** a small shell script that lives in the test folder, not in the repository.
  It starts one test copy with Unity's `-logFile` so each copy writes its own Unity log; started the plain way both
  copies share `Player.log` and each launch wipes it (the #424 crash's Unity log was lost that way). Use it for every
  start. If the repository should carry a copy, the coordinator copies it to `tools/` with every path made relative
  or taken from an argument (no user names or home paths).
- **The bot:** it does nothing unless `Mods/KingmakerCoop/autotest/enable.txt` exists (leave it as `enable.off`
  when done). A run starts when the host copy's `autotest/run.txt` gets a new first line, e.g.
  `scenarios: party-change, levelup-owner`; results go to `autotest/result-<id>.txt` and each copy's log (prefix
  `BOT`). Scenarios are `tests/scenarios/*.txt` (`# needs:` and `# features:` headers, `retry`, `always`, `{host}` /
  `{client}`; pick characters by owner). A scenario that needs a switch turns it on itself (`H feature <name> on`,
  `C feature <name> on`) and ends with `always H cleanup` when it spawned, downed or fought. Steam mode:
  `autotest/steam.txt` (`docs/steam-bot.md`, `docs/steam-two-accounts.md`).
- **Saves:** the test copies use the early Oleg's Trading Post save. Bot shortcuts (#354) reach later content
  without story set-up; a difference seen only after a shortcut must be checked on a real later save. Kingdom
  scenarios found a kingdom: one per session, `H backup-load beforekingdom` to go back.

## Game tests still to run (in this order)

Each line goes into the host copy's `autotest/run.txt`. Install the newest build on both copies first. Every pull
request lists what its run must show; after each run file one issue per cause, move facts in `NOTES.md`, and remove
`needs-game-test` from what the run settled.

**A. Default-on changes of 0.9.1 and 0.9.2 (they affect every session, run first):**
1. `scenarios: deaths-door, autopause-damage, confusion-cast, vendor, dialog-check, clock-jump` (#489: `pausedeath`,
   `autopausehost`, scenario fixes; #450 items 2–7).
2. `scenarios: levelup-check, levelup-owner` (#480 `levelcheck`), then by hand on player 2's copy the level-up
   button of a host character: no window, one line.
3. `scenarios: inspect-knowledge, savedie` (#463 `inspecthost`, #467 `killhost`).
4. `scenarios: field-cave-go, turns, field-home`, then `tb-join` (#479 `tbhost`); by hand, the turn-based button and
   key on player 2's copy in a fight change nothing.
5. `scenarios: party-notes, camp-jobs` (#478 `partynote`, #461).
6. `scenarios: party-ai-p2` (#498 `owneraway`), and alt-tab on player 2's copy in a fight: no doubled attacks.
7. `scenarios: pause-load`, then a far `goto-area` with player 2's window in the background (#462 `loadscale`);
   restart both copies and check the first load line already shows raised limits.
8. `scenarios: vendor, item-use-answers, copy-scroll, camp-ask, traps, dialog-check`: no "the host did not answer"
   line (#499 `requestwait`).
9. `scenarios: load-mem` (#491; memory lines on both copies; do the `Profiler` figures appear?).
10. `precheck` after a join with one both-copies switch on only on player 2's copy (#494).

**B. Opt-in, each scenario turns its switch on itself:**
11. `scenarios: script-roll, dialog-check-decide, pit, decide-epoch` (#460, #468, #486; note `H script-names` and
    `C decisions pit`).
12. `scenarios: confusion-orderhost, script-move-p2, party-ask` (#477, #482, #493), then by hand with `orderhost`
    on: player 2 charges and casts a touch spell (#492), summons with `summonowner` on (#500).
13. `scenarios: attack-agree, savebuff` (#497 `attackhost`/`visiblehold`, #481 `savebuffhost`).
14. `scenarios: motion`, then `turns, spawn-turns` with `motion` on (#476); `scenarios: crowd-delta, crowd-100` (#501).
15. `scenarios: repair-party, repair-roster, repair-levels` (#484).
16. `scenarios: save-delta, save-parts` (#488).
17. `scenarios: layout-keep, click-feel` (#464, #490; repeat click-feel under `lag-moderate`), `load-mem` with
    `loadquiet` on, `join-handoff-rejoin` with `loadquiet` on.
18. `scenarios: castfix` with a spontaneous caster for player 2 (#465).

**C. Content the early save lacks (copy one of the owner's later saves into a test copy, never the real install):**
`spellcast-variant`, `copy-scroll`, `map-travel`, `map-hop`, `quest-deadline`, `camp-ambush`, `kingdom` (advisors),
`interchapter` last, `party-wipe` last of all (it ends the host's game), and a soak (`soak: 30`) with the frame-cost meter.

**D. Outside the one-Mac setup:** the two-account Steam test (`steam-join`, `steam-lobby-recreate` with
`steam.txt` = `public` and two accounts that are not friends: #327, #496); a real two-computer session (#151
checklist; lobby approval, lobby re-creation, save timing, log markers, slow link); Windows: the installer checks
in #485 and a Mac host with a Windows player (#494).

## Open work, by kind

Numbers are GitHub issues; list them fresh before starting, this is a snapshot.

- **Built, waiting for a game run:** #378, #397, #435, #445, #446, #447, #450, #452, #469, and the tracking issues
  #430, #433, #436.
- **Bugs and gaps not built:** #495 item 2 (party-ask's fixed party index), #324 (untraced combat gaps), #368
  (area effects; #466 and #502 open), #370 and #387 (random picks in spells and scripts), #216 steps 2–3, #218, #351
  follow-ups.
- **Collected follow-ups:** #326 (reviews nobody has done), #329 (bot), #330 (player-2 feedback), #331 (game runs
  owed), #354 (shortcut areas), #206, #74, #68.

## Things that bit us

- **Keep-both merges drop or double lines silently** (see the round steps above). Build, read each conflict whole,
  run the line check, regenerate generated files.
- **A copy open during an install keeps the old DLL.** Read the result file's version line.
- **Memory on the shared Mac:** two copies at about 4 GB each on 16 GB swap hard; loads then take up to 15 minutes
  and player 2's copy crashed twice (#424). Free memory before a run; one load should take under about 65 s.
- **Timing checks under load:** run at most three or four suites at once; `COOP_TEST_SLOW` raises every wait. A
  program on the cloud machine listens on 127.0.0.1:28471, so offsets 16500 and 17500 fail a join check.
- **Bot scripts must pick characters by owner** and give them back with `always`; BotTest enforces it, and the
  #323 sweep fails a scenario that spawns without `always H cleanup`.

## For the owner before a session with a friend

Send the friend the newest zip (Mac or Windows bundle) and `docs/SETUP.md`: copies with different versions are
refused at join, and the refusal now lists everything to change. Use "Check before playing" on both computers first.
Issue #151 is the checklist.
