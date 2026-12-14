## 2026-12-14 — walkup-chest: the walk never reached the chest; clear the hostiles, say where the walker stood

walkup-chest failed "C clickhost-arrival held 1 -> fail: wanted 1; walk-up held 0" in the PC rerun round 2 (main 002dd67a,
q861b7dea1001; the story-box-pairs folder holds the same run). It is not covered by a later merge: it failed on today's main.
It passed once (fef3f04e, q886x019). Every clickhost counter was 0 on both copies after the 40 s walk, the chest was untouched
on both ("state=[p;0=u] items 3"), and the joined copy's metrics for the scenario showed atkwait swings (its own attacks), so
the walker most likely met a fight on the way (Old Sycamore has hostiles). Likely a set-up fault; not confirmed.

- Scenario: `H clear-enemies 100` + `wait 6` after both copies picked the chest (before, a kill's loot bag could be picked).
- Bot: `clickhost-arrival`'s FAIL now says how far the walker is from the object, its state, and whether the walker and the
  party are in combat (GameBridge.Clickhost; game members already used in the mod: `UnitEntityData.IsInCombat`,
  `Player.IsInCombat`, `CharacterName`, `Position`). The real build against the 2.1.7b dlls: coretypes ok.
- No triage label or lint yet: the cause is not confirmed. Rerun on the PC: walkup-chest. If it fails again, the FAIL line
  says where the walker was; bring back the joined copy's log lines between "walkup go" and "clickhost-arrival" that contain
  "combat", "attack", "Vyleen" or "interact".
- Ran: scenariolint (0), full preflight on walkup-chest (0 findings), whole suite `tools/test-quiet.sh --par 4`: 10202 ok, 0 failed. `always H cleanup` added for the kill (BotTest #323). Not run in the game.
