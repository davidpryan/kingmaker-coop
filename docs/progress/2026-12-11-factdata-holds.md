## 2026-12-11 — Second never-synced audit; grapple and swallow-whole conditions follow the host

- Audit (`docs/research/never-synced.md`, "Second audit"): every hooked game method a joined copy skips, read in the IL
  for what else it writes, plus grapple/swallow, items, unit, player, kingdom and area save data. One real gap of note:
  the conditions grapple and swallow-whole parts set without a buff (CantMove, CantAct, untargetable). Six low ones
  listed, two leads ruled out (timed enchantments, non-lethal damage).
- `factdata` gains "hold.cm", "hold.ca", "hold.ut" keys: the host sends them while a unit's grapple or swallow part holds
  them; a joined copy without the part holds the same conditions (`UnitState.AddCondition(cond, null)` /
  `RemoveCondition(cond)`, `IsUntargetable.Retain/Release`) and lets go when the host's end, the switch goes off or the
  session ends.
- Test first: the new `tests/FactdataTest.cs` checks (grapple and swallow held and let go with host and three joined
  players) fail on the old `Factdata.Differences`, which skipped keys a joined copy did not have.
- Every-mistake check: none (found by the scan, no failed run).

Ran: tools/test-quiet.sh whole suite (10035 ok, 0 failed); real build with the game libraries, coretypes ok. Not run in the game:
needs a fixture with a grappling enemy (Shambling Mound) for a scenario; queued as a PC idea, no scenario yet.
