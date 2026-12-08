## 2026-12-08 — clickhost covers walk-up objects (the use at an order's arrival)

A game run found every chest of Old Sycamore is an Approach (walk-up) object, so the click rule never engaged and a
joined copy's arrival ran the chest's story triggers a second time (the host's relayed order runs them too). New
`Clickhost.DecideArrival` (tests in ClickhostTest) and a hook on `UnitInteractWithObject.OnAction`: on a joined copy,
this player's walk-up chest opens here with its triggers held and not sent; any other walk-up use is left to the host's
arrival. Scenarios `walkup-chest`, `walkup-lever`. Built against the 2.1.7b gamelibs: coretypes ok, 221/221 hooks.
Never run in the game.
