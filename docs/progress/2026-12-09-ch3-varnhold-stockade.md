# 2026-12-09 ch3-varnhold via the stockade

PC (PR 861 build): ch5-pitax and ch6-dreamscape saved; ch5-rushlight saved (its only failure is an `expect-instep` with no state check).
`goto-area VarnholdVarnhold_Enter` crashes the host's area load (NullReference in the navmesh lookup); `VarnholdStockade_Enter` loads without
a crash, in the area `VarnholdStockade`. The recipe and its check now use that entrance and area name. Not run in the game.
