## 2026-12-14 — vendor-buyback: gold first, and the bot (and the deal path) sell no item that sits in a slot

Nightly 2026-12-13, chunk q70d844631001: vendor-buyback failed "C buyback -> buying StandardHandaxe back costs 8, the
party has 2" (set-up: the scenario "vendor" before it spends the save's gold) and then every expect-instep differed:
the host's "H sell-mark" had sold a LightShield that the ranger (owned by the joined player) held in slot 3, and the
joined copy kept it worn (party.<ranger>.equip 3=LightShield; items.kinds 24 vs 23). "DESYNC not mended by resending
inv, eq" followed, and vendor-price (next in the chunk) passed only after the automatic resend of everything: its
RESYNCED line is this drift, not a fault of its own.

- sell-mark (and the plain "sell" action, GameBridge.cs) picked "any item with no Wielder". GUESSED [not checked in the
  IL]: an item in the weapon set not in use has no Wielder but has a HoldingSlot, so the bot sold worn gear. Both now
  also need `HoldingSlot == null`, as the sell-table bot action already did.
- The same "not worn" test guards the host's side of a joined player's deal (`GameBridge.Vendor.cs` count and move,
  `GameBridge.Vendorprice.cs`): a loose copy is now never confused with one held in an unused weapon set.
- vendor-buyback starts with "H reward gold 500" (as field-vendor).
- Check: scenariolint rule `buy-no-gold` now covers `buyback` too (selftest cases buyback-no-gold / buyback-gold; the old
  scenario gives 2 findings).

Still open (sync, not fixed here): when the host's game takes an item out of a slot of a character a joined player owns,
the joined copy kept it, and the "eq" resend did not take it off either. Bring back from the joined copy's log the lines
around "DESYNC not mended by resending inv, eq" (16:14, chunk q70d844631001, copy b).
Rerun on the PC: vendor,vendor-buyback,vendor-price. Not run in the game.
