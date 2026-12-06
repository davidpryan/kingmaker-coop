# Game run A on 0.9.4: checklist for the owner (about 1 hour, one Mac, two test copies)

Prepared 2026-12-06. Never work in the real game install or its saves: use the two test copies (`docs/SETUP.md`,
`docs/steam-bot.md`). Not run yet; everything below is what to do, not a result.

## Before

- [ ] Both test copies on the 0.9.4 build (`tools/build-mcs.sh` on the Mac, then the installer or Unity Mod Manager's Reload).
- [ ] The log says "Steam Cloud saving is off" (#355) on both copies.
- [ ] Both copies loaded the same early Oleg's Trading Post save, party out of combat, two or more in the party.
- [ ] Rename `autotest/enable.off` to `enable.txt` on the host copy (the bot on). `autotest/` shared by both copies.
- [ ] Note the previous result file (r92a) to compare against: `autotest/result-r92a.txt`.

- [ ] **All former opt-in switches are on by default in this build** (owner's decision 2026-12-06; none but a few ran in
      the game). Delete each copy's old `switches.txt` so it has the defaults, and expect more to be active than in r92a.
      A scenario that switches its own `# features:` on and off now turns them off at its end: that is harmless. If a copy
      misbehaves, press safe mode in the mod window (it turns every switch off, former opt-ins too) and say which switch.

## Scenario lines, one at a time in `autotest/run.txt` (wait for the result file before the next)

Each scenario switches its own `# features:` on and off; read its `# Needs:` header (`tests/scenarios/<name>.txt`) first.

| # | run.txt line | What it checks | Notes |
|---|---|---|---|
| 1 | `scenarios: repair-party, repair-levels, repair-roster, party-ask` | r92a failures: repairs say done only when the key matches; party-ask index | party-ask needs fewer than six in the party |
| 2 | `scenarios: pit, savebuff, attack-agree` | r92a failures: pit host 3 / joined 2; Sleep on host; attack spawn timing | |
| 3 | `scenarios: fizzle, area-follow, crowd-delta, motion, click-feel` | new combat switches, first game run | crowd-delta spawns many units |
| 4 | `scenarios: host-turns` then `scenarios: host-turns-swap` | `hostturns`; the swap run needs `host.txt` naming the former client | on both copies |
| 5 | `scenarios: mercenary-ask, save-delta, layout-keep` | `mercask`, `snapdelta`/save delta, `ownlayout` | mercenary-ask adds Botmerc; `H backup-load mercask` undoes it |
| 6 | `scenarios: dialog-check-decide, quest-deadline, story-box, script-teleport` | story switches | quest-deadline needs a save with a timed objective: skips otherwise, that is fine |
| 6b | `scenarios: party-ask` with `partyask` on, on both copies; also by hand: the host changes its party in the party screen, and F5 on the host while the joined copy picks (#446, #447, fixed in code, never run in the game) | no `asked for a fresh save` in the joined log | the log-seen fix (#495) is in this build: a retry can no longer pass on its own failure line |
| 6c | `scenarios: dialog-reward` | `rewardhost` (#538): a conversation reward is not taken again from the host's loot | needs a container within 40 m; by hand too: talk to someone who gives a reward with a chest nearby, the client log says "not asked of the host's loot" and the host's gold rose once |
| 7 | `soak: 15` | short soak with the frame-cost meter | |

## After

- [ ] Compare: `python3 tools/compare-results.py autotest/result-r92a.txt autotest/result-<new id>.txt`.
- [ ] Copy the new result file and both copies' logs somewhere under `local/` (git ignores it) and give them to a session
      (a Haiku/Sonnet thread reads them: one issue per cause, labels `found`, `bug`, `needs-game-test`).
- [ ] A session moves what the run confirmed or refuted in `NOTES.md` and writes the `PROGRESS.md` entry.
- [ ] Switch the bot off: rename `enable.txt` back to `enable.off`.

A SKIP with a reason is not a failure; a FAIL with its reason line is what to file. Do not paste logs with your name or
paths into a commit.
