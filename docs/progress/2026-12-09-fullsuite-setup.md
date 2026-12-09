## 2026-12-09 — Set-up faults of the full suite, second pass (setup group)

From the PC full suite (423 scenarios on 9b326b9): faults that were the scenario's or the bot's own, plus one in the mod.
- Mod: `SelectionManagerBase.Instance` is never assigned in 2.1.7b (IL: no caller of its setter; the game reads
  `Kingmaker.UI.Selection.SelectionManager.Instance`). `LocalRefuseOrder` and `SelectedWithInputNow` read the base one, so
  their "the player clicked it" guess never held; now read the right one. NOT run in the game.
- Bot: `mid-pick-name` gave the game's RandomPartyUnit a null ForbiddenBlueprints (ArgumentNullException); stop/hold read the
  right selection manager; `dialog-state open` fails when no conversation stands; `sell-dup-worn` and `worn` for the sell table.
- Report: a wrapper scenario (lag-heavy, lag-moderate: only `include`) is no longer "-- NOT TESTED".
- Scenarios: `talk any` (3), `C*` order for a member nobody gave away (ch5-irovetti-revive), index after a dismiss
  (story-guest-leaves), `Oleg` (vendor-price), enemy for turns, CombatExpertise (reload-toggle), gold (spawn-trade),
  worn Dagger (sell-table-worn), `expect-same last` after walkup/keychest answers (3 scenarios).
- Seven scenarios that open a conversation (ch6-firstworld-trials, ch6-pludok-fate, ch7-prize-choice, ch7-storyteller,
  ch7-word-battle, dlc2-centaur-check, n-dialog) passed or failed on "no conversation on either copy" since #881; every
  `H dialog-open` is now followed by `H dialog-state open`. Why the conversation does not stand is for the logs.
- New BotTest checks: talk takes a member, an order for a member not given to a joined copy, `expect-same last`, dialog-open shown.
- Open, need logs: n-twins-switch, dlc2-hire-4, check-varnhold-lot, raven-refuse-name, toggles, layout-keep, choice-faction,
  dungeon-run-end, prologue-split-travel (fixtures dlc3-endless, prologue-end unbuilt?).
Tests (2026-12-09, after all five groups were applied together): tools/test-quiet.sh with 26 suites (Bot Botpick Fieldtrip Botswitches Soak Calendar Fixtureedit KingdomPatch Diffparts Checkwait Botrest Kingdomdeep Rearm Life Attackroll Attackwait Confuse Decisions Hostlag Rejoinhold Solobackup Localrefuse Gearowner Maptravel Loottrig Topicdrift): 1576 ok, 0 failed; the whole suite not yet run. Real build (tools/build-mcs.sh against the 2.1.7b dlls): compiled, `coretypes: ok`, no hook list change.
Nothing here has run in the game.
