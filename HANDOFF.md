# Hand-off for the next round (rewritten 2026-12-06, at 0.9.4)

Read `CONTEXT.md` first, then this file, then the top entry of `PROGRESS.md`. The plan and the round types are in
`docs/PLAN.md`. Rewrite this file at the end of every round: it is the state, not a log (the log is `PROGRESS.md`).
The hand-off for 0.8.6 that stood here is in git history (`git log -p HANDOFF.md`).

## Where things stand

- **0.9.4 on `main`.** Whole suite 5344 ok, 0 failed (also rerun 2026-12-06 in the cloud with this round's changes);
  `tools/build-mcs.sh` ended `coretypes: ok` on the owner's Mac for 0.9.4 (PROGRESS 2026-12-03).
- **Last game run:** `r92a` on 0.9.2 (two copies, one Mac): 447 passed, 15 failed. Its failures were fixed or the
  scenario corrected in 0.9.3/0.9.4 but **not rerun**.
- **Never run in the game:** everything merged in 0.9.0–0.9.4 behind opt-in switches (list below), anything over real
  Steam since 0.5.0, the kingdom, camp and world-map scenarios, spell preparation applied on the host.
- **Not seen does not mean broken, and fake-game passes do not mean working.** Say which one applies.

## Next round: game run A on 0.9.4 (owner at the Mac, ~1 hour)

Install the 0.9.4 build on both test copies, check the log line "Steam Cloud saving is off" (#355), rename
`autotest/enable.off` to `enable.txt` on the host copy, then one line at a time in `autotest/run.txt`. Each scenario
switches its own `# features:` on and off; check its `# Needs:` header before the line.

1. Reruns of r92a's failures, fixed since: `scenarios: repair-party, repair-levels, repair-roster, party-ask, party-ask-save,
   party-ask-out` (the last two are new and fully bot-driven: #446's held ask and refusal; `party-ask-out` is a race with
   the host's load, so a FAIL on its timing is a scenario problem first)
   then `scenarios: pit, savebuff, attack-agree`.
2. New combat switches (0.9.1–0.9.4): `scenarios: fizzle, area-follow, crowd-delta, motion, click-feel`.
3. New party and save switches: `scenarios: host-turns, host-turns-swap, mercenary-ask, save-delta, layout-keep`.
4. Story switches: `scenarios: dialog-check-decide, quest-deadline, story-box, script-teleport`.
5. A short soak with the frame-cost meter: `soak: 15`.

Afterwards: one issue per cause (labels `found`, `bug`, `needs-game-test` until a rerun passes); move what the run
confirmed or refuted in `NOTES.md`; write the `PROGRESS.md` entry; rewrite this section as "game run B" with what is
left. Switch the bot off (`enable.off`) at the end.

**Game run B** (needs later saves, see `docs/PLAN.md` section 3, save library): `castfix`, `spellprep`,
`spellprep-metamagic` (with `spellprepfix`), `spellcast-converted`, `spellcast-variant`, `camp-ask`, `camp-ambush`,
`map-travel`, `map-hop`, `map-encounter`, then one of `kingdom-screen`/`kingdom-view`/`kingdom` per session (last;
`H backup-load beforekingdom` to go back), `party-wipe` last of all.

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
