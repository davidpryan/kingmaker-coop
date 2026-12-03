# Design: animate host-run units on the joined copy from their move intent

Status: being built (#452), behind the opt-in switch `motion` (both copies). Nothing here has run in the game.
Game version read: 2.1.7b (member names and call sites read from `Assembly-CSharp.dll` with reflection; "IL" means
"read from the method's body", not seen in a game run).

## 1. Today

A joined copy does not decide orders for units that are not the party's (enemies, neutral NPCs, summons):
`OnLocalRun` cancels the ones its own copy makes ("cancelled here: the host decides this"). The host runs its own
and **relays** every sendable one (`Session.OnLocalCommand`: "host decides: run and sent"), and the joined copy runs
the relayed order (`Execute`), so a relayed MoveTo or Attack already walks the unit with the game's own pathing.
What is not relayed: kinds the mod cannot describe (`Describe` returns null: continuous moves, cutscene moves in the
normal mode, approach parts of some orders), orders that reached a joined copy before it had the unit, orders lost
while it loaded, and units whose relayed order ended early here (blocked path, different target position). Those
units move only by the snapshot's corrections: about two a second, with each moving unit's velocity
(`Protocol.WriteVelocities`); `FeedbackSmooth` glides a unit toward the host's position for 0.25-0.5 s once it is
`FollowMinMetres` (0.75 m) off while moving, or beyond its tolerance, and teleports beyond twice the tolerance
(switch `glide`, guard rules `pos.glide`, `pos.glide.stuck`). Two things make the stop-and-go look (solver-435,
#455): the 0.75 m clause also glides units that a relayed order is already walking (the network delay alone puts
them that far behind), and `FeedbackSnapshotAge()` returns 0, so a glide aims at where the host's unit was, not
where it is by now. #455 fixes the age and keeps the velocity until the next snapshot; this design does not touch
that and is rebased on it.

So this design: (a) never fights a relayed order: a unit that a relayed command is walking or engaging gets no local
order, and counts as "followed" for the drift rule (no 0.75 m glides, corrections only beyond the tolerance);
(b) gives a local move only to a unit the host reports walking while no command walks it here.

## 2. What the game offers (2.1.7b)

- `UnitEntityData.Commands` (`UnitCommands`): `Move` (the running `UnitMoveTo` or null), `Standard`, `Attack`,
  `Raw`. `UnitMoveTo`: `Target` (Vector3), ctor `(Vector3 target, float approachRadius)`, `Orientation`, `Roaming`.
- `UnitCommand` (base): `IsRunning`, `IsFinished`, `TargetUnit`, `ApproachPoint`, `ApproachRadius`,
  `MovementType` (`UnitAnimationActionLocoMotion.WalkSpeedType`: Slow, Normal, Charge, Stealth; get/set),
  `OverrideSpeed` / `SpeedLimit` (float?, get/set), `AiAction`, `CreatedByPlayer`.
- `UnitEntityData.CurrentSpeedMps` (IL: the running command's `OverrideSpeed`, else `ModifiedSpeedMps` scaled by
  `MovementType` and combat). `UnitEntityData.DesiredOrientation` (set; the game turns the unit to it over frames),
  `GetLookAtAngle(Vector3)`.
- `UnitEntityView.AgentASP` (`UnitMovementAgent`): `IsReallyMoving`, `WantsToMove`, `Path` (`Pathfinding.Path`,
  public `vectorPath`; `ABPath.endPoint`). The destination itself is private (`m_Destination`, `m_NextWaypoint`); it is
  not needed: the command's `Target` / `ApproachPoint`, or the path's last point, give it.
- Who issues moves (IL): `ClickGroundHandler.RunCommand` (sets `MovementType`, `SpeedLimit`), `UnitRoamingController`
  (`MovementType` from the roaming settings, `UnitMoveTo.Roaming = true`), the AI brain (`AiAction`), cutscene
  commands. `UnitMoveController.Tick` walks every awake unit's agent (`TickMovement`) and copies the view position
  into `Position`; in turn-based combat it calls `InterruptMove` on units that may not move now.

## 3. The wire addition

An optional tagged block after the velocities (tag `0x4D`, then a count; same rule as the velocity block: an older
reader stops before it, a reader that does not find its tag rewinds). The host writes it only when its own `motion`
switch is on. Present = every unit not listed **stands**. Entry per listed unit:

| field | bytes | meaning |
|---|---|---|
| unit index | 2 | index into the snapshot's unit list |
| head | 1 | kind (2 bits: stand, move, engage), walk type (2 bits), has-speed, absolute |
| move: destination | 6 (12 if absolute) | x, y, z relative to the unit's snapshot position, Int16 at 5 cm (+-1638 m) |
| move: approach radius | 1 | 0.1 m units, up to 25.5 m |
| move: speed | 1 if has-speed | host's `CurrentSpeedMps`, 0.1 m/s units, up to 25.5 |
| engage: target index | 2 | the unit it fights (index into the same list) |

A walking unit costs 11 bytes (the velocity block already costs 12), an engaged one 5, a standing one 0; the block
header 5. The fake-game crowd snapshot (100 units, half moving) stays under `Crowd.BytesPerUnitBudget` (320 B); game
runs measured 213-241 B/unit, so a fight with every enemy moving adds about 5%. No protocol version bump: the
trailing-block rule already covers it.

**Host (what intent is read):** for each living non-party unit: `Commands.Move` running -> move to its `Target`
with its `ApproachRadius`, `MovementType`, speed; else a running command with a `TargetUnit` while the agent
`IsReallyMoving` (an attack or spell still approaching) -> move to its `ApproachPoint`; else the agent moving with a
path -> move to the path's last point; else a running command with a `TargetUnit` -> engage; else stand.

## 4. The joined copy's local order

- Only for units this copy does not run orders for (not the party, not owned here), alive, `CanMove`, view present,
  game mode Default, not paused, **not in turn-based combat** (first version: see 6).
- The order is `new UnitMoveTo(dest, approach)` with the host's `MovementType` and `OverrideSpeed` = host speed,
  run under `ApplyingRemote` (and the flag `MotionApplying`): `OnLocalRun` lets it through at its first line, nothing
  is sent (a joined copy never sends a non-party order anyway), and the order-origin design (`docs/design/order-
  origin.md`) classifies it `Remote` (ApplyingRemote beats all). `MotionApplying` lets a later classifier name it
  "motion". The mod keeps a reference to the command to recognise its own order later (arrived, replaced by the game).
- Never an attack, ability, interaction or any other command: the game part builds only `UnitMoveTo`; a source
  check in the tests holds it to that. Engage only turns the unit (`DesiredOrientation`) toward its target.
- Rules (game-free `Motion.Decide`): another command running here (a relayed order) -> nothing, the unit counts as
  followed; stand/engage -> stop our move; move, none running -> start unless already
  within approach + 0.3 m, or the same intent already arrived; move, ours running -> replace only when the
  destination moved by more than max(0.75 m, 20% of the distance left), or the walk type or speed changed. An order
  the game ended (`IsFinished`) with an unchanged intent counts as arrived and is not restarted. Guard rule
  `motion.order` (per unit) caps starts and replacements; tripped -> no local orders for that unit: corrections
  glide as before.

## 5. Drift policy

While our order or a relayed order is running for a unit, `FeedbackSmooth` no longer glides it just for being 0.75 m off while the
host reports it moving (that clause is what makes today's stop-and-go); it corrects only beyond the unit's tolerance
(already widened for moving units by `MovingTolerance`: half the round trip plus a snapshot interval of travel).
Beyond twice the tolerance it teleports as today. Counters: moves started, replaced, arrived, stopped, lost (ended
by something else), relayed (snapshots where a relayed order already walked the unit), drift glides while following, teleports while following.

## 6. Turn-based mode

The turn controller moves a unit only on its turn (`UnitMovementAgent.CanMoveInTurnBased`) and `UnitMoveController`
interrupts other moves; a local order on the joined copy could take part in its own copy's turn bookkeeping (a
guess). First version: in turn-based combat no local orders are made and running ones are stopped; corrections work
as before. A game run on `turns` / `spawn-turns` with `motion` on must show no change there.

## 7. What a game run must show

`motion` scenario on both copies (enemies spawned at 14 m walk to the party): on the client `motion` counts moves
started > 0 and drift glides well below today's glide count for the same scenario with `motion` off; `motion drift`
max under 3 m while they walk; enemies' walk animation plays (look); no attack or ability lines from the client's
own copy for enemies (`Non-party order` lines unchanged); no `motion.order` guard trips. Open questions only a run
answers: whether `OverrideSpeed` makes feet slide, whether the client's own AI brain or roaming controller
interrupts the local move (counted as "lost"), and how often an approach toward a moving target replaces.
