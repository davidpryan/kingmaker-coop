## 2026-12-09 — rays and touch spells wait for the host's attack dice (switch attackwait)

Coordinator's question after the sr-wait run: does a joined player's ray or touch spell roll its attack on the host?
It did not. `attackhost` replays the host's dice for every `RuleAttackRoll`, rays included, but a joined player's own
cast runs one round trip before the host's, so the dice were never there and the copy rolled its own; `attackwait` only
held `UnitAttack` swings. A ray could hit on one copy and miss on the other, and the spell's effect (and its spell
resistance check) then happened on one copy only. [IL] The roll is made in the ability's routine:
`AbilityDeliverProjectile.Deliver` (NeedAttackRoll) and `AbilityDeliverTouch.Deliver` build the `RuleAttackRoll`.
- New hook (owner `attackwait`): prefix on `AbilityExecutionProcess.Tick()`. On a joined copy, a process whose ability
  makes an attack roll and has a unit target is held before its first step until the host's attack dice for
  caster>target are in the store (`DecisionStore.Ready`), as long as a swing (1.5 s, more on a slow link). Once let go,
  never held again (`ConditionalWeakTable`). Never held: an instant delivery (`m_InstantDeliver`: an item used from the
  inventory is ticked in a loop by `ItemEntity`), a point target, the caster itself, a dead target.
- `attack-state` shows the spell hold's counters ("spells ..."). Scenario `ray-wait` (player 2 casts a ray three times).
- Tests: wiring checks in `AttackwaitTest`. Built against 2.1.7b (`coretypes: ok`); hook list regenerated. Whole
  suite: see the commit. Not run in the game.
- Open: Scorching Ray and other multi-ray spells make several rolls per cast; only the first is waited for (the host's
  rolls are made and sent together, so the rest should be there too). A touch spell's charge held in the hand is a
  separate ability use; [guess] its touch also goes through AbilityDeliverTouch.
