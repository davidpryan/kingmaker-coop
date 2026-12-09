## 2026-12-09 - group M (botui): layout-keep, lootwin, raise-after-death, and six verify-only scenarios

Not run in the game. Game members checked in the 2.1.7b IL (ikdasm of Assembly-CSharp.dll).

- layout-keep ("H layout-print 1: no action bar"): not a wrong UI instance. The bot reads `Descriptor.UISettings`, not a
  UI controller. `UnitUISettings.Slots` is null until the game first calls its private `GetSlot` (IL: it then allocates
  0x8c entries), so a member whose bar was never shown answered "no action bar", and the put-back after a load skipped
  such a member (helm and backpack included). Fix (c/b): `OwnlayoutSlots(ui)` allocates the array the same way; used by
  OwnlayoutRead, OwnlayoutPutBack and layout-swap. If the member's bar is then all empty, layout-swap answers "skip".
- lootwin ("C lootwin-window open: no loot window open"): cannot tell without logs (d). `loot-chest` answers "skip" when
  no container with items is within 40 m of the unit, and a skip does not stop the scenario; the next step then failed.
  Now `lootwin-window open` answers "skip" when no container was ordered open, and otherwise the fail names what was
  ordered. Lines that would decide: the client's `Bot: container '...' at x,z` log line (present = ordered, the unit did
  not reach it or the interaction was refused) and the answer of `C loot-chest`.
- raise-after-death: "down final" does kill. IL: UnitLifeController tick turns MarkedForDeath or ForceKill into Dead;
  in the death handler ForceKill sets IsFinallyDead at once, before the difficulty / DeathDoorCondition branch that put
  the "dead" case on death's door. `KillUnit` sets ForceKill. Revive (ResurrectAndFullRestore) clears it. Verdict a.
- energy-drain: a, #881 `protect {mine} off` before `negl-apply` plus the closer; FieldtripProtect takes a member.
- timed-buff-clock: a (b), #887 casts twice exactly like buffparams, which has the same lines; closer added.
- companion-away, duel-lock, autopause-name, stophold: a, #887 (SelectionManager.Instance, `orderhost` feature listed,
  refusals-mark, autopausehost off on the client). No SelectionManagerBase.Instance use is left in src/.

Tests: `tools/test-quiet.sh Bot` 185 ok / 0 failed (port offset 5000); build-mcs against the 2.1.7b libraries ok,
coretypes ok.
