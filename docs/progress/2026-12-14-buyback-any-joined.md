## 2026-12-14 — vendor-buyback: "buyback any" on a joined copy finds the host's sale by the goods list

PC rerun 2026-12-14 (main 93506679), chunk q763451541002: after PR 1000's gold fix `vendor-buyback` got to step 37 and
failed "C buyback any -> fail: no sold goods (with a SellTime) in Bokken's stock on this copy", 5 s after `H sell-mark`.
Every fingerprint comparison before it passed (steps 9-33), so the vendor's goods are synced.

Is the buy-back list synced? Yes, by blueprint and count: the host's sale reaches the joined copy's vendor as a good in
"vendor.stock" (GameBridge.Vendor.cs ApplyVendorStock), but without `ItemEntity.SellTime`, which the mod never copied
(NOTES 2026-12-07). Checked in the 2.1.7b IL today: SellTime is set by `VendorLogic.Deal` and copied by
`ItemEntity.Split`, and read only by `VendorLogic.CleanupStoreItems` (drops sold trash older than
CleanupStoreItemsFrequency when trading opens). No price, no window reads it. So a joined player sees and can buy back
what the host sold (a joined copy's buy goes to the host, which finds it in its stock); the bot's "any" looked for the
one mark the joined copy never has. A test-bot fault, not a sync gap.

Fixed: `src/Buybackpick.cs` (game-free): "buyback any" takes a good with a SellTime (sold on this copy) first, else the
first good the host's last goods list for this vendor added here. Game part: ApplyVendorStock notes the blueprints it
added (`GameBridge.Botshop.cs` `_botshopHostAdded`, bot only); the answer says which way it picked. Test
`tests/BuybackpickTest.cs` (5 checks). NOTES.md and docs/game/README.md: the SellTime facts moved from unknown to [IL].
Real build against the 2.1.7b dlls: `coretypes: ok`. Game members: VendorLogic.Deal/CleanupStoreItems,
ItemEntity.SellTime/Split [IL, read today]; nothing new is called.
Rerun on the PC: vendor-buyback. Not run in the game.
