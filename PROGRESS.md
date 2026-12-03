# Progress

Newest entry first. What is verified and what is not is kept in `NOTES.md`.

## 2026-12-03 — mutation twins against 0.9.3, twins for the new rules

Twins (2-5 each) added to the new game-free rules: Snapdelta, Spawnpace, Partyxp, Clockjump, Partyask, Hostask,
Levelcheck, Pausedeath, Storyfix, Motion, Attackroll, Killhost, Savebuff, Loadlimit, Tbhost, Decisions (SaveDelta and
Orderorigin already had five each). The gaps they showed got tests (tests only, no twin weakened):
Levelcheck (no party.xp heard with a known XP table: no refusal), Snapdelta (the joined copy drops a late delta and
a delta whose base is in another area), Decisions (an item resent after use is a duplicate; a hold whose site went
away starts afresh), Motion (only the walk type changed: replace); on the whole suite `menu_pause_others_unpause` (Session, #251) was missed too and ActivityTest now injects a third player's unpause during the host's window (LifeRig exposes its two link ends). Result of `tools/mutants/run.sh` on 231 twins: 231 caught, 0 MISSED, 0 broke-the-build after the tests above; see
the pull request (twins of the narrow rules run against their own suites, the Session/Net/TestBot/Blackbox/Activity/
Botcleanup/Botsteam/SafeFile/PartyMemory twins against the whole suite). `COOP_TEST_PORT_OFFSET=2700 tools/test.sh`: 5065 ok, 0 failed. Fake-game tests only.

## 2026-12-03 — 0.9.4: repairs verified, area spells, combat items, mercenaries, DLC import, hosting turns, cleanup

**Game run on 0.9.2** (`r92a`, finished 2026-12-02 evening): 447 passed, 15 failed. Passed in the game: decide-epoch,
levelup-check, levelup-owner, party-notes, inspect-knowledge, savedie, confusion, confusion-orderhost, script-move-p2,
party-ai-p2, deaths-door, autopause-damage, script-roll, clock-jump. Failed: the in-place repairs said done while the
key still differed (fixed in #510), party-ask's fixed index (scenario fixed in 0.9.3), pit (host 3, joined 2), one
savebuff step (Sleep not on the host), one attack-agree step (spawn timing).

**Merged into 0.9.4** (fake-game tests only): #510 story repairs count only when the key matches afterwards, lost
companions in story.roster, out-of-game members brought into play (#483); #512 taking turns at hosting (`hostturns`,
opt-in, #396); #514 DLC imports are the host's (`dlcimporthost`, #374); #515 who is inside area spells follows the host
(`areafollow`, opt-in, #368); #507 level-up check refuses only for a fight involving the character or party; #508 an
older save goes with its own decision table (#433); #513 small follow-ups (#329, #330); #516 Stop() ends reconnect
attempts (#509); #519 player 2's own mercenary (`mercask`, opt-in, #312; pushed by the coordinator with the owner's OK
after the agent's GitHub write was refused); #511 summoner read from the game for a summon the host never noted (#445);
#517 interrupted casts from the host (`fizzlehost`, opt-in) and report-only energy drain and early combat leave (#324);
#518 mutation twins: 231 of 231 caught. #18 closed (already on main).

**Merge repairs by hand:** SendSaveFile and SendSaveFileAs combined (#512 autoLoad, #508 older); one LevelCheck entry;
Main.cs method endings (#514, #515, #517); the level check's twin wraps the per-unit fight checks; the roster plan keeps
#510's code with #518's twins on it (the three twins rerun: caught).

Tests: `tools/test.sh` 5344 ok, 0 failed; `tools/build-mcs.sh` ends `coretypes: ok`; stub build compiles; hook inventory
194/194 hooks, 47/47 rule hooks, 62/62 lookups.

## 2026-12-02 (20:00–20:45) — 0.9.3: generated lists, snapshot age, combat checks, docs caught up

**Merged** (fake-game tests only): #506 the test file list, the suite list, BothCopies (`.MustMatch()`), HookOwners
(`OwnerTable`, duplicates are a named test failure) are generated or self-registering; `tools/test.sh` replaces the
AGENTS.md command and `tools/regen.sh` remakes the generated hook files; #504 real snapshot age for glides (`snapage`,
opt-in); #466 report-only state check of area effects, buff timers and casters, stealth (`combatcheck`); #503 buff ends
follow the host (`buffends`, opt-in); #502 spell resistance in area spells from the host (`areahost`, opt-in, both
copies); #505 NOTES.md and HANDOFF.md caught up for 0.9.2. AreadecideTest asks every tick while holding (the store
restarts a hold whose site stopped asking, #486); the pithost text says 30 s.

**Game run on 0.9.2 under way** (`r92a`): party-ask still failed on a fixed index (scenario fixed here); the in-place
repairs ran (story.party done 4, story.levels done 5) yet a whole save was still asked for: to be looked into.

Tests: `tools/test.sh` 5056 ok, 0 failed; `tools/build-mcs.sh` ends `coretypes: ok`; stub build compiles.

## 2026-12-02 (19:20–20:00) — 0.9.2: player orders, level-up check, requests, attack rolls, changes-only snapshots, Windows

**Merged** (fake-game tests only, none has run in the game): order origin steps 3–7 (#477 orderhost for characters
the rules took over, #482 script and cutscene orders, #492 charge and touch follow-ups, #498 owneraway default-on:
the host fights for an away player (#378), #500 summonowner (#445)); client requests steps 3–4 (#480 level-up check
before the window opens, #493 the state check skips keys a pending request will change, #499 tracked requests with
`req.ack`); #497 host attack rolls (`attackhost`) and the visible hold (`visiblehold`); #501 changes-only snapshots
(`snapdelta`, 10 B/unit against 286 in the fake game) and paced script units; #485 Windows installer (never run on
Windows); #487 setup guide; #494 everything player 2 must change, listed at join; #496 lobby search for non-friends
(#327); #495 log-seen skips the bot's own lines.

**Merge repairs by hand:** one BothCopies list (eleven switches: motion, attackhost, orderhost, summonowner added);
one OrderHost entry; click-feel and local-refuse read the new `hostDecides`; WinInstall.cs back in the test command.

Tests: merged tree, full suite (AGENTS.md command): 4963 ok, 0 failed; `tools/build-mcs.sh` ends `coretypes: ok`; stub
build compiles; hook inventory 185/185 hooks, 47/47 rule hooks, 56/56 lookups.

## 2026-12-02 (18:20–19:30) — 0.9.1: eighteen pull requests merged; 0.9.0 confirmed in the game

**Game run on 0.9.0** (`check90`, 201 passed, 1 failed): player 2's mod time in crowds of 46–158 units is now
1.0–1.7 ms per frame (was 45–70 ms) and the worst frame 447 ms (was 6.9 s), so #435 is confirmed. `levelup-owner` 34/34,
so experience matches (#432). `decide-epoch` 6/6, `confusion` 29/29, `script-roll` 15/15, `party-change` 30/30,
`party-ask` 38/39 (a fixed party index in the script; and `log-seen` matched its own failure line, #495).

**Owner decisions:** #378 the host fights with player 2's characters while player 2 is in a menu; #379 the host's
turn-based setting wins; #445 a summon follows its summoner's owner; level-up stays applied at once with a check
before the window opens (decided by the coordinator at the owner's request, on #430).

**Merged into 0.9.1** (fake-game tests only): #462 load limits scale with measured loads (#397); #465 castfix level
(#459); #461 camp jobs told to player 2 (#313); #478 party notices (#311); #464 player 2's own layout (#383, opt-in);
#479 the host's turn-based setting wins (#379); host decisions steps 3–5 (#460 scripted rolls, #468 dialog checks
opt-in, #486 pit with a 30 s wait, #450 item 1); #463 monster knowledge from the host (#384); #467 save-or-die kills
left to the host (#367); #481 buffs from one-shot saves (#366, opt-in); #484 in-place repairs of story.party, roster
and levels (opt-in); #488 partial saves (#25 step 2, opt-in); #489 deaths while paused, bot cleanup waits, joined
copy's auto-pauses left to the host (#450, #217); #490 click-to-start measurement and smoother corrections of player
2's own characters (#472, opt-in); #491 memory around loads, quiet loads (#424, opt-in); #473–#476 movement intent for
host-run units (#452, opt-in `motion`).

**Merge repairs by hand:** two method endings in `src/Main.cs`; the roundsave gate now reads RoundsaveHost, KillHost
and SaveBuffHost together; one correction rule in `FeedbackSmooth` for own units (#472) and others (#452); doubled
HookOwners and FileDefaults entries.

Tests: merged tree, full suite (AGENTS.md command): 4739 ok, 0 failed; `tools/build-mcs.sh` ends `coretypes: ok`;
stub build compiles; hook inventory 179/179 hooks, 47/47 rule hooks, 55/55 lookups.

## 2026-12-02 (17:10–18:30) — 0.9.0: frame cost, experience, and the first steps of the three designs

**Game run on 0.8.9 first** (#450): confirmed in the game: confusion 27/27 (#428), script-roll 15/15 (#429),
party-change 30/30 (#425), spawn-fight 30/30 with the cleanup (#427), clock-jump (+857 s in one step, ends 0.5 s from
the host, #426). Still failing: pit (late host Reflex results, joined copy rolls its own), a kill made while paused never
reached the joined copy, auto-pause from the joined copy still stops everyone (#217), and script problems.

**Merged into 0.9.0** (fake-game tests only, nothing of this has run in the game):
#455 (#435) the joined copy makes the host's new units a few per frame and spreads a message backlog over frames
(switches `spawnpace`, `msgbudget`; the 5–7 s frames were unit creation); #456 (#432) each character's experience is
the host's figure (`partyxp`); host decisions steps 1–2 (#453 core store and fuzz case, #454 epoch and occurrence
table; no behaviour change); order origin steps 1–2 (#449, #457: every order logged with its origin, log only); client
requests steps 0–2 (#448 save asks counted by cause, #451 request table, #458 party pick as a request behind opt-in
`partyask`, fixes #446/#447).

**Owner decisions taken:** dialog.check moves to the host-decisions channel (opt-in first); the drift rule stays count
only. Waiting: #378, #379, #445 (summon follows its summoner's owner), level-up as a request (three options on #430).

Tests: merged tree, full suite (AGENTS.md command): 4367 ok, 0 failed; `tools/build-mcs.sh` ends `coretypes: ok`; stub
build compiles; hook inventory 171/171 hooks, 47/47 rule hooks, 48/48 lookups.

## 2026-12-02 (16:07–17:00) — 0.8.9: five fixes merged, three designs waiting for the owner, more game runs on 0.8.8

**Merged** (fake-game tests only, none has run in the game yet): #438 confused characters owned by a joined player
get their rounds from the host (#428); #442 scripted rolls and picks paired by run number, no silent drop at 16
(#429), and `expect-same ok:` works; #439 a refused party-screen pick is put back from the host's list without a save
(#425, switch `partyundo`); #440 a joined copy's clock jumps forward to the host's when 1–60 min behind (#426, switch
`clockjump`); #441 bot `cleanup`, version line in result files, stale-DLL refusal, `kill-enemy ... if-any` (#427).
Merge conflicts were only the AGENTS.md test command, the LoopbackTest run line and two scenario endings.

**Designs, not built, waiting for the owner:** #437 tell player orders from game orders (#436); #434 one ordered
channel for the host's decisions (#433); #431 a joined player's actions as requests (#430).

**Seen in the game on 0.8.8:** script-teleport 11/11 (fix confirmed); camp-ask now answers the joined player (fix
confirmed; the scenario expects auto-camp, which is off by default); levelup-owner 30/31, experience differs after a
level-up (#432); crowd-40/aoe/100 82/82, 213–241 B/unit, but the joined copy's mod time is 45–70 ms per frame with a
6.9 s frame in `session.messages` (#435); loot-chest, loot-differs, stash-put, toggles, who-paused, host-windows,
join-handoff-rejoin, pause-load, fight (one timing step) passed; vendor, traps and dialog-check skipped (the party was
at Thorn River camp after script-teleport).

Tests: merged tree, full suite (AGENTS.md command): 4114 ok, 0 failed; `tools/build-mcs.sh` ends `coretypes: ok`;
stub build compiles.

## 2026-12-02 (10:50–15:00) — game test pass on 0.8.7 (two copies, one Mac)

**First, a correction.** The first batch this morning ran 0.8.5. The copies were open before 0.8.7 was copied in, and
the bot did not reload the DLL. After a restart both copies ran 0.8.7 (host refused the mismatch, as it should).
From 12:35 the copies were started with `Start test copy.command` (in the test folder, not in the repo), which gives
each copy its own Unity log through `-logFile`. Before that, both copies shared `Player.log` and each launch wiped it.

**Seen in the game (0.8.7):**
- Passed: spawn-onesided (repair by fresh save, #298), spawn-dialog, gear-owner, deaths-door, spawn-fight (except
  the "no enemy left" step), spellprep 29/29 and spellprep-metamagic 21/21 with `spellprepfix` on, castfix,
  spellcast-converted, prone, mirror, stealth, autopause-name, precheck-autopause, map-encounter (a real random
  encounter, both copies followed), save-game-quick, save-game-auto, save-load-cross, client-save-hold, save-parts
  (78% of a save unchanged between hand-offs), save-rescue, cutscene, book-event, story-box, menu-pause,
  kingdom-view, kingdom-screen, kingdom-day (the parts that ran; no advisor could be appointed, so 30 steps skipped).
- Crashes: player 2's copy crashed twice while loading the host's save: 11:12 in Mono's garbage collector on a
  thread-pool thread (crash report), 12:17 with no report. The Mac was at 14 of 16 GB with 11 GB swap. A load took
  927 s. After the owner freed memory, loads took 40–65 s and there were no more crashes (#424).
- Bugs found: #425 a refused party-screen confirm stays on the joined copy (whole save follows); #426 the joined
  copy's game clock stays minutes behind after a slow load; #428 the host cancels a confused character's AI attacks
  when another player owns the character; #429 scripted random picks shift by one after the joined copy rolls its own;
  camp ask threw a NullReferenceException on the host when the fire was placed while paused (fixed, `e85673d`).
- Bot and script fixes: level-up xp/window skipped the owner check (`3c3ad49`); script-teleport built a TeleportParty
  without an AfterTeleport list and left the host in the loading screen (`cbb1b24`). Script problems are listed on
  #427 (deaths-door leaves a fight behind, `expect-same ok:` never matches, `expect-paused-by none` reads unpause
  lines, camp-ambush leaves a CR5 boar fighting, map-travel/map-hop/spellcast-variant/copy-scroll/quest-deadline
  need content the early save does not have).
- The three fixes above are on main but have **not** run in the game: the copies still had the 0.8.7 DLL.

Tests: each commit ran the full suite (AGENTS.md command): 4003 ok, 0 failed; `tools/build-mcs.sh` ended
`coretypes: ok`.

## 2026-12-01 (21:20–23:40) — shortcuts to untested parts, two-account Steam preparation, cloud safety

Nothing here has run in the game; fake-game tests only. Tracking issue #354 lists the areas.

**Bot shortcuts and scenarios from the early save** (each area in its own `GameBridge.Bot<Area>.cs`):
companions, party screen, level-ups, mercenary trace, and casters recruited for player 2 so the six spell scenarios
stop skipping (#363); world map, roads, locations, camping, camp jobs, rest encounters (#359); a working kingdom —
advisors, events, region claims, building, kingdom days — and a kingdom-day scenario (#356); cutscenes, book events
with the choose-character step, chapter screens (#362); prone, confusion, pit, mirror image, stealth scenarios that
bring their own enemies and spells (#357); the game's own quicksave/autosave, a load during a host save, the rescue
save (#360). Shortcuts skip story set-up: a difference seen only after one must be checked on a real later save.

**Two Steam accounts on one Mac:** the bot's Steam mode (#358: `autotest/steam.txt`, host opens a real lobby, the
other copy joins; joinask/steam-state/steam-drop-lobby/set-name actions; scenarios steam-join, steam-markers,
steam-public-approval, steam-lobby-recreate) and the owner's setup guide `docs/steam-two-accounts.md` (#353: both
copies as Spacewar, app 480; second macOS user; shared folder; first-trial checklist; how to undo).

**Steam Cloud (#351):** the game uploads every save to Steam Cloud and may delete the oldest cloud saves when space
runs short; the test copies ran as Kingmaker (640820), so their co-op saves went to the owner's real cloud. Since
#355 a test copy (bot enabled or a save-folder override) switches the game's cloud replication off and logs it.

**Found by reading the code, not yet seen:** #361 (the game's own quicksave/autosave is not counted as a host save,
so player-2 orders in that window are refused instead of held); a cutscene catch-up lookup in the wrong list (in
PR #362's body; catch-up is off; the owner decides whether to file it).

Tests: full suite 3519 ok, 0 failed (offset 13000). Both builds pass; coretypes ok. Every line each PR added was
checked against the merged tree.

## 2026-12-01 (16:25–18:45) — test tooling finished: fuzzer, mutation twins, #344, #345

All test tooling and test-side fixes; no game run. Merged: the sync fuzzer (#347), the mutation-twin harness
(#343), 59 twins for the game-free files (#346), 62 twins for `src/Session.cs` and `src/Net/` (#350, fixes #342):
every twin is caught by a check or explained, after 16 new checks in the tests (one twin removed as unable to
change behaviour; `menu_pause_others_unpause` guards a sender that does not exist yet). Rows in the #342 table say
whether a twin was judged by a whole-suite or a single-suite run.

Mod fix from the fuzzer: **#344** (#349) — an order or pick-up that reaches the host during its own loading screen
is now refused ("order not done: the host was loading") instead of being relayed without running on the host.
Behaviour change: with `savehold` off, an order during a host save is now refused and not relayed. Seen only in
fake-game tests; in the game: player 2 orders a move while the host changes area.

Test-side fix: **#345** (#348) — `LagTransport` keeps reliable messages in order per connection like TCP and Steam;
the fuzzer's workarounds are gone. Test ports StealthTest, ConfuseTest, ConfusewireTest, PitwireTest and
SaveDeltaTest moved below 32768.

Run the fuzzer long with `COOP_FUZZ_RUNS=3000` (see `docs/fuzz.md`); run the twins with `tools/mutants/run.sh`
(README there; group by `--suites` for speed). On the cloud machine use test offsets up to 15000.

Tests: full suite 3307 ok, 0 failed (offset 13000) on the merged tree; both builds pass, coretypes ok; every line
each PR added checked against the merged tree. Fuzzer: 3000+ seeds with 0 failures on each fix branch.

## 2026-12-01 (15:25–16:20) — test tooling from the coop-anything playbook review (stopped, handed over)

The owner had the playbook (cranebeaker/coop-anything, unchanged at 836ec31) reviewed for gaps and chose two to start:
a sync fuzzer and mutation twins. Both are test tooling only; no mod behaviour changed. Stopped early by the owner;
nothing below is merged yet, and nothing ran in the game.

- **Sync fuzzer, PR #347** (`tests/FuzzTest.cs`, `docs/fuzz.md`): seeded random 2–3 player sessions on the fake game
  over a lossy link, checked by oracles (converge, nothing twice, nothing stale, no echo, repairs settle, quiet,
  refusals answered), with shrinking and a replay line. 100 seeds in the suite (~9 s); 17,000 seeds run by hand.
  It found two real bugs: **#344** (an order reaching the host during its own loading screen is relayed but neither
  run nor refused) and **#345** (`LagTransport` lets a bulk message overtake an earlier priority message, which real
  transports cannot). Planted bugs were caught and shrunk to 1–4 steps.
- **Mutation-twin harness, PR #343** (`tools/mutants/`: `Mut.On`, `run.sh`, README): one deliberate break at a time,
  compiled only with `-d:COOP_MUT` (not in the shipped DLL), reporting caught / MISSED / broke-the-build.
- **Twins for the other game-free files, PR #346** (targets #343's branch): 59 twins in 29 files, all caught after
  three new test checks (SaveDelta, Spawnwatch, GearOwner).
- **Twins for Session.cs and src/Net, branch `wip/342-session-twins`** (no PR): 63 twins written; 9 confirmed
  caught, 5 likely MISSED, the rest not yet run. Steps are on #342 (label handover).
- Test-setup findings: a program on the cloud machine listens on 127.0.0.1:28471, so suite offsets 16500/17500 fail
  a join check; StealthTest and ConfuseTest still use ports above 32768.

Tests: none run for this entry (documentation only); each PR above lists the suite it ran (3276–3279 ok, 0 failed).

## 2026-12-01 (14:20–16:00) — round without game tests: safe fixes, scripts, guide, issue clean-up (0.8.6)

Nothing in this entry has run in the game; the owner asked for work that needs no test. Fake-game suite only.

**Merged** (PRs #334–#341): players' guide for 0.8.5 (`FIRST-SESSION.md`, `PLAYING.md`, #334); public-lobby
refusal remembered by Steam account, not name (#306, #335); the host refuses a level-up for a character the
sender does not control and tells player 2 when the host levels one of theirs (#309, #336); the host refuses
orders for a unit a running cutscene holds (#308, #338, host side only; the client-side hold is a comment on
#308); four checks that passed for the wrong reason fixed and two fake-game gaps closed (#337); a save counts as
sent even while Steam holds other traffic, and the state parser accepts `-Infinity` (#332, #333, #341);
spawn-onesided waits for one repair and says REPAIRED or EXCUSED, every scenario restores what it opens with
`always` lines and waits with `retry` after travel, checked by a new BotTest rule (#323, #339); eight small fixes
from the hand-over notes (#325, #340: refused item copy answered, camp/exit positions parsed safely, a table
trimmed, held-request names checked, episode count, refusal wording on a third copy, names scrubbed from the
bot's result files). Three dead duplicate message lines left by an earlier merge removed from `Session.cs`.

**Issues:** 13 old hand-over notes were checked item by item and closed; what was still open moved to #324
(untraced combat gaps), #326 (reviews nobody has done; #328 folded in), #327 (re-created lobby and non-friends),
#329 (bot follow-ups), #330 (player-2 feedback and Check before playing), #331 (game runs still owed). The
two-computer checklist #151 is rewritten for 0.8.5 (covers 0.8.6 too).

**Open for the owner:** #74 asks whether `tests/installer-test.sh` should join the test command in `AGENTS.md`.

Tests: full suite 3276 ok, 0 failed, 0 KNOWN (offset 13000). Both builds pass; coretypes ok; hook list
125/47/46 same. Every line each PR added was checked against the merged tree.

## 2026-11-30 (17:25–20:00) — fourth agent round, game-test pass on the test copies, wrap-up (0.8.5)

**Owner decisions recorded:** #49 public-lobby joiners need the host's approval (built, #278); #79 names and the
home path stripped from text logs (built, #277); #55/#251 player 2 pauses while the host is in a menu (built, #273).

**Seen in the game** (two test copies on one machine, bot; builds of 0.8.4, 9565cb8 and 3d70259):
- Passed every step: spawn-fight (with the #235 fix: a unit made for a paused joined copy enters at once),
  spawn-turns (33 steps; the #233 bot pacing fix), spawn-trade, abil (#219), menu-pause (30 steps, #251), weather
  (#213), item-use-answers (by-owner pick), spellcast, field-trap-hunt (96 steps: three trips with trap checks and
  the way home; the bot held its steps through host loading screens of up to 67 s, #252).
- Travel with the save from the loading screen and the client following: seen again on every trip.
- Names in the logs show as aliases (#79).
- spawn-onesided: the stale ready save could not repair a one-sided unit (#284); after #298 the host makes a fresh
  save and `spawn-show` works, but the scenario's second hide collides with the 600 s spacing (#323).
- Script problems found and fixed: trade window left open after spawn-dialog (#279, #304), party members picked by
  index (#245, #253, #305, #316), host loading too long for fixed waits (#252, #274).
- Skipped: spellcast-converted and spellcast-variant (the early save has no caster with a conversion or variant),
  copy-scroll, camp, world map, kingdom (need a later save or an outdoor camp spot; see HANDOFF.md).

**Merged** (batches 11–16, fake-game tests only unless listed above): lobby approval, log scrubbing, menu pause,
lobby refusal ends reconnect, ready save in a fight, short precheck lines (#261, #276, #281); bot fixes (#274, #280,
#282, #304, #316); world-map reveals and key (#283, #286), cached light notes (#290); save timing and shared log
markers (#288, #292); host re-creates a lost Steam lobby, players rejoin the right host (#293); snapshots held back on
a slow link and the Steam queue capped (#295); table trims (#296); onesided fresh save (#298); auto-pause fixes and
naming and Check before playing listing (#285, #291, #315); kingdom screens, view-only kingdom, kingdom options
(#289, #294, #302); opt-in host decisions for prone, stealth, confusion, pits and mirror images (#299, #301, #297,
#303, #319) and the confusion forced-order rule (#287); host damage numbers on player 2's copy (#317); save parts
measured per handoff (#318); confusion bot actions (#320); test-suite waits for messages in flight (#322).

**Merging:** keep-both merges again dropped lines silently (a `return false;` in a prefix, method endings, a doubled
hook-owner entry). Each batch was repaired by hand and checked line by line against its PR branches before pushing.

Tests: full suite 3217 ok, 0 failed. Both builds pass; coretypes ok; hook list all same (125/47/46).
Test copies: bot switched off; build 3d70259 installed. See `HANDOFF.md` for the next round.

## 2026-11-30 (14:30–16:50) — third solver round, more game runs, wrap-up (0.8.4)

**Seen in the game** (two test copies on one machine, bot; builds of main `e237e02` and `1296f22`):
- `spawn-trade` passed every step: a spawned merchant stayed on both copies (#179 fixed: it had been spawned while
  paused), same stock fingerprint on both before and after each deal, client buy, host buy, client sell, prices
  the same for 78 items.
- `spawn-dialog`: two conversations started by the host showed the same cue on both; the client's answer moved the
  host's conversation on; a conversation that opens a trade put both copies in the trade window. Three script steps
  failed (the chosen answer opens the trade), and the client still showed the conversation 3.5 s after the host
  ended it (the client waits 4 s on purpose; #235, PR #247 shortens it).
- `spawn-fight` (second run): the spawned enemy was "here" on the host and "waiting" on the client, so the client's
  attack found nothing (#235: a unit made on a copy that is paused right after does not enter until unpause).
- `spawn-turns`: turn-based fight started with the same initiative order on both; then every bot step took about
  four minutes (#233: the bot waited for a save the game refuses in a fight).
- `castcheck` 15 of 15 and `spellcast` 8 of 8 passed. `copy-scroll` skipped itself (no scroll that character can
  copy). `item-use-answers` failed two steps because party member 0 is the client's in this save (#245, script).
- `field-cave`: the host travelled into a fight; the save made in the loading screen was sent on arrival, the
  client loaded it, and both copies were in step with the fight running (#187 fixed by #202). The script's own
  steps failed because the host's loading took about 2.5 minutes with its window in the background.

**Merged since 0.8.3** (fake-game tests only unless listed above): batches 6 to 10, PRs #191–#193, #195, #197,
#200–#205, #207, #209, #222, #227, #230, #232, #234, #236–#243, #246–#250. In short: travel save from the loading
screen and follow (#187); spawn while paused (#179); bot loot accounting (#190); six performance items (quiet
rebuilds, quiet-frame allocations and others, #152–#157); spell preparation by player 2 in three steps (#15: sent
and compared, applied on the host, metamagic spells; the applying part `spellprepfix` is **opt-in** until a game
run); variant and spontaneous casts (#16 step 3); `castfix` (opt-in); weather from the host; ability damage and
drain from the host; death's door mark; game-over told at once; units only one copy has (`onesided`); world-map key
in the state check (`mapcheck`); camp answers and notices; world-map travel shown; camp ambush units; world-map
random encounter follow; item use, camp and object use held while the host saves; screen-line queue; bot step
pacing in a refused save, `retry` directive, units entering a paused joined copy (`enternow`), quicker close of a
host-ended conversation; the test suite removes its temp folders (#244: 26 GB had built up and filled the disk).

**Not merged, handed over** (wip branches with a hand-over comment on the issue): #228 lobby version refusal,
#229 castcheck `combat` placeholder, #226 Check before playing line lengths. Not started: #216 stealth, #217
auto-pause per copy, #218 confusion.

**New default-on switches that can load a save on a joined copy:** `onesided` (at most two saves a session) and
`mapcheck`. If the first real session shows false alarms, switch them off in the mod window.

Tests: full suite 2713 ok, 0 failed. Both builds pass; coretypes ok; hook list all same (108/47/46).
Test copies: left in the outdoor area of the `field-cave` run with a fight running; load a co-op save to go on.
See `HANDOFF.md` for the next round.

## 2026-11-30 (13:05–14:25) — research round, second solver round, bot content tools, more game runs (0.8.3)

**Seen in the game** (two test copies on one machine, bot):
- `spawn-fight` passed every step: an enemy spawned by the bot got the host's id on the client; the client's attack,
  the host's combat-log lines on the client (2 lines), the refusal for a dead target, body loot and rest; in step after.
- `spawn-vendor`: the spawned vendor was gone from the host's area seconds later while the client kept it (#179).
- `field-camp`: `goto-area` to the bandit camp and home again, both copies in step, `protect` buff on 3 of 3; a container
  looted there by the client and items identified the same on both. The camp's enemies and people are already dead
  in this save, so vendor, sell, dialog and fight parts skipped.
- `field-cave`: the host arrived next to hostile animals, could not save in combat, and the client stayed behind in
  the old area for the whole time (#187, a real gap for any travel that ends in a fight).
- `loot-chest`, `stash-put`, `lootwin` with `fill-container` on both copies: 81 steps passed; one counter showed a
  client take that found fewer items on the host than it took (#190).

**Merged** (fake-game tests only unless listed above): field trips, spawn, fill-container, tb-set and a turns scenario,
scenario `# needs:` headers (#140–#143, #54); item-use answers, gear line, crossed dialog clicks (#146–#148);
metamagic casts and scroll copy by the host (#163, #90); difficulty, other mods, other mods' patches, lobby version in
Check before playing (#150, #43, #44, #121); rescue save after a lost host (#24); game-state track in recordings
(#56); packet-level lag (#29); party memory per campaign, soak run line, refusal hold, ready save vs casting, held
orders across a reconnect (#158–#162).

**Research filed, not built:** performance (#152–#157), kingdom and items for the bot (#144, #145), world map and
checklist for the next two-computer session (#149, #151).

Tests: full suite 1976 ok, 0 failed. Both builds pass; coretypes ok; hook list all same (99/47/46).

## 2026-11-30 (10:30–13:15) — finding pass, solver round and the first game runs of 0.8.x (0.8.2)

**Seen in the game** (the owner's two test copies on one machine, bot runs, save without enemies, vendors or full chests):
- 0.8.0: game-build check at load (98 of 98 hooks, 47 rule hooks, 46 lookups); join, handoff, rejoin; session recording;
  toggles from the client reach the host; who-paused line; host "away" notice; feature switches; orders held and
  replayed during host saves. 151 steps passed, 13 failed (all from the save or the scripts, see #124), and a toggle
  "off" sent during a host save was lost in 3 of 4 rounds (#110).
- 0.8.1 (with this round's fixes): 134 passed, 0 failed, 24 skipped (no container, no vendor); the save-stress scenario
  passed all rounds (toggle off, pause and orders during saves).
- Two 12-minute soaks with lag changes and forced disconnects: no exceptions, no guard trips, drops recovered; state
  checks 0 of 132 and 1 of 135 differing. The first soak had no simulated lag until the first rejoin (fixed, seen fixed
  in the second). Under lag the host's recording file was pruned while in use (#125, fixed in 0.8.2, not yet seen).
- Not seen: anything needing enemies, vendors, containers, conversations, a second machine.

**Merged this round** (tested against the fake game; issues carry `needs-game-test` where a game run is needed):
orders across areas (#36); held orders keep their order (#104); requests other than orders held during saves, toggle
answers followed both ways (#106, #110); pause during a save (#109); reload loops (#105, #112); quick reconnect on
direct sessions (#107); joins use the ready save and the fallback save goes only to who needs it (#22, #37); party
memory per campaign (#21); loot.all parts (#34); sell table and worn items (#111); class-level game types boxed and
checked by the build (#93); recordings: no Steam id or address (#94), pruning (#125); mod version refused at join
unless allowed (#50); player guides (#108); bot and scenario fixes, skip instead of fail, save-stress scenario (#124);
spell format and report-only cast keys (#88, #89); host's combat log lines for the others (#91); own-copy refusals on
screen (#38); ready save spacing (#1); autonomy log sampling (#2).

Tests: full suite 1675 ok, 0 failed. Both builds pass; coretypes ok; hook list all same (98/47/46).

## 2026-11-30 (23:30–02:45) — overnight agent round: 103 GitHub issues and PRs, 31 PRs merged (0.8.0)

Run by a coordinator with researcher, issue-finder and solver agents working through GitHub issues and pull requests
(davidpryan/kingmaker-coop). Nothing of this round has run in the game; every fix below is tested against the fake game
only, and the issues that need a game run carry the label `needs-game-test`.

Fixed and merged (issue numbers):
- Player 2's play: own characters no longer lost for each host save (#42); orders and loot takes that arrive while the
  host saves are held and replayed (#23, switch `savehold`); toggles such as Power Attack or Rage reach the host (#14,
  switch `toggles`); vendor sell table items no longer come back (#39); mid-fight joiners get the host's initiative
  order (#40); a conversation ends when the host goes to the main menu (#45); who paused is shown (#35); the host's
  full-screen windows and Esc menu are shown to the others (#55, switch `hostwindows`, report only).
- Connections: one failing message no longer disconnects a player (#47); messages over 1 MB are refused at the sender
  (#67); a client that cannot store the host's save tells it and stops asking (#51); the client keeps trying to
  reconnect for 15 minutes and gives up on a host that stays at the main menu for 10 (#31, #71); the direct host caps
  players at 8 and closes connections that never say Hello (#48).
- Harmony 2 (shipped by UMM 0.33.3 behind the Harmony12 name) runs every prefix even when one blocks the call: patches
  that share a blocked method now ask whether it was blocked (#19, #33).
- Logs and recordings: Save my logs caps recordings at 20 MB (#3); player names are aliased in recordings (#4);
  reconnect attempts no longer delete the dropped session's recording (#64).
- Performance: story flags compared by an allocation-free signature instead of per-frame dictionaries (#20); a frame
  cost meter (#28, switch `framecost`).
- Load safety: feature-only game types moved out of GameBridge's class-level fields (#5).
- Installer and tools: the Mac installer recovers after a Steam update or Verify integrity (#9, with a shell test);
  bundle script, replay build and soak report fixes (#8, #10, #11); docs brought up to date (#12).
- Tests: wiring checks (#52), a lifecycle fake game with real save/load windows on an in-memory link (#46), weak checks
  fixed (#13), lag simulation keeps the goodbye (#65), opt-in switch blocking (#66), state hash shared objects (#7),
  RNG generator report (#6 step). `COOP_TEST_PORT_OFFSET` lets several suites run at once. Two timing checks made
  robust on a busy machine (leave reconnect race, lanes bound).

Open for the next session: #97 (orders crossing areas, #36) conflicts with the save holds and is left as a hand-over;
the spellcasting plan (#88–#91 are ready-to-start steps for #15–#18 and #41); #49 (public lobby on the join-code
option); #93, #94 (found in a review of tonight's merges); hand-over issues #57, #58, #68, #74, #79, #95.

Tests: full suite 1315 ok, 0 failed, 5 KNOWN (#36). Both builds pass. Hook list all same on 2.1.7b (98 hooks, 47 rule
hooks, 46 lookups).

## 2026-11-29 (22:00–23:25) — round 7: whole-state check, recorder, randomness map, game-build check, soak (0.7.0)

Five helpers, merged. Nothing of this round has run in the game yet.
- **statehash** (research and a report-only prototype; opt-in switch, off by default): the game's own serializer
  (`JsonSerializer.Create(DefaultJsonSettings.DefaultSettings)`) runs in memory on the Player, the party and each
  area's entity data. Both copies hash these item by item (4 ms a frame at most, one section a minute, only when
  nothing moves much) and log the differing JSON paths. Repair by partial load is not practical; differences point at
  new field repairs. Write-up: docs/research/statehash.md.
- **blackbox** (switch "Session recording", on): every message sent and received, local inputs, state summaries and
  checks recorded to logs/recordings/*.bbx (10 MB segments, 50 MB a recording, newest 5 kept), included in Save my
  logs. tools/replay: timeline, replay against the fake game, host/client compare. Cost measured in the tests:
  about 0.4 µs a small message, 3 µs a snapshot.
- **rng** (research; opt-in "RNG diagnostics", off): every rules die and most cosmetic effects draw from Unity's single
  shared stream, never seeded and not saved, so seeding the client from the host cannot work for combat, AI,
  movement or world-map travel. A keyed state swap could cover one-shot generators (spawned bodies' loot, kingdom
  day, camp encounter roll). Write-up: docs/research/rng.md.
- **hookcheck:** a list of every hooked method and looked-up member of 2.1.7b with a normalized IL hash is built into
  the dll. At load, a missing or changed member switches off only its feature for that run, with the reason in the
  window, the log and Check before playing (both players see the other's result). Every Install*Hooks group now runs
  through Safely(), and five startup reflection lookups are null-safe. Generated list: 91 hooks, 47 rule hooks,
  45 lookups, all same on 2.1.7b (run against the game assemblies here, not in the game).
- **soak:** a bot "soak" mode (random safe actions for N minutes, seeded, with lag changes and forced disconnects;
  only on a "Coop soak"/"Coop sync" save; stops cleanly on conversations, combat, guard trips) and
  tools/soak-report.py. How-to: docs/soak.md.

Fixes found while merging:
- **Stairs-following never ran:** `PartsTeleportPostfix` was in class Main, but Hook() looks patch methods up in
  Hooks, so only the empty prefix was installed. Moved into Hooks. Hook() now refuses a missing prefix or postfix
  instead of installing without it (a script check found no other case).
- **Phases "InStep -> Settling":** the settle time grows with the measured round trip, so a delay that rose after
  settling sent an in-step client back to Settling (the intermittent PHASES failure several helpers saw, also on
  78ceda5). Settling now ends once per arrival.
- One opt-in switch list for both diagnostics (they are outside "All on", off in safe mode).

Tests: 1028 checks; all suites passed (incl. HOOKCHECK, RNG, STATEHASH, BLACKBOX, SOAK); two earlier full runs of the
merge before the soak merge also passed (956 checks). Both builds pass.

## 2026-11-29 (20:00–20:45) — switches, guard, check before playing (0.6.3)

Owner reports the **Steam join code works** between two computers (seen by the owner).
Three helpers, merged:
- **switches:** 23 on/off switches in a "Features" section of the mod window, Safe mode and All on, saved in
  switches.txt, listed in reports and Save my logs. Seen in the game (two test copies): safe mode on both, a chest
  take and state checks in step with everything off, all on again, a single switch off and on — 29/29 steps.
- **guard:** counts automatic actions per minute per kind (and per unit/item/container); a kind far over its normal
  budget is paused (2 min, doubling), falls back to the old behaviour, turns the light yellow and is logged. Seen in
  the game: a forced trip, the yellow light naming it, the pause lifted on command.
- **precheck:** "Check before playing" (local before joining; both computers compared once joined: version and build
  fingerprint, hooks, Steam, DLC with reasons, language, turn-based and auto-end-turn settings, test bot and lag off,
  round trip and a timed test message both ways, phase, light, switched-off features, guard pauses). Seen in the
  game, with two fixes made after the first run: the build fingerprint now reads the mod folder's dll (UMM loads a
  renamed copy), and macOS volumes reporting 0 MB free are skipped (it said "0 MB free" on a Mac with 24 GB free).
  On one Mac the background copy answers slowly (low frame rate), so the check warned "slow connection"; the warning
  now says a game in the background also causes this.
FIRST-SESSION.md has a short "New in 0.6.x" section (check, light, switches, guard, logs).

Tests: 754 checks; all suites passed (incl. PRECHECK, SWITCHES, GUARD). Both builds pass.

## 2026-11-29 (19:05–19:40) — first in-game run of rounds 3–5 (two test copies, one Mac; 0.6.1, then 0.6.2)

Both copies: 88 of 88 hooks. Scenario runs with the new bot modes:
- **join-handoff-rejoin, no lag: 14/14.** Seen: join, handoff save sent and loaded, the host pausing while the client
  loads and unpausing ("Paused while Client bot is loading" / "is back; unpaused"), session phases logged
  (InStep → ReceivingSave → LoadingHostSave → Settling → InStep), the client's game clock eased 0.5 s back to the host's
  ("running it slower, never backwards"), sync light green, round trip measured, rejoin keeping este.
- **Main set, no lag: 98 passed, 50 failed.** The save (prologue, Oleg's Trading Post) has no trader, no one with a
  conversation, no enemies and no traps: vendor, vendor-price, dialog-check, fight and traps fail on that alone. The
  rest of the failures were one real bug: a host character walking to a chest stayed 5.4 m off on the client for
  minutes; the glide along the navmesh was blocked, "finished" without arriving and restarted endlessly (400 glides,
  0 teleports), and the catch-up could not fix it either. **Fixed (0.6.2):** after two glides that end still beyond the
  tolerance, the unit is moved directly (logged).
  Seen working in the same run: host's container contents sent before player 2's loot window opens; a loot bag made
  on the host, copied and removed on player 2's copy; a take from a stale slot refused, with the reason sent to player
  2; puts into the shared stash and a chest done by the host; catch-up asked and applied (and correctly reporting it did
  not help); difference reports written; the ready co-op save made (the host shows ~4 s "not in a game" while it saves).
- **With simulated lag (150 ms ± 50, 5% loss), 0.6.2: 85 passed, 1 failed** (join-handoff-rejoin, loot-chest, lootwin,
  stash-put, pause-load). The one failure: no chest with items left within 40 m (the bot had emptied them). Positions
  in step; the open loot window refreshed in place for the host's take.
- **Autonomy log (client):** on area load the client's own copy ran AreaDidLoadTrigger and DeactivateTrigger action
  lists (UnlockFlag, LockFlag, DetachBuff, StopCutscene, RunActionHolder, AddPremiumReward); flags are copied from the
  host afterwards.

Not seen yet (needs a later save or two computers): vendors, conversations, fights, traps, kingdom, turn-based,
portraits, stairs between floors, Steam join codes.

Tests: 644 checks; all suites passed. Both builds pass.

## 2026-11-29 (night) — known gaps closed in code (0.6.1)

Five helpers, merged:
- **vendorprice:** prices in Kingmaker depend only on item cost (with charges), the vendor's price component and two
  modifiers set by story actions; the host now works out player 2's deal itself, uses its own figure and tells
  player 2 when it differs (refuses if they can't pay it).
- **kingdom:** `story.kingdom` is corrected in place when only plain values differ (turn, build points, unrest,
  name, day, stats, trimmed finished events). Events, projects, buildings, regions, resources and advisors still
  load the host's save (their changes run actions or facts).
- **tbmore:** player 2's delay relayed to the host; surprise-round flags copied and round 0 followed; auto-end-turn
  setting compared at join; no AI planning on a turn player 2's copy holds for the host.
- **lootwin:** player 2's open loot window refreshed in place with the game's own RefreshAllSlots (closed with a
  message if that fails); takes from a stale slot refused cleanly; dropped-loot bags made on the host only and
  copied to player 2 under the host's id.
- **itemstate:** charges, identified and non-removable copied per item (inventory, worn, shared stash), new non-story
  state-check key `items.state`; player 2's own charge use held until the host's figure arrives.

Tests: 644 checks; ALL, P2P, BOT, LAG, LEAVE, PORTRAITS, RECOVER, FEEDBACK, LANES, TIME, PHASES and KINGDOM suites
passed. Both builds pass. Nothing from rounds 3–5 has run in the game yet.

## 2026-11-29 (late evening) — round 4 merged: bugs from the first session, structural changes 2, 1A, 5, 6

Seven helpers, merged into 0.6.0 (protocol 17):
- **parts:** stairs between floors are a same-area teleport (`Game.LoadArea` → `Game.Teleport` → `TeleportParty`,
  lights and audio matched to the camera's `LocalMapArea`). The host now announces it (`parts.enter`), player 2's copy
  runs the same teleport, the state check compares a new non-story key `areapart`, a failed follow asks for the save once.
- **loot:** chest contents are fixed per area visit (from loot tables), not rolled per copy — the earlier guess was
  wrong; bodies are rolled when spawned. Player 2's loot window now waits up to 1 s for the host's list and shows
  that; on arrival in an area player 2 matches all containers and bodies to the host's; the host's TakeLoot also
  searches inactive containers (other floors).
- **dlcsave:** the co-op save tidy never ran because `SaveRoutine` copies the SaveInfo before `PrepareSave` names its
  file; the mod now follows that copy (this also wakes up the recover part's ready save). DLC: read via Steam
  (owned and installed), reasons logged per DLC and exchanged; DLC items no longer turn into stand-ins and loop on a
  copy without the DLC; player 2 does not auto-load a save from a DLC campaign it doesn't own; missing blueprints are
  skipped with one line.
- **ids:** summons made for the host get the host's id (prefix on `SpawnEntityWithView`); map objects for interact
  orders, conversations and exits are found by id, position only as a logged fallback.
- **autonomy** (step A, logging only): what player 2's copy runs on its own — controllers per mode, scripted action
  types with their starter, rule types with the initiator — written to logs/autonomy-*.txt and Save my logs.
- **phases:** explicit session phases with logged transitions and consistency checks; fixes a second save request
  after the resync button and the bot stepping during loads the host did not cause.
- **scenarios:** tests/scenarios/*.txt, `include` and `scenarios:` run modes, end-of-run METRICS lines, and
  tools/compare-results.py.

Tests: 616 checks; ALL, P2P, BOT, LAG, LEAVE, PORTRAITS, RECOVER, FEEDBACK, LANES, TIME and PHASES suites passed. Both
builds pass. Nothing from rounds 3 and 4 has run in the game yet.

## 2026-11-29 (evening) — round 3 merged (0.6.0, protocol 17); first two-computer session; GameBridge split

**First real two-computer session (owner, two Macs, 0.5.0, Steam route).** It connected and played: joining,
handoff, orders both ways, area-part changes in Oleg's Trading Post, chests. Seen problems (host log
coop-20261129-165601-60082, uploaded by the owner):
- The second computer reports no DLC while the host has Endless, Tieflings, Varnhold (warning shown) — real or
  read too early, not known.
- Area-part changes (stairs between floors of Oleg's) ran on the host only ("UnitAreaTransition: run on host only");
  player 2's characters were carried by the corrections, but player 2's copy stayed on the old part: darkness.
- Player 1 opened a chest; the relayed order opened the loot window on player 2's copy too; it did not update when
  player 1 took everything, and player 2 could "collect all" again (the host found 0 of those items, so nothing was
  created on the host; player 2's extra items were removed by the next belongings sync).
- Player 2 looted chests their own character opened, and the host found 0 of most items ("found 0 in the host's
  loot"): chest contents are generated when first opened, separately on each copy.
- "the new co-op save is not on disk; no old co-op save removed" after a handoff save: keeping the newest N co-op
  saves did not run.

**Round 3 merged** (nine helpers): delay measurement and the host's clock on state messages, settling values left
out of the state check, the client's game clock following the host's (time); priority and bulk lanes, paced saves,
pause while someone loads (lanes); refusals shown to player 2 and smoothed movement (feedback); sync light,
catch-up before reload, difference reports, a save kept ready (recover); vendor stock from the host and checked
client deals (vendor); stash and container moves (stash); custom portraits by content (portraits); trap looks on
player 2's copy (traps); turn-based basics (turns). Plus fixes from the session: the loot window opens only for the
player whose character opened it; player 2's camera follows when their characters are carried far; the join
advice names macOS's Local Network setting for "No route to host".

**GameBridge split** into `src/Game/GameBridge.cs` (core) and one `GameBridge.<Part>.cs` per part (owner's OK;
AGENTS.md rule updated). No code change; both builds pass.

Tests: 525 checks; ALL, P2P, BOT, LAG, LEAVE, PORTRAITS, RECOVER, FEEDBACK, LANES and TIME suites passed, before and after the split. Nothing of round 3 has run in the game.

## 2026-11-28 (15:10) — one-click Mac installer for friends

`tools/mac-installer/` builds `KingmakerCoop-0.5.0-Mac.zip`: double-click `Install Kingmaker Co-op.command`. It finds
the Steam copy (Steam library folders, else asks), installs Unity Mod Manager 0.33.3 by its Doorstop method (no game
data file patched; loader inside `Kingmaker.app`; `Contents/MacOS/Kingmaker` renamed `Kingmaker-original` with a
small starter in its place), then the mod. `Uninstall Kingmaker Co-op.command` undoes it. The manager's files come
from its official download (MIT; Doorstop loader LGPL 2.1, licence texts included).

Checked: what the manager's own console installer writes for Doorstop was captured in a sandbox and matches what the
script installs byte for byte; install, reinstall and uninstall against a fake Steam folder leave it exactly as
before. **Seen on the owner's Mac (test copy, not the real install):** the owner double-clicked the installer; the
test copy, started afterwards, logged "[Manager] Injection successful", loaded Kingmaker Co-op 0.5.0 with 69 of 69
hooks, and hosted. The test copy now runs this way (its Assembly-method backup is in `_coop_tmp/assembly-method-backup`).
Not seen: a download with macOS's quarantine (the "Open Anyway" step), a start from Steam itself, Apple Silicon vs
Intel differences, the uninstaller on a Mac.

## 2026-11-28 (afternoon) — seven threads merged; joining by address made understandable; join codes

Seven helpers worked in parallel; their branches are merged (protocol 16, mod 0.5.0):
- **local**: a client no longer rolls locks, traps, perception, identification or the kingdom's day; the host rolls
  and sends map-object states (`local.objects`) and identified counts. Interact orders name the exact component.
- **confirm**: no early or repeated announcements (vendor deals after the deal, summons, rests, camp asks, item
  use), nothing waiting for a tick while paused (hostility, summons).
- **audit**: every state-check key checked against its correction; `info.` keys are report-only; party keys use
  blueprint names (not the localized name); damage instead of hit points; a buff-retry counter bug fixed.
- **repair**: story differences are first patched in place (flags, quests, a small clock difference, chapter); the
  save is loaded only if that fails twice or the key cannot be patched.
- **net**: simulated lag/loss transport and `autotest/lag.txt`; pause race and flag-order fixes; DLC/mod-version
  compare on join; refusal on a different game release; invariant number formats.
- **leave**: goodbye message (`Bye`), keep-alive, reconnect and Rejoin, characters returned on return, Save my logs,
  keep the newest N co-op saves in the real folder (only the mod's own, listed ones).
- **players**: client loads (F9) turned into a request; party screen relayed; dismiss/respec/mercenary/dropping
  blocked on clients; stealth and weapon sets relayed; client exits refused during a host conversation.
  `FIRST-SESSION.md` is the owner's checklist.

The owner's first two-computer test (direct join) failed: nothing reached the host (see NOTES). Changes for it: the
reason a join failed stays in the window with advice; "address:port" and pasted text are accepted; connecting gives
up after 12 s instead of hanging; the host's window shows its local addresses and counts connections that reached
it; incoming connections are logged. **Steam join codes**: the host's lobby shows a 7-letter code (K7Q-2M9X), the
joiner types it; optional "anyone with the code may join" (public lobby). The test bot skips run files older than
30 minutes.

**Seen in the game** (two copies on one Mac, runs 1128zb1, 1128zb2): 16/16 steps with simulated lag including an
area change; map-object states identical; a client's interaction relayed and its result copied; leave and rejoin
returned the character without a save. **Not seen:** Steam join codes (needs two Steam accounts), two computers,
everything else from the threads above that the runs did not touch.

Tests run: the AGENTS.md command, 274 checks: ALL, P2P, BOT, LAG and LEAVE suites passed. Both builds pass.

## 2026-11-28 (overnight, end) — world-map relay seen; what is left

- **World map, a client's click** (run 1128za5): the client's travel click was cancelled on its own copy and sent
  to the host ("the host leads travel"); the host answered (it refused: no road to Oleg's is open in this story
  state, the location had only been revealed by the bot). The client's clock and position did not move; in step.
  The travel itself is untested for lack of an open road.
- Not run in the game, for lack of material in this save: summons (no summoning spell ready), real camping (camp
  screen), kingdom screens (no kingdom yet), cutscenes, a regenerating enemy, wand charges.
- Never run: Steam lobby and invites, two computers, Mac with Windows. These need a second person.

## 2026-11-28 (overnight, late) — code review fixes; save writer; recoveries from game over

A helper reviewed tonight's merged code and found six defects; all six fixes are applied:
1. **The save-folder override left the save writer pointing at the usual folder** (`PrepareSave` builds a
   `ZipSaver` from the usual path before the mod changes `FolderName`). The writer is now rebuilt for the test
   folder. **Seen since:** a new co-op save (`Manual_14_Coop_sync_1.zks`) was written into the test folder.
   Before this fix, saves this copy made could have been written to the usual folder, and the writer clears a file
   of the same name there first. Two autosave-named files of tonight (`Auto_1.zks`) and co-op saves did reach the test
   folder, so the effect on the usual folder is not known; **the owner should check the real saves folder.**
2. A new conversation's start no longer drops the previous conversation's last answers on clients.
3. Conversation steps no longer play on after a client leaves the session; they are cleared on load.
4. A client that is still joining is no longer blocked from talking, answering, exits and potions.
5. "Dead for good" corrections are rate-limited like other kills (no log flood while paused).
6. Camping flags are reset when a session stops.

Also: the test bot's host reloads the newest co-op save when its own game is over (seen: recovered from a party
wipe by spiders in the Old Sycamore); bot actions `load-latest`, `kill-enemy <unit> hard` (for a kobold leader the game
kept standing); a client's potion use in a fight is refused by the host's game, as the game itself refuses it.

Tests run: 136 session checks + P2P + bot checks, all passing. Built against the real libraries.

## 2026-11-28 (overnight, later) — soak run; client game-over; drafts from four helpers merged

**Soak in a real fight** (Old Sycamore, kobolds; 14 rounds of orders, unpauses and state checks; run 1128zl):
79 passed, 8 failed. What failed, and what was done:
- **A client's own game declared game over.** Its party was briefly all down between corrections and the game's
  `GameOverController` ended its game; the host played on. On the game-over screen the client also could not be
  revived (`Resurrect` threw). Now: clients skip `GameOverController.Tick` (the host decides); a revival that throws
  falls back to setting the life state directly; a client found on the game-over screen asks for the host's save as
  "stuck", and the host then sends its newest existing save even in a fight. **Seen:** the stuck client asked,
  received the newest save 12 s later during the fight, loaded it and was back in normal play.
- **Party buff counts differed** (client one more each): AI-only buffs (not copied, by design) were counted in the
  state check. They are left out of the count now. One buff difference on Tartuccio remained; not explained yet.

**Merged from helpers (all built against the real libraries and type-checked; none seen in the game yet):**
- World map: a client's travel, enter, encounter, teleport and claim clicks go to the host as requests; the host
  makes the same call. Kingdom actions are host-only on clients; the host's kingdom changes make the next state
  check urgent; new key `story.kingdom` (a fingerprint of turn, build points, unrest, events, advisors, regions).
- Hostility by relation: snapshots carry each unit's attack-factions set when it matters; clients match it.
- Summons: clients no longer spawn their own summons; the host tells them what it summoned and they spawn the same.
- Bot action `regen [name]` to find regenerating units and where they appear.
- Consumables: a used item's identity travels with the order (`SpellbookGuid` = `item:<guid>:<slot>`); a client's
  use from the inventory is sent to the host; spent charges no longer flicker back.
- Camping is host-only: a client's camp click is sent to the host; the end of a camp sends a save.
- Cutscenes: the host reports starts and ends; a client logs any it does not play (no correction made yet).
Protocol version 15. Hooks: 53 of 53 installed in the game.

Tests run: 136 session checks + P2P + bot checks, all passing.

## 2026-11-28 — README and PLAYING.md brought up to date; tests for the bot's roles and newer runs, game messages

Documents only, plus tests; nothing here touches the game or ran in it.
- `README.md`: status, feature list, a new "Seen in the game, and not yet" part and "What it still does not do"
  rewritten from the 2026-11-28 entries below. The bot action list now matches `GameBridge.BotAction` and
  `TestBot`, grouped host only / client only / either, one line each. The claim that Windows and macOS players can
  play together is now marked as not tried.
- `PLAYING.md`: conversations with their story outcomes, a client's exit click and own level-ups going to the
  host, joining during a fight, world-map saves; untested: Steam invites, two computers, Mac with Windows.
- `src/TestBot.cs` (testability only): an optional `copyId` constructor argument, so two bots in one process
  count as two copies of the game. Default 0 = the process id, as before; `Main.cs` is unchanged.
- New checks in `tests/BotTest.cs` (the bot hosts on port 7777, as before): the copy named in `host.txt` hosts
  although the other copy polls first, and again on the next run after both left the session (fails, as checked,
  when the head start in `LookForRun` is removed); a newer id in `run.txt` ends a run that is still going ("stopped
  early") and the newer run then finishes with the same host.
- New checks in `tests/LoopbackTest.cs` (port 47853): with two clients, a game message from the host reaches both,
  one from a client reaches the host only; a state check that arrives while the client is in a conversation
  (`StoryBusy`) is held and judged afterwards, naming the difference (the earlier checks only counted saves).
- `NOTES.md` not changed.

Tests run (ports moved to 479xx in an uncommitted copy, nothing else on 7777): 107 session checks + 13 P2P + 14 bot
checks, all passing (`mcs -langversion:6`, Mono). The stand-in type-check (`-d:COOP_STUBS`, with `Main.cs`) compiles.
Not built against the real libraries; not run in the game.

## 2026-11-28 (overnight, continued) — a real story conversation, flags, joining mid-fight, experience

Seen in the game (runs 1128zd to 1128zj, build kc43 to kc45):
- **The camp's own parley (`B1_AkirosAndKressle_Dialog`)** started by walking up to Kressle; 13 answers were
  mirrored cue for cue on both copies. Its outcome ran on both: `KressleFate=2` was set by each copy's own run of the
  conversation, and Kressle, Akiros and the bandits left the camp on both.
- **Fault found and fixed: a conversation announced before it began.** `StartDialog` only schedules; the host told
  the others three times, and once for a conversation that never began (another was running), which left the
  client waiting 25 s and then out of step. The host now announces from `StartScheduledDialogImmediately`, once, and
  a client that is told of a new conversation closes the old one at once.
- **A conversation that starts a fight.** `GoblinOpener`, started with the camp's vendor as speaker (bot-staged),
  made him an enemy on both copies through its own `SwitchToEnemy` action; both copies fought him; in step.
- **Story flags copied live.** A flag set on the host only (`set-flag`) showed on the client within 4 s, twice.
- **Joining during a fight.** The client went back to the main menu (`to-menu`) and rejoined while the host was in
  combat; the host could not save, sent the newest existing save after 10 s; the client loaded it and was in step.
- **Fault found and fixed: experience overshoot.** Clients topped up experience with `GainPartyExperience`, which
  the game scales by the experience-rate setting (client 2477 against host 2288). Experience is now written
  directly, the same amount for each party member, up or down. After a +2712 change the copies matched exactly,
  and after a host kill in a fight the client gave no experience of its own (in step).

Noticed, not fixed: after rejoining mid-fight, the client's copy of the vendor was fighting but not counted as an
enemy by `IsEnemy` (the host's `SwitchToEnemy` is a relation, not a faction change, and only factions are copied).

Tests run: 124 session checks + P2P + bot checks, all passing. Built against the real libraries.

## 2026-11-28 (overnight) — death on clients, a client's exit click, a client's level-up, world-map saves

Seen in the game (runs 1128s to 1128za, two copies, Thorn River Camp, build kc34 to kc41):
- **Dead for good.** A party member killed outright on the host was killed for good on the client
  ("Killed Tartuccio to match the host (dead there for good, alive here)"); revived on the host, revived on the
  client. In step after each.
- **Fault found and fixed: revival loop while paused.** A fight pauses the game when it starts; the game settles
  life states only on ticks that do not run while paused, so a revival on the client never took and was retried on
  every correction (258 times in one run). Now a revival sets the life state at once, and kills and revivals are
  limited to one per unit every five seconds. Rerun afterwards: two revivals, no loop.
- **Fault found and fixed: experience given twice.** The client gained experience for kills the host had made
  (2054 against 2036): the host's damage killed the unit on the client's next tick and the game paid out again.
  Clients no longer give experience for units killed by the host's corrections (`GiveExperienceOnDeath = false`).
  Not yet rerun in a fight.
- **A client's level-up through Commit()** (the window's confirm path) went to the host as a plan of 9 choices,
  1194 bytes; the host applied it ("applied") and the state check was in step with no save.
- **A client's click on an area exit** was sent to the host, which led the party there. The host's game showed
  the "trophies left" window (loot still in the area); the client was told so. After the host chose Leave (bot
  action `leave-zone`), the party went to the world map; the host saved there and the client loaded it; in step.
- **Fault found and fixed: no saves on the world map.** The mod only saved in normal play; the world map is now
  allowed while the party stands still. And a refused save logged a line every frame (1 MB of log); it now logs once.
- **AI-only buffs** (`ImpatienceTickingBuff`, `ImpatienceBuff`, `TargetedImpatienceBuff`, `TargetedPatienceBuff`,
  found by their components at start-up) are no longer copied.
- The bot keeps the same copy as host from run to run (a swap had undone the host's travel).

Built, not yet seen: a regenerating enemy killed on the host (none in reach); conversations matched to a speaker in
the area; the bot's `to-menu`.

The level-up relay, speaker search, main-menu action and AI-buff list came from three helpers working in parallel
(their notes: `local/research/`); the gold-flicker fix and PLAYING.md from a fourth, in its own copy, merged here.

Tests run: 124 session checks + P2P + bot checks, all passing. Built against the real libraries. Protocol 13.

## 2026-11-28 — gold flicker after a client's vendor deal; tests for recent session code; PLAYING.md

**Gold flicker (cause found against the fake game; not run in the game).** After a client's deal, the client's next
belongings tick still had the host's inventory from before the host made the same deal. `ApplyInventory` always
fills a shortfall, so after a purchase the client's gold went back up to the old figure (and a sold item came back);
when the host's new figure arrived, the gold grace from `NoteLocalTrade` kept that surplus for its four seconds.
That is the `gold: host=597 here=622` seen four seconds after the Jhod purchase. Fix in `Session.cs`:
`NoteLocalTrade` now starts a hold (`TradeHoldSeconds`, 10 s): while it lasts the client applies the host's
inventory with its own gold and its own counts of the traded items, and the hold ends as soon as the host's figures
equal the client's; after 10 s without that (a deal the host did not make) the host's figures are taken.

New checks in `tests/LoopbackTest.cs` (ports 47951-47952):
- a client's game message sent before its welcome is dropped, one sent after it arrives (fails if the `_welcomed`
  guard in `SendGame` is removed);
- after a client's deal its gold and traded items do not flicker back (failed before the fix: early and later);
- items from a local deal are not reported to the host as loot;
- a deal the host does not make is undone after the time limit (failed before the fix).

`PLAYING.md`: a short guide for the players. Note that the "What it still does not do" list in `README.md` is out of
date (it still says conversations and vendors are host-only).

Tests run: 123 session checks + P2P + bot checks, all passing (`mcs -langversion:6`, Mono). Not built against the
real libraries and not run in the game.

## 2026-11-28 — skill checks in conversations and vendor deals seen in the game, in later areas

The bot moved the test copy out of the prologue with `goto-area` (Oleg's Trading Post, then Thorn River Camp). The
host's travel sent a save each time and the client was in step after loading it. The story state is still the
prologue's, so Oleg's is empty of people; Thorn River Camp has the bandits, Akiros, Kressle and a vendor (Jhod).
To find material, the bot searches the game's conversations for ones the game would start now that reach a skill
check, a vendor or a fight (`find-dialog`), starts one on the host (`start-dialog <name> [speaker]`) and steers
answers toward the target (`answer seek check|trade|fight`).

Seen in the game (runs 1128k to 1128q):
- **Skill checks inside a conversation.** `OTP_Traps` (Perception) and `OTP_Tar` (Lore: Nature): the host rolled,
  logged "telling the others", and the client logged "taking the host's result"; both copies were at the same
  next cue. Counters on the two sides: 1 sent, 1 forced, each time.
- **Seven story conversations mirrored cue for cue** (`OTP_Traps`, `OTP_Tar`, `Bokken_dialogue`,
  `OlegDialog_OTPnormal`, `PilgrimTOE_Dialog`, `TotemPrisoners`, `Dialogue_Akiros`), each ending on both copies,
  with the state check in step afterwards and no save asked for. One answer in `OTP_Tar` put both copies through
  a loading screen at the same time; they came back in step.
- **Vendor deals.** With the real vendor (Jhod Kavken) the client bought a scroll for 25 gold; the host took the
  same item from its own copy of his stock; in step. With a party member given goods on both copies (`stock`),
  client buy, client sell and host buy all ended in step. One state check four seconds after the Jhod purchase
  showed the client's gold back at the old figure before it settled: a flicker to look at.

Not shown:
- **A conversation that starts a fight.** `TotemPrisoners` and `Dialogue_Akiros` were steered toward their fight
  action and ended on both copies without a fight on either (no enemies at Oleg's; at the camp the branch the bot
  took did not start one). So there is still no run in which a conversation turns into combat.
- **A vendor window opened by a conversation.** `Bokken_dialogue`, `OlegDialog_OTPnormal` and `PilgrimTOE_Dialog`
  were steered to their trade answer; nobody was trading afterwards on either copy, because the vendor those
  conversations belong to is not in the area. The deals above were started by the bot, not by a conversation.

Bot fixes on the way: a queued newer run now replaces a stale one; a failing host action is recorded instead of
ending the run.

Tests run: 119 session checks + P2P + bot checks, all passing. Built against the real libraries.

## 2026-11-28 — rest, level-up and kills run in the game; the test copy's save folder finally holds

Runs p and 1128a (two copies, prologue), from the result files and logs:
- **Rest:** `H rest` healed the party on the host (damage 11 to 0) and the client logged "Rest copied from host";
  in step afterwards.
- **Level-up:** Linzi and Tartuccio were levelled 1 to 2 on the host without the window. The client's level sum
  differed, it asked for the host's save once, loaded it, and was in step. (In run p that load failed because of
  the save-folder fault below; in 1128a it passed.)
- **Kill:** an enemy force-killed on the host was dead on the client at the next check.
- **Down / revive:** outside combat the game stands an unconscious member up at once, so `revive` found nothing
  to do. Not tested in a fight.
- **Travel:** the prologue's only exit cannot be walked to (`travel` reported it). Untested.
- 1128a: 10 of 10. Hooks: 12 of 12.

**Save folder, what it took.** The game sets the save path in three places: `SaveManager.UpdateSaveListAsync`
resets `m_SavePath` to the usual folder at every list refresh, `UpdateSaveListTask` reads it, and `PrepareSave`
gives each new save its place from the usual folder directly. All three are hooked now. Wrong turns on the way,
each of which wrote to or deleted from the real saves folder: setting the field once (lost at the next refresh);
reapplying it every second with a forced list refresh, which blocks the main thread (one copy froze on a loading
screen and had to be restarted by the owner); a hook on `get_SavePath` and a write to the read-only
`SaveFolderName`, neither of which moved new saves. While the folder was not holding, about nine saves named
"Coop sync" were written to the real folder and five more of this mod's saves were removed from it by the
tidy-up. The tidy-up now never runs unless a save folder override is set, and only inside that folder. The real
folder may still hold a few "Coop sync" saves from tonight; they can be deleted by hand.

Tests run: 119 session checks + P2P + bot checks, all passing. Built against the real libraries.

Not done from the owner's list: vendors and a skill-check conversation in the game (no vendor or check in the
prologue save); travel; a client's exit click; final death in the corrections; client level-ups; down/revive in a fight.

## 2026-11-28 — rest copied to clients; bot actions for rest, travel, death and level-up; save folder by hook

Three look-ups of the game's code were done in parallel (rest, travel, level-up and death); their notes are in
`local/research/` (not committed). From them:
- **Rest.** `RestController.ApplyRest(UnitDescriptor)` is hooked: after the host's game rests a character, each
  client applies the same rest (spell slots, ability uses, fatigue: things the host's corrections do not carry).
  Bot action `rest [hours]` uses the game's scripted rest, `RestController.StartScripted(true)`.
- **Travel.** Bot actions `where`, `goto-area <enter point>`, `travel <unit> [now]` (the nearest exit, the way a
  click does it). A client's click on an exit is still not relayed; the look-up says it is feasible, identified by
  the exit's `MapObject.UniqueId`. The world map should stay host-driven.
- **Death and level-up.** Bot actions `kill-enemy`, `down <unit> [dead|final]`, `revive`, `level-up <unit>`.
  Read from the game's code, not tried: the way a client's unit is killed to match the host (damage past its
  hit points) cannot kill a regenerating unit and does not make a party member finally dead; and a client who
  levels up their own character would be overwritten by the host's save. Neither is changed yet.
- **Save folder.** The every-second reapply from the last entry was wrong: it logged each second and one copy
  then stayed on a loading screen (cause not proven). Replaced by a hook on `SaveManager.SavePath`, so every save
  manager the game makes answers with the test folder. Hooks: 10 of 10 installed in the running game.
The stand-in type-check now runs with `-d:COOP_STUBS`, which leaves out the bot actions that use parts of the game
the stand-ins do not model; the real build compiles them. The build needs `Newtonsoft.Json.dll` from the game
(a parameter type of the windowless level-up call).

Tests run: 119 session checks + P2P + bot checks, all passing. Built against the real libraries.
**None of this entry's actions has run in the game yet**, except that the 10 hooks install.

Next: run them; then relay a client's exit click, final death in the corrections, and client level-ups.

## 2026-11-27 — conversations run on every copy; vendor deals; own save folder; more bot actions

**Conversations (seen in the game, run k: 22 of 22).** The host announces the dialogue it starts and each answer;
every client starts the same dialogue and picks the same answers, so the conversation's effects happen on each
copy. A client's click on an answer goes to the host as a request and comes back to everyone. In the run both copies
showed `Dialogue_Kesten_Dialog` at the same cue after each of four answers (two asked for by the client, two chosen
by the host), the end was mirrored, and the state check afterwards was in step with no save sent.
Hooks: 8 of 8 installed in the real game (`DialogController.StartDialog`, `SelectAnswer`, `StopDialog`,
`RuleSkillCheck.OnTrigger`, `VendorLogic.Deal`, plus the earlier three).
Not seen in the game: a skill check inside a conversation (the host's result is forced on clients through
`RuleSkillCheck.EnsureSuccess`), a conversation with a map object, one that starts a fight or opens a vendor, and
walking up to someone as a client (the order is relayed and ran, but the only character with a conversation in the
test save is out of reach, so the bot started that conversation directly on the host).

**Vendors (built, not run: there is no vendor in the test save).** When a client closes a deal it tells the host what
was bought, sold and for how much; the host does the same with its copy of the vendor's stock.

**Saves.** `Mods/KingmakerCoop/savefolder.txt` names a folder for this copy's saves; the test copy now has one.
Fault found in the first version: the game makes a new save manager when it loads a save, which pointed at the usual
folder again, so one later save went to the real folder; the mod now reapplies the folder every second (build after
run l; not yet rerun). Old "Coop sync" saves are removed after each new one, keeping one. **In run l that removal
ran against the list from the real folder and deleted nine "Coop sync" saves there** (this mod's own, from today;
no other save is ever matched). It is now limited to the folder in use.

**Other.** Steam status is written to the log; both copies signed in after `steam_appid.txt` was added. A character
talking to someone is relayed like other orders. New bot actions: `talk <unit> [now]`, `answer <n>`, `dialog-state`,
`end-dialog`, `cast <unit>`, `hurt <unit> <n>`, and `rejoin <seconds>` for the client.
Runs: g 20/22 and h 22/24 (the failures were answers with no conversation open), k 22/22, and l, a 142-line soak
of moves, pauses, a handoff and a rejoin: 103/103. Client abilities, host-side damage and leaving-and-rejoining all
ended in step. Protocol version 12.

Tests run: 119 session checks + P2P + bot checks, all passing. Built against the real libraries.

Next: bot actions for rest, travel, level-up and death (API being looked up); a save with a vendor and a skill check.

## 2026-11-27 — a whole fight through both copies; story flags copied live; newcomers during a fight

Run e (cold start, previous build) stalled: the newest co-op save had been taken seconds before a fight, the host
loaded into combat, the game refuses to save in combat, and the second copy sat at the menu with nothing in the log.
Run f (this commit's build, reloaded into the running copies): **24 passed, 0 failed, played inside that fight.**
From the logs: the copy already in the area joined without a save; enemy and companion orders ran on the host and
were replayed on the client; attacks of opportunity were relayed; damage results were left to the host and hit
points corrected; four bodies and a container were looted by the client; one state check mid-fight differed
(experience 110 against 101, dead 4 against 3) and the next, a second later, was in step.

New in this commit, **not yet seen in the game**:
- Story flags are copied from the host as they change (`MsgType.Flags`), and a flag only the client has is cleared.
  No flag changed during run f, so this did not run. It is meant to stop a full load over one flag (run c).
- A newcomer at the menu while the host cannot save gets the newest existing save after ten seconds, once; if the
  story has moved on since that save, the state check asks for a fresh one when saving is possible again.
  In run f the menu copy happened to host, so this did not run either.
- The host now logs when a save is due but the game refuses it.
Protocol version 11.

Tests run: 115 session checks + P2P + bot checks, all passing. Built against the real libraries.

Not checked: whether the copies signed in to Steam after `steam_appid.txt` was added (the mod does not write its
Steam status to the log yet).

Next: write Steam status to the log; a run where a flag changes; a run where the in-fight copy hosts.

## 2026-11-27 — the "closed unexpectedly" reports were older copies failing on quit

The two test copies from run d never closed: their logs continue and the owner confirms the windows are open.
The system crash reports (copied to `local/crash/`) are for two other process ids, both stamped 22:48:51, and a
third from 21:49. All three have the same stack: the application terminating (`NSApplication ... shouldTerminate`)
into a Metal assertion while a render context is released. No mod or Mono frame on the faulting thread. So: copies
of the game that were being quit failed in the game's own shutdown, and macOS reported it. Why two reports carry
a time when no copy was being closed is not known. The entry below called this an open fault of run d; it is not.

## 2026-11-27 — test bot runs in the game (four runs); both copies then closed unexpectedly

Two copies on one Mac, prologue, driven by the test bot. Results are in each run's `autotest/result-<id>.txt`.

- Run a (build fe365a0): the bot loaded the newest co-op save from the main menu, hosted, the other copy joined and
  loaded; 6 steps passed, then the owner returned both copies to the menu. Not a fault of the mod.
- Run b: stalled after the client's pause. **Fault found:** the mod's timers ran on game time, which stands still
  while paused, so corrections, state checks and the bot all stopped during a pause. Fixed (real time, in `Main`).
- Run c: 19 passed, 5 failed. Both copies reloaded the new DLL by themselves. Pause/unpause, unequip/re-equip by the
  client, body and chest looting by the client, and the save handoff all ended in step. Faults: the bot gave
  steps while the client was on a loading screen (4 failures); after the client opened a container its story flags
  differed from the host's (19 against 18), it asked for a save and loaded it; it asked twice for the one save.
- Run d (this commit's build): **24 passed, 0 failed**, including an attack ordered by the client. Joining while
  already in the host's area sent no save and both were in step at once. The flag difference did not recur (the
  container had been opened before), so its cause is still unknown; flags are now logged by name when they change.
  Sides and combat state were copied to the client in this run ("put into combat to match the host"), but that
  happened around a save load, so it is seen running, not yet seen fixing a fight.

**Open fault:** seconds after run d ended, the owner reports both copies closed unexpectedly. Neither mod log shows
an error; both end with the run summary at 22:49:39. Cause unknown; the system crash report and Unity's
`Player.log` are outside the folders this workspace can read.

Changed in this commit: real-time timers; one save request at a time from a client; the bot waits while a save is
being made, sent or loaded, and stops if the host leaves the game for a minute; a joiner already in the host's
area gets a state check and no save; silent-peer limit on Steam connections raised from 120 s to 300 s (a
150 s loading screen was seen); story flags and interaction targets logged by name. Protocol version 10.

Tests run: 110 session checks + P2P + bot checks, all passing. Built against the real libraries.

Next: read the crash report; repeat run d to see whether the closing repeats; find the flag a container sets.

## 2026-11-27 — second run results; story sync on request with loop guards; test bot

Second instrumented run (build cb3f5b1, two copies on one Mac), from the logs and the owner's report:
- The mod manager's Reload button reloads this mod in a running game.
- The second player looted a body: the host found the same items in its own copy of the loot and handed them over
  ("found 2 in the host's loot").
- Copying sides and combat state was in that build but no fight was run with it; still unverified.

Changed since, **none of it run in the game**:
- **Story sync on request instead of pushed saves.** The state check now carries a story fingerprint (chapter, game
  hours, party levels, party, roster, quests, unlocked flags). After a conversation, cutscene, rest, level-up or
  party change the host sends a check at once and no save. A client asks for a save only if its story fingerprint
  differs. Travel to another area and joining still send a save.
- **Guards against a loading loop** (the owner's concern): a client does not ask within 12 s of arriving; the host
  answers at most one request per client until that client reports it has arrived, and not more often than every
  20 s; after 3 loads in a row that did not bring the story into step the client stops asking and says so.
- **Test bot** (`src/TestBot.cs`, off unless `autotest/enable.txt` exists; see README). Reloads the mod when the DLL
  changes; on a new `autotest/run.txt` one copy hosts (loading the newest co-op save from the main menu), the other
  joins, and a script of orders, pauses, equipment changes, looting, an attack and a save handoff is played, each
  followed by a state comparison. `tests/BotTest.cs` runs the bot against two fake games.
- Protocol version 9 (`Bot`, `Ready`, urgent state check).

Tests run: 106 checks + P2P + bot, all passing (command in `AGENTS.md`, which now includes the bot files).
Rebuilt against the real libraries, zero errors.

Not solved: a conversation still cannot be followed without a load on the other side; that needs dialogue
mirroring, which is planned and not built.

Next: start two copies once; read `autotest/result-<id>.txt` and both logs; fix what the bot finds.

## 2026-11-27 — first instrumented two-copy run: what the logs show

Two copies on one Mac, prologue (area `JamandisMansion`), game 2.1.7b. In this run the host did everything; the second
player was not given a character, so client-to-host looting and equipment are **still untested**.

Seen working, from both logs:
- Join; automatic save on join (written in about 2 s, 607 KB); the client loaded it in about 18 s; state check "in step".
- Host looted a body: `UnitLootUnit` relayed and replayed; client inventory brought into line two seconds later.
- Host changed equipment and dropped two items: client unequipped and equipped to match, removed the dropped items;
  state check back in step within about 12 s.
- Non-party orders: run and sent on the host, cancelled on the client, replayed there.
- Experience and a looted ring copied to the client. Party change and level-up on the host led to an automatic save,
  which the client received and loaded.
- No exceptions in either log.

Faults found:
1. **The client was never in combat** (`units.inCombat: host=4 here=0` for the whole fight; about 90 position
   corrections in five seconds; only one damage result skipped). The fight was started by a conversation that ran
   only on the host, so on the client nobody had turned hostile. Fix: the host's corrections now carry each unit's
   side and whether it is in combat, and the client copies both (`SwitchFactions`, `JoinCombat`, `LeaveCombat`).
2. **Story changes reached the client late or by luck.** New triggers for an automatic save: a conversation or
   cutscene ending, and the party changing. (The game refuses saves in combat, so a fight that starts straight out of
   a conversation is still covered only by fix 1 until it ends.)
3. Each automatic save made a new save file (`Manual_6_Coop_sync_2`, `Manual_7_...`). The previous one made in the
   same session is now deleted through the game's own `DeleteSave` once the next is written.
4. The game version showed as UNKNOWN (Unity's own string). Now read from `Kingmaker.GameVersion.GetVersion()`.

Noted, not changed: buffs named `...Patience...`/`...Impatience...` on Linzi were copied and removed repeatedly.
They look like short-lived AI timers; harmless so far, but noisy.

Tests run: 92 checks, all passing. Rebuilt against the real libraries, zero errors. The fixes have not run in the game.

Next: reload the mod in both copies, give the second player a character, and repeat: loot, equipment change and a
fight **as the second player**.

## 2026-11-27 — diagnostics added so each two-copy run tells more

The owner asked for fewer test runs. Added, before the next one:
- **Per-copy log** (`Mods/KingmakerCoop/logs/coop-<time>-<process>.log`), started with game, mod, manager and OS versions.
- **Every party order** logged with its verdict: run and sent, cancelled (and why), from another player, could not be
  rebuilt (and why). Non-party orders are counted, and each new type and verdict is logged the first time it is seen.
- **Five-second summary line**: non-party orders run and cancelled, orders from others run and failed, damage/heal
  results left to the host, and the host's corrections applied (moved, hit points, killed, revived, buffs, summons paired).
- **State check**: every five seconds the host sends a summary of its state (area, pause, gold, experience, inventory
  fingerprint, unit counts, hit points in combat, and each party member's hit points, level, buff count and equipment by
  name). Each client compares it with its own and logs the differences, once per change. This is the first automatic
  measure of whether the two games are in step, including in combat.
- Inventory, gold, experience and equipment changes made to match the host are each logged; so are loot requests and
  what the host found.
- Full stack traces for failures. Area and menu transitions. Save handoff steps with sizes.
- **"Mark this moment in the log"** button, so the tester can say "after marker 3 I looted the chest".
- **Reload without restarting**: the mod supports Unity Mod Manager's Reload button (it leaves the session and removes
  its hooks first), so a new build can be tried without closing either copy.

Tests run: 90 checks, all passing. Rebuilt against the real libraries, zero errors. None of the above has run in the game.

## 2026-11-27 — orders, ownership and pause sync confirmed in the game; loot and equipment not

Owner's report from two copies on one Mac:
- **Seen working:** a client's character moving on the host; the host's character moving on the client; a player
  being unable to order a character they do not own; shared pause.
- Combat sync: not judged.
- **Not working:** a client looting; a client's equipment change reaching the host.

Listing every order type in the real game code (18 of them) showed why looting failed and found more gaps:
- Looting a body is its own order (`UnitLootUnit`), which the mod did not know, so it was cancelled for clients.
- Chest and door orders were described by `cmd.Target.Point`; they now use the object's own position
  (`UnitInteractWithObject.Interaction`), which does not depend on the order having a target.
- Also unknown until now, and cancelled for clients: switching weapon set (`UnitSwitchHandEquipmentSet`, a likely
  part of the equipment report) and toggling abilities (`UnitActivateAbility`). All three are now relayed.
- Attacks of opportunity, fleeing, self-harm and "do nothing" are forced by the rules, not ordered by a player.
  They were being cancelled on every machine for characters owned by a client. They are now the host's decision for
  every unit and replayed on clients; a client cannot send them.
- Unsynced host actions (talking, area exits, camping) are no longer held up on the host by characters others own.
- Loot found by the host is now moved with the game's own `Transfer`, keeping the real item.

Why equipment changes did not arrive is **not known**. To find out, each running copy now writes its own log
(`Mods/KingmakerCoop/logs/coop-<time>-<process>.log`) with lines for joins, party, inventory, loot requests and
their results, and equipment sent, received and applied. Before this, two copies on one machine overwrote each other
in the manager's single log.

Tests run: 87 checks, all passing. Rebuilt against the real libraries, zero errors. None of this has run in the game.

Next: repeat loot (a body and a chest) and an equipment change with two copies, then read both logs.

## 2026-11-27 — second two-copy test: the joiner loads the host's save; a character was handed over

With the fixes below in place (owner's report, two copies on one Mac over 127.0.0.1):
- The second copy, at the main menu, received the host's save and **loaded into the game**.
- The host handed a party member to the second player through the mod window.
- The manager's log shows no error lines from the mod (the two copies share one log file, so only one side is visible).

Not yet reported either way: whether orders, pause, combat results, loot or equipment actually stay in step.

Next: the checklist in the owner's hands - move each side's character and watch the other screen, try to move a
character you do not own, pause, fight, loot, equip.

## 2026-11-27 — first two-copy test on one Mac: join works, save handoff found two faults

Two copies of the test install on the owner's Mac, second joined over 127.0.0.1.
- **Worked:** connection and handshake in the real game (host log: `Player joined`).
- **Fault 1:** the host was in combat, so the automatic save waited, then gave up after 60 seconds without a clear
  message. Now it waits for as long as the fight lasts and says what it is waiting for.
- **Fault 2:** the save sent by hand reached the second copy, which was at the main menu, and loading it failed with
  "destination scene is not valid". The in-game load call does not work from the main menu. `LoadSave` now uses the
  main menu's own `LoadGame` when a `MainMenu` object exists (as another Kingmaker mod does).
- So the transfer of a save between two real copies is confirmed as far as "arrived and load attempted".
  Whether it loads correctly from the menu, and everything after that, is still untested.
- Tests run: 78 checks, all passing. Rebuilt against the real game and manager libraries, zero errors.

Further fixes made the same evening from reading the real game code (none run in the game yet):
- The host asks the game's own `SaveManager.IsSaveAllowed()` before saving for the others.
- If the game declines a save without calling back, the mod stops waiting after 45 seconds instead of never saving again.
- The save folder comes from `SaveManager.SavePath`.
- A client that has just finished loading takes the host's pause state instead of pushing its own onto everyone.
- Confirmed in the game code: `MainMenu.LoadGame(save)` wraps `Game.LoadGame` in the menu's enter-game sequence.
- Tests run: 80 checks, all passing. Rebuilt against the real libraries, zero errors.

The owner confirmed the second copy was at the main menu when the load failed, which is the case the first fix targets.

Next: restart both copies with the new build and repeat; then assign a character to the second player and move it.

## 2026-11-27 — solo hosting runs without errors; one unexplained crash on loading a save

- The owner loaded a save in the test copy with the mod idle: the game crashed and that save no longer showed in its
  slot. Cause unknown; the crash-run log was overwritten. An autosave and a new save then loaded normally.
- **The test copy shares the real install's save folder** (Unity stores saves by product name, not by install folder).
  This was not caught beforehand. Until the test copy has its own save folder, back up `Saved Games` before testing.
- The owner then hosted a direct game solo and reports everything running. The manager's `Log.txt` during that
  session has no lines from the mod beyond loading (no "Update failed", "Order hook failed", "Belongings sync failed"
  or "Automatic save failed"), so the per-frame host code and the order hook ran against the real game without
  throwing. Nothing was sent to anyone: no client has ever joined.

Next steps, in order:
1. Get the game's `Player.log` from the crash, if it still exists, and find out whether the mod, the manager's patch
   or running outside Steam was involved.
2. Give the test copy its own save folder.
3. Two copies on one machine joined over 127.0.0.1.
4. Steam session in the test copy, then the first lobby test.
5. Then vendors, then dialogue.

## 2026-11-27 — the game loads the mod: hooks 3 of 3

First run of the mod inside the game (macOS test copy, game 2.1.7b, Unity Mod Manager 0.33.3). From the manager's
`Log.txt`: `[KingmakerCoop] Version '0.4.0'. Loading.` / `Hooks installed: 3 of 3` / `Active.` / `LOADED 1/1 MODS`,
no errors. The owner confirms the mod window shows hooks 3/3.

What this shows: the DLL loads, the three Harmony patches attach to real methods, the window draws.
What it does not show: anything about hosting, joining or sync. No session has been started yet.

Steam: the window says "Waiting for the game to start Steam". Expected cause (not confirmed): the test copy was
started outside Steam, so the game has no Steam session. Likely fix to try with the owner's approval: a
`steam_appid.txt` containing `640820` beside the app, with the Steam client running.

Next steps, in order:
1. Solo smoke test: load a save, press "Host a game" (direct), then move, fight and loot as usual. The game should
   behave exactly as without the mod. Read `Log.txt` afterwards.
2. Two copies on one machine joined over 127.0.0.1.
3. Steam session in the test copy, then the first lobby test.
4. Then vendors, then dialogue.

## 2026-11-27 — test copy starts with Unity Mod Manager; mod was in the wrong folder

- The owner started the test copy: it runs, Unity Mod Manager 0.33.3 injected, game version read as 2.1.7b.
- The manager loaded 0 mods because on macOS it reads `<game dir>/Mods` (next to `Kingmaker.app`); the mod had been
  put in `Kingmaker.app/Mods`. Copied to the right folder. Not yet restarted, so the mod itself has still never loaded.
- Next: restart the test copy; check that "Kingmaker Co-op" is listed and reports hooks 3/3; read `Log.txt`.

## 2026-11-27 — Unity Mod Manager installed in the test copy; mod placed

Done:
- Unity Mod Manager 0.33.3 downloaded by the owner from the link in the author's README
  (zip SHA-256 `0b73e7e4ea0232567fe9f886c638f634718d0d8e5b9da43cc1146f078f8da7ce`). Its `0Harmony12.dll` has the same
  hash as the one in the author's repository.
- The installer (`mono Console.exe`, Assembly method) was run in a sandbox against a mirror of the test copy to see
  exactly what it changes, and those changes were then copied into the test copy with the owner's approval:
  `Managed/UnityEngine.UIModule.dll` patched (original kept as `UnityEngine.UIModule.dll.original_`),
  `Managed/UnityModManager/` (7 files), and `Kingmaker.app/Mods/`.
- The mod was rebuilt against the real `UnityModManager.dll` (zero errors) and placed in
  `Kingmaker.app/Mods/KingmakerCoop/` of the test copy.
- Tests run: 77 checks, all passing.

Not done: the game has not been started with any of this. Nothing here is known to load.

Next steps, in order:
1. Owner starts the **test copy** (`Kingmaker.app` inside the copied folder, not the Steam one) and reports: does it
   start; does Ctrl+F10 open the mod manager; does "Kingmaker Co-op" show hooks 3/3; what the Steam line says.
   Unknowns to watch: macOS may object to the modified app; the copy may hand over to Steam and start the real install.
2. Read the mod manager's log from the test copy and fix whatever it reports.
3. One machine, two copies (direct IP on 127.0.0.1) before any two-PC or Steam test.
4. First real Steam test: does the game's app id allow a lobby?
5. Then vendors, then dialogue.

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
