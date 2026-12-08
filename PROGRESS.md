# Progress

Newest entry first. New entries are NOT added here: each goes in its own file in `docs/progress/` (see its README; `tools/progress.sh` shows the newest) and is folded in later. What is verified and what is not is kept in `NOTES.md`. Read the top entry or two; older
entries are in `docs/history/` (move entries there when this file passes about 200 lines, keeping the last few days).

## 2026-12-07 — kingdom risk scenarios, second part (compiled against the game's libraries)

Read the real members with Mono.Cecil from `/mnt/project-files/gamelibs` and built with `tools/build-mcs.sh` (coretypes ok). New bot words in
`GameBridge.BotKingdomRisk.cs`: `kingdom-quit` (`KingdomState.ForceRemoveLeader`, what a quit calls), `kingdom-history` (the game's own record of each
event's roll, DC, margin, modifiers: `expect-same history`), `kingdom-artisans`, `kingdom-artisan-gift` (unlock, `RequestGift`, `CollectGift`),
`kingdom-regions`, `kingdom-auto` (`KingdomAIRunner.PlayOneDay`: advisors resolve events alone). New scenarios `kingdom-auto`, `kingdom-weeks`;
`kingdom-advisor-quit`, `-roll`, `-artisan`, `-projects`, `-coronation` extended. Found: no named "displeasure" field in the kingdom types (not readable);
`KingdomTimelineManager.FailIgnoredEvents` is not public (no bot word); the emissary and Tsanna answers are story dialogues (no kingdom word makes them).
Not run in the game.

## 2026-12-07 — kingdom management risk scenarios (7 scenarios, 5 bot words, game-free rules)

From `docs/risks/wiki-systems.md` entries 1, 2, 6, A, B, C and the ch2 list's game-over entry. New scenarios (no fixture save: backup, `kingdom-found`, `kingdom-setup`,
`always H backup-load` last, never run in the game): `kingdom-chain` (two events, one ignored, 30 + 14 days), `kingdom-roll` (three real
dice rolls by the host), `kingdom-projects` (project starts, 14 days, exclusive ones), `kingdom-gameover` (stats and unrest forced low, 28 days,
`gameover-try`), `kingdom-artisan` (build, 120 days, item list compared), `kingdom-coronation` (two scheduled events in a row), `kingdom-advisor-quit`
(kingdom half only: the quit itself needs a dialogue answer word and an advisor-displeasure reader that do not exist yet; a seat-clear by reflection was
dropped because the hook check lists every lookup and needs the game's dlls). New bot words in `src/Game/GameBridge.BotKingdomRisk.cs` (reached from
`BotKingdomAction`, no edit to GameBridge.cs): `kingdom-stats` (one-word report for `expect-same stats/unrest/bp/day/seats/events/finished/eventnames`),
`kingdom-days <n>` (1 to 120), `kingdom-roll`, `kingdom-stat`, `kingdom-unrest`. Rules game-free in `src/Kingdomrisk.cs`, `tests/KingdomriskTest.cs`
(also checks the shape of the seven scenarios). Ran: whole suite on the fake game, 6043 ok, 0 failed (143 suites). NOT built against the game (needs a Mac build + coretypes run): the new game part
uses only members already used in GameBridge.BotKingdom.cs and GameBridge.Kingdom.cs. Not run in the game. Not covered: the coronation emissary choice,
Tsanna, artisan item arrival as an item (only the item list is compared), advisors resolving events by themselves, the 14-day ignore penalty as a named switch.

## 2026-12-07 — "Sync to Host" button for the joined player (switch syncbutton)

