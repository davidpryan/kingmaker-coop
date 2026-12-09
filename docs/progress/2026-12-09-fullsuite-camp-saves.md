## 2026-12-09 — Full suite: camp and save scenarios (group camp-saves)

Read-only triage of the PC full suite (main 9b326b9 / 1ff2dec) against main 40daf6a; IL read from the 2.1.7b libraries.
PR 804 (camp-ask's pause in the state check, camp-end closing the window) is separate: it does not explain these.

- Camp (camp-watch, rest-encounter, rng-gens, ch2-camp-rest): after camp-go the game waits in phase Camp for the results
  window's rest button; the night's encounter roll (RestController.StartSleepPhase -> TryRollRandomEncounter) comes only after
  it. The four scenarios never pressed it ("host camping yes phase Camp" for 300 s). Each now has `retry 60 H camp-continue 8`;
  rest-encounter and ch2-camp-rest also clean up their fight.
- rest-fatigue: the bot's fatigue-set had the sign the wrong way round (FatigueHours = period - extra hours: 12 asked gave 58)
  and changed the host only; fixed, and the scenario hands the host's save over before comparing.
- save-rescue, solo-backup: since rejoinhold is on by default the copy reconnects 0.5 s after its own drop, so no rescue save
  and no solo time. `solo-gap` now makes the next lost host unreachable for that long (Session.RejoinBlockSeconds, used once);
  the hold runs out as after a crash. save-rescue uses 30 s, solo-backup 50 s.
- save-pack: only saves of 2 MB or more are packed; the early save is smaller. It now asks for the epilogue fixture.
  save-delta/save-carry: the reason for the whole sends is in each step's own answer ("last whole: ..."); to read on the PC.
  Found: with a fourth player who joined late, the next save to everyone goes whole to all (no common kept save);
  a split send is proposed, not made.
- backup-events: asks for the ch2-kingdom fixture its header needed. load-combat-save: player 2 attacks so the fight starts.
  load-varnhold-save: closes the preset's opening conversation before saving, as build-varnhold-lot does.
  lostlarn-illusion: `always H cleanup` (its fight went on into map-catchup; the line itself came with the combat group).
- Bot: every "cannot be saved now" answer names why (mode, the game's save check, combat, scene, encounter, travel).
- BotTest: camp-continue before the night, a handoff after fatigue-set, solo-gap past the rejoin hold for a rescue or solo
  backup, a fixture for `save-delta packed`, a kingdom for calendar-jump, cleanup after clear-enemies / spawnpick-run.
- Test: RejoinholdTest "block".

Tests (2026-12-09, after all five groups were applied together): tools/test-quiet.sh with 26 suites (Bot Botpick Fieldtrip Botswitches Soak Calendar Fixtureedit KingdomPatch Diffparts Checkwait Botrest Kingdomdeep Rearm Life Attackroll Attackwait Confuse Decisions Hostlag Rejoinhold Solobackup Localrefuse Gearowner Maptravel Loottrig Topicdrift): 1576 ok, 0 failed; the whole suite not yet run. Real build (tools/build-mcs.sh against the 2.1.7b dlls): compiled, `coretypes: ok`, no hook list change.
Nothing here has run in the game: rerun the scenarios above on the PC. Left for logs: savedie, roundsave, party-ask-save, the chapter half of backup-events.
