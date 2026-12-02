# Hand-off for the next round (written 2026-11-30, 20:00, at 0.8.5; updated 2026-12-01 for 0.8.6 and the test tooling)

Read `AGENTS.md` first (it is the rule book), then the top entry of `PROGRESS.md`, then this file.
`docs/agent-briefing.md` holds the working rules for helper agents (researchers, finders, solvers) in one place.

## Where things stand

- **Version 0.8.6** on `main` (0.8.5 plus the no-test round of 2026-12-01: see `PROGRESS.md`). Full suite, both builds, coretypes and the hook list pass (figures in `PROGRESS.md`).
- **Seen in the game** (two test copies on one machine, driven by the bot): join, save handoff, rejoin, pause,
  orders, toggles, loot, stash, spawned fights (real-time and turn-based), a merchant, conversations, travel
  including travel into a fight, three field trips with trap checks, ability damage, weather, player 2 pausing with
  the host's menus, casting checks. Details by date in `NOTES.md`.
- **Never seen in the game:** anything on two real computers over Steam since 0.5.0 (lobby approval #278, lobby
  re-creation #293, slow-link snapshot hold-back #295, log markers #292, save timing #288); the opt-in host
  decisions (prone, stealth, confusion, pits, mirror images); damage numbers on player 2's copy (#317); kingdom,
  camp, world map; spell preparation applied on the host (`spellprepfix`, opt-in).
- **Not seen does not mean broken, and passing fake-game tests does not mean working.** Say which one applies.

## First game runs to do (in this order)

Each line is what goes into `autotest/run.txt` on the host's test copy. The bot is OFF: rename `autotest/enable.off`
to `enable.txt`, install the newest build on both copies, wait for both to reload (about 30 s).

1. `scenarios: spawn-dialog, deaths-door, gear-owner, spawn-fight` — the by-owner scripts (#316), close-trade
   (#304), host damage numbers on player 2 (#317: `C clog-count texts`, `C clog-count quiet`).
2. `scenarios: spawn-onesided` after fixing the script as #323 says — does a freshly made save repair a one-sided
   unit?
3. `scenarios: save-parts` — the save's parts and how much is unchanged between handoffs (#318; decides #25 step 2).
4. `scenarios: autopause-damage, autopause-name, precheck-autopause` (#285, #291, #315).
5. Opt-in host decisions, each with its switch on on both copies (`H feature <name> on`, `C feature <name> on`):
   `prone` (pronehost), `confusion` (confusionhost), `mirror` (mirrorhost); pits need a Create Pit caster.
6. `scenarios: castfix` and `scenarios: spellprep, spellprep-metamagic` with `spellprepfix` on — need a later save
   with a player-2 character who prepares spells. When they pass, make `spellprepfix` default-on.
7. `scenarios: spellcast-converted, spellcast-variant` — need a caster with a spontaneous conversion or a variant spell.
8. `scenarios: camp-ask`, then `scenarios: camp-ambush` — need an outdoor area where camping is allowed.
9. World map (needs a world-map save): `scenarios: map-travel`, `scenarios: map-hop`, `scenarios: map-encounter`.
10. `scenarios: kingdom-screen`, `scenarios: kingdom-view`, `scenarios: kingdom` — each must be the last of a
    session (they found a kingdom); go back with `H backup-load beforekingdom`.
11. `scenarios: party-wipe` — ends the host's game; run it last and load a save by hand.
12. A soak (`soak: 30`) with the frame-cost meter.

Items 6–11 need a later save than the early trading-post save the test copies use. Copying one or two of the
owner's later saves into the test copy (never the real install) unlocks them.

After each run: file what failed as an issue (one per cause), move confirmed or refuted guesses in `NOTES.md`,
remove `needs-game-test` from issues the run settled.

## The next real two-computer session

This is the most valuable single step now. Use issue #151 (checklist, updated this round) and hand-over #265.
New since 0.8.4 and only checkable there: public-lobby approval (#278), lobby re-creation after the host drops
(#293; turn the host's Wi-Fi off 30–60 s), save timing lines (#288), shared log markers (#292: press "Mark this
moment" on each copy), slow-link behaviour (#295). Save my logs on both computers at the end.
Open question from the review (#321): after the host re-creates its lobby, can a joiner who is not the host's Steam
friend find the new lobby?

## Test tooling (added 2026-12-01)

- Sync fuzzer: `tests/FuzzTest.cs` runs 100 seeds in the suite; long runs with `COOP_FUZZ_RUNS`/`COOP_FUZZ_SEED`
  (`docs/fuzz.md`). Run it long after any change to the session layer.
- Mutation twins: `tools/mutants/run.sh` (README there). 121 twins across the game-free code, all caught or
  explained (#342 table). Add a twin with every new rule and a check that catches it.

## Shortcuts and the two-account test (added 2026-12-01 night)

- Before any game run: the test copies must have #355 (cloud off). Check the log line "Steam Cloud saving is off".
- Shortcut scenarios, one area per run, each with its run.txt line in its PR (#356, #357, #359, #360, #362, #363):
  start with `scenarios: party-change, levelup-owner`, then the six caster scenarios, then camp/world map, combat
  mechanics, saves (`save-rescue` last), story scenes (`interchapter` last), kingdom (`kingdom-day`, one per session,
  `H backup-load beforekingdom` to go back).
- Two Steam accounts on one Mac: follow `docs/steam-two-accounts.md`, then `docs/steam-bot.md` (`steam.txt`
  `friends` / `public` and the run lines). The first trial decides whether two Steam clients and a background game
  work under two macOS users.

## Open work, by kind

Numbers are GitHub issues. List them fresh before starting; this is a snapshot.

**Bugs and gaps not built:** #308's client-side hold (comment on #308), #309's client-side prefix (comment on
#309), #310 (story-opened party screen), #324 (untraced combat gaps).

**Research written up, not built:** #307 (bot cutscene actions), #311 (party changes are silent), #312 (mercenaries),
#313 (camp jobs), #314 (book events, chapter screens), #216 steps 2–3, #217 step 4, #25 step 2 (after save-parts
numbers), #26 (snapshot deltas), #18 step 3, #17, #6.

**Collected follow-ups** (the old hand-over notes were closed on 2026-12-01 and folded into these): #326 (reviews
nobody has done), #327 (re-created lobby and non-friends), #329 (bot follow-ups), #330 (player-2 feedback and
Check before playing), #331 (game runs still owed). Still open as hand-overs: #206 (scenario names, needs the
game), #74 and #68 (short remaining lists).

## Things that bit us

- **Keep-both merges drop lines silently.** This round they dropped a `return false;` in a Harmony prefix (which
  would have turned a skip into a pass-through), method endings, and doubled a hook-owner entry and a script line.
  After every batch: build, read each conflict, and check line by line that every line each PR added is still there
  (a small script comparing `git diff <merge-base> <branch>` with the merged files does it in seconds).
- **Opt-in switches stand with the other `O(...)` lines** at the end of the switch list.
- **Timing checks under load:** #322 makes the suite wait for messages in flight and moves test ports below 32768;
  watch whether flakes stop. `COOP_TEST_SLOW` raises every wait on a slow machine.
- **Bot scripts must pick characters by owner** (`H pick ... owned H|C`) and give them back with `always`; a check
  in BotTest enforces it. A test copy can be left with an odd assignment by an aborted run: `H assign <name> H`.
- **Default-on switches that can load a save on a joined copy:** `onesided` (now asks for a fresh save, gives up on
  a unit a load did not fix), `mapcheck`. Watch the first real session.

## For the owner before the next session with a friend

Send the friend the newest zip: copies with different versions are refused at join. Use "Check before playing" in
the mod window on both computers first. Issue #151 is the checklist.
