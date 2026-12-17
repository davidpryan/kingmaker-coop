## 2026-12-17 — First PC run of the 19 gap scenarios (PR 1124): 14 pass, the window words' faults fixed

PC queue job `2026-12-16-gap-scenarios` (main 48600ac0). PASS on the first run: dialogfix-drift, recstream-gap, ui-spellbook,
itemtrig-ring, save-worker-big, dlgreplace-mirror, resync-askers-3, and all seven new table-of-four variants (resync-gold-4,
dungeon-hub-rest-4, prologue-hallway-trap-4, dungeon-state-same-4, ch6-pludok-fate-4, dlc-flag-guest-4, random-ally-arrival-4).

| Scenario | Result | Cause | Fix |
|---|---|---|---|
| ui-vendor-open, verbgate-refuse | could not start: the joined copy in mode FullScreenUi, "in the spellbook" | cascade: ui-spellbook's cleanup `ui-inv close` closed nothing while the spellbook tab was open (TEST-FAULT) | `ui-inv close` / new `ui-spell close` close the service window whichever tab is open, ok when none is; ui-spellbook ends `always C ui-spell close`; lint `option-not-restored` and BotTest #323 now require an `always` closer for `ui-inv open`, `ui-spell open`, `ui-vendor open`, `ui-level open`, `ui-drag begin` |
| ui-inv-drag-gear | main steps passed; the cleanup `always C ui-drag cancel` failed ("no drag is held") | a cleanup that fails after the drop consumed the drag (TEST-FAULT, rule "always-... after its own") | `ui-drag cancel` and `ui-vendor close` answer ok when nothing is held/open |
| ui-levelup-save | `ui-level done`: no level-up window open | the scenario's `H handoff` while the window was open makes the joined copy load the host's save, which closes every window: not the host save a player sees (TEST-FAULT) | the save while the window is open is now `H game-save quick 3` (a host save, no load on the joined copies) |
| ui-inv-drag | unequip by drop: "still worn (wanted: in the stash)" | NOT KNOWN. [IL 2.1.7b] `InventorySlotsController.HandleSlotDragEnd` takes `UIUtility.GetEndDragAction(from, to)`: 0 (onto an empty slot) and 1 (swap) go to its general path, which refuses with a bark when the worn slot will not give the item up; a host `give` during the hold may have redrawn the stash | the drop's answer now carries what the release looked like (`Uiwin.DropContext`: action, slot kinds, target occupied, start slot redrawn, slot refuses, game mode); the next run says which; cleanup fixed as above |

Ran: UiwinTest, scenariolint selftest (230 cases) and lint (0 findings), real build `coretypes: ok`, whole suite in the PR.
Not run in the game since. Next: rerun ui-inv-drag, ui-inv-drag-gear, ui-levelup-save, ui-vendor-open, verbgate-refuse.
