## 2026-12-07 — player 2's clicks on map objects run on the host (switch "clickhost", game-data scan row 3)

Read from 2.1.7b's IL (NOTES.md, same date): a click uses a Direct map object at once (`ClickMapObjectHandler.TryInteract`
or an overtip -> `InteractionComponent.Interact(user)`, no order), so a Direct use that does not roll ran on player 2's
copy alone, and its story triggers (`GenericInteractionTrigger`, `DeviceInteractionTrigger`, `DoorInteractionViewTrigger`
on `IInteractionHandler`) never ran on the host. New `src/Clickhost.cs` (rule, `ClickhostTest`) and
`src/Game/GameBridge.Clickhost.cs`: on a joined copy, inside a click, a Direct non-rolling use by the player's own
character is skipped and sent as the existing tracked `local.interact` request (mode "all"); the host runs the whole
`Interact`. A loot container opens here (the window is the player's) and only its triggers are held back and sent (mode
"triggers"; the host raises the same `IInteractionHandler` call without opening a window). The camp fire keeps its own
path; another player's character is refused; proximity, scripts and relayed Approach orders are unchanged. Hooks: the
three click entries (prefix/postfix marking the click) and the three trigger types' `OnInteract`/`OnInteractionRestricted`;
`InteractiveObjectOvertipController.OnClick` added to `MultiHooked` (orderorigin hooks it too, all void). Bot actions
`click`, `clickhost-stats`, `clickhost-last`, `clickhost-ran`; scenario `p2-lever` (never run in the game). Compiled
against the real 2.1.7b dlls in the cloud (`tools/build-mcs.sh`: coretypes ok, hook list 210 of 210 match); hook list and
inventory regenerated. Twin `clickhost_other_used_here` caught. Tests: whole suite after merging main, see the last commit. Never run in the game.
