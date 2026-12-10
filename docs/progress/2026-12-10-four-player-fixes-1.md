## 2026-12-10 — Four-player table q923x002: map-travel-4 and spawn-trade-4 fixed (both test faults)

- map-travel-4 (37 pass, 1 fail, main 327aec8): C3's map click reached the host after the journey ended ("world map
  not taken: the party is already there"), so C3 counted no refusal. The journey is short; the clicks now come right
  after each copy sees the host travelling, with no waits or host step between them. Not a mod bug: C1 and C2 were refused.
- spawn-trade-4 (79 pass, 1 fail): `sell-put` took a StandardHandaxe that sat in a weapon set not in use (a slot but
  no wielder), so C3's equipment differed from the host's while it lay on the sell table (state check
  `party.<unit>.equip`; in step again after the deal). A player cannot sell a slotted item without unequipping it, so the
  bot handler (`src/Game/GameBridge.Selltable.cs`) now takes only loose items. Not a mod bug.
- Checks: real build with the game dlls, coretypes ok; preflight on both files 0 findings; `--static` 0.
- Whole suite: `test-quiet: 9646 ok, 0 failed, exit 0, 704 s`. Never run in the game; rerun both on the PC table of 4.