The window already had a one-press "Out of step?" button (#112: catch-up from the host's live state, the host's save only if that fails). It is now "Sync to Host" with a confirmation (second press within 8 s), a 30 s wait after a sync was asked for, a line under it, and a log line (`src/Syncbutton.cs`, `Session.PressSyncToHost`, `src/Main.cs`). Switch off: the old one-press behaviour. Bot action `sync-button [armed|started|cooling]`, scenario `sync-button` (never run in the game), `tests/SyncbuttonTest.cs`, `docs/HOSTING.md`. No hotkey: the game's input hooks were not touched. The Main.cs and bot-action lines are game-typed and not compiled here (needs the Mac build).

## 2026-12-07 — bot actions and scenarios for the seven switches no scenario reached (run C gaps list)

Seven switches stood in `BotTest.NoScenarioYet` for want of a bot action: stophold, wearer, healthtrig, partymemory, requestwait, diskroom,
dlcitems (all seven are now named by a scenario and left the list). Game-free actions, in `src/Botswitches.cs` (suite `BotswitchesTest`): `disk-free
<mb|real>` (swaps `Session.FreeMbOf`), `disk-notice <text>`, `ack-mute on|off` (new `Session.BotMuteAcks`: the host sends no req.ack), `memory-reset`,
`memory-reset-on-leave` (the host's steps wait during `C rejoin`, so the reset is done at the leave), `memory-file [n]`, and `owner-is <unit> H|C` in the
bot's host actions. Game-typed actions, in `src/Game/GameBridge.Botswitches.cs`: `stop`/`hold`/`hold-is`, `requests-pending`, `give-ring`, `wear-same`,
`unwear-same`, `ring-wearers`, `dlc-item-add host|standin`, `healthtrig-hit [n|half]`, and `healthtrig-state <counter> [n]`. New scenarios: stophold,
diskroom, requestwait, partymemory, wearer, dlcitems, healthtrig. **The game-typed part was written without the game's dlls: it has not been compiled,
and none of the scenarios has run in the game.** Guessed names: `BlueprintItemEquipmentRing`, `DamageDescription.CreateDamage()`, `DamageBundle(...)`,
`SelectionManagerBase.SelectedUnits` being a `List<UnitEntityData>`. The first Mac build (`tools/build-mcs.sh`, coretypes) is the first check.
Not done: holdslow, skipautosave and buffends (opt-in switches; the coverage check does not ask for them). The partymemory scenario's owner check can
pass without the file while "entitytable" keeps a leaving player's characters granted to the host; its `memory-file` checks are the real ones.
Tests: whole suite 6089 ok, 3 failed (loadinggap, rejoinnote: the same 3 fail on origin/main). Also added holdslow, skipautosave, buffends (actions hold-key, hold-slow, autosave-skipped, buff-end, buff-left; scenarios holdslow, skipautosave, buffends).


## 2026-12-07 — scenario `summon-death`: does a dead summon stay in the host's character lists? (run F finding)

Run F: the host kept `summon-owner`'s dead summon in `ControllableCharacters`/`AllCharacters`, the joined copy dropped it. NOT answered from
the code here: no game IL or run reaches this cloud session, and the issue's own guess was that a summon is not in `ControllableCharacters` at
all, which run F contradicts for the bot's summon. Candidates, all GUESSED: the bot's summon was put on the party's faction (`summon-side`) or was
made with a flag the real spells do not use; or a summon really is added by the game and removed on the joined copy only. New bot actions
`summon-kill` and `summon-lists` (list sizes on each copy, where the summon is) and scenario `summon-death` (sizes agree before, with the summon
alive, and after it died). No fix was written: it would be a guess. Run `summon-death` on the Mac; if the sizes differ, the line names the copy
that still counts the dead unit, and the fix (host drops it like the joined copy, or the reverse) follows. Game part not compiled here. Tests: whole suite (offset 3000) 6078 ok, 3 failed: LoadinggapTest "the save is half way" and RejoinnoteTest (2), which fail the same way on origin/main without this change.

## 2026-12-07 — run F: `summon-owner` summon was "controllable no"; the scenario no longer switches `summonowner` off

Run F (12 failures, one cause): the bot's summon from the game's test enemy stayed in the mobs' faction, and `IsDirectlyControllable`
is false for a faction the player does not control (design order-origin, "Also seen"), so the mod saw no summoner. New bot action
`summon-side <member>` (both copies, retry on the joined one) puts the summon on its summoner's faction; `summon-make` does it on
the host too. GUESSED, from the IL reading: that this is the only reason (a real run decides). The scenario's closing
`feature summonowner off` lines are gone: the switch is on by default, so they left `owner-table` with 18 skipped steps. Game part not
compiled here; needs a Mac build and a rerun of `summon-owner` then `owner-table`. Tests: whole suite (offset 3000) 5985 ok, 0 failed.


## 2026-12-07 — three suite failures on main fixed (loadinggap, rejoinnote)

Main at 004d334 failed 3 checks: `[loadinggap] #529.3` and two `[rejoinnote]` mid-transfer checks (PRs #591, #595 were written
before `savedelta` went on by default). Cause: with the switch on the host reads the save in one frame (PartsPlan), so no
streamed transfer is half way after 3 s. Fix: both suites switch `SaveParts` off around their run, as LifeTest's savestream
already does. Tests only. Whole suite after: 6081 ok, 0 failed. Nothing run in the game.
## 2026-12-07 — research: fourth pass over the handoff's unread pages (docs only)

Worked through `docs/risks/RESEARCH-HANDOFF.md` section 4 and appended a "Fourth pass (2026-12-07)" section to each of
`docs/risks/walkthrough-early.md`, `walkthrough-middle.md`, `walkthrough-late.md` and `wiki-systems.md` (new items,
addenda to existing ones, each claim marked read/unread and verified/inferred). Pages read: 89 loads in one hour
(GOG changelog pages 2 to 6, Gamer Guides chapter pages, ludo.guide, Fextralife stubs, 25 fandom wiki pages through the
built-in browser). Failed: Fextralife Camping, Patch Notes body, Lantern King, Irovetti, Endings (404 or empty); Reddit
(refused by the browser pane); Steam (content-preference wall); Owlcat forum (expired certificate). Repo checks:
alignment is not part of the state check (walkthrough-middle item 10 still rests on a grep). Section 8 of the handoff
file lists what is still unread. No code changed; nothing here has run in the game. Tests: whole suite (`tools/test-quiet.sh`, fake game) 5984 ok, 1 failed: the LoopbackTest timing check "a player's pause made during the loading pause is left in place afterwards"; no code changed here, so not from this change, and not re-run (the runner cannot select LoopbackTest's own checks). `docs/generated/codemap.md` was already out of date on main; left alone.

## 2026-12-07 — named network profiles and the network test tier

Owner asked for simulated delay and packet loss in the standard suite before a first session with a friend over Steam.
Most of it already existed (`LagTransport`: delay, jitter, loss as resend stalls, upload speed, per-packet loss;
`autotest/lag.txt`; `LagTest` flows at 150/5% and 300/10% with per-message loss). Added: `NetProfile` in
`src/Net/Transport.cs` with two standard profiles, `good-wifi` (60 +/- 20 ms one way, 1% loss per 1200-byte packet,
1024 KB/s up) and `bad-link` (200 +/- 60 ms, 5%, 256 KB/s); `lag.txt` may hold a profile name instead of numbers.
New `tests/NetprofileTest.cs` on LifeTest's in-memory link and simulated clock (no ports): join, 20 orders in order,
a tracked request and its ack, a resync request (one host save, client loads, back in step), a 3 MB save intact; under
each profile, one seed in the normal suite (under 1 s). `COOP_TEST_NET=full` runs 5 seeds and adds join + 2 MB save
over the Steam transport with a fake Steam (~10 s); 40 seeds per profile passed once. Duplication and reordering are not
simulated: TCP and Steam's reliable sends (all the mod uses) cannot produce them. `LifeRig` takes an optional profile.
`Main.cs`: only the lag.txt log line names the profiles; not compiled against the game here. Whole suite 6002 ok,
0 failed. Not run in the game.

## 2026-12-07 — sync holes round: gaps 4, 7, 9, 11 (no behaviour change)

Gap 4: no code change (guess kept, see NOTES); new scenario `dialog-pay` (never run in the game). Gap 9: already handled on main (journal redraw
after Repair = `journalrefresh`, #547; influence report-only = #548); NOTES now lists enchants not copied, buy-back SellTime and influence as Unknown.
Gap 11: `src/Digestbuckets.cs` + `DigestbucketsTest`; the state-check line says "N of M values differ in story 3, party 1 - ..."; no wire change, protocol
version unchanged. Gap 7: both installers warn (never block) when Assembly-CSharp's SHA-256 is not in `tools/tested-builds.txt` (empty; the owner
fills it); install test matrix added to `docs/SETUP.md`. Not run on Windows or Mac. Suite line in the pull request.

## 2026-12-07 — scenario coverage gaps 1 and 10: tags and a game run C list

Tagged scenarios that already exercise a switch (`journal-refresh` names `repair`; `motion` and `click-feel` name `glide`; `load-mem` names `loadquiet`) and took `glide` and `repair` out of `BotTest.NoScenarioYet`. Re-check: `holdslow`, `skipautosave`, `buffends` (opt-in, exempt from the gap check) and `stophold`, `wearer`, `healthtrig`, `partymemory`, `requestwait`, `diskroom`, `dlcitems` still have no honest scenario (no bot action reaches them). No new scenario files. The scenarios never listed for a run (prone, stealth, confusion*, script-roll, script-teleport, mirror, layout-keep, repair-roster, save-delta, camp-jobs, map-travel, map-hop, vendor, kingdom advisor, #354/#331 files) are now in a "game run C additions" paragraph in `HANDOFF.md` and `docs/PLAN.md`. Whole suite with `COOP_TEST_PORT_OFFSET=3000 tools/test.sh`: 0 failures, 140 suites ran after LoopbackTest's own checks. Nothing run in the game.

## 2026-12-07 — rejoin notices, stale transfer line, load-failure cause, link-cut and rejoin tests (gaps 3, 5, 6)

Game-free (`src/Rejoinnote.cs`, `tests/RejoinnoteTest.cs`, `src/Session.cs`): (a) the notice after the host is lost (and at the
host's menu) no longer says "keep playing or save"; it says the host's save replaces what is done alone on rejoin and whether a
backup (#24) is made first. "Receiving the host's save... NN%" is replaced when the session stops mid transfer. (b) a save that
will not load on a joined copy now names a DLC or game-version difference from the welcome as the likely cause, in SaveNotice
and LastProblem. (c) `tests/scenarios/rejoin-fight.txt` and `rejoin-dialogue.txt` (never run in the game); `LinklossTest` gains
an attack in flight and a conversation answer in flight at the cut. (d) a 3-joined-player drop-one case was already in
`LinklossTest` (Fight, Pause, TwoCuts); nothing added. No in-game run; no host migration.

## 2026-12-07 — gap 2: party wipe on a joined copy becomes a feature ("partywipe")

The joined copy's skip of the game's party-defeated check had no switch. Now `src/Partywipe.cs` (game-free,
`PartywipeTest`): switch "partywipe" (on by default; off = the game's own check runs there), `OwnCheck` (run / wait for
the host / follow the host's game over), a throttled "every character here is down, waiting for the host" line, and
the revive gate/outcome of the all-down-on-one-copy throw path. `GameBridge.Partywipe.cs` holds the hook body (moved
out of `GameBridge.cs`), `InstallPartywipeHooks` in `Main.cs`, owner by `OwnerPart`. Not run in the game: `party-wipe`
scenario (now with `# features: ... partywipe`) still never ran. Tests: see the pull request for the whole-suite line.

## 2026-12-07 — game data scan: content kinds the mod may not handle, ranked (analysis only)

Counted every scripted and data type the 2.1.7b content uses, read-only from the owner's test copy: 332,736 library
objects (`sharedassets1.assets`) and 549,840 scene objects (2,841 scene files), 1,831 game types filed by base class
(218 game actions, 65 context actions, 125 conditions, 62 evaluators, 40 cutscene commands, 768 components), then
checked against the mod's hooks and switches. Ranked list: `docs/risks/game-data-scan.md`; full generated table:
`docs/risks/game-data-types.md`; tools to rerun: `tools/game-data-scan/`. Top risks found: script zones fire per copy
(~3,200 zones; nothing in `src/` names them), cutscenes run per copy with their own random delays (`CommandDelay`
6,120 uses), and Direct map objects that do not roll run on player 2's copy only when player 2 uses them (code read;
share of Direct objects unknown). No mod behaviour changed; nothing run in the game. Whole suite before the commit:
5985 ok, 0 failed (`tools/test-quiet.sh`; its "docs/generated out of date" note is a file-name case difference on
Linux, `Botcombat.cs` vs `BotCombat`, not from this change, so `docs/generated/` was left alone).

## 2026-12-07 — per-load heap probe (switch "loadprobe", off by default) for the next soak

Run D left one hypothesis: the joined copy's live heap rose about 25 MB/hour while it loaded 10 saves and the host none. New `src/Heapprobe.cs`
(`HeapProbe`, game-free): a forced collection when a load starts and 8 s after it ends, the step per load logged ("heap after a collection, load N:
before/after, +X MB; all N loads: total, median"), shown by the bot's `mem`, and in the soak's samples as `heap.loads_probed` / `heap.load_delta_mb`
with a "load probe" line in the report. Fed from `Session.LoadQuietTick`, so it uses the same load moments as the existing memory watch. Switch
`loadprobe` is off by default (a forced collection is a hitch per load); a soak turns it on in `switches.txt`. Tests: HeapprobeTest (step, delay,
a load starting before the delay, totals, failing reading, default off, report line); the "one opt-in off by default" check now expects statehash and
loadprobe. Whole suite 5964 ok, 0 failed. Not compiled against the game (nothing here touches game types) and never run in the game.

## 2026-12-07 — design stage 5, second part: the joined copy stores the host's save on the worker thread

After SaveEnd, with "savedelta" on, the rebuild from parts, the write and the kept copy with its hash
(`StoreCompute`) run on the save worker; the copy counts as receiving the save until it is done (`ReceivingSave`
replaces sixteen "a save is arriving" checks); a new SaveBegin or the end of the session waits for it. "saveworker" is
now "both". Fake game, 16 MB saves: joined copy's longest main-thread step 208 → 11 ms (`SaveworkerTest`). Not run in
the game. Tests: whole suite (offset 3000) 5970 ok, 0 failed.

## 2026-12-07 — design stage 5, first part: the host's save parts are made on a worker thread

`src/Saveworker.cs` (game-free, `SaveworkerTest`): one background thread per session, jobs in order. With "savedelta"
on, the host's read, SHA-256, zip directory and parts build for a handoff (`PartsCompute`) run there; the decisions
(`PartsChoose`, `PartsApply`) stay on the main thread; SaveBegin waits in the queue as a mark until the job is done, so
"a save is being sent" holds for every caller; no digest goes out meanwhile. New switch "saveworker" (opt-in, on);
saves under 2 MB stay in the frame. Fake game, 16 MB save: host's longest main-thread step 188 → 20 ms. Not run in the
game. Tests: whole suite (offset 3000) 5967 ok, 0 failed.

## 2026-12-07 — scenario `summon-owner` for #445 (a summon follows its summoner's owner)

New bot part `src/Game/GameBridge.Botsummon.cs`: `summon-make` (host: a real `RuleSummonUnit` from a party member, directly
controllable, default blueprint the game's test enemy), `summon-check` (exists here, `mark`, `owner mine|host|player`, `moved <m>`),
`summon-move` and `summon-last-order`. `tests/scenarios/summon-owner.txt`: the host makes player 2's summon, player 2 orders it
(expect "run and sent", it moves on both copies), the host's own order is refused ("belongs to"). Game part NOT compiled or run
here: it needs a Mac build (`tools/build-mcs.sh`, coretypes) and then a run of the scenario. GUESSED: the bot's controllable flag
stands in for the real spells' flag (not read). Tests: whole suite (offset 3000) 5952 ok, 0 failed; `docs/generated/codemap.md` regenerated.

## 2026-12-07 — triage: ranked fix queue of the open issues

Documentation only (`docs/triage/fix-queue-2026-12-07.md`): ranks the 38 open issues against runs A, B and C. Code work now: #310, #530 only; #397, #351, #17 turned out
to be built on main already (game runs only), #495 goes to the scenario thread. No code changed, so no suite run.

## 2026-12-07 — gap 8: missing suites and the #530 / #529 tests (game-free tests only, no behaviour change)

- `tests/VisibleholdTest.cs` and `tests/PausedeathTest.cs` already existed (#541); the one duplicate `Pausedeath.DeadNow` check was removed from `tests/BotTest.cs`.
- New `tests/KingdomPatchTest.cs`: the KingdomPatch rule cases moved out of `KingdomTest` in `tests/LoopbackTest.cs`, plus checks that fail when the rule is loosened (#529).
- New `tests/LoadinggapTest.cs`: #530.1 (client out of its loading screen before the Welcome: not reproduced; the host sends the newcomer's save after the Welcome and the load sends Ready, no 120 s wait) and #529.3 (host leaves mid save transfer: client offline, no load, no partial file; its SaveNotice stays stale, not asserted).
- #530.2 (Steam queue never empty) was already tested in `P2PTest` (#68.2/#332); #529.3 resync after a story difference is covered by many suites (MapkeyTest, OnesidedTest, ...).
- #529.1: all 22 `Check(...&&...||` lines read by script (no `&&` and `||` at one nesting level in any Check): no precedence mistakes.
- Suite: see the pull request.

## 2026-12-07 — design stage 4, first step: the notice ticks timed one by one (sampled), deep state-hash steps off the snapshot frame

`src/Ticksample.cs` (game-free, `TicksampleTest`): the 37 notice ticks in `GameBridge.Tick` are each timed one frame
in 16; the five-minute frame-cost line names the four costliest. `Cadence.HeavyDue` (CadenceTest): a deep state-hash
step waits for a frame without the host's snapshot step. Game part not compiled here. Tests: whole suite (offset 3000) 5930 ok, 1 failed: LoopbackTest "a player's pause made during the loading pause is left in place afterwards", a pause-timing check this change does not touch; it passed when LoopbackTest was rerun alone (166 ok).

## 2026-12-07 — design stage 3, second part: the joined copy's frames are not copied to carry buff times

`SnapdeltaClient.OnDelta` merges with `carry: false` (as the host's records since part 1); the applied frame's buff
times are read with `Snapdelta.LeftAt` and `Session.AppliedGameHours` (game side: `MatchBuffs`, `Buffstacks`, not
compiled here). Fake game (`ChurnTest`): joined copy 60 → 17 KB per snapshot; ceiling now 24 KB. SnapdeltaTest's
buff-time comparisons read times as of the frame (exact within 1 ms). Tests: whole suite (offset 3000) 5923 ok, 0 failed.

## 2026-12-07 — research: bigger redesigns for players 2 to 4 (`docs/research/players-architecture.md`)

Decision doc, no code. Weighs lockstep, a whole-game thin client, an entity ownership/authority table with one request
pipeline, a unified replication layer, host migration / headless host, and other co-op mods. Recommends an "authority
core": one game-free entity table (owner, authority, parent, epoch) replacing `_owners`/`_summoners`/`_departed`, every
client ask as a verb on `Hostask`, `Snapdelta` generalised into a keyed record stream, and host-only systems one
controller class at a time (buffs next). Rejects lockstep and a JSON-patch replication layer; defers host migration
(#550 stands). First spike S1: the entity table under `OwnerOf`, with a fake-game test of three copies and an in-game
`authority-drop` scenario. Also asks the next game run for the never-run `rng-check` and `statehash-expect-same` data.
Nothing ran in the game. Tests: whole suite 5676 ok, 0 failed (cloud, offset 7000). `docs/generated/codemap.md` was already out of date on main; left for a regen PR.

## 2026-12-07 — roundsave: the host's character attacks the held kobold so a combat round runs

Run E and F: Hold Person landed on the spawned kobold but the joined copy never logged "a per-round saving throw ... left to the host" (0
conditions). GUESSED cause: no combat round ever ran (a held kobold does not fight, the party does not start one), and the condition's round save
only runs in a round. `tests/scenarios/roundsave.txt` now has `H attack {hosts}` (the bot's existing UnitAttack at the nearest living enemy) before the
wait, and `always H clear-enemies 40` before the cleanup. Scenario only, no code; not run in the game, so whether it makes the line appear is open.
Tests: whole suite 6083 ok, 0 failed (tools/test-quiet.sh, cloud).

## 2026-12-07 — run F failures (main fa44fbe): cutscene baseline, state-hash DeathTime, scenario hygiene; dialog-check-decide traced to summon-owner

Read `runs/runF`. Passing now: buffparams, confusion, stealth, party-ai-p2, book-event, interchapter.
- **dialog-check-decide** (12 values differ after the conversation: story.levels host 11 / here 10, story.party, story.roster, `party.FirstKobold.*`
  dead on the host and absent on the joined copy): NOT a dialog bug. The scenario before it in the run, `summon-owner`, makes a controllable
  summon (`summon-make`, a FirstKobold, xp 69) and `H cleanup` kills it; the host keeps the dead summon in `ControllableCharacters` and
  `AllCharacters` (the digest's `story.party`/`story.roster`/`story.levels`) and the joined copy has dropped it. Whether a summon that dies in
  normal play stays in the host's lists like this is the summon thread's question; the leftover is theirs. The same scenario ends with
  `summonowner` switched OFF (default on), which made `owner-table` skip its in-step checks right after it. Not changed here.
  Also: `expect-same mode` could not match ("(mode" is not a word): dropped.
- **cutscene** (scenario/bot side only): my ambient baseline (run D fix) was taken at the first `cutscene-state`, after `play-cutscene`, so the
  bot's own scene counted as ambient ("none yet; playing here: none (and 2 ambient...)"). It is now taken at the first cutscene action in an area.
- **reports**: dead kobolds left by earlier scenarios differ only in `State.DeathTime` (host ts:103518, here ts:103476); dropped under `State` in
  the state hash rules (tested).
- **confusion-cast**: the caster was 28 and 35 m from the victim when ordered to cast, so no Confusion landed. `go-near {victim.name} 4` before each cast.
- **solo-backup**: the backup WAS made (result shows the file; the diagnosis text of #594 was not needed). The last `expect-instep 90` got no answer
  in 100 s because the joined copy was still loading the host's save: `retry 120 C phase InStep` first.
- **item-enchant**: the joined copy gave no answer for 30 s right after `backup-save`: `wait 20` after it.
- **roundsave**: still no "per-round saving throw" line. Hold Person lands; no combat round runs (the held kobold and the unprovoked party never
  fight), so the joined copy's `BuffStatusCondition` never rolls. GUESSED, not changed (needs a way to start a fight in the scenario).
Tests: whole suite 5987 ok, 0 failed (tools/test-quiet.sh, cloud); fake game only.

## 2026-12-07 — run E failures (partial run on 17b48f9): scenario fixes, cutscene play time, solo-backup diagnosis text

Read `runs/runE` (642 passed, 16 failed). party-ask, party-ask-save, party-ask-out, cutscene-less steps and savebuff now pass (PR #585 worked:
savebuff passed on the recast; reports' statehash is switched off again after it).
- **items.state mismatch** (confusion, confusion-cast, party-ai-p2, `itemstate-diff`: `StandardDagger host=- here=en=d8e1...`): the `item-enchant`
  scenario adds an enchantment on the host that reaches the joined copy, and never takes it away; a copy never removes an enchantment the host
  lacks, so every later scenario's state check differed. It now backs the host up first and loads that backup in an `always` line.
- **reports**: the area differences were ambient cutscenes' `PlayTime` (host 10590 s, here 10453 s, each copy counts from its own load):
  `StateHashRules.Default` drops `PlayTime` in `CutscenePlayerData` (tested).
- **owner-table**: `expect-same party=` could not find the word (the line printed `party=7cff3a91`, and the digests were equal on both copies);
  the line now prints `party: <digest>` and the scenario compares `party`.
- **dialog-check-decide**: `expect-instep` mid-conversation gets "no state check arrived" (none runs while a conversation is open) and
  `expect-same cue` after the conversation ended has no cue; the first is dropped (the one after the conversation stays), the second compares `mode`.
- **buffparams**: the kobold was `asleep` with no buff of any kind and Sleep did not land (savebuff's kobold was fighting and took it);
  Hold Person landed on a kobold in roundsave, so buffparams uses it (CL and DC are what it checks).
- **solo-backup**: still not explained. The log excerpts keep no `Co-op:` lines except a few, so the line added in #585 was not visible. The
  bot's failure text now carries `Session.SoloDiag` (tracking, seconds alone, backed up, welcomed, what the last host save looked like and why
  no backup was due) in the result file. Seen in run E: the client was `PlayerLoading` for 18 s after the handoff, so the host's save did arrive and load.
- **roundsave** (log line "a per-round saving throw ..." never appeared, "0 conditions"): Hold Person landed, but nothing says the joined copy
  ever rolled a round save: GUESSED that no combat round ran (the kobold was held and nobody fought). Not changed.
- **stealth** step 131 ("no answer from the client in time" for one `expect-instep`): one-off, the next steps passed. Not changed.
Tests: whole suite 5955 ok, 0 failed (tools/test-quiet.sh, cloud); fake game only.

## 2026-12-07 — run D failures: cutscene, party-ask waits, reports switch, solo-backup log, Sleep scenarios

Read run D (branch `runs/runD`, built on 7861236, so before #572/#581 and the entity-table merges: those cannot be the cause).
- **cutscene** (5 steps): `cutscene-state none` counted two ambient idle scenes (JhodTRC_Idle, AkirosLeaving) that play on both copies for
  as long as the area is loaded; the bot's own scene ended on time. `cutscene-state` now takes what was playing when it first looked in
  an area as ambient (`Scenepick.WithoutAmbient`) and says so in its line. Tested game-free; the game part is not compiled here.
- **party-ask-save / party-ask-out**: the client's request has a 10 s wait (`LagAllowance`); the answer came later and was ignored (no
  pending request), while the host's `.done` still applied (done-applied 1, answer-taken 0). Run D's save took 11.3 s, a host load longer
  still. GUESSED from the counts (the log excerpts hold no party lines): the host now sends `req.held` when it holds a tracked request
  during its save and the client moves the deadline out 60 s (`Hostask.OnHeld`); the client also keeps waiting while the host says it is
  loading (`Hostask.KeepWaiting`, `Session.HostLoading`). An ignored answer was already logged ("an answer about a party pick is ignored").
- **reports**: the inventory difference (UnitPartWeariness.LastStackTime) was already fixed by #567, merged after run D. The scenario now
  switches `statehash` off again on both copies in `always` lines (it is off by default since #564), so later steps and soaks do not pay.
- **solo-backup**: NOT diagnosed. The excerpts have no solo line; `SoloBackupBegin` never ran (notice empty, not busy). Added one log
  line when a host save is about to load and no backup is due, with the reason (`Solobackup.WhyNot`). #571 cannot matter on a test copy
  (it skips every save there already).
- **savebuff / buffparams** (Sleep does not land on the Kobold Sentinel at DC 60, it did in run C): NOT diagnosed. The scenarios now report
  the victim's and the game's state (plain `ability-buffs` line shows dead/asleep/hp/paused/mode), unpause, cast once more and judge after.
- **#445 scenario**: not added; it needs a bot action that orders a real summon, which is game-typed code I cannot compile in the cloud.
  `owner-table` covers the table rules with made-up summons.
Tests: whole suite 5941 ok, 0 failed (tools/test-quiet.sh, cloud); fake game only, nothing run in the game.

## 2026-12-07 — run D "joined copy's memory grows 60 MB/hour": mostly a bad measurement; soak now reads the live heap

Read the run D soak (branch runs/runD, 87 client minutes). The client's `mem.gc_floor_mb` (lowest of 60 readings of `GC.GetTotalMemory(false)` in
a minute) swung 555..1055 MB and the report's slope came from that noise: the end value (591 at minute 84) was below the start (656). Lowest floor
per 15 minutes: client 553, 559, 562, 581, 585, 589 (about +25 MB/hour); host flat at 517..526. The client loaded 10 saves in the 90 minutes
(rejoin in the soak), the host none, so per-load retention (the game's, the mod's, or both) fits; tables stayed flat (1686 entries) and a static
sweep of the mod's collections found none that only grows (the "SaidAt" tables are keyed by a bounded set of tags; unit-keyed ones clear on area
change). No code retention was found, so none was "fixed". The speed PRs (#556, #574, #580) cut allocation churn, not retention, and do not
answer this. Change: `mem.live_mb` (heap one second after a collection; `Soak.cs`), the report judges growth on it with a median-of-pairwise-slopes
and a first/last-quarter lows flag; floor kept, unflagged when live exists. Tests: SoakTest 103 ok, whole suite 5926 ok 0 failed (swinging floor not flagged, rising live heap
flagged, Theil-Sen). Not run in the game: a Mac soak must show whether `mem.live_mb` rises, and if so how per load (look at saves.loaded vs live).

## 2026-12-07 — #324 item 1, step S5 leftover: stacking buffs counted like the host's (switch "buffstacks")

The players-architecture research found S5 (host-only buffs) mostly built already (buff lists with time left in snapshots, `buffends`,
`buffparams`, `savebuffhost`, `visiblehold`, `areafollow`); the leftover was #324 item 1: MatchBuffs keyed both sides by blueprint, so the
number of instances of a stacking buff was never compared. New game-free `src/Buffstacks.cs` (count per blueprint, plan of instances to add
or take away for blueprints both sides have, at most 4 per correction) and `src/Game/GameBridge.Buffstacks.cs`, called at the end of
MatchBuffs: acts only for buffs whose `BlueprintBuff.Stacking` prints "Stack" (a soft lookup by name, GUESSED, so not in the hook list yet),
after two corrections agree, under the usual `buff.fix` guard. Switch `buffstacks` (client, opt-in, so on by default). **Not compiled against
the game** (parsed with `mcs --parse` only) and never run in the game; no scenario yet (needs a save with a stacking buff such as a poison).
Tests: `BuffstacksTest` 8 ok. Whole suite 5828 ok, 1 failed (Hookcheck: the lookup was a direct GetField; now a soft lookup) and Hookcheck
rerun 105 ok, 0 failed; nothing else changed between the two runs.

## 2026-12-07 — design stage 3, first part: the session's own memory churn (snapshots, encode, per-frame lists)

`tests/ChurnTest.cs` (new): allocations of the snapshot path in the fake game, with ceilings. Host 102 → 37 KB per player
per snapshot (the host's record of what a player holds no longer copies every unit with timed buffs: `Snapdelta.Merge`
with `carry: false` and `UnitSnapshot.BuffHours`, proved to make the same deltas over 300 snapshots), joined copy 70 →
60 KB, small Game message 3.2 → 2.4 KB (`Protocol.Encode` reuses a per-thread stream; `UnitSnapshot` lists not made for
copies). Game side (not compiled here): Healthtrig drain, Lootwin sweep and statehash's round sweep make no list per
frame. Details in docs/design/efficiency.md section 8. Tests: whole suite (offset 3000) 5830 ok, 0 failed.

## 2026-12-07 — entity table step S4: one keyed record stream (switch "recstream")

Phase 4 of `docs/research/players-architecture.md`, on top of S3 (#581). New game-free `src/Recordstream.cs`: `RecordHost` keeps records
(type, key, payload) and makes, per player, the changes since the last frame that player acknowledged (`rec.d`: s, b, r, x), a keyframe when
there is no usable base or every 30 s; players on the same base and frame share one encoded message (docs/design/efficiency.md's "one delta
per distinct ack baseline"). `RecordReplica` rebuilds the records on a joined copy, answers `rec.ack`, and asks `rec.key` when it lacks the
base. First user: the entity table (types o, p, g; `EntityTable.Rows` / `ReplaceFromRows`) goes as records instead of the whole `entity.table`
message every change and every 10 s. `Session.PutRecords` / `RecordsOf` let any part register state. Snapdelta (units, binary) is unchanged.
Switch `recstream` (both, must match; off: S2's whole-table message). `rec.d` and `rec.ack` count as periodic for the session recorder.
Tests: `RecordstreamTest` (deltas, lost messages, removals, SetType, sharing between players, missing base, drop, old base), `EntitiesTest` runs
the S2 checks over records and over the whole message. Whole suite 5906 ok, 0 failed (cloud). Never run in the game.

## 2026-12-07 — entity table step S3: one host check for every request about a character (switch "verbgate")

Phase 3 of `docs/research/players-architecture.md`, on top of S2 (#579). New game-free `src/Verbs.cs`: the requests a joined copy sends about one
character (castfix.ask, local.interact, players.stealth, players.weaponset, spellprep.book, toggles.set, turns.end; item.use, item.copy, levelup and
tbmore.delay have their own refusal) with the field that names the unit. With `verbgate` on (host), `Session.VerbGate` checks each before the game
layer sees it: the unit must be under the asker's control now (`AuthorityOf`, so a character the host plays for a player who left counts as the
host's). A refused one is not handed to the game, the player gets a line saying why (`feedback.refused`, kind `verb`; none for the two background
ones, castfix.ask and players.weaponset), and a tracked request (Hostask key/req) gets `req.ack` with ok=0 at once. Verbs with their own refusal are
only counted (`VerbsCounted`) and passed on. Before: five of these were refused silently on the host. The game handlers' own checks stay as a
backstop. Tests: `VerbsTest` 23 ok (rules; three players with the gate on and off). Whole suite 5873 ok, 0 failed (cloud). Never run in the game.

## 2026-12-07 — entity table step S2: the host's table on every copy; a player who leaves keeps their characters (switch "entitytable")

Phase 2 of `docs/research/players-architecture.md` (S1b folded in). With `entitytable` on (both copies, on by default as every opt-in):
- A player who leaves keeps their characters on the host's table; the host is granted control ("left") instead of taking them over. `OwnerOf`
  now answers who controls a unit (grant, else owner), so every caller sees the host for those characters as before; the new `HomeOf` answers
  whose they are, `GrantReasonOf` why someone else plays them. The rejoin hand-back, the host's `Assign`, and a campaign switch clear the grant.
  `_departed` and the party-memory files are unchanged (they still decide who gets what back).
- The host sends its table (`entity.table`: owners, summon links, grants, version) when it changes (at most twice a second) and every 10 s;
  a joined copy keeps it as a replica for `HomeOf` and takes the host's summon links, so it knows a summon's player before anyone clicks it.
- Not changed: who may give orders, the Party message (it still carries who controls each character), the away rule (#378 stays a per-order
  route: a grant would also let the host's own clicks move an away player's character, which the owner did not decide).
Tests: whole suite 5850 ok, 0 failed (cloud). `EntitiesTest` 77 ok (wire round trip; three players with the switch on and off: summon known on a copy that never saw it, leave keeps
home and grant on the host and on the others' replicas, rejoin clears it, a host's reassignment while away is kept). `entity.table` counts as periodic for the session recorder (blackbox).
Never run in the game.

## 2026-12-07 — 0.9.5 release prepared (not cut)

Version 0.9.5 in `Info.json`; `CHANGELOG.md` (every change on `main` since 0.9.4, `55b5ca1`, grouped, with PR numbers);
`docs/release-notes-0.9.5.md` (draft notes, known limits, what the owner runs before the cut). No tag, no GitHub release: the
cut waits for the game run that tonight's automated run is to report on. Nothing new was run in the game; the notes say so.
`CONTEXT.md` version line updated. `docs/generated/codemap.md`: `tools/gen-docs.py` run on Linux rewrites four links
(`BotCombat.cs`, `BotMap.cs`) to the wrong case, because the cloud file system is case-sensitive; the committed file (made on
the Mac) is kept, so `gen-docs.py --check` reports it out of date here. Regenerate on the Mac before the cut.
Tests: whole suite in the cloud, `tools/test-quiet.sh`: 5692 ok, 0 failed before main moved (log in `local/test-logs/`); see the merge commit for the run after it.
## 2026-12-07 — run C: toggle abilities the host switches reach the other copies

Run C's state hash (round 29, confusion-cast, logs/statehash-*.txt on runs/runC): a toggle ability (09d742e8...) was
running on the host only ("IsRunning: host=true here=false", its buff copied to the joined copy without its parent
context). Thread "toggles" (#14) only sent a joined player's own clicks to the host; a toggle the host's AI switched for
a confused or away player's character, or the host's own player switched, never left the host. Now the host lists the
party's toggles once a second and sends each changed one ("toggles.state" with host=1; `src/Togglesync.cs`, tested in
`TogglesyncTest`); the others take it in both directions, except for a toggle their own player clicked in the last 2 s.
Not explained yet: a weapon enchantment (d8e1ebc1...) on the joined copy only in the same round; run D's files may
show whether it follows the toggle's buff. Fake game only; the bridge part is not compiled here.

## 2026-12-07 — design stage 2: the state hash in two tiers (owner's OK)

`src/Statetier.cs` (game-free) and `src/Game/GameBridge.StateHash.cs`: most rounds are quick (a few fields per item read
directly, no JSON; units: blueprint, damage, dead, level, experience, in game, buffs; quests, flags, inventory, stash by
content); only items whose quick sums differ go through the existing recheck, which serializes them. Every 4th round of a
section (per area) and forced rounds are deep as before, without items over 1.5 M characters last time unless forced
(host's list in `statehash.begin`). Fake benchmark: a 186-item area round's normalize-and-hash ~700 ms and ~570 MB
allocated against 0.1 ms and 21 KB quick. **Game part not compiled here**: build on the Mac first. The switch's
default is the other thread's (PR 564). Tests: whole suite (offset 3000) on main at 7861236 + this change: 5746 ok, 0 failed.

## 2026-12-07 - #530: session test for "arrival swallowed while not let in" (candidate 1 of #68)
- Added `tests/ArrivalgapTest.cs`: client in a loading screen, host's Welcome delayed 3 s by a LagTransport, client comes
  into the game before the Welcome. Result: it passes. The host's hand-over clears, so candidate 1 is not a bug in the
  fake-game suite (the host's save send makes the client load again, and that arrival is seen). No code changed.
- Ran: whole suite `tools/test-quiet.sh`, 5735 ok, 0 failed. Fake game only, not a run in the game.

## 2026-12-07 — #310: a joined player's party screen says the host picks

The request path (#430 step 2, "partyask") was already on main: a joined player's confirm is a request the host takes
or refuses. What was missing was any word on player 2's story-opened screen (Oleg's pick, a recruit into a full party).
Now `AfterGroupScreenShow(true)` on a welcomed joined copy with "partyask" on shows one line through `LocalRefuseShow`
(`Partyask.ScreenLine`: the host picks the party for this scene; your pick is sent as a suggestion). Game-free rule
`Partyask.ShowScreenLine` and two checks in `tests/PartyaskTest.cs`. No new hook. Full suite: 5732 ok, 0 failed.
**Not run in the game**: the line's look and timing on a real story screen are unseen; `tests/scenarios/party-change.txt`
(`party-screen open` on both copies) is the run to watch for it. The screen is still shown on both copies (the issue's
"close it when the host's closes" is not done).

## 2026-12-07 - #351 gap: "Coop solo backup" saves also kept out of Steam Cloud (switch "cloudskip")

Confirmed on main: `cloudskip` (default on) skips upload/delete of "Coop sync" saves for real players and everything on test copies (`cloudoff`). One gap found: the solo backup save ("Coop solo backup", `src/Solobackup.cs`), also mod-made and multi-MB, was still uploaded and could push old real saves out. `Cloudskip.SkipSave` now matches it by name or file name (`Solobackup.IsBackupName/IsBackupFileName`); players' own saves stay with the game. Tests: 4 new checks in `CloudskipTest`. Whole suite (cloud, Mono): 5734 ok, 0 failed. Not run in the game; no hook changed, so the hook list needs no regeneration.

## 2026-12-07 — entity table, step S1 of the players-architecture research (`src/Entities.cs`)

First spike of `docs/research/players-architecture.md` (PR #562). New game-free `EntityTable`: per unit an owner, a summoner (parent), an
authority grant and an epoch, with a table version. `Session` now keeps ownership and summons in it (`_owners` and `_summoners` are gone);
`OwnerOf` resolves through it, and the new `AuthorityOf` (grant, else owner) is what the order and equipment checks ask. S1 sets no grants,
so authority is ownership and behaviour is unchanged except two fixes under the existing switch `summonowner`: past 256 summons only the
oldest link is forgotten (the old list was cleared whole), and a summon's summon follows the chain up (8 links at most). Not done in S1, on
purpose: the leave, rejoin and away (#378) rules still change ownership as before; `_departed` is tied to the per-campaign party memory
files (identity keyed), so moving it onto grants is its own step.
Tests: new `EntitiesTest` (table rules; a host and three players over PartyHub: copies agree on the party digest, a summon chain is ordered
by its player and accepted by the host, drop and rejoin keep every copy in agreement). Bot actions `owners`, `owners-summon`,
`owners-expect` (`src/Game/GameBridge.Entities.cs`, **not compiled here**: no game dlls in the cloud) and scenario `owner-table` (never run
in the game). Run line: `scenarios: owner-table`. Whole suite 5736 ok, 0 failed (cloud, offset 8000).


## 2026-12-07 - Flaky and slow scenario review (cloud, from runs A, B, C)

Result files carried no timing, so "slow" was judged from scripted `wait` totals and retry use. PR 561 had already
moved `buffparams` and `roundsave` to a spawned enemy and fixed the `buff-params` unit lookup; nothing of mine was
needed there (rebased, theirs kept).
- **Retry use in passing runs:** only `pit-count` (5 of 10 tries) and `crowd-wave-tick` (29 of 75) used more than a
  third of their window; no window needs widening. party-ask:32 (3 fails in A and B) passed in C after #545.
- **Slowest by scripted waits (s):** save-delta 135, kingdom-day 120, kingdom-screen 115, pause-load 100,
  save-load-cross 97, kingdom 95, solo-backup 93, save-parts 90, quest-deadline 85; mostly saves and loads that need
  the time, so no wait was trimmed without data.
- **New:** the result file now has a `SCENARIOTIME <name>: <n> s` line per scenario (first to last answer, waits and
  retries included), after the SCENARIO lines. Next run: trim from those numbers.
- Tests: whole suite run before the rebase (5692 ok); rerun after, see the commit.

## 2026-12-07 — statehash: a dead unit's prone time and fatigue's clock are not compared (run C)

Run C's 119 differing area items (logs/statehash-*.txt, on branch runs/runC): every one rechecked was a dead spawned
kobold differing only in `State.Prone.Duration` (the time it has lain there, counted by each copy: 3666 s against
3654 s); the party differed in `UnitPartWeariness.LastStackTime`. Neither is compared any more
(`StateHashRules.DropUnder("Prone", "Duration")`, `Drop("LastStackTime")`; `StateHashTest.RunC`). Still reported and
worth a look: in confusion-cast the party had a weapon enchantment on the joined copy only and an activatable ability
running on the host only (round 29). The default-off part of this branch was dropped: #564 did it. Fake game only.

## 2026-12-07 — save pieces are read in place on receive (frame cost, run C `session.messages`)

`Protocol.Decode` copied each 256 KB SaveChunk piece out of the packet (`ReadBytes`) before the file write. Now
`Session` uses `Protocol.DecodeSaveChunkView` for that type: `Message.Bytes` is the packet, the piece is
`Bytes[BytesOffset, BytesOffset + BytesCount)` (`PieceLength`); `Decode` and every other reader are unchanged
(`BytesCount` -1 = the whole array). It refuses what Decode refuses. Saves one 256 KB array per chunk (about 100 chunks
a minute during a transfer); with the TCP buffer reuse in #558 the receive of a chunk is down from four or five
save-sized arrays to two (the transport's `ToArray` stays). New checks in `LifeTest`. Ran: whole suite, see the PR.
Not run in the game.

## 2026-12-07 — state hash off by default (owner's choice), every 5 minutes when on

Run C (every opt-in really on): `bridge.statehash` was the top line on both copies, 4-17 ms/frame, worst frames 1.2-3.9 s.
Its own cost line for an area round on the host: 185 items, 9.3 MB of JSON, serialize 5.7 s + normalize 4.7 s over 148
frames (29 s), longest single item (a Trap) 1174 ms. Items cannot be split, so the 4 ms frame budget cannot bound a
stall. Owner's choice (decision card): off unless asked for; the test scenarios switch it on themselves. New
`FeatureSwitches.D(...)`: an opt-in whose default is off (`Default = false`; safe mode and "all on" treat it like any
opt-in); `statehash` uses it. `ShIntervalSeconds` 60 -> 300 for when it is on. **An existing `switches.txt` that says
`statehash=on` (written since #552 writes every opt-in) keeps it on: set it off or delete the file.** Tests: statehash was
the model opt-in in `LoopbackTest`'s switch checks and in "every opt-in is on"; they use `rng` now, and a check says
statehash is the one default-off opt-in. Ran: whole suite, see the PR. Game side only stub-compiled; not run in the game.

## 2026-12-07 — design for a lighter mod (docs/design/efficiency.md) and its stage 1: one planner for periodic steps

Read run C (branch `runs/runC`) against the code: the multi-second frames are the collector (heap growth 2.55 GB host /
2.21 GB client in the 15-minute soak, 4x run B), `statehash` is most of the average (4-17 ms/frame, ~9 MB of JSON per
area round), saves make the worst frames around loads. The page ranks eight architecture changes (statehash in two
tiers, an allocation pass, one planner, shared unit/party views, saves on a worker, message records, a diagnostics
profile, snapshots by baseline) and stages them with targets for the next soaks. Micro-fixes stay in speed.md (other thread).
Stage 1 built: `src/Cadence.cs` (game-free) plans the host's snapshot step (heavy) and the belongings step (deferrable)
in `Session.Update`; a deferrable step waits one short frame instead of sharing it, run counts unchanged.
Fake benchmark (`CadenceTest`): frames holding both steps 351 -> 0 in 15 min at 8 fps, worst of the two 8.9 -> 5.4 ms.
Not run in the game. Tests: whole suite (offset 3000) 5700 ok, 0 failed.

## 2026-12-07 — run C: scenario fixes (buffparams, roundsave) and spawn steps for four skipped scenarios

- buffparams: Sleep cast at Linzi never landed, while savebuff's Sleep at a spawned kobold did: Sleep takes enemies
  only. roundsave: "HoldPerson cannot be aimed at Linzi (targets self/enemies)". Both now cast (DC 60) at an enemy
  the host spawns, as savebuff does; `buff-params` takes a party index or "spawned" (it said "no unit 1").
- dialog-check-decide: no plain conversation holds a skill check ("0 check-talker unit blueprint(s)"). A check-talker
  now only needs a check; plain ones come first (`Botpick.PlainFirst`, tested), and the scenario backs the host up
  first and loads that backup at the end.
- dialog-reward: new host action `go-near-container` (party 3 m from the area's nearest container, empty or not;
  "skip:" when none) before fill-container; the "needs: container 40" line is gone.
- facing: spawns a neutral plain talker 8 m away first. itemstate: `H give cheapest wand` first.
Fake game only; the new and changed bridge code is not compiled here.

## 2026-12-07 — run C: player 2's game-over screen stays; quest-deadline no longer ends the host's game

party-wipe (run C on 7a1b94e): the joined copy showed the host's game over ("game over shown here 2 time(s)") but was
in mode Default 46 s later. Cause: the older fallback in `GameBridge.Tick` asks a copy on its own game-over screen for
the host's save once a minute, so it loaded the host's save at once and left the screen it had just shown, and then
showed it again. Now `Showgameover.AskHostSave` (game-free, tested) asks only while the host plays on; while the host's
game is over too, the copy waits for the host to load a save (as #532 says).
quest-deadline: "objective-start any" took `05_DoomCounter_long` (CursedKing), a doom counter; its fail most likely
ended the host's game (the client asked for a save for "gameover" twice), so `C gameover-try` was rightly not refused
and ended player 2's game. `Questclock.PickToStart` now takes a doom counter only when nothing else fits, and
`gameover-try` answers "skip:" (without running) while the host's game is over. Also: the stub build lacked
`ShowGameOverTick` (an `#else` was missing). Fake game only.

## 2026-12-07 — run C: items.state differed for good (host 3, client 4); the failed check now names the items

Run C on 7a1b94e: from confusion-cast on, every state check failed on `items.state: host=3:08642dbd here=4:623f91e4`
(confusion-cast, stealth, party-ai-p2), so the joined copy held one item with a state the host's item lacked, and the
copy's once-a-second correction (`ItemstateApply`) never removed it. The only state it cannot take back is
identification ("left identified (the game has no way back)"). Suspected cause, not confirmed (the run's excerpts hold
no item lines): `AllowIdentifyRoll` let a joined copy roll identification while `ApplyingRemote`, i.e. while it ran
the host's order or copied the host's change (two catch-ups were applied in confusion-cast); a success there and a
failure on the host leaves the item identified on the joined copy only. Now a welcomed joined copy never rolls
identification (the host's `local.ident` brings every one it makes), and such stopped rolls are counted.
New bot action `itemstate-diff` (client: the groups that differ from the host's last list, by item name; host: its
own list), and a failed state check whose report names `items.state` carries its answer (`TestBot.DiffDetails`), so
the next run shows which item it is. Fake game only (`BotTest` checks the detail); the bridge part is not compiled here.

## 2026-12-07 — scenarios for the kingdom, world-map travel and camping on the chapter-2 fixture, and rng-gens

Four new scenario files, no code: `ch2-map-travel` (map-travel's journey on the `ch2-kingdom` fixture), `ch2-camp-rest`
(camp jobs, the night's forced encounter roll and the healers' spells on the fixture), `ch2-kingdom-events` (backup,
advisors, a started event, assign, three days, resolve; the joined copy watches), and `rng-gens` (issue #6: the generator
log of the `rng` switch, loot after a spawn fight and the camp roll, `rng-gens-expect`; the missing scenario file). All
use the existing bot actions and `# fixture:` header; the ch2 ones end by loading the fixture again. Whole suite run in
the cloud against the fake game (see the commit). **Nothing ran in the game**; they need the "Coop fixture ch2-kingdom"
save on the host test copy and SKIP without it. Scenarios still to build from the coverage plan: mid-cutscene chapter
switch, late mythic level-up.

## 2026-12-07 — chapter fixtures: the first jump mechanism and one chapter-2 scenario

Plan and coverage matrix in `docs/research/chapter-coverage.md` (four research passes; chapter names, the Kingmaker cheat
list and the community-save terms are **unverified**, web pages were partly unreachable). Built: `src/Fixture.cs` (game-free:
tag rule, newest save of a tag, chapter answer, `# fixture: <tag> [chapter N]` header), the header in `TestBot.Expand`
(load, wait, check the chapter; a copy without the save SKIPs the whole scenario), `tests/FixtureTest.cs` (rule + two copies
against fake games: loads, skips, bad header fails), bot actions `fixture-save`, `fixture-load`, `fixture-chapter`, `fixture-list` in
`src/Game/GameBridge.BotFixture.cs`, scenario `ch2-kingdom-day`. **The game part was not compiled (no game libraries in the
cloud) and nothing ran in the game**: build on the Mac first. A fixture is a save named "Coop fixture <tag>" in the test
copy's save folder; never committed. Whole suite: see the commit message.
## 2026-12-07 — three small speed items, stacked on #556

(1) `TbmoreAllowBrain` builds its note text only when the 30 s rate limit lets the note out (`TurnsNoteDue`); game side,
stub-compiled only. (2) `Snapdelta.Make` keeps the base frame's slot map (one dictionary per base instead of per
player and snapshot); new checks in `SnapdeltaTest`. (3) TCP receive loop reuses its slice buffer and its bulk stream
(a save chunk was a new slice array, a doubling stream, a copy, and `Decode` copied again: about 4-5 arrays of 256 KB).
`docs/research/speed.md` has the receive path section and what was left out and why. Ran: whole suite 5682 ok, 0 failed
(before the doc edit). Not run in the game.

## 2026-12-07 — three small sync holes: item enchantments (#546), journal redraw (#547), companion influence report (#548)

Each its own commit, rule in a game-free file with tests, thin game part, opt-in switch, scenario. **None of it ran in the game, and the
game parts were not compiled** (the cloud has no game libraries): build with `tools/build-mcs.sh` on the Mac first and fix what the compiler says.
- `itemenchant` (#546, `src/Itemenchant.cs`): enchantments beyond the blueprint's travel as `en=guid+guid` in the item state; the joined copy adds
  the ones it lacks, never removes (a buff's may be one). `ItemEntity.AddEnchantment`, `ItemEnchantment.IsTemporary`, the enchantment blueprint
  lookup are guesses found by name through reflection (soft, so not in the hook list yet: after a run shows them right, make them direct calls and run
  `tools/regen.sh`). Scenario `item-enchant`.
- `journalrefresh` (#547, `src/Journalrefresh.cs`): after `RepairQuests`, an open journal is told to redraw once (IFullScreenUIHandler with
  "Journal", a guess). Scenario `journal-refresh` (bot actions `journal-break`, `journalrefresh-stats`).
- `influencecheck` (#548, `src/Influencecheck.cs`): digest key `info.companions.influence`, report only; where the figure lives is unknown, so the
  first look logs what it found by name (members and flags named like influence). Scenario `influence-check`. Repair only after a run shows a difference.
- BlackboxTest: its byte counts no longer cross a segment header (the header holds the switch list and grows with each switch).
- Also written: `docs/research/installer-nonwindows.md` (research items for macOS, Linux, Proton, Steam Deck; the Windows installer is skipped on purpose).
Tests: whole suite (offset 6000) after the last code commit: see the commit line of the pull request. `questclock`'s "opt-in, on by default" check fails
in some orders (it also does with main alone in `Hookcheck Questclock`); the FeatureSwitches.Load fix in another thread should cure it.
Run line for the owner: `scenarios: item-enchant, journal-refresh, influence-check`. Not done: the 0.9.5 cut (waits for a passing game run); player 2 keeping the backup save is not part of this change.

## 2026-12-07 — opt-in switches really default on (follow-up to #523)

#523 made every opt-in start on (`O()` sets `On = true`), but `FeatureSwitches.Load` still turned every opt-in off
before reading `switches.txt`, and `Format` wrote only the opt-ins that were on. So in the game a copy with no
`switches.txt`, or one written before #523, ran with every opt-in off. Now: `FeatureInfo.Default` (true), `Load`
gives every switch its default before reading the file, `Format` writes `name=on|off` for every opt-in,
`ResetToDefaults()` for tests. Tests that asserted "opt-in, off by default" now assert on by default; tests of
behaviour with a switch off set it off themselves; suites that restored an opt-in to off now restore it on
(Hookcheck resets to defaults after its safe-mode checks). Two Life checks now pin their switch off because they
measure the old path: the #258 slow-link fight (whole snapshots; with `snapdelta` on they are small deltas) and
savestream (streamed whole file; with `savedelta` on, the host reads the save into memory in one frame: about 20 MB
and 200 ms in that frame for a 20 MB save in the fake game). That cost of `savedelta` is not new but now applies by
default: worth a look before a long game run. Fake game only; nothing run in the game.
Run B (deleted `switches.txt`): likely ran with every opt-in off except those a scenario switched on itself; see the PR.

## 2026-12-07 — #550: a backup save of player 2's solo play before the host's save replaces it (switch "solobackup")

After the host drops, player 2 plays on alone; on rejoin the host's save is loaded and that play was lost silently. Owner's
call: no host migration, just keep a backup and say where it is. New `src/Solobackup.cs` (rule, game-free,
`tests/SolobackupTest.cs`) and a `SoloBackup*` section in `src/Session.cs`: `LoseHost` (after a joined session) starts counting
the seconds this copy is in a game while not joined; when the host's save is stored and about to be auto-loaded and 20 s or more
were played alone, the load waits (`LoadHostSaveNow` was cut out of the save-received code to be called later), this copy makes a
co-op save (`BeginSave`), names the file in the mod window (`SoloBackupNotice`, `Main`) and the log, then loads the host's save. No
moment to save within 20 s: it loads anyway and the window says no backup was made. Switch `solobackup` (client, on by default).
Bot actions `solo-gap`, `solo-mark`, `solo-report` and scenario `tests/scenarios/solo-backup.txt` for the next game run
(**never run in the game**; the bot actions were not compiled against the game here). The backup is saved under its own name "Coop solo backup" (`IBackupGame`, `src/Game/GameBridge.Solobackup.cs`), which the "Coop sync" tidy-up (`CoopSaveRules`) does not match, so it is never removed by it; its own tidy-up keeps the newest 3 (`Solobackup.ToRemove`, run when the next backup starts, ledger `solo-backups-made.txt`). The game part was not compiled here (no game dlls).
Tests: `SolobackupTest` 40 ok (incl. the two tidy-ups leaving each other alone); whole suite 5605 ok, 1 failed: `[questclock] 'questclock' is an opt-in switch` fails only in the
whole run (passes alone); the unchanged base fails the same check in a whole run (5573 ok, 1 failed), so it is not from this change (the FeatureSwitches.Load fix is in another thread).

## 2026-12-07 — speed research and client save receive: one hash instead of three (frame cost, step 5)

`docs/research/speed.md`: ranked findings from five read-only code reviews (nothing measured; the review of the receive
path returned no report and is still open). First safe item done: on the joined copy a parts save was hashed three
times in the frame `SaveEnd` arrives (the kept copy before the rebuild, the rebuilt save, then the stored save again in
`KeepPartsBase`, which also read the file again). The kept copy's hash is now remembered when it is stored
(`_partsBaseSha`) and passed to `SaveDelta.Rebuild` (new overload; the old one stays), and `KeepPartsBase` takes the
rebuilt bytes and their verified hash. About 370 ms and one save-sized read less per save on a 20 MB save (estimate from
185 ms per 20 MB hashed). A kept file damaged after it was stored is still never accepted: the rebuilt save's hash is
checked against the host's (new checks in `SaveDeltaTest`; only the reason text differs). Ran: whole suite (see the
commit). Not run in the game.

## 2026-12-06 — game run B: party-ask and savebuff changed again

Run B (results on branch `runs/runB`) passed every run A fix but two. **party-ask**: the game refused the host's confirm
with Linzi taken out too, so every pick that left this party of three with two was refused (why is a guess). The host
now brings the newcomer back from the reserve: `pick` also sets `{name.name}`, and `party-screen toggle` looks in
`Player.RemoteCompanions` (that the screen takes a reserve member this way is a guess). **savebuff**: Linzi never slept
either, and the joined copy never ran a save branch. GUESSED: Sleep stops at 4 hit dice. The victim is now the
spawned test kobold, named `spawned` in `ability-use` and `ability-buffs`. dialog-check-decide and quest-deadline
skipped in run B (no talker within 300 m; no started objective with a deadline): see the thread for options.

Tests: BotTest and WiringTest (named suites), stub type-check build of `src/Game`, and the whole suite once:
5386 ok, 0 failed; after merging main, 5554 ok, 0 failed (main's QuestclockTest check of q.On depended on
the suites' order: HookcheckTest's safe mode leaves opt-ins off, which many later suites rely on; the check no longer
reads On). Not run in the game.

## 2026-12-07 — #330 items 5, 7, 8 (3 skipped)

Items 5 and 7 were already done on main (PLAYING.md says cheat or tweak mods go on the host's copy only; FIRST-SESSION.md
says to set the same custom difficulty on both computers); no change. Item 8: when the host's save has not brought the joined
copy back into a game (the check in `Session.PhaseFrameEnd`: 30 s without a loading screen, or 600 s), and the newest Check
before playing holds both copies' "bp" facts and they differ, the copy logs and adds to the warnings "The host's save did not load
here - game content differs (see Check before playing)" (`ContentRules.LoadTimeoutNote`, `Session.ContentFacts` set by
`PrecheckExchange`; `tests/ContentloadTest.cs`). Without a check run nothing new is said. Item 3 skipped: it reads the game's
`TimeScaleInPlayerTurn` / `TimeScaleInNonPlayerTurn` settings, which the mod has never touched (a new game member, not allowed
this round). Fake game only; the wording on screen is not seen in the game.

## 2026-12-06 — save parts: the new save is hashed once, not twice (frame cost, step 4)

On the host with "savedelta" on, `PartsPlan` read the whole save, took its SHA-256, and then `SaveDelta.BuildParts`
took the SHA-256 of the same bytes again, all in the frame the save was ready. Measured here on Mono: 20 MB hashes in
about 185 ms, so the hitch was about 370 ms of hashing plus the reads. `BuildParts` now takes the hash the caller has
(an overload; the old signature stays); the payload is byte for byte the same (new check in `SaveDeltaTest`). Ran:
whole suite, see the commit. **Not done:** the one hash that remains (about 185 ms for 20 MB), the read, and the
zip directory work still run in one frame. Spreading them over frames means `SendSaveFileAs` queues its messages in a
later frame, and its seven callers (handoff, fallback, resend, ready save) assume `_saveQueue` is filled when it
returns: a "preparing" stage with its own guard is needed, which is a design step for the owner. Not run in the game.

## 2026-12-06 — #397: check that the loading limits follow the measured loads, test the hang

Found on checking: #397's proposed change is already on main since 0.9.1 (#462: `src/Loadlimit.cs`, switch "loadscale",
keep-alive key "ld", `Loads.Scale(...)` on the player-lost, host-lost, loading-pause, await-ready and Steam silent-peer limits, wording in
the mod window). Nothing in the protocol changes: "ld" is an extra key old copies ignore. What was missing from the issue's
"How to verify" was a load that hangs for ever: added `LoadlimitTest.Hang` (a 927 s load raises the limit to the ceiling, 1800 s; a silent loading
player is waited for at 1700 s and dropped past 1800 s). Fake game only; the issue keeps `needs-game-test` (late-save load times never measured).
Tests: `COOP_TEST_PORT_OFFSET=8000 tools/test-quiet.sh Loadlimit` 32 ok; whole suite once (line in the commit).

## 2026-12-06 — #327: switch "lobbysearch" for the reconnect's lobby search

The lobby search itself (host puts its id in lobby data `hostid`; `P2PRejoin.Next` calls `SearchLobby` when the host's presence names no other lobby; `SteamBackend.LobbyOfHost`) was already on main (PR #496). This step adds what was missing: `FeatureSwitches.LobbySearch` ("lobbysearch", client, default on like the other former opt-ins) and `P2PRejoin.SearchEnabled`, wired in `Main` (`LobbySearchOn`); with it off the reconnect never searches. Tests in `tests/P2PTest.cs` (switch off: no search; the switch exists). No wait-for-presence-callback was added: `Next` runs once per reconnect attempt and `FriendLobby` re-requests the presence each time, so an answer that arrives late is read by the next attempt. Not run in the game: whether Steam answers a non-friend's presence after the shared lobby is gone, and whether `RequestLobbyList` with the `hostid`/`mod` filters finds a public lobby (needs the two-account public run of `steam-lobby-recreate`, checklist 0.8.5 item C3 in #151; Steam API calls `RequestLobbyList`, `AddRequestLobbyListStringFilter`, `GetLobbyByIndex`, `GetLobbyData` are Steamworks, not in game-members.md).

## 2026-12-06 — #351 step 2: the mod's "Coop sync" saves kept out of Steam Cloud (switch "cloudskip")

New `src/Cloudskip.cs` (rule, game-free, `tests/CloudskipTest.cs`), `src/Game/GameBridge.Cloudskip.cs` (thin), hooks in
`Main.InstallCloudskipHooks` (Safely): prefixes on `SteamSavesReplicator.RegisterSave(SaveInfo)`, `DeleteSave(SaveInfo)`
and `PullUpdates()` skip a "Coop sync" save (name or file name as `CoopSaveRules`), and everything on a test copy
(`CloudoffTestCopy`, from the cloudoff part). Switch `cloudskip` (opt-in list, both copies). Not run in the game. Not
verified here: the type's namespace (guessed `Kingmaker.EntitySystem.Persistence`, fallback search by name), the
parameter name (taken as `__0`), `PullUpdates()` signature. The hook list is NOT regenerated (needs the game's dlls):
run `tools/regen.sh "<Managed>"` on the Mac; until then the `hookcheck` check "the hook list knows every hook" fails.
Suite (offset 2000): 5382 ok, 2 failed (that check, and a pause check "a player's pause made during the loading pause"
that this change does not touch).
## 2026-12-06 — spell random picks leave buffs to the host; health triggers on the decision channel (#370, #387, #433 step 6)

Found at the start: the three designs (#433, #430, #436) and the player 2 control fixes (#445 `summonowner`, #378
`owneraway`) were already built and merged; they wait for game run A, not for code. Built this round (fake-game tests
only, nothing ran in the game):
- `savebuffhost` also covers random picks in spells: hooks on `ContextActionRandomize`, `ContextActionOnRandomTargetsAround`
  and `ContextActionOnRandomAreaTarget` count a random depth; inside it a joined copy leaves every buff change to the
  host (caster included) for a target whose buffs the corrections carry. Types found with `Assembly.GetType` (namespace
  guessed, NOTES.md). `savebuff-state` reports how many were in a random pick.
- Host-decisions step 6: health and damage trigger firings go on the channel (domain `trigger`); the joined copy drains
  them each frame (`DecisionStore.ReadySubjects`), so a stale firing (before its load) or a duplicate never runs, and one
  from after a save it is about to load waits. The old `trigger.fired` topic is ignored with a log line.
- Step 7 (confusion) left out on purpose: its message is resent latest state. The design doc's status says so.
Whole suite: 5372 ok, 1 failed: the hook list does not know the three new hooks yet (`tools/regen.sh` needs the game's
dlls; run on the Mac). Needs in-game: `savebuff` and a random-target spell with `savebuffhost` on; `healthtrig` boss wave.

## 2026-12-06 — conversation rewards no longer counted twice (#538, switch `rewardhost`)

Question from the research thread: do a conversation's rewards (gold, items, XP, party rest) double on player 2,
since they run on every copy with no switch? Read in the code and reproduced against the fake game:

- **Items and gold: yes, when matching loot lies nearby.** The totals are the host's, but player 2's belongings tick
  (`Session.SyncBelongingsTick`) took the reward for a pick-up made there and sent `LootTake`; the host then took the
  same items and coins out of any container or body in the area (`TakeLoot`/`TakeGold`). `RewardhostTest` with the
  switch off: a 50 gold + 1 ring reward ends at +100 gold and 2 rings on both copies, and the chest is emptied.
- **Experience: no.** Player 2 never reports experience; a surplus there is set back to the host's figure.
  **Party rest:** copied from the host's rest as before.

Fix: switch `rewardhost` (on by default, joined copy). A prefix/postfix on `ActionList.Run()` marks the outermost
list; out of combat, player 2 measures the party's belongings around it and `Session.NoteScriptedGain` leaves the
gain out of the next pick-up report (a real pick-up beside it is still reported) and keeps it for the usual 4 s.
Not routed through the host-decisions channel: the totals are already the host's and the double came only from the
echo. New: `src/Rewardhost.cs`, `src/Game/GameBridge.Rewardhost.cs` (bot actions `reward`, `reward-stats`),
`tests/RewardhostTest.cs`, scenario `dialog-reward` (run A checklist row 6c, HANDOFF next round 4b). The hook line in
`hooks/hooks-2.1.7b.txt` was written by hand from the existing `ActionList::Run()` lines (same method, same
fingerprint); `tools/hook-inventory/inventory.txt` was not remade (needs the game's dlls): the next
`tools/build-mcs.sh` on the Mac remakes both.

Tests (cloud, Mono): whole suite 5398 ok, 0 failed (`tools/test-quiet.sh`); stub type-check build with `COOP_STUBS` shows only the usual Steam
errors. Real build, coretypes and hook inventory not run. **Nothing here has run in the game.**

## 2026-12-06 — game over shown to player 2 (issue #532, switch `showgameover`)

On a party wipe a joined copy never showed game over: its own check is off (`AllowGameOverCheck`, no switch) and the
host's screen reached it only as a notice ("your copy plays on by design"). Now the host decides and every copy shows
it: a welcomed joined copy that hears a `gameover*` activity from the host calls `Player.GameOver(reason)` with the
host's reason, once per game over (re-armed when the host leaves the screen). Rule `src/Showgameover.cs`, test
`tests/ShowgameoverTest.cs`, game part `src/Game/GameBridge.Showgameover.cs` (called from `ActivityTick`), switch
`showgameover` (client, on by default). The `other` end screen is not copied. `party-wipe` now also checks
`C mode-check GameOver` and the new bot step `C game-over-shown`; it is in Game run B (HANDOFF).
**Not run in the game**: `Player.GameOver` called from a joined copy, and what its ForImport save does there, are
guesses (NOTES unchanged). Also fixed a stale Questclock test (it still expected `questclock` off by default).
Tests: whole suite 5384 ok, 3 failed (two #54 scenario-name checks for showgameover, one stale Questclock check); fixed, those suites rerun: 181 ok, 0 failed.

## 2026-12-06 — "facing": standing units face the host's way (#324 item 5)

Issue #324's items 1 (ends: `buffends`; caster: `buffparams`) and 3 (`fizzlehost`) were already fixed; 2 (combat end)
and 4 (negative levels) are measured and wait for game data; the rank part of item 1 waits for game data too (#517).
Item 5 needed no game data: the snapshot never carried orientation, so a standing unit could face differently on the
two copies (looks only; flanking is the host's).

- `src/Facing.cs` (game-free): one byte per standing living unit (256 steps) in an optional tagged block at the very
  end of a keyframe (after the keyframe number, so an older reader keeps its number) and the delta field
  `Snapdelta.FFacing`. A joined copy turns a unit when host and here differ by more than 20 degrees in two snapshots
  in a row, at most once a second per unit, never its own characters, a unit with a running order, one the motion
  part follows, while paused, in turn-based combat or outside the normal mode.
- `src/Game/GameBridge.Facing.cs`: the host reads `Orientation`; the joined copy sets `DesiredOrientation` (as the
  motion part does to face a target). Bot action `facing [reset | need N | turn DEGREES]`; scenario
  `tests/scenarios/facing.txt` (`scenarios: facing` on the Oleg's save).
- Switch `facing` in the opt-in list (so on by default like the others since 2026-12-06), not must-match: the host
  sends when on, a joined copy follows when on. No hook, no reflection lookup.

Tests (cloud container, Mono from Ubuntu): new `FacingTest` (angles, keyframe and delta wire, follower rule, switch;
two mutation twins, both caught), named suites Snapdelta, Motion, Bot; whole suite 5408 ok, 0 failed (before the bot action and scenario were added; BotTest and FacingTest rerun after them: 181 ok, 0 failed). A stub
type-check of `src/Game` (`-d:COOP_STUBS`) compiles apart from the known Main/Steam references; the real build and
coretypes need the game's dlls (owner's Mac). **Nothing here has run in the game.**

## 2026-12-06 — scenarios for default-on switches without one, part 1 (#535)

Three scenarios and two suites, written in the cloud, **none run in the game**:
- `reports` (rng, statehash, framecost, autonomy, saveasks, settle, quietsample), `itemstate` (a charged item named
  like "Wand"; the charge actions now answer `skip:` instead of `fail:` when the party has none), `portraits`.
  BotTest's `NoScenarioYet` lost those seven names. saveasks has no action: its counts are read by eye.
- `VisibleholdTest` and `PausedeathTest` (the rule files had no suite of their own).
- HANDOFF: "Game run C" lists the new scenarios and eleven older ones that no run list named (prone, stealth,
  confusion x3, script-roll, script-move-p2, mirror, cutscene, book-event, copy-scroll).
Part 2 (same PR, own commit): scenarios `buffparams`, `roundsave` (Sleep and Hold Person by guessed names, as savebuff)
and `script-lists` (scriptunits and hostlists counters only; nothing makes a script run). healthtrig waits for #527.
Both names left `NoScenarioYet`; whole suite rerun, see the commit.

Tests: whole suite 5394 ok, 0 failed (Mono from Ubuntu, installed with the standing permission). No game dlls: the
real build was not run, the changed game line is a string only.

## 2026-12-06 — party screen checks driven by the bot (#446, #447; scenarios only, not run in the game)

Game run A could not check #446/#447 without a person at the party screen; the bot already opens, toggles and confirms
the screen on both copies, so what was missing was assertions that do not read log lines. `src/Partyasktally.cs` counts
what the party-ask path did (host took/refused/done sent; joined answer taken/refused/done applied; whole saves asked
for); bot actions `party-ask-mark` and `party-ask-report <name[=N|>=N]> [why:<text>]` read it (GameBridge.Players.cs
notes, GameBridge.BotParty.cs answers). `party-ask` now asserts from state; new `party-ask-save` (the confirm lands in
the host's quicksave: held, taken late, same party, no save asked for) and `party-ask-out` (the confirm lands while the
host loads: refusal "not in a game"). AGENTS.md: standing OK to install Mono in a cloud container. Tests: Partyasktally,
Partyask, Bot suites ok; whole suite 5360 ok, 0 failed (tools/test-quiet.sh, 597 s). Unverified in the game: the game part compiles only on the Mac, the
action names and the scenarios' timings.

## 2026-12-06 — link loss in a fight and a conversation, 3 and 4 joined players (#537)

- New `tests/LinklossTest.cs` (host + 3-4 players over PartyHub, no ports): link cut with an order on the wire while the
  host cannot save (fight), a newcomer cut while the host waits for a quiet moment (conversation), two cuts in one
  frame with the returns in the other order, the pauser cut, all players cut. All hold except one bug, fixed:
- **Bug (fake game):** a save due only for a newcomer's join (or urgent resync) was still made when the host could save
  again, after that newcomer had left, and sent to every player in step, who all loaded it for nobody. `RequestHandoff`
  now takes the player it is for; `DropPlayer` cancels a not-yet-started save asked for only by players who are gone
  (`Session._handoffFor`). Travel and other requests keep their save.
- Fuzzer: five character ids, 20 fixed seeds each at 3 and 4 players in the suite; 150 seeds each at 3 and 4 and 40 crowd
  seeds each were run once and held every oracle. Observed, not changed: a player who joins from the menu during a
  conversation makes the host save for everyone in step once it ends, even with a ready save (not link loss).
- Scenarios `link-cut-fight` and `link-cut-dialog` (client `soak-drop`). **Not run in the game.** Host migration out of scope.
- Ran: whole suite 5397 ok, 0 failed (before the scenario files; BotTest, BotpickTest, WiringTest, LinklossTest rerun
  with them: 228 ok). No game dlls here: real build, coretypes, hook inventory not run; no hook changed.

## 2026-12-06 — game run A on 0.9.4: causes of the failures, bot and scenario fixes

Run A (two copies, one Mac, TCP, bot-driven; results on branch `runs/runA-094`). Each failure was traced in the
result files, the log excerpts and the code. **None showed a co-op sync bug**: both copies stayed in step
(`expect-instep` passed throughout). The causes were in the bot, the scenarios or the test setup:

- **Missing scenario files** (fizzle, area-follow, host-turns, host-turns-swap, mercenary-ask): they were copied to
  the test copy by hand. `tools/build-mcs.sh` and `KingmakerCoop.csproj` now build every `tests/scenarios/*.txt` into
  the DLL; the bot runs the built-in file and uses a folder file only for a name the DLL does not carry (a differing
  folder copy is logged). The step texts in the results matched the repository's files, so no old copy ran.
- **repair-levels**: `storyfix-done` read the session's counters, and repair-party had already repaired levels once,
  so it passed before this scenario's repair ran. The counts are now marked at each scenario's start
  (`Storyfix.Counts.Mark/SinceMark`). That the level was repaired a little later is a guess (METRICS, instep).
- **party-ask #495**: the host's own pick toggled Tartuccio out, the game kept the party screen open, and
  `party-screen go` still said ok. It now fails with the reason; the scenario picks Linzi. Tartuccio being required
  there is a guess.
- **attack-agree**: the spawn checks ran before `H unpause`; the host adds a spawned unit only on an unpaused tick.
  Nine scenarios had that order; all unpause first now, and BotTest checks it (autopause-name keeps its order on
  purpose).
- **crowd-delta cleanup** (17 deaths not applied in 15 s) and through it **motion** and **click-feel**: the settle
  unpauses whenever the game is paused, a failure names its last look, earlier unapplied kills are waited for, and
  motion/click-feel start with `cleanup` and `crowd-count at-most 0` (new). Click-to-start now counts a unit that
  starts walking for move orders too (`Clickfeel.StateOf`); that the game never set IsStarted is a guess. Why the
  game did not apply the 17 deaths is not known.
- **savebuff**: the index-0 victim never slept even at DC 60 on both copies (also r92a); guessed elf immunity. The
  victim is now Linzi or Tartuccio. The switch itself was never reached, so nothing is known about it yet.
- **mercenary-ask**: `merc-turn {client} free` became `merc-turn Client bot free` and the action read "Client".
  Fixed (`Mercask.TurnName`).
- **host-turns-swap**: both copies on one Steam account share one who-controls-whom line (a known limit). The host now
  logs it and the turn steps answer `skip: ... share one account`; the scenarios need two accounts.
- **dialog-check-decide**: only a trader was near; `answer seek check` fell back to answer 0, which opened the trade
  window. Seek now skips when no answer leads there; dialog scenarios end with `end-dialog` and `close-trade` on both
  copies (BotTest checks it). That left window is what stopped **quest-deadline** from starting. Its
  `always H backup-load` then loaded a backup of an earlier run: without `older`, backup-load now loads only a backup
  written since the game started.
- **runA8**: `soak: 15` after a run id line is refused; the failure and `docs/soak.md` now say it must come first.
- Soak (15 min): 157 passed, 0 failed; mod time per frame 3.2 ms (host) and 2.5 ms (client), above the 2 ms aim; one
  1.5 s host frame in `bridge.itemstate` during garbage collection. Not acted on.

Tests (cloud container, Mono from Ubuntu, installed with the owner's OK): named suites for each commit (BotTest,
StoryfixTest, ClickfeelTest, MercaskTest, HostturnsTest, SoakTest), a stub type-check build of `src/Game` with
`COOP_STUBS` for each game-side change, and the whole suite once on the final tree: 5365 ok, 1 failed (LoopbackTest's timing check "so does a rest", which passed in the run before and alone
afterwards: 166 ok; the run before failed only FieldtripTest's count, fixed since). After merging main (every opt-in
switch on by default, #521-#523): whole suite 5366 ok, 0 failed. The real
build, coretypes and hook inventory were not run (they need the game's dlls); no hook changed. **Nothing here has run
in the game**; every scenario named above needs a rerun.
## 2026-12-06 — every opt-in switch on by default (owner's request)

`O(...)` now starts `On = true` (`src/Session.cs`); 14 suites updated (11 assertions flipped to "on by default"; Crowd, Fuzz, Blackbox pin `snapdelta` off because they measure whole snapshots). `docs/generated/`, CONTEXT.md, HANDOFF.md, `docs/run-a.md` follow. Fake-game tests only; none of this ran in the game. Whole suite: see the commit.
## 2026-12-06 — host snapshot: whole encode only for keyframes (frame cost, step 3)

Run B (all opt-ins on): host `session.snapshot` 1.8 → 3.8 ms/frame, worst frame 1.27 s with "collector ran". Two
caveats before blaming the switches alone: run B had 2000–2300 frames per 5 min against 3000–3800 in run A, and the
snapshot is made at a fixed 4/s, so the same work shows as more ms per frame when frames are slower; the crowd was
109 units in B, 139 in A. What the code did wrong with "snapdelta" on: `SendSnapshots` encoded the whole snapshot
(about 25 KB, MemoryStream growth included) on every snapshot, although only keyframes (join, load, every 10 s) use it.
Now `whole()` is encoded on demand: for a keyframe, or when a link has a backlog (the "behind" check needs the size).
`Session.SnapshotsEncodedWhole` counts it; new check in `SnapdeltaTest` (6 of 37 snapshots encoded whole). Not done:
`SnapdeltaHost.For` still decodes each delta back and merges it per player ("what the player will have"), which
allocates a unit list per snapshot per player; changing that needs care (quantized values) and a run to confirm it
matters. Ran: whole suite (see commit). Not run in the game.

## 2026-12-06 — item digest cached by signature (frame cost, step 2)

`ItemstateDigestKeys` (items.state, info.items.enchants) built groups, lists, sorted strings and per-item LINQ on every
digest on both copies. It now makes one allocation-free pass that folds the item states and the extra enchantments into
two signatures (`Flagsig.AddItemState`) and rebuilds the two texts only when a signature or the client's host list
changed. Same texts as before when rebuilt (the old code moved to `ItemstateDigestBuild`). Ran: whole suite (game-free
code untouched, so this only shows nothing else broke). **Not built against the game's dlls, not run in the game**;
stacked on PR 525.

## 2026-12-06 — host itemstate watcher without allocation (frame cost, step 1)

Run A (0.9.4) frame-cost lines: host avg 3.2 ms, worst 1.6 s in `bridge.itemstate` marked "collector ran", i.e. the
garbage collector hit while the once-a-second item scan was allocating. `ItemstateTick` (host) built groups, lists,
text and a hash every second just to compare it with the last one. It now makes a 64-bit change signature
(`Flagsig.AddItemState`, `ItemstateSignature`) that makes no text for items in their default state and builds the
full list only when the signature changed or on resend/ask. Same changes trigger a send as before (same triples).
Ran: `tools/test-quiet.sh` whole suite, 5347 ok, 0 failed (new checks in `FlagsigTest`: order, what matters, no
allocation). **Not built against the game's dlls and not run in the game** (no game here): `GameBridge.Itemstate.cs`
needs the Mac build and a soak to show `bridge.itemstate` falling. Next: `session.digest` (`ItemstateDigestKeys`
also builds groups and per-item enchant LINQ), `session.messages` save-chunk copies, `bridge.notices`.

## 2026-12-06 — game-run summary script (`tools/gamerun.sh`)

No game code changed. `tools/gamerun.sh summary|start|collect`: condenses a two-copy run's `result-<id>.txt` (and
optionally both logs) into one screen: per-scenario verdict, FAIL steps with reasons, SKIP reasons, regressions via
`tools/compare-results.py`, error-looking log lines; `collect` copies result and logs into `local/runs/<id>/`.
Test: `tests/gamerun-test.sh` on fixtures in `tests/fixtures/gamerun/` (ok). The fixtures and the log patterns come
from reading `src/TestBot.cs`, **not from a real run**: game run A's logs are the first check (log-line patterns and
`start` are unverified). Not in `tools/test.sh`; the C# suite is untouched.

## 2026-12-06 — `dotnet build` fixed for macOS (csproj only; not run)

`KingmakerCoop.csproj`: `tools/**` is no longer compiled into the mod (the replay tool and the UnityModManager stand-in
broke the build); `UnityEngine.ImageConversionModule` is referenced (used by `GameBridge.Portraits.cs`); the
UnityModManager and Harmony paths come from `UmmDir` / `UmmDll` / `HarmonyDll` (default `<Managed>/UnityModManager`, so
Windows and the usual layout are unchanged). `tools/build-mcs.sh` untouched. NOT run: no dotnet or game in the cloud, so
this needs one `dotnet build -c Release` on the Mac. Mac run of the first version (PR comment): 55 errors, UnityModManager 0.33 depends on 0Harmony 2.3.6 built for net48, so a net46 target could not resolve it (MSB3275). Fixed by targeting net48 (output now `bin/Release/net48/`); still unrun. The game-free suite is unaffected (it does not read the csproj).

## 2026-12-06 — usage-efficient workflow: context maps, game summary, quiet and filtered tests, plan

No game code changed. Added `CONTEXT.md` (the one page to read first; AGENTS.md's reading order now starts with it),
`docs/PLAN.md` (round types, model per job, the testing ladder without a second player, roadmap, playbook techniques),
`docs/game/README.md` (the game's own behaviour by subsystem, tagged [run]/[IL]/[guess], from NOTES.md, the research
pages and the part files' comments), and three generated maps in `docs/generated/` made by `tools/gen-docs.py`
(game members by subsystem from the hook list; a code map with each file's suite, game part and the line numbers of
its game notes; the 122 feature switches). `tools/outline.py` lists a file's types and members with line numbers.
`tools/test-quiet.sh` prints failures and a summary only (log in `local/test-logs/`); `COOP_TEST_ONLY` (in
`tests/LoopbackTest.cs`, class Suites) runs named suites, a name that matches no suite fails; `--changed` picks the
suites of changed files. `tools/playbook-check.sh` says whether coop-anything changed (unchanged at 836ec31).
`.claude/agents/` (solver: Sonnet, researcher: Sonnet, docs-keeper: Haiku) and `.claude/skills/` (start-round,
finish-round). Entries before 2026-12-02 moved to `docs/history/`; `HANDOFF.md` rewritten for 0.9.4 with game run A.

Tests (cloud container, Mono 6.8 from Ubuntu, installed with the owner's OK): `tools/test-quiet.sh` 5344 ok, 0 failed,
552 s; `tools/test-quiet.sh fizzle Door nosuch`: 44 ok, 1 failed (the unknown name, as meant), 1 s. The real build,
coretypes and hook inventory were not run (they need the game's dlls); no game code or hook changed.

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

