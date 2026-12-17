## 2026-12-17 — Gap scenario rerun: the drag's drop target and the window close fixed

**Rerun 2026-12-17 (job 2026-12-17-gap-rerun, main c1694798): 3 of 5 pass** (ui-levelup-save, ui-vendor-open, verbgate-refuse).
- ui-inv-drag: the new drop context said "drop onto a slot with an item (swap); from EquipSlot to ItemTypicalSlot (target
  holds an item)": every shown stash slot was full, so the bot dropped worn armour onto another item and the game refused the
  swap (TEST-FAULT). The unequip now drops on an empty stash slot widget (shown first, then the stash's other widgets) and
  skips with that reason when there is none.
- ui-inv-drag-gear: `always C ui-inv close` failed with "open now: True, mode Pause": the window hides over the next frames.
  The close now answers ok once asked (and says whether it is still drawn); a window really left open stops the next scenario
  at its start check, which names it.

Ran: real build `coretypes: ok`; whole suite `tools/test-quiet.sh --par 4` 10770 ok, 0 failed. Not run in the game since.
