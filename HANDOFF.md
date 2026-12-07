# Hand-off for the next round (rewritten 2026-12-06 after game run A, at 0.9.4)

Read `CONTEXT.md` first, then this file, then the top entry of `PROGRESS.md`. The plan and the round types are in
`docs/PLAN.md`. Rewrite this file at the end of every round: it is the state, not a log (the log is `PROGRESS.md`).
The hand-off for 0.8.6 that stood here is in git history (`git log -p HANDOFF.md`).

## Where things stand

- **0.9.4 on `main`.** Whole suite 5344 ok, 0 failed (also rerun 2026-12-06 in the cloud with this round's changes);
  `tools/build-mcs.sh` ended `coretypes: ok` on the owner's Mac for 0.9.4 (PROGRESS 2026-12-03).
- **Last game run:** run A on 0.9.4 (two copies, one Mac), 2026-12-06. Its failures were traced to the bot, the
  scenarios and the test setup (no sync bug seen) and fixed in the cloud; **not rerun**.
- **Never run in the game:** everything merged in 0.9.0–0.9.4 behind opt-in switches (list below), anything over real
  Steam since 0.5.0, the kingdom, camp and world-map scenarios, spell preparation applied on the host.
- **Not seen does not mean broken, and fake-game passes do not mean working.** Say which one applies.

## Next round: rerun of game run A's failures (owner at the Mac, ~40 min)

Run A on 0.9.4 is done (results on branch `runs/runA-094`, causes and fixes in `PROGRESS.md` 2026-12-06). Build from
`main` with `tools/build-mcs.sh` (it now puts every scenario into the DLL: nothing to copy, and an old copy in
`autotest/scenarios` is ignored and logged). Install on both copies, then:

1. `scenarios: repair-party, repair-levels, party-ask, party-ask-save, party-ask-out` (the last two are new and fully
   bot-driven, #446: the held ask and the refusal; `party-ask-out` races the host's load, so a timing FAIL is a scenario
   problem first)
2. `scenarios: savebuff, attack-agree, pit`
3. `scenarios: fizzle, area-follow, crowd-delta, motion, click-feel` (all five files are built in now)
4. `scenarios: mercenary-ask, dialog-check-decide, quest-deadline, story-box`
4b. `scenarios: dialog-reward` (#538, switch `rewardhost`: conversation rewards counted twice when loot lay nearby)
5. host-turns and host-turns-swap only with two Steam accounts (one per copy); on one account they now skip.
6. A soak with the soak line first in run.txt: `soak: 15`.

Watch for: click-feel's "never started" (if it remains, IsStarted is not the cause), crowd-delta's cleanup last look
(paused or not), dialog-check-decide skipping when no one near has a skill check (it needs a talker with one).
Afterwards one issue per remaining cause (labels `found`, `bug`, `needs-game-test`).

**Game run C** — add `owner-table` (entity table S1, never run in the game; the bot actions were not compiled) and `solo-backup` (#550, never run in the game: player 2 plays alone ~30 s after a drop, then the host's handoff save must be preceded by a backup save) — (any save out of combat, written 2026-12-06 for the untested-defaults list, #54; all of these have
**never run in the game**): `reports` (rng, statehash, framecost, autonomy, saveasks, settle, quietsample), `itemstate`
(needs a wand or other charged item; skips without), `portraits`, `buffparams`, `roundsave` (both guess a spell's blueprint name), `script-lists` (smoke only). Also never listed in any run before: `prone`, `stealth`,
`confusion`, `confusion-cast`, `confusion-orderhost`, `script-roll`, `script-move-p2`, `mirror`, `cutscene`, `book-event`,
`copy-scroll`.

**Game run C, additions (2026-12-07, coverage gaps 1 and 10; every file below has never run in the game):**
from the lists of #354 and #331: `prone`, `stealth`, `confusion`, `confusion-cast`, `confusion-orderhost`, `script-roll`,
`script-teleport`, `mirror`, `layout-keep` (needs a save inside the dungeon), `repair-roster`, `save-delta`, `camp-jobs`,
`map-travel`, `map-hop`, `vendor` (SKIP expected for `traps` on the early save), `save-game-auto`, `save-game-quick`,
`save-rescue`, `precheck`, `hookcheck`, `menu-pause`, `ch2-kingdom-day` / `ch2-kingdom-events` (kingdom advisor path, later save);
and the switches tagged this round: `journal-refresh` (now also names `repair`), `motion` and `click-feel` (name `glide`), `load-mem` (names `loadquiet`).
Still no scenario: `holdslow`, `skipautosave`, `buffends`, `stophold`, `wearer`, `healthtrig`, `partymemory`, `requestwait`, `diskroom`, `dlcitems` (`BotTest.NoScenarioYet` has the reasons).

**Game run B** (needs later saves, see `docs/PLAN.md` section 3, save library): `castfix`, `spellprep`,
`spellprep-metamagic` (with `spellprepfix`), `spellcast-converted`, `spellcast-variant`, `camp-ask`, `camp-ambush`,
`map-travel`, `map-hop`, `map-encounter`, then one of `kingdom-screen`/`kingdom-view`/`kingdom` per session (last;
`H backup-load beforekingdom older` to go back from a later session), `party-wipe` last of all (it now checks that player 2 sees the game-over screen too, #532).

## Open work, by kind (snapshot; list issues fresh)

- **Bugs:** #495 (bot log-seen, party-ask index), #446, #447 (party screen), #378, #445, #218 (hand-over).
- **Research written up, not built:** #387, #370 (scripted rolls and random picks), #216 (stealth), #17, #16, #15
  (spells), #6 (RNG keyed swap), #307, #310, #314.
- **Designs (one approved step per round):** #433 host decisions, #430 requests, #436 order origin, #452 motion.
- **Old hand-overs to fold or close:** #68, #74, #206, #326, #329, #330, #331.
- **Needs people or accounts:** #151 two computers, #327 and #352 Steam.

## Decisions taken (record new ones here with the date and the issue)

- 2026-12-02: #378 the host fights with player 2's characters while player 2 is in a menu; #379 the host's turn-based
  setting wins; #445 a summon follows its summoner's owner; level-up stays applied at once, with a check before the
  window opens (#430); dialog.check moves to the host-decisions channel, opt-in first; the drift rule stays count only.
- 2026-12-06: rounds read `CONTEXT.md` first; whole suite once per commit, named suites while iterating.

- 2026-12-06: owner turned every opt-in switch on by default (small PR `claude/defaults-on`); a switch that fails in game run A
  is switched off again in its own PR. Safe mode still turns everything off.

## Things that bite

- **Keep-both merges drop lines silently** (a `return false;` in a prefix, method endings in `Main.cs`, doubled table
  entries). After every merge: build, then compare each branch's added lines with the merged files.
- **Timing checks under load:** run at most three or four suites at once; `COOP_TEST_SLOW` stretches waits.
- **Bot scripts pick characters by owner** (`H pick ... owned H|C`) and give them back with `always`. A test copy left
  with an odd assignment by an aborted run: `H assign <name> H`.
- **Default-on switches that can load a save on a joined copy:** `onesided`, `mapcheck`. Watch them in every run.
- **Opt-in switches stand with the other `O(...)` lines** at the end of the switch list.

## For the owner before a session with a friend

Send the friend the newest zip (different versions are refused at join), use "Check before playing" on both
computers, and follow #151.
