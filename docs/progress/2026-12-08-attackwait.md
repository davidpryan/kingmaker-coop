## 2026-12-08 — player 2's swings wait for the host's dice (switch "attackwait")

**Problem (first Windows run).** Player 2's log: `host decision attack ... came after this copy rolled its own: host 20=17|hit, here 20=9|hit: dropped`,
then corrections (`Experience ... set to the host's 324 (was 306)`, `Kobold Sentinel set to the host's 18`). A joined copy swings with its own
character when its animation lands, which is one trip before the host has run the same order, so the host's dice (domain "attack",
`src/Attackroll.cs`) were never there. The old design note in `GameBridge.Attackroll.cs` ("the swing is never held") accepted that and left it to
the state check, which shows as flicker and drift and can diverge on kills.

**Fix.** The swing waits. `UnitCommand.Tick()` (public, non-virtual; read in the 2.1.7b IL with Cecil) sets the private `m_IsAnimationActHandled`
and calls `OnAction()` once the animation has acted; `UnitAttack.OnAction()` -> `TriggerAttackRule` makes the `RuleAttackWithWeapon` and with it the
`RuleAttackRoll`. A prefix on `Tick` (`AttackWaitPrefix` -> `GameBridge.AttackWaitHolds`, `src/Game/GameBridge.Attackwait.cs`) returns false for a
`UnitAttack` on a joined copy whose animation has acted, not yet handled, whose host result is not in the store, for at most 1.5 s of real time
(`AttackWait.MaxSeconds`, `src/Attackwait.cs`). The animation keeps playing; nothing is rolled or applied while it waits. The next tick asks again, the
tick that goes on runs `OnAction` and the attack roll finds the host's result in the store (`DecisionStore.Ready` only peeks, the roll still
takes it), replays the host's dice, and every outcome of the swing follows them. After 1.5 s the swing goes on and rolls its own as before; the
late host result is compared and dropped (counted). Cost: one round trip between the swing landing and its result showing. Not held: commands
without an animation act, a dead target, a host copy.

**Switch.** `attackwait` (client, default on like the other former opt-ins; needs `attackhost` on both copies; off = the old behaviour).
Bot: `C attack-wait expect [maxLate]`, and `attack-state` now prints the wait counters.

**Tests.** `AttackwaitTest` (new): the hold rule, `DecisionStore.Ready`, and 12 swings per network profile (`good-wifi`, `bad-link`) over the
simulated `LagTransport` with and without the wait: without it every host result comes late and every swing rolled its own (the bug, caught);
with it each swing uses the host's dice unless its wait ran out, and only those come late. Wiring checks read the hook, patch and switches.
Scenario `tests/scenarios/attack-wait.txt` (needs `autotest/lag.txt` = `bad-link`): attack-agree's fight with the wait on and
`C attack-wait expect 0`. Built against the 2.1.7b libraries, `coretypes: ok`; whole suite 6515 ok. Not run in the game.

**Open.** (1) Not seen in the game: whether the held tick leaves the swing animation looking right for a round trip (a frozen weapon) and
whether the `IsActed` frame is when a client's own swing reaches `OnAction`. (2) A swing the host never runs (cancelled there, target already
dead on the host) waits the full 1.5 s and then rolls its own, which also skews that pair's occurrence count until the drift rule
(`DriftThreshold`) re-aligns it. If the log shows `no host dice ... after 1.5 s` often, that is where to look. (3) Damage dice are still each
copy's own; the corrections set hit points as before.
