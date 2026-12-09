## 2026-12-09 — Set-up fixes from the PC full suite (interim, 148 of 423 run on 1ff2dec/9b326b9)

Read `local\fullsuite\summary.md` on the PC (41 FAIL, 1 NO-STEPS). Fixed the failures that were the scenario's or the
bot's own set-up, not the mod; the rest (attack-wait, boss-leaves, boss-phase, crowd-allies, camp-ask, kingdom-long,
companion-away, guard-detect, advisor-row, berserk-round, confusion-cast, backup-events, autopause-name, area-moving-target,
attack-agree, climb-fail-p2, camp-watch, gear-owner, duel-lock) are left to their threads.

- Bot: bare `activity` was taken by the switch-setting `activity <code>|off` (src/Botswitches.cs, #838) and refused;
  it now falls through to the report (host-windows, key-companion-death, kingdom-screen, party-wipe, ch7-curse-deadline,
  dungeon-run-end, epilogue-end).
- Bot: `dialog-state` with no conversation says `cue none`, so `expect-same cue` passes when both copies have none
  (day-triggered-talk, dialog-check-chain/-decide/-twice, kingdom-interrupt); one copy closed still fails.
- Bot: the host's `kill-enemy` no longer needs the anchor member to be the host's (forced-party-two and ~30 lines
  `H kill-enemy {mine}` where {mine} is player 2's).
- Bot: `start-dialog <name> <speaker>` with no such speaker in the area answers `skip:` (dialog-crossed).
- Scenarios: clock-ahead 3600 -> 3000 (backup-restore), objective-deadline 7200 -> 3600 (deadline-rest), goto-area
  names with a space (dlc-scene-capital, dynscene-companion), kingdom-event `Plague` -> `C22-DiseaseCases` (kingdom-auto),
  `H kingdom-found` in choice-unrecruit, `# fixture: ch4-synth chapter 4` on coronation-stats, protect off before damage
  (energy-drain, abil), spawned enemy hp so it lives until the step (autopause-damage hp 300, fight hp 2000),
  detach-reattach-owner gives the returned guest to player 2 before its order, faction-swap had no steps (written now,
  never run).
- Sweep: 61 scenarios turned on `protect all` and never off, so later scenarios' members were immune
  (energy-drain, abil): each ends with `always H protect all off` now (field-* trips excepted).
- New BotTest checks (game-free): clock-ahead and objective-deadline ranges, goto-area words, a kingdom day or event
  needs kingdom-found / a fixture, and the protect closer.

Tests: whole suite 9185 ok, 5 failed (FieldtripTest: field-* scenarios pin their step counts; the protect line was
taken out of those), then Bot, Fieldtrip, Botswitches 238 ok, 0 failed. Real build against the game's 2.1.7b dlls with
tools/build-mcs.sh: compiles, `coretypes: ok`. Nothing here has run in the game yet: rerun the listed scenarios on the PC.
