## 2026-12-11 — The six minor never-synced gaps; a grapple scenario that needs no fixture

- `factdata` now also carries (rows 11-16 of `docs/research/never-synced.md`, second audit):
  - buff flags `<guid>.f0` (from a spell, not dispelable);
  - per-buff counters `<guid>.k<n>` on poison, save-or-die, save-each-round, afterbuff and damage-each-round components;
  - stealth spotters `spot.<unit>` (added with `AddSpottedBy`, removed from `m_SpottedBy`);
  - `mfd` (MarkedForDeath from stat damage);
  - ability resources `r.<resource>` of enemies in combat;
  - companion alignment `al.x`/`al.y` (party members other than the main character, who has `alignsync`);
  - `RespecsUsed` on a `#player` line.
  Not done, with reasons in the table: enemy spell slots, `SourceAreaEffectId`, formations, `FxActive`,
  `FreeformData`, perception ranks, guard sets, `DidTrigger`.
- Presence keys (holds, `mfd`, `spot.*`) are compared from the union of keys, so a key the host dropped is let go.
- Test first: the new `tests/FactdataTest.cs` checks (flags, poison counter, enemy resource, spotter, mark, alignment,
  respecs, with host and three joined players) failed before the rule and game part took them.
- Grapple scenario `tests/scenarios/fact-data-grapple.txt`: no fixture save is needed. The host spawns a Shambling Mound
  beside player 2's character and forces the hold with the new bot word `factdata-grab <member> on|off`, the same
  `UnitPartGrappleInitiator.Init`/`UnitPartGrappleTarget.Init` calls `ContextActionGrapple` makes (no buff, null context,
  which `UnitHelper.TryBreakFree` accepts [IL]). GUESSED: that the hold lasts the 4 s wait (break-free is tried once a
  round; if it frees early, both copies should still agree, but the hold itself would go untested).
- Every-mistake check: none (found by the scan, no failed run).

Ran: tools/test-quiet.sh whole suite (see PR); real build with the game libraries, coretypes ok; scenariolint 0
findings; preflight static and with the game libraries 0 findings. Not run in the game: fact-data and fact-data-grapple
are queued for the PC, on hold while it runs other tests.
