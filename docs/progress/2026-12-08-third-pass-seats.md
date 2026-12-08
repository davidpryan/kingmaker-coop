## 2026-12-08 — third review pass M10: seats with two key-less players of one name

After 714 (seats on) and 726 (rejoinhold by id) merged: two key-less "Ann"s who both dropped in a fight; the second one
reconnected first and was seated by the shared name on the first one's id, which ended the first one's drop wait.
`SeatFor` now skips seating by a shared key-less name and gives back the id the copy's `RejoinOf` names, when that id was
handed to the same name and is free. Test: `RejoinholdTest.SharedNameBoth` (3 failures on the old code). M11 does not
apply on main (717 merged without its shared-key `MemoryKey` change). Not run in the game.
