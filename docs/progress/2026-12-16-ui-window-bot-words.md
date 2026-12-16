## 2026-12-16 — Test bot drives the game's own windows (issue #1114)

Added `src/Game/GameBridge.Botui.cs`: words `ui-inv`, `ui-drag`, `ui-level`, `ui-spell`, `ui-vendor` that open the real windows and
call what their buttons and drag handlers call (`ItemSlot.StartDrag`, `ISlotsController.HandleSlotDragEnd`,
`ILevelUpInitiateUIHandler.HandleLevelUpStart`, `CharacterBuildController.Commit`, `SpellBookController.MemorizeWithSound`,
`SpellSlotItem.TryForgetSpell`, `IVendorUIHandler.HandleTradeStarted`, `VendorUI.Deal`). Game-free answers in `src/Uiwin.cs` + `tests/UiwinTest.cs`.
Scenarios: `ui-inv-drag`, `ui-inv-drag-gear`, `ui-levelup-save`, `ui-spellbook`, `ui-vendor-open`. IL facts: `docs/game/README.md`, "UI windows".

Ran (no game): `tools/build-mcs.sh` ending `coretypes: ok`; scenariolint 0 findings; preflight static and `--changed` 0 findings;
datacheck on each new scenario 0 findings; fullsuite budget strict exit 0; the test suite (see commit). Nothing ran in the game.
Not done: formation and action-bar drags, the camp window (not enough time to read their handlers); the vendor window is opened with the
conversation action's call, not by playing a conversation. No sync bug found: without a run there is nothing to fail first; the
scenarios are the check for "a redraw while a drag is held moves another item" (`ui-drag state` / `drop` say so).
