# Run list: scenarios named by Partial risk rows that have not passed in a PC game run

From the "Promote partly covered risks to covered" thread, 2026-12-08. Each scenario is named by at least one Partial row in
`docs/risks/COVERAGE.md`; `docs/risks/partial-sort.md` lists which rows. Run each once on two copies and send back
the SCENARIO line (passed / failed / skipped) per scenario; a SKIP counts as not run and the skip reason is useful.
Scenario files are on main (`tests/scenarios/<name>.txt`); the header says what save each needs. Groups below share a save.

## early save, two or more in party (54)

`scenarios: advisor-row, area-follow, buffends, buffparams, camp-ambush, camp-ask, camp-jobs, camp-meal, camp-rations, camp-watch, chapter-strand, choice-unrecruit, companion-away, confusion, confusion-orderhost, deadline-rest, deaths-door, dialog-check-chain, dialog-check-decide, dialog-check-twice, dialog-gated-answer, dialog-story-state, diskroom, dlc-import, dlc-missing-guest, dlcitems, encumbrance, facing, faction-swap, field-trap-hunt, forced-party-two, healthtrig, influence-check, item-enchant, itemstate, mercenary-ask, party-change, party-wipe, pet-owner, polymorph, quest-deadline, reload-state, repair-party, repair-roster, rest-encounter, rest-fatigue, rng-gens, romance-counter-sync, savedie, script-lists, skipautosave, story-guest-leaves, traps, wearer`

## Oleg trading post / vendor save (14)

`scenarios: book-event, cutscene, dialog-check, loot-chest, loot-differs, pool-wave, script-roll, sell-table, spawn-onesided, stash-put, switches, turns, vendor, vendor-price`

## kingdom: any save outside combat (13)

`scenarios: kingdom, kingdom-advisor-quit, kingdom-artisan, kingdom-auto, kingdom-chain, kingdom-coronation, kingdom-day, kingdom-gameover, kingdom-projects, kingdom-roll, kingdom-view, kingdom-weeks, rest-resources`

## world-map save (5)

`scenarios: kingdom-screen, map-encounter, map-hop, map-travel, time-weather-leg`

## coop fixture ch2-kingdom (4)

`scenarios: ch2-camp-rest, ch2-kingdom-day, ch2-kingdom-events, deadline-ladder`

## coop fixture ch4-rage-end (1)

`scenarios: choice-alliance`

## coop fixture ch2-curse (1)

`scenarios: choice-curse-branch`

## coop fixture ch3-tomb-exit (1)

`scenarios: choice-exit-event`

## coop fixture ch3-renown (1)

`scenarios: choice-faction`

## Ravaged Capital save (late fixture) (1)

`scenarios: random-ally-arrival`

Already clean on the PC (nothing to do): cutscene-steps, motion, respec, save-load-cross, zone-edge

Ran with failures or skips, need a fix or a different save: pool-wave (2 failed, 0 skipped), romance-counter-sync (0 failed, 6 skipped)
