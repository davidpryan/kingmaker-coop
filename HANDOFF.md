# Hand-off for the next round (written 2026-11-30, 16:50, at 0.8.4)

Read `AGENTS.md` first (it is the rule book), then the top entry of `PROGRESS.md`, then this file.
`docs/agent-briefing.md` holds the working rules for helper agents (researchers, finders, solvers) in one place.

## Where things stand

- **Version 0.8.4** on `main`. Full suite, both builds, coretypes and the hook list pass (figures in `PROGRESS.md`).
- **Seen in the game** (two test copies on one machine, driven by the bot): join, save handoff, rejoin, pause, orders,
  toggles, loot, stash, spawned fights, a spawned merchant (buy and sell), conversations, travel between areas
  including travel into a fight, turn-based start, casting checks. Details by date in `NOTES.md`.
- **Never seen in the game:** anything on two real computers over Steam; everything merged in the last three
  batches (list under "First game runs to do"); kingdom, traps, camping with an ambush, the world map.
- **Not seen does not mean broken, and passing fake-game tests does not mean working.** Say which one applies.

## First game runs to do (in this order)

Each line is what goes into `autotest/run.txt` on the host's test copy. Install the 0.8.4 build on both copies first.

1. `scenarios: spawn-fight, spawn-dialog` — checks #235 (units entering a paused joined copy, `enternow`; a
   host-ended conversation closing) and the `retry` directive.
2. `scenarios: spawn-turns` — checks #233 (bot steps during a turn-based fight).
3. `scenarios: field-cave` — passed by hand on the earlier build; the script should wait until the host is back in
   a game instead of a fixed time (see the comment on #187). Fix the script, then rerun.
4. `scenarios: abil, deaths-door, weather, spawn-onesided, castfix` — first runs of #219, #220, #213, #194, #208.
5. `scenarios: spellprep, spellprep-metamagic` — `spellprepfix` is opt-in: switch it on on both copies first. Needs
   a character of the joined player who prepares spells (the early save's bard skips the first scenario). When both
   pass, make the switch default-on (one line in `FeatureSwitches`, see the q7 comment on #15).
6. `scenarios: spellcast-converted, spellcast-variant` — #16 step 3.
7. `scenarios: camp-ask`, then `scenarios: camp-ambush` — need an outdoor area where camping is allowed.
8. `scenarios: field-traps-go, field-trap-hunt` — never run.
9. World map (needs a world-map save): `scenarios: map-travel`, `scenarios: map-hop`, `scenarios: map-encounter`.
10. `scenarios: kingdom` — must be the last of a session; go back with `H backup-load beforekingdom`.
11. `scenarios: party-wipe` — ends the host's game; run it last and load a save by hand.
12. A soak (`soak: 30`) with the frame-cost meter, to see whether the performance work shows.

After each run: file what failed as an issue (one per cause), move confirmed or refuted guesses in `NOTES.md`,
remove `needs-game-test` from issues the run settled.

## Open work, by kind

Numbers are GitHub issues. List them fresh before starting; this is a snapshot.

**Handed over with code on a branch (finish, test, open a PR):**
- #228 lobby version refusal should end the automatic reconnect — `wip/228-lobby-refusal-final`.
- #229 castcheck's `combat` placeholder read as a change — `wip/229-ready-save-combat`.
- #226 Check before playing: very long lines — `wip/226-precheck-lines` (builds and full suite not run yet).
  The one check that blocked #228 and #229 is a timing check in the lanes test ("a player's pause made during the
  loading pause is left in place afterwards"); it passes alone and on main. Rerun on a quiet machine.

**Bugs and gaps nobody has started:** #218 confusion (two copies' dice steer one character), #216 stealth rolled
per copy, #217 auto-pause settings per copy, #245 item-use-answers scenario picks party member 0 by index (script).

**Research written up, not built:** #41 damage numbers for player 2 (steps 2–3), #26 snapshot deltas, #25 save
deltas, #17 scroll copy follow-ups, #18 step 3, #6 RNG keyed state swap.

**Hand-over notes from earlier rounds** (what was reviewed and what was only skimmed): #231, #221, #206, #189, #185,
#162, #114, #113, #95, #74, #68, #58, #57, #16.

**Waiting for the owner:** #49 (should joining a public lobby need the host's approval?), #79 (clean names and the
home path out of text logs, or only warn?), #55 (optional pause of player 2 while the host is in a menu), #151
(checklist for the next two-computer session).

## Things that bit us this round

- **Parallel PRs touch the same lines** (the test command in `AGENTS.md`/`README.md`, the `Run()` chain in
  `tests/LoopbackTest.cs`, the switch list and `HeldGameTopics` in `src/Session.cs`, the message and tick lines in
  `src/Game/GameBridge.cs`). A keep-both merge four times produced code that did not compile (a table closed twice,
  a method twice, a class not closed). After every batch: build, look at each conflict by hand, run the suite.
- **Opt-in switches must stand with the other `O(...)` lines** at the end of the switch list; in the middle the
  switch tests fail.
- **Timing checks flake when several suites run on a small machine.** Seen: lanes pause check, a savehold check, a
  rescue test that could not bind its port (the test ports lie in the machine's ephemeral range). Rerun before
  blaming a change; if a check flakes twice, file it.
- **The test suite used to leave temp folders behind** (26 GB in a day, disk full). Fixed in #244; tests now get
  their folders from `TestTemp.New(...)` and a wiring check enforces it.
- **Bot scripts assume things about the save** (who owns party member 0, which answer a dialog has, how long a
  loading screen takes). Prefer ownership and `retry`/`skip:` over indexes and fixed waits.
- **Default-on switches that can load a save on a joined copy:** `onesided`, `mapcheck`. Watch the first real
  session; each can be switched off in the mod window.

## For the owner before the next session with a friend

Send the friend the newest zip: copies with different versions are refused at join. Use "Check before playing"
in the mod window on both computers first. Issue #151 is the checklist.
