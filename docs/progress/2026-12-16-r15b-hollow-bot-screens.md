## 2026-12-16 — hollow rerun: layout-keep and kingdom-view get the bot steps they lacked

Both passed hollow on every PC run (latest job 2026-12-16-hollow68). Label: **TEST-FAULT** (a missing bot step); no change to
what the mod sends or refuses.

| Scenario | Skip | Fix |
|---|---|---|
| layout-keep | `C layout-swap {member} 0 1 -> slots 0 and 1 are both empty` | new `layout-fill <member> <slot> ... / undo`: puts the member's own abilities, then toggles, into empty slots on that copy (rule `PartyMemory.LayoutBook.FillPicks`, tested); both copies fill 0 and 1 the same way before the swap; always: undo |
| kingdom-view | `C kingdom-try rename -> refused only in the kingdom screen (mode Default)` | `kingdom-enter view` / `kingdom-leave view` on a joined copy open and leave its own view-only kingdom screen by the calls the host's steps use (GameHelper.EnterKingdomArea / LeaveKingdomArea, the world map button and the screen's exit); who may use them is `Kingdomsteps.ScreenWho` (tested); `kingdom-try screen` waits for the screen |

Checks: scenariolint `layout-unfilled` and `rename-outside-screen` (each flags its old file and nothing else).

Verified [IL 2.1.7b]: `UnitUISettings.SetSlot(slot, index)` is `Slots[index] = slot`; `TryToInitialize` fills bars only when the
`AutofillActionbarSlots` option is on; the fields `MechanicActionBarSlot.Unit`, `MechanicActionBarSlotAbility.Ability`,
`MechanicActionBarSlotActivableAbility.ActivatableAbility`; class `MechanicActionBarSlotEmpty`. `GameHelper.EnterKingdomArea` /
`LeaveKingdomArea` are the calls `H kingdom-enter` already makes. Guessed: that a joined copy's own entry into the kingdom screen is
handled as a player's (#269 view-only line, no host follow); that filled ability slots survive the host save's load as the
put-back expects; that the companion picked has an ability or toggle of its own.
Not run in the game. PC rerun: layout-keep kingdom-view. Bring back: the `layout-fill` and `kingdom-enter view` lines.
