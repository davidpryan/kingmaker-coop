## 2026-12-08 — Every wire message type encoded and decoded in one suite (weak-spot sweep, test holes item 5)

Weak-spot sweep (thread "Find remaining co-op weak spots"): no suite encoded and decoded SaveEnd, Inventory, LootTake,
Equip or Bot, and none went over every `MsgType`. New `tests/ProtocolTest.cs` (49 checks): a filled sample of every type
(SnapDelta has its own suite) comes back field for field, and a new type without a sample fails the suite; every
cut-off copy of the 13 fixed-shape types, an unknown type and an empty packet are refused with an exception (Session
then ends that connection); list lengths past the decoder's limits (Inventory 20000, Equip 128, Lobby 64, SaveChunk,
Game, Flags) are refused, and the biggest real lists stay well inside them. No bug found; nothing in `src/` changed.
Whole suite on main of 2026-12-08 19:30: 8267 ok, 1 failed, the failure being main's own (topicdrift: `loot.closed` undeclared, fixed by PR 813).
